// Copyright (c) 2024 Ivan Murzak. All rights reserved.
// Licensed under the Apache License, Version 2.0.

import {
  MachineCredentialProvider,
  MachineCredentialStore,
  MachineCredentialStoreUnreadableError,
  CredentialLockBusyError,
  HttpTokenRefresher,
  LoginRequiredError,
  REFRESH_HTTP_TIMEOUT,
  describeErrorWithCause,
  unityAdapter,
} from '@baizor/gamedev-cli-core';
import { verbose } from './ui.js';
import { CLOUD_SERVER_BASE_URL } from './config.js';

/**
 * The CLI's single seam onto cli-core's `MachineCredentialProvider` (unified-machine-auth 02/04,
 * task d2 / W2). Every Cloud-mode Bearer the CLI presents comes through here — the provider owns
 * proactive refresh (inside the 60 s expiry skew), reactive refresh (driven by a hub 401), the
 * cross-process credential lock, and the family-aware machine-store view. The CLI never reads
 * `accessToken` raw off disk: a raw read returns a token that may be seconds from expiry (or past
 * it) with nobody refreshing, which is exactly the defect this module replaces
 * (the pre-d2 `readMachineStoreCloudToken`).
 */

/** Injectable construction options — tests point the provider at a temp store + a fake AS. */
export interface CloudCredentialProviderOptions {
  /** The credential store to serve from; defaults to the shared per-machine store. */
  store?: MachineCredentialStore;
  /** Authorization-server base for the refresh endpoint; defaults to the hosted cloud. */
  serverBaseUrl?: string;
  /** Injectable `fetch` for the refresher (tests). */
  fetchImpl?: typeof fetch;
}

/** The calls (by their abort signal) whose refresh token went to the server: it may be rotated there already. */
const presented = new WeakSet<AbortSignal>();

/**
 * Build a `MachineCredentialProvider` wired the way this CLI consumes it:
 * `HttpTokenRefresher` against the AS root, and `unity-mcp-cli` as the component-default client
 * id — used ONLY for `families.legacy` (a stored family's own `clientId` always wins, 04 §3).
 */
export function createCloudCredentialProvider(
  options: CloudCredentialProviderOptions = {},
): MachineCredentialProvider {
  const store = options.store ?? new MachineCredentialStore();
  const refresher = new HttpTokenRefresher({
    defaultServerBaseUrl: options.serverBaseUrl ?? CLOUD_SERVER_BASE_URL,
    ...(options.fetchImpl ? { fetchImpl: options.fetchImpl } : {}),
  });
  const markingRefresher: typeof refresher.refresh = (request) => {
    if (request.signal && !request.signal.aborted) presented.add(request.signal);
    return refresher.refresh(request);
  };
  return new MachineCredentialProvider(store, { refresh: markingRefresher }, {
    defaultClientId: unityAdapter.clientId, // unity-mcp-cli
    onWarning: (message) => verbose(`[credential-provider] ${message}`),
    onTelemetry: (event) => verbose(`[credential-provider] ${event.type}: ${event.family} (${event.reason})`),
  });
}

/** Lazy singleton for the default (real per-machine) store — one provider per CLI process. */
let defaultProvider: MachineCredentialProvider | undefined;

function resolveProvider(options?: CloudCredentialProviderOptions): MachineCredentialProvider {
  if (options?.store || options?.serverBaseUrl || options?.fetchImpl) {
    return createCloudCredentialProvider(options);
  }
  defaultProvider ??= createCloudCredentialProvider();
  return defaultProvider;
}

/** TEST-ONLY: drop the cached default provider (e.g. after re-pointing HOME). */
export function resetCloudCredentialProviderForTests(): void {
  defaultProvider = undefined;
}

/**
 * Read a valid plugin-plane access token for a Cloud-mode call, PROACTIVELY refreshing under the
 * cross-process lock when the stored token is within the expiry skew. Returns `undefined` when the
 * machine is effectively not signed in — no credential, a dead family, an unreadable store, or a
 * lock that stayed contended — so callers surface their actionable "not logged in" error instead
 * of issuing a silent unauthenticated request (defect E / D11). The precise reason is logged via
 * `verbose()` (never token bytes).
 */
