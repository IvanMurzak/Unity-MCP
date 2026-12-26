// Runs a command in a real pseudo-terminal, with python3's `pty` module: Node has none.
import { spawn, spawnSync } from 'child_process';

/** Copies the terminal's output to stdout, and reads what to do from stdin: `C` presses Ctrl+C, `T` sends SIGTERM,
 * `H` closes the terminal. */
const SCRIPT = `
import os, pty, select, signal, sys
pid, fd = pty.fork()
if pid == 0:
    os.execvp(sys.argv[1], sys.argv[1:])
fds = [fd, 0]
while True:
    ready = select.select(fds, [], [])[0]
    if 0 in ready:
        keys = os.read(0, 100)
        if not keys:
            fds.remove(0)
        for key in keys.decode():
            if key == 'C':
                os.write(fd, b'\\x03')
            if key == 'T':
                os.kill(pid, signal.SIGTERM)
            if key == 'H':
                os.close(fd)
                fds.remove(fd)
        if fd not in fds:
            break
    if fd in ready:
        try:
            data = os.read(fd, 65536)
        except OSError:
            break
        if not data:
            break
        os.write(1, data)
status = os.waitpid(pid, 0)[1]
sys.exit(128 + os.WTERMSIG(status) if os.WIFSIGNALED(status) else os.WEXITSTATUS(status))
`;

/** Why no pseudo-terminal can be used here; undefined when one can. */
export function ptyUnavailable(): string | undefined {
  if (process.platform === 'win32') return 'Windows';
  const { status, error, stderr } = spawnSync('python3', ['-c', 'import pty, os; os.close(pty.openpty()[0])'], { encoding: 'utf-8' });
  return status === 0 ? undefined : `no pseudo-terminal: ${error?.message ?? stderr.trim().split('\n').pop()}`;
}

export interface PtyRun {
  press(key: 'C' | 'T' | 'H'): void;
  /** The exit code as a shell reports it (128 + signal), and everything the terminal got. */
  done: Promise<{ code: number | null; output: string }>;
}

export function runInPty(command: string[], env: NodeJS.ProcessEnv): PtyRun {
  // `CI` and a dumb terminal turn the spinner's animation off.
  const { CI: _ci, ...rest } = env;
  const child = spawn('python3', ['-c', SCRIPT, ...command], { stdio: ['pipe', 'pipe', 'inherit'], env: { ...rest, TERM: 'xterm-256color' } });
  let output = '';
  child.stdout.on('data', (d: Buffer) => (output += d.toString()));
  return {
    press: key => { child.stdin.write(key); },
    done: new Promise(resolve => child.on('close', code => resolve({ code, output }))),
  };
}

/** The spinner hides the cursor: whether it did, and whether the cursor is visible at the end. */
export function cursorOf(output: string): { hidden: boolean; visibleAtEnd: boolean } {
  const hide = output.lastIndexOf('\u001B[?25l');
  return { hidden: hide >= 0, visibleAtEnd: output.lastIndexOf('\u001B[?25h') >= hide };
}
