// Copyright (c) 2024 Ivan Murzak. All rights reserved.
// Licensed under the Apache License, Version 2.0.

import * as fs from 'fs';
import * as path from 'path';
import {
  MachineCredentialProvider,
  MachineCredentialStore,
  MachineCredentialStoreUnreadableError,
  CredentialLockBusyError,
  HttpTokenRefresher,
  LoginRequiredError,
  describeErrorWithCause,
  MachineCredentialLock,
  unityAdapter,
} from '@baizor/gamedev-cli-core';
import { renewalSignals } from './signal-hold.js';
import { verbose } from './ui.js';
import { CLOUD_SERVER_BASE_URL } from './config.js';
import { SIGN_IN_READ_LIMIT_MS, SIGN_IN_RECHECK_MS, SIGN_IN_READ_TIMEOUT_MESSAGE, isReadTimeout } from './sign-in-store.js';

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
  /** A provider to use as it is, instead of building one from the options above (`TimedCloudSignIn`). */
  provider?: MachineCredentialProvider;
  /** The longest wait for the saved sign-in to be read; at most, and by default, the limit of the command (`limitSignInWait`). */
  readTimeoutMs?: number;
  /** Told that there is no token because the read ended at that limit: retry, do not sign in again. */
  onReadTimeout?: () => void;
}

/** What a caller that only reads the sign-in may ask to be told. */
export type ReadReport = Pick<CloudCredentialProviderOptions, 'onReadTimeout'>;

/**
 * Build a `MachineCredentialProvider` wired the way this CLI consumes it:
 * `HttpTokenRefresher` against the AS root, and `unity-mcp-cli` as the component-default client
 * id — used ONLY for `families.legacy` (a stored family's own `clientId` always wins, 04 §3).
 */
export function createCloudCredentialProvider(
  options: CloudCredentialProviderOptions = {},
  lock?: MachineCredentialLock,
): MachineCredentialProvider {
  const store = options.store ?? new MachineCredentialStore();
  const refresher = new HttpTokenRefresher({
    defaultServerBaseUrl: options.serverBaseUrl ?? CLOUD_SERVER_BASE_URL,
    ...(options.fetchImpl ? { fetchImpl: options.fetchImpl } : {}),
  });
  return new MachineCredentialProvider(store, refresher, {
    ...(lock ? { lock } : {}), // default: cli-core's, which waits up to 75 s
    defaultClientId: unityAdapter.clientId, // unity-mcp-cli
    onWarning: (message) => verbose(`[credential-provider] ${message}`),
    onTelemetry: (event) => verbose(`[credential-provider] ${event.type}: ${event.family} (${event.reason})`),
  });
}

/** cli-core takes a folder that is not writable for a lock that another process holds, and would wait for it in vain. */
function isWritable(directory: string): boolean {
  try {
    fs.accessSync(directory, fs.constants.W_OK);
    return true;
  } catch (err) {
    return (err as NodeJS.ErrnoException).code === 'ENOENT'; // created with the lock
  }
}

/** The store's lock within `budgetMs`. A store that cannot be locked (a read-only or full disk) counts as busy. */
export async function acquireCredentialLock(directory: string | undefined, budgetMs: number): Promise<MachineCredentialLock> {
  const lock = new MachineCredentialLock(directory, { acquireBudgetMs: Math.max(0, budgetMs), onWarning: verbose });
  if (!isWritable(path.dirname(lock.lockPath))) throw new CredentialLockBusyError(lock.lockPath, 0);
  try {
    await lock.acquire();
    return lock;
  } catch (err) {
    if (err instanceof CredentialLockBusyError) throw err;
    verbose(`Cannot lock the credential store: ${describeErrorWithCause(err)}`);
    throw new CredentialLockBusyError(lock.lockPath, 0);
  }
}

/**
 * A lock whose `withLock` holds another one. cli-core, which saves a renewed sign-in on `process.exit` too, refreshes and
 * releases the lock it was given: both go to the one that is held, or `credentials.lock` would stay behind for 60 s.
 */
export class ForwardingLock extends MachineCredentialLock {
  private inner: MachineCredentialLock | undefined;

  /** `fn` in the hold of the acquired `lock`, which is released after it. */
  protected async hold<T>(lock: MachineCredentialLock, fn: () => T | Promise<T>): Promise<T> {
    this.inner = lock;
    try {
      return await fn();
    } finally {
      this.inner = undefined;
      lock.release();
    }
  }

  override refresh(): boolean {
    return this.inner ? this.inner.refresh() : super.refresh();
  }

  override release(): void {
    if (this.inner) this.inner.release();
    else super.release();
  }
}

/** The longest wait of a tool command for the store's lock: longer than another process renews the sign-in (two requests of at most 15 s). */
let lockWaitMs = 40_000;

/** The longest wait for PowerShell to read the sign-in. Not a limit of the renewal: one that was sent is always finished. */
let readLimitMs = SIGN_IN_READ_LIMIT_MS;

/** For a command whose own `--timeout` may be shorter. */
export function limitSignInWait(timeoutMs: number): void {
  lockWaitMs = Math.min(lockWaitMs, timeoutMs);
  readLimitMs = Math.min(readLimitMs, timeoutMs);
}

