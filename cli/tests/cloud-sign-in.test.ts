// Copyright (c) 2026 Ivan Murzak. All rights reserved.
// Licensed under the Apache License, Version 2.0.

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { MachineCredentialLock, MachineCredentialStore } from '@baizor/gamedev-cli-core';
import { TimedCloudSignIn } from '../src/utils/cloud-sign-in.js';
import { renewalSignals } from '../src/utils/signal-hold.js';

const SERVER = 'https://sign-in-deadline.example.invalid';
const OLD_ACCESS = 'synthetic-old-access';
const OLD_REFRESH = 'synthetic-refresh-1';
const FRESH = 'synthetic-fresh-access';
const ROTATED = 'synthetic-refresh-2';

function reply(): Response {
  return new Response(JSON.stringify({
    access_token: FRESH, refresh_token: ROTATED, expires_in: 3600, token_type: 'Bearer',
  }), { status: 200, headers: { 'Content-Type': 'application/json' } });
}

describe('TimedCloudSignIn send deadline', () => {
  let directory: string;
  let store: MachineCredentialStore;
  let clock: number;

  beforeEach(() => {
    directory = fs.mkdtempSync(path.join(os.tmpdir(), 'unity-sign-in-deadline-'));
    store = new MachineCredentialStore(path.join(directory, 'store'));
    clock = Date.now();
    store.write({
      version: 1, clientId: 'unity-mcp-cli', serverTarget: SERVER,
      accessToken: OLD_ACCESS, refreshToken: OLD_REFRESH,
      // Still valid, but inside the provider's proactive-renewal window.
      expiresAt: new Date(clock + 30_000).toISOString(),
    });
    // Advance the clock at specific I/O boundaries, without relying on DPAPI speed.
    vi.spyOn(Date, 'now').mockImplementation(() => clock);
    // Main now reads asynchronously with a real-time PowerShell timeout. These
    // dispatch tests control time at read boundaries; keep real encrypted-store
    // I/O, without making its wall-clock speed consume the synthetic budget.
    vi.spyOn(store, 'readStateAsync').mockImplementation(async () => store.readState());
  });

  afterEach(() => {
    vi.restoreAllMocks();
    if (!path.resolve(directory).startsWith(path.resolve(os.tmpdir()) + path.sep)) {
      throw new Error('Unexpected temporary directory');
    }
    fs.rmSync(directory, { recursive: true, force: true });
  });

  function afterLockedRead(effect: () => void): void {
    const read = store.readState.bind(store);
    let reads = 0;
    vi.spyOn(store, 'readState').mockImplementation(() => {
      const result = read();
      if (++reads === 2) effect();
      return result;
    });
  }

  it.each(['read', 'renew'] as const)('defers a first %s send when the locked read reaches the deadline, then allows a later attempt', async method => {
    const before = fs.readFileSync(store.credentialsPath);
    afterLockedRead(() => { clock += 100; });
    const fetchImpl = vi.fn(async () => reply());
    const timed = new TimedCloudSignIn(() => 100, { store, serverBaseUrl: SERVER, fetchImpl });

    expect(await timed[method]()).toBe(method === 'read' ? OLD_ACCESS : undefined);
    expect(fetchImpl).not.toHaveBeenCalled();
    expect(fs.readFileSync(store.credentialsPath)).toEqual(before);
    expect(fs.existsSync(new MachineCredentialLock(store.baseDirectory).lockPath)).toBe(false);
    expect(renewalSignals.holding).toBe(false);

    clock += 1000;
    expect(await timed.renew()).toBe(FRESH);
    expect(fetchImpl).toHaveBeenCalledTimes(1);
    expect(store.read()?.refreshToken).toBe(ROTATED);
    expect(await timed.renew()).toBeUndefined();
    expect(fetchImpl).toHaveBeenCalledTimes(1);
  }, 30_000);

  it('does not start a first request after settle during the locked store read', async () => {
    const before = fs.readFileSync(store.credentialsPath);
    const fetchImpl = vi.fn(async () => reply());
    const timed = new TimedCloudSignIn(() => 100, { store, serverBaseUrl: SERVER, fetchImpl });
    afterLockedRead(() => { void timed.settle(); });

    expect(await timed.renew()).toBeUndefined();
    expect(fetchImpl).not.toHaveBeenCalled();
    expect(fs.readFileSync(store.credentialsPath)).toEqual(before);
    expect(await timed.renew()).toBeUndefined();
    expect(fetchImpl).not.toHaveBeenCalled();
  }, 30_000);

  it('finishes and saves a request already started before expiry, while settle waits', async () => {
    let sent!: () => void;
    const started = new Promise<void>(resolve => { sent = resolve; });
    let answer!: (response: Response) => void;
    const response = new Promise<Response>(resolve => { answer = resolve; });
    const fetchImpl = vi.fn(async () => {
      clock += 200;
      sent();
      return response;
    });
    const timed = new TimedCloudSignIn(() => 100, { store, serverBaseUrl: SERVER, fetchImpl });
    const renewal = timed.renew();
    await started;
    let settled = false;
    const settling = timed.settle().then(() => { settled = true; });
    try {
      await Promise.resolve();
      expect(settled).toBe(false);
    } finally {
      // Release the fake response even if an assertion fails, so the lock and
      // signal hold finish before the temporary store is removed.
      answer(reply());
      await Promise.all([renewal, settling]);
    }

    expect(await renewal).toBe(FRESH);
    expect(fetchImpl).toHaveBeenCalledTimes(1);
    expect(store.read()?.refreshToken).toBe(ROTATED);
    expect(renewalSignals.holding).toBe(false);
  }, 30_000);

  it('allows a safe lost-response retry beyond the deadline and after settle, then saves it', async () => {
    let sent!: () => void;
    const started = new Promise<void>(resolve => { sent = resolve; });
    let calls = 0;
    const fetchImpl = vi.fn(async (_url: string | URL | Request, init?: RequestInit) => {
      expect(new URLSearchParams(String(init?.body)).get('refresh_token')).toBe(OLD_REFRESH);
      if (++calls === 1) {
        clock += 200;
        sent();
        throw new TypeError('synthetic lost renewal response');
      }
      return reply();
    });
    const timed = new TimedCloudSignIn(() => 100, { store, serverBaseUrl: SERVER, fetchImpl });
    const renewal = timed.renew();
    await started;
    const settling = timed.settle();

    expect(await renewal).toBe(FRESH);
    await settling;
    expect(fetchImpl).toHaveBeenCalledTimes(2);
    expect(store.read()?.refreshToken).toBe(ROTATED);
  }, 30_000);

  it('does not rearm a renewal that really sent requests and exhausted its retry', async () => {
    const fetchImpl = vi.fn(async () => {
      clock += 200;
      return new Response(JSON.stringify({ error: 'temporarily_unavailable' }), {
        status: 503, headers: { 'Content-Type': 'application/json' },
      });
    });
    const timed = new TimedCloudSignIn(() => 100, { store, serverBaseUrl: SERVER, fetchImpl });

    expect(await timed.renew()).toBeUndefined();
    expect(fetchImpl).toHaveBeenCalledTimes(2);
    clock += 1000;
    expect(await timed.renew()).toBeUndefined();
    expect(fetchImpl).toHaveBeenCalledTimes(2);
    expect(store.read()?.refreshToken).toBe(OLD_REFRESH);
  }, 30_000);
});
