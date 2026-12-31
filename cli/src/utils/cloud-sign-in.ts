import { CredentialLockBusyError, MachineCredentialLock } from '@baizor/gamedev-cli-core';
import {
  acquireCredentialLock,
  createCloudCredentialProvider,
  readCloudAccessToken,
  refreshCloudAccessToken,
  type CloudCredentialProviderOptions,
  type ReadReport,
} from './cloud-credentials.js';
import { renewalSignals } from './signal-hold.js';

/**
 * The machine's ai-game.dev sign-in for a command with a time limit (`status`, `wait-for-ready`), one instance per run.
 * Same credential handling as the tool commands, except: reading the store and waiting for its lock end at the limit, no first renewal
 * request starts after it, and a store that cannot be locked (a read-only or full disk) counts as busy instead of throwing.
 * A token that is still valid is then used as it is.
 *
 * A renewal that was sent is always finished, up to 35 s past the limit (two requests of at most 15 s: cli-core repeats a
 * failed one once): the server may have rotated the refresh token already, and leaving before the new one is saved signs
 * the machine out. Only a sign-in stored without a client id (by an old plugin) may need more requests.
 */
export class TimedCloudSignIn {
  private readonly credentials: CloudCredentialProviderOptions;
  private deadline = 0;
  private stopped = false;
  /** The running call sent the refresh token: the process must not end before it is done. */
  private sent = false;
  private running: Promise<unknown> = Promise.resolve();
  private sends = 0;
  private renewed = false;
  private deferredBeforeSend = false;
  private readonly createProvider: () => ReturnType<typeof createCloudCredentialProvider>;
  /** The last {@link renew} gave no token because the sign-in could not be read in time. */
  renewReadTimedOut = false;

  /** `limitMs`: the time a call may take, asked when it starts; `maxLockWaitMs`: how much of it may go into the wait for the lock. */
  constructor(private readonly limitMs: () => number, options: CloudCredentialProviderOptions = {}, maxLockWaitMs = Infinity) {
    const send = options.fetchImpl ?? fetch;
    const heldSend = renewalSignals.fetch(send);
    const lock = new TimedLock(options.store?.baseDirectory, () => (this.stopped ? 0 : this.deadline - Date.now()), () => this.sent, maxLockWaitMs);
    this.createProvider = () => createCloudCredentialProvider({
      ...options,
      fetchImpl: (...request) => {
        // The provider re-reads the store after acquiring the lock. That I/O
        // can exhaust the budget too: check again before the first dispatch.
        // Once sent, retries must finish even after expiry or settle().
        if (!this.sent && (this.stopped || Date.now() >= this.deadline)) {
          this.deferredBeforeSend = true;
          throw new CredentialLockBusyError(lock.lockPath, 0);
        }
        this.deferredBeforeSend = false;
        this.sent = true;
        this.sends++;
        return heldSend(...request);
      },
    }, lock);
    this.credentials = {
      serverBaseUrl: options.serverBaseUrl,
      provider: this.createProvider(),
    };
  }

  /** The stored access token, renewed when it is about to expire; undefined when there is no usable one. */
  read(report: ReadReport = {}): Promise<string | undefined> {
    return this.call(readCloudAccessToken, report);
  }

  /**
   * The new access token after the server refused the stored one; undefined when it did not work. Done once: only a call
   * that sent nothing because of lock contention or deadline expiry may be repeated.
   */
  async renew(): Promise<string | undefined> {
    if (this.renewed) return undefined;
    const sends = this.sends;
    this.renewReadTimedOut = false;
    const token = await this.call(refreshCloudAccessToken, { onReadTimeout: () => { this.renewReadTimedOut = true; } });
    this.renewed = token !== undefined || this.sends > sends;
    return token;
  }

  /** Before the process ends: sends nothing more, and waits for a renewal that was sent. */
  async settle(): Promise<void> {
    this.stopped = true;
    if (this.sent) await this.running;
  }

  private call(run: typeof readCloudAccessToken, report: ReadReport = {}): Promise<string | undefined> {
    const readTimeoutMs = this.limitMs();
    this.deadline = Date.now() + readTimeoutMs;
    const provider = this.credentials.provider;
    const sends = this.sends;
    const result = renewalSignals.run(() => run({ ...this.credentials, readTimeoutMs, ...report })).finally(() => {
      if (this.deferredBeforeSend && this.credentials.provider === provider) {
        // cli-core records an attempt before invoking fetch. Discard that
        // cooldown only when this call deferred without sending any HTTP.
        if (this.sends === sends) this.credentials.provider = this.createProvider();
        this.deferredBeforeSend = false;
      }
      this.sent = false;
    });
    this.running = result.catch(() => undefined);
    return result;
  }
}

/** The lock of the credential store, waited for no longer than `remainingMs` and `maxWaitMs`. Once `sent`, a repeat is always allowed. */
class TimedLock extends MachineCredentialLock {
  constructor(
    private readonly directory: string | undefined,
    private readonly remainingMs: () => number,
    private readonly sent: () => boolean,
    private readonly maxWaitMs: number,
  ) {
    super(directory);
  }

  override async withLock<T>(fn: () => T | Promise<T>): Promise<T> {
    const lock = await acquireCredentialLock(this.directory, Math.min(this.maxWaitMs, this.remainingMs()));
    try {
      if (!this.sent() && this.remainingMs() <= 0) throw new CredentialLockBusyError(this.lockPath, 0);
      return await fn();
    } finally {
      lock.release();
    }
  }
}
