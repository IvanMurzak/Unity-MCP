import { CredentialLockBusyError, MachineCredentialLock, describeErrorWithCause } from '@baizor/gamedev-cli-core';
import {
  createCloudCredentialProvider,
  readCloudAccessToken,
  refreshCloudAccessToken,
  type CloudCredentialProviderOptions,
} from './cloud-credentials.js';
import { verbose } from './ui.js';

/**
 * The machine's ai-game.dev sign-in for a command with a time limit (`status`, `wait-for-ready`), one instance per run.
 * Same credential handling as the tool commands, except: waiting for the store's lock ends at the limit, no renewal is
 * sent after it, and a store that cannot be locked (a read-only or full disk) counts as busy instead of throwing. A token
 * that is still valid is then used as it is.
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
  private releaseSignals: () => void = () => {};
  private running: Promise<unknown> = Promise.resolve();
  private sends = 0;
  private renewed = false;

  /** `limitMs`: the time a call may take, asked when it starts. */
  constructor(private readonly limitMs: () => number, options: CloudCredentialProviderOptions = {}) {
    const send = options.fetchImpl ?? fetch;
    const lock = new TimedLock(options.store?.baseDirectory, () => (this.stopped ? 0 : this.deadline - Date.now()), () => this.sent);
    this.credentials = {
      provider: createCloudCredentialProvider({
        ...options,
        fetchImpl: (...request) => {
          if (!this.sent) this.holdSignals();
          this.sent = true;
          this.sends++;
          return send(...request);
        },
      }, lock),
    };
  }

  /** The stored access token, renewed when it is about to expire; undefined when there is no usable one. */
  read(): Promise<string | undefined> {
    return this.call(readCloudAccessToken);
  }

  /**
   * The new access token after the server refused the stored one; undefined when it did not work. Done once: only a call
   * that sent nothing, as the store was locked, may be repeated.
   */
  async renew(): Promise<string | undefined> {
    if (this.renewed) return undefined;
    const sends = this.sends;
    const token = await this.call(refreshCloudAccessToken);
    this.renewed = token !== undefined || this.sends > sends;
    return token;
  }

  /** Before the process ends: sends nothing more, and waits for a renewal that was sent. */
  async settle(): Promise<void> {
    this.stopped = true;
    if (this.sent) await this.running;
  }

  /** Until the sent renewal is saved, the first Ctrl+C or SIGTERM waits for it. A second one ends the process at once. */
  private holdSignals(): void {
    const signals: NodeJS.Signals[] = ['SIGINT', 'SIGTERM'];
    let received: NodeJS.Signals | undefined;
    const onSignal = (signal: NodeJS.Signals) => {
      const second = received !== undefined;
      received = signal;
      if (second) this.releaseSignals();
      else process.stderr.write('Saving the renewed ai-game.dev sign-in before the exit. Press Ctrl+C again to exit now.\n');
    };
    for (const s of signals) process.on(s, onSignal);
    this.releaseSignals = () => {
      this.releaseSignals = () => {};
      for (const s of signals) process.removeListener(s, onSignal);
      if (!received) return;
      // As the signal alone would have ended it; Windows has no such exit codes of its own.
      if (process.platform === 'win32') process.exit(received === 'SIGINT' ? 130 : 143);
      process.kill(process.pid, received);
    };
  }

  private call(run: typeof readCloudAccessToken): Promise<string | undefined> {
    this.deadline = Date.now() + this.limitMs();
    const result = run(this.credentials).finally(() => {
      this.sent = false;
      this.releaseSignals();
    });
    this.running = result.catch(() => undefined);
    return result;
  }
}

/** The lock of the credential store, waited for no longer than `remainingMs`. Once `sent`, a repeat is always allowed. */
class TimedLock extends MachineCredentialLock {
  constructor(
    private readonly directory: string | undefined,
    private readonly remainingMs: () => number,
    private readonly sent: () => boolean,
  ) {
    super(directory);
  }

  override async withLock<T>(fn: () => T | Promise<T>): Promise<T> {
    const lock = new MachineCredentialLock(this.directory, { acquireBudgetMs: Math.max(0, this.remainingMs()), onWarning: verbose });
    const busy = () => new CredentialLockBusyError(this.lockPath, 0);
    try {
      await lock.acquire();
    } catch (err) {
      if (err instanceof CredentialLockBusyError) throw err;
      verbose(`Cannot lock the credential store: ${describeErrorWithCause(err)}`);
      throw busy();
    }
    try {
      if (!this.sent() && this.remainingMs() <= 0) throw busy();
      return await fn();
    } finally {
      lock.release();
    }
  }
}