function readTimeoutOf(options: CloudCredentialProviderOptions | undefined): number {
  return Math.max(0, Math.min(readLimitMs, options?.readTimeoutMs ?? readLimitMs));
}

/** The time left of `readTimeoutMs` for {@link ownToken}, once the token was read. */
function recheckTimeout(readTimeoutMs: number, startedAt: number): number {
  return Math.max(SIGN_IN_RECHECK_MS, startedAt + readTimeoutMs - Date.now());
}

/** The default provider's lock. After it gave up once it is only tried, not waited for, until it is free again. */
class ToolCommandLock extends ForwardingLock {
  private gaveUp = false;

  override async withLock<T>(fn: () => T | Promise<T>): Promise<T> {
    let lock: MachineCredentialLock;
    try {
      lock = await acquireCredentialLock(undefined, this.gaveUp ? 0 : lockWaitMs);
      this.gaveUp = false;
    } catch (err) {
      this.gaveUp = true;
      throw err;
    }
    return this.hold(lock, fn);
  }
}

/** Lazy singleton for the default (real per-machine) store — one provider per CLI process. */
let defaultProvider: MachineCredentialProvider | undefined;

let holdSignals = false;

/**
 * For the CLI's entry point: a Ctrl+C or SIGTERM waits until a renewal that the default provider sent is saved. Not on by
 * default, as `runTool` is also a library function.
 */
export function holdSignalsDuringRenewal(): void {
  holdSignals = true;
}

/** `work` with `provider`, which ends the hold of a renewal it sent. */
function held<T>(provider: MachineCredentialProvider, work: () => Promise<T>): Promise<T> {
  return holdSignals && provider === defaultProvider ? renewalSignals.run(work) : work();
}

function resolveProvider(options?: CloudCredentialProviderOptions): MachineCredentialProvider {
  if (options?.provider) return options.provider;
  if (options?.store || options?.serverBaseUrl || options?.fetchImpl) {
    return createCloudCredentialProvider(options);
  }
  defaultProvider ??= createCloudCredentialProvider(holdSignals ? { fetchImpl: renewalSignals.fetch(fetch) } : {}, new ToolCommandLock());
  return defaultProvider;
}

/**
 * `token`, when the cloud issued the sign-in: one of another server is not for ai-game.dev. Asked after the token was read,
 * as another tool may have replaced the sign-in since the command started.
 */
async function ownToken(provider: MachineCredentialProvider, options: CloudCredentialProviderOptions | undefined, timeoutMs: number, token: string | undefined): Promise<string | undefined> {
  const cloud = options?.serverBaseUrl ?? CLOUD_SERVER_BASE_URL;
  const state = await provider.store.readStateAsync({ timeoutMs });
  if (state.status === 'unreadable') throw new MachineCredentialStoreUnreadableError(state.reason, state.cause, state.codecFailure);
  const issuer = (state.status === 'ok' && state.credentials.serverTarget?.trim()) || cloud;
  try {
    if (new URL(issuer).origin === new URL(cloud).origin) return token;
  } catch {
    // Not a URL: not the cloud either.
  }
  verbose(`The stored sign-in is for ${issuer}, not for ${cloud}: not used`);
  return undefined;
}

/** TEST-ONLY: drop the cached default provider (e.g. after re-pointing HOME). */
export function resetCloudCredentialProviderForTests(): void {
  defaultProvider = undefined;
}

/**
 * Read a valid plugin-plane access token for a Cloud-mode call, PROACTIVELY refreshing under the
 * cross-process lock when the stored token is within the expiry skew. Returns `undefined` when the
 * machine is effectively not signed in — no credential, a dead family, an unreadable store, a read
 * that ended at its time limit (`onReadTimeout`), or a lock that stayed contended — so callers surface their actionable "not logged in" error instead
 * of issuing a silent unauthenticated request (defect E / D11). The precise reason is logged via
 * `verbose()` (never token bytes).
 */
export async function readCloudAccessToken(
  options?: CloudCredentialProviderOptions,
): Promise<string | undefined> {
  const provider = resolveProvider(options);
  const readTimeoutMs = readTimeoutOf(options);
  const startedAt = Date.now();
  try {
    const token = await held(provider, () => provider.getAccessToken({ family: 'plugin', readTimeoutMs }));
    return await ownToken(provider, options, recheckTimeout(readTimeoutMs, startedAt), token);
  } catch (err) {
    return degradeToSignedOut(err, 'read', options);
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
): Promise<string | undefined> {
  const provider = resolveProvider(options);
  const readTimeoutMs = readTimeoutOf(options);
  const startedAt = Date.now();
  try {
    const document = await held(provider, () => provider.refresh({ family: 'plugin', readTimeoutMs }));
    return await ownToken(provider, options, recheckTimeout(readTimeoutMs, startedAt), document.accessToken ?? document.families?.plugin?.accessToken ?? undefined);
  } catch (err) {
    return degradeToSignedOut(err, 'refresh', options);
  }
}

function degradeToSignedOut(err: unknown, operation: string, options: CloudCredentialProviderOptions | undefined): undefined {
  if (isReadTimeout(err)) {
    verbose(`Cloud credential ${operation}: ${SIGN_IN_READ_TIMEOUT_MESSAGE}`);
    options?.onReadTimeout?.();
    return undefined;
  }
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
