/**
 * One Ctrl+C can arrive twice: from the terminal and, forwarded within milliseconds, from `npx`. A person does not press
 * it twice this fast.
 */
const SAME_SIGNAL_MS = 100;

/** A listener that does not end the process on the raised signal lets the command go on after this. */
const SIGNAL_ARRIVAL_MS = 1000;

/** Node hands a signal to its listeners when the event loop polls: surely between two of these. */
const nextTurn = () => new Promise<void>(resolve => { setImmediate(resolve); });

const SIGNALS: NodeJS.Signals[] = ['SIGINT', 'SIGTERM'];

/**
 * Keeps Ctrl+C and SIGTERM from ending the process between sending a refresh token and saving the new one: the server
 * may have rotated it already, so the sign-in would be lost and the lock of the credential store left behind.
 *
 * Signals act as usual until {@link fetch} sends a request in work given to {@link run}. From then on the first signal
 * waits for that work, then it is raised again; a second one acts at once. For the CLI only: a library must not touch the
 * signals of its host. One per process, `renewalSignals`: two would hold back and put back the listeners of each other.
 */
class SignalHold {
  private running = 0;
  private release: (() => void) | undefined;
  /** The signal that waited was raised again. */
  private raised = false;

  /** A request was sent and the work that sent it is not done. */
  get holding(): boolean {
    return this.release !== undefined;
  }

  /** `send` for the renewal request. */
  fetch(send: typeof fetch): typeof fetch {
    return (...request) => {
      if (!this.holding) this.hold();
      return send(...request);
    };
  }

  async run<T>(work: () => Promise<T>): Promise<T> {
    this.running++;
    try {
      return await work();
    } finally {
      this.running--;
      if (this.running === 0 && this.holding) {
        // Saving is synchronous: a signal that came meanwhile is still to be delivered, and lost without the listener.
        await nextTurn();
        await nextTurn();
        // Work that started in between ends the hold itself.
        if (this.running === 0) this.release?.();
      }
      // With a listener the signal arrives a moment later: the command must not go on, and report a result, until then.
      if (this.raised) await new Promise(resolve => setTimeout(resolve, SIGNAL_ARRIVAL_MS));
    }
  }

  /** Listeners that are there already (the spinner's, which exits the process) are put back when the signal may act. */
  private hold(): void {
    let received: { signal: NodeJS.Signals; at: number } | undefined;
    const onSignal = (signal: NodeJS.Signals) => {
      if (!received) {
        received = { signal, at: Date.now() };
        process.stderr.write('Saving the renewed ai-game.dev sign-in before the exit. Press Ctrl+C again to exit now.\n');
      } else if (Date.now() - received.at >= SAME_SIGNAL_MS) {
        received.signal = signal;
        this.release?.();
      }
    };
    // `rawListeners` keeps the wrapper of a `once` listener, so it is put back as one.
    const held = SIGNALS.map(signal => {
      const listeners = process.rawListeners(signal) as NodeJS.SignalsListener[];
      process.on(signal, onSignal);
      for (const listener of listeners) process.removeListener(signal, listener);
      return { signal, listeners };
    });
    this.release = () => {
      this.release = undefined;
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
      this.raised = true;
      process.kill(process.pid, received.signal);
    };
  }
}

export const renewalSignals = new SignalHold();