export async function readCloudAccessToken(
  options?: CloudCredentialProviderOptions,
  signal?: AbortSignal,
): Promise<string | undefined> {
  const provider = resolveProvider(options);
  try {
    return await provider.getAccessToken({ family: 'plugin', signal });
  } catch (err) {
    return degradeToSignedOut(err, 'read');
  }
}

/**
 * REACTIVELY refresh the plugin-plane family now — the hub answered 401 while the local expiry
 * still looked fine (revocation, clock skew). Runs the same locked critical section as the
 * proactive path. Returns the fresh access token, or `undefined` when the family is dead /
 * signed out (the caller falls back to its "not logged in" error).
 */
export async function refreshCloudAccessToken(
  options?: CloudCredentialProviderOptions,
  signal?: AbortSignal,
): Promise<string | undefined> {
  const provider = resolveProvider(options);
  try {
    const document = await provider.refresh({ family: 'plugin', signal });
    return document.accessToken ?? document.families?.plugin?.accessToken ?? undefined;
  } catch (err) {
    return degradeToSignedOut(err, 'refresh');
  }
}

/**
 * How long a renewal that was sent may still run once its caller's time is up: the server may have rotated the refresh
 * token already, and leaving before the new one is saved signs the machine out. Two requests (cli-core repeats a failed
 * one once) and the pause between them.
 */
export const RENEWAL_SETTLE_MS = 2 * REFRESH_HTTP_TIMEOUT + 5_000;

const MAX_TIMER_MS = 2 ** 31 - 1;

/** The stop functions of the running {@link cloudTokenWithin} calls. */
const running = new Set<() => Promise<unknown>>();

/**
 * {@link readCloudAccessToken} or {@link refreshCloudAccessToken} for a command with a time limit. Never throws: no token
 * in time, or an error of the credential store (a read-only or full disk), is `undefined`. Waiting for the store's lock
 * ends at `timeoutMs`; a renewal already sent gets up to `settleMs` more.
 */
export function cloudTokenWithin(
  call: typeof readCloudAccessToken | typeof refreshCloudAccessToken,
  timeoutMs: number,
  options?: CloudCredentialProviderOptions,
  settleMs = RENEWAL_SETTLE_MS,
): Promise<string | undefined> {
  const controller = new AbortController();
  const { signal } = controller;
  const timers: NodeJS.Timeout[] = [];
  let giveUp: () => void = () => undefined;
  const gaveUp = new Promise<undefined>((resolve) => { giveUp = () => resolve(undefined); });
  const token = call(options, signal).catch((err: unknown) => {
    verbose(`Cloud credential store failed: ${describeErrorWithCause(err)}`);
    return undefined;
  });
  const stop = (): Promise<unknown> => {
    if (presented.has(signal)) {
      timers.push(setTimeout(giveUp, settleMs));
    } else {
      controller.abort(); // nothing was sent, and nothing will be
      giveUp();
    }
    return result;
  };
  timers.push(setTimeout(() => void stop(), Math.min(timeoutMs, MAX_TIMER_MS)));
  running.add(stop);
  const result = Promise.race([token, gaveUp]).finally(() => {
    running.delete(stop);
    timers.forEach(clearTimeout);
  });
  return result;
}

/** Before `process.exit`: drop the {@link cloudTokenWithin} calls that sent nothing, wait for the ones that did. */
export async function settleCloudTokens(): Promise<void> {
  await Promise.all([...running].map((stop) => stop()));
}

function degradeToSignedOut(err: unknown, operation: string): undefined {
  if (err instanceof LoginRequiredError) {
    verbose(`Cloud credential ${operation}: login required (${err.message})`);
    return undefined;
  }
  if (err instanceof MachineCredentialStoreUnreadableError) {
    verbose(`Cloud credential ${operation}: store unreadable — sign in again to replace it (${err.message})`);
    return undefined;
  }
  if (err instanceof CredentialLockBusyError) {
    verbose(`Cloud credential ${operation}: credential store busy — retry shortly (${err.message})`);
    return undefined;
  }
  throw err;
}
