import { CredentialLockBusyError, MachineCredentialLock, describeErrorWithCause } from '@baizor/gamedev-cli-core';
import {
  createCloudCredentialProvider,
  readCloudAccessToken,
  refreshCloudAccessToken,
  type CloudCredentialProviderOptions,
} from './cloud-credentials.js';
import { verbose } from './ui.js';

/**
 * One Ctrl+C can arrive twice: from the terminal and, forwarded within milliseconds, from `npx`. A person does not press
 * it twice this fast.
 */
const SAME_SIGNAL_MS = 100;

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
  /** The signal that waited for the renewal was raised again. */
  private ending = false;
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

  /**
   * Until the sent renewal is saved, the first Ctrl+C or SIGTERM waits for it. A second one ends the process at once.
   * Listeners that were there before (the spinner's, which exits the process) are put back when the signal may act.
   */
  private holdSignals(): void {
    const signals: NodeJS.Signals[] = ['SIGINT', 'SIGTERM'];
    let received: { signal: NodeJS.Signals; at: number } | undefined;
    const onSignal = (signal: NodeJS.Signals) => {
      if (!received) {
        received = { signal, at: Date.now() };
        process.stderr.write('Saving the renewed ai-game.dev sign-in before the exit. Press Ctrl+C again to exit now.\n');
      } else if (Date.now() - received.at >= SAME_SIGNAL_MS) {
        received.signal = signal;
        this.releaseSignals();
      }
    };
    // `rawListeners` keeps the wrapper of a `once` listener, so it is put back as one.
    const held = signals.map(signal => {
      const listeners = process.rawListeners(signal) as NodeJS.SignalsListener[];
      process.on(signal, onSignal);
      for (const listener of listeners) process.removeListener(signal, listener);
      return { signal, listeners };
    });
    this.releaseSignals = () => {
      this.releaseSignals = () => {};
      for (const { signal, listeners } of held) {
        const added = (process.rawListeners(signal) as NodeJS.SignalsListener[]).filter(listener => listener !== onSignal);
        for (const listener of added) process.removeListener(signal, listener);
        for (const listener of [...listeners, ...added]) process.on(signal, listener);
        process.removeListener(signal, onSignal);
      }
      if (!received) return;
      if (process.platform === 'win32') {
        // `process.kill` would end the process without its listeners there, and with exit code 1.
        process.emit(received.signal, received.signal);
        process.exit(received.signal === 'SIGINT' ? 130 : 143);
      }
      this.ending = true;
      process.kill(process.pid, received.signal);
    };
  }

  private call(run: typeof readCloudAccessToken): Promise<string | undefined> {
    this.deadline = Date.now() + this.limitMs();
    const result = run(this.credentials).finally(() => {
      this.sent = false;
      this.releaseSignals();
      // With a listener the signal arrives a moment later: the command must not go on, and report a result, until then.
      if (this.ending) return new Promise<never>(() => {});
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
