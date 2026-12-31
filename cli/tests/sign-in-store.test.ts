// A saved sign-in that cannot be read in time, or written: what is said about it, and how long the CLI waits.
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  MachineCredentialStore,
  MachineCredentialStoreUnreadableError,
  MachineCredentialStoreUnwritableError,
  STORED_SIGN_IN_READ_TIMEOUT_REASON,
} from '@baizor/gamedev-cli-core';
import { SIGN_IN_READ_TIMEOUT_MESSAGE, isReadTimeout, savedSignInStatus, signInError } from '../src/utils/sign-in-store.js';

let dir: string;
beforeEach(() => { dir = fs.mkdtempSync(path.join(os.tmpdir(), 'sign-in-store-')); });
afterEach(() => fs.rmSync(dir, { recursive: true, force: true }));

describe('a sign-in that could not be saved', () => {
  const failed = (cause: unknown) => signInError(new MachineCredentialStoreUnwritableError('three possible causes', cause)).message;

  it('names its one reason, not all of them', () => {
    const cases = {
      'could not be started': signInError(Object.assign(new MachineCredentialStoreUnwritableError('three possible causes'), { codecFailure: 'no_host' })).message,
      'did not answer in time': failed(Object.assign(new Error('x'), { code: 'ETIMEDOUT' })),
      'blocks PowerShell': failed(Object.assign(new Error('x'), { code: 'EPERM' })),
      'could not encrypt it': failed(new Error('x')),
    };
    for (const [reason, message] of Object.entries(cases)) {
      expect(Object.keys(cases).filter((other) => message.includes(other))).toEqual([reason]);
      expect(message).toMatch(/^The sign-in could not be saved on this computer\./);
      expect(message).not.toContain('three possible causes');
    }
  });

  it('is told from every other error, which is kept', () => {
    const other = new Error('network');
    expect(signInError(other)).toBe(other);
  });
});

it('only a read that timed out means "retry", not a write', () => {
  const late = Object.assign(new Error('x'), { code: 'ETIMEDOUT' });
  expect(isReadTimeout(new MachineCredentialStoreUnreadableError(STORED_SIGN_IN_READ_TIMEOUT_REASON, undefined, 'timeout'))).toBe(true);
  expect(isReadTimeout({ kind: 'no-login', reason: 'r', codecFailure: 'timeout' })).toBe(true);
  expect(isReadTimeout(new MachineCredentialStoreUnreadableError('r', undefined, 'refused'))).toBe(false);
  expect(isReadTimeout(new MachineCredentialStoreUnwritableError('r', late))).toBe(false);
  expect(isReadTimeout(undefined)).toBe(false);
  expect(SIGN_IN_READ_TIMEOUT_MESSAGE).not.toMatch(/login/);
});

it('knows whether there is a saved sign-in without decrypting it', () => {
  const codec = { encrypt: (b: Buffer) => b, decrypt: vi.fn((b: Buffer) => b) };
  const store = new MachineCredentialStore(dir, codec);
  expect(savedSignInStatus(store)).toBe('missing');
  fs.writeFileSync(store.credentialsPath, '');
  expect(savedSignInStatus(store)).toBe('missing');
  fs.writeFileSync(store.credentialsPath, 'encrypted');
  expect(savedSignInStatus(store)).toBe('ok');
  expect(codec.decrypt).not.toHaveBeenCalled();
});
