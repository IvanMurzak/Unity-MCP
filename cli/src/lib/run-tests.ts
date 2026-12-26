// Library-safe `runTests`: run a project's Unity tests through the editor's own command line (`-batchmode -runTests`),
// with no MCP plugin or server involved, and turn the NUnit report into a verdict. No console output, no exit.

import { spawn, type ChildProcess } from 'child_process';
import * as fs from 'fs';
import * as path from 'path';
import {
  killProcessTree, MachineCredentialLock, CredentialLockBusyError,
  SESSION_DIR_NAME, ensureAiGameDevGitignore, takeoverFileName,
} from '@baizor/gamedev-cli-core';
import { findEditorPath, getProjectEditorVersion } from '../utils/unity-editor.js';
import { canonicalPath, findUnityProcess } from '../utils/unity-process.js';
import { parseCompilerMessages, type CompilerMessage } from '../utils/compiler-messages.js';
import { parseNUnitReport, toJUnitXml, type TestReport } from '../utils/nunit-report.js';
import { readSessionLease } from '@baizor/gamedev-cli-core';
import { createProjectSession, hasLiveSessionLease, validateEditorPath } from './editor-session.js';

export type TestMode = 'EditMode' | 'PlayMode';

/** Editor arguments `runTests` manages itself; passing one in `extraArgs` is a usage error. */
export const RESERVED_TEST_ARGS: readonly string[] = [
  '-projectPath', '-batchmode', '-runTests', '-testPlatform', '-testResults', '-testFilter', '-testCategory',
  '-assemblyNames', '-logFile', '-quit',
];

/** Default `--timeout`: an hour, so a hung editor never blocks a CI job forever. */
export const DEFAULT_TEST_TIMEOUT_SECONDS = 3600;

/** The largest `--timeout` a timer can hold (2^31-1 ms); a larger one would fire at once. */
export const MAX_TEST_TIMEOUT_SECONDS = 2_147_483;

/** After a kill, how long to wait for the editor's exit before giving up on it. */
const KILL_GRACE_MS = 30_000;

export interface RunTestsOptions {
  projectPath: string;
  /** `EditMode` (default) or `PlayMode`. */
  mode?: TestMode;
  /** `-testFilter`: test names or a regex (Unity's syntax; `;` separates several). */
  filter?: string;
  /** `-testCategory`. */
  category?: string;
  /** `-assemblyNames`. */
  assemblies?: string;
  /** NUnit report path (default `<project>/Logs/test-results.xml`: Unity's Logs/ folder, never committed). */
  output?: string;
  /** Also write a JUnit report here. */
  junitOutput?: string;
  /** Editor log path (default: the report path with `.log`). */
  logFile?: string;
  /** Kill the editor after this many seconds (default `DEFAULT_TEST_TIMEOUT_SECONDS`). */
  timeoutSeconds?: number;
  /** Pass `-nographics` (no GPU on the machine; PlayMode rendering is skipped). */
  noGraphics?: boolean;
  /** Explicit editor executable; default: the installed editor of the project's (or `unityVersion`) version. */
  editorPath?: string;
  unityVersion?: string;
  /** Extra editor arguments (after `--`). */
  extraArgs?: string[];
  onStatus?: (message: string) => void;
  deps?: Partial<RunTestsDeps>;
}

export interface RunTestsDeps {
  findEditor: (version: string | undefined) => Promise<string | null>;
  /** PID of an editor that has the project open, or undefined. */
  findOpenEditor: (projectPath: string) => number | undefined;
  /**
   * Close the project's editor when the CLI started it (its session lease names it): a warm headless editor left by
   * `exec` / `compile` / `run-tool`. Resolves to the pid closed, or undefined (none of ours, or it would not close).
   */
  closeOwnedEditor: (projectPath: string) => Promise<number | undefined>;
  spawn: (command: string, args: string[]) => ChildProcess;
  /** Kill `pid` and every process it started; true when the kill was delivered. */
  killTree: (pid: number) => Promise<boolean>;
}

const defaultDeps: RunTestsDeps = {
  findEditor: version => findEditorPath(version),
  findOpenEditor: projectPath => findUnityProcess(projectPath)?.pid ?? (hasLiveSessionLease(projectPath) ? -1 : undefined),
  closeOwnedEditor: async (projectPath) => {
    // Only a headless editor: a windowed one (exec --window) is in front of the user. Asked through its plugin with the
    // project's connection, so it saves before quitting; never killed (a call may still be running in it).
    if (!hasLiveSessionLease(projectPath) || readSessionLease(projectPath)?.mode !== 'headless') return undefined;
    const session = await createProjectSession(projectPath, {});
    const closed = await session.closeOwned({ timeoutMs: 60_000, force: false });
    return closed.kind === 'closed' ? closed.pid : undefined;
  },
  // Its own process group on POSIX, so the kill reaches the import workers and compilers the editor starts.
  spawn: (command, args) => spawn(command, args, { stdio: 'ignore', windowsHide: true, detached: process.platform !== 'win32' }),
  // cli-core: `taskkill /T /F` on Windows, the process group elsewhere.
  killTree: killProcessTree,
};

export interface RunTestsPaths {
  editorPath: string;
  output: string;
  junitOutput?: string;
  logFile: string;
}

/**
 * A run with a report. `verdict`: `failed` when a test failed; `no-tests` when no test ran (none matched, or every one
 * was skipped or ignored), so nothing was verified, and `message` says why with the filters echoed; `passed` otherwise.
 */
export type RunTestsVerdict = {
  kind: 'completed';
  report: TestReport;
  paths: RunTestsPaths;
  editorExitCode: number | null;
} & ({ verdict: 'passed' | 'failed' } | { verdict: 'no-tests'; message: string });

export interface RunTestsFailure {
  kind: 'failure';
  /**
   * `usage`: bad options; `editor-not-found`; `project-open`: an editor holds the project (a second one cannot open
   * it); `no-verdict`: the editor ended without a report (compile errors, license, crash); `timeout`.
   */
  reason: 'usage' | 'editor-not-found' | 'project-open' | 'no-verdict' | 'timeout';
  message: string;
  paths?: Partial<RunTestsPaths>;
  editorExitCode?: number | null;
  /** Compiler errors found in the editor log (`no-verdict`): the usual reason there is no report. */
  compilerErrors?: CompilerMessage[];
  /** The last lines of the editor log (`no-verdict`, `timeout`). */
  logTail?: string[];
}

export type RunTestsResult = RunTestsVerdict | RunTestsFailure;

/** The editor arguments of a run. Exposed for tests. */
export function buildTestArgs(projectPath: string, options: RunTestsOptions, paths: RunTestsPaths): string[] {
  return [
    '-batchmode',
    ...(options.noGraphics ? ['-nographics'] : []),
    '-projectPath', path.resolve(projectPath),
    '-runTests',
    '-testPlatform', options.mode ?? 'EditMode',
    '-testResults', paths.output,
    '-logFile', paths.logFile,
    ...(options.filter ? ['-testFilter', options.filter] : []),
    ...(options.category ? ['-testCategory', options.category] : []),
    ...(options.assemblies ? ['-assemblyNames', options.assemblies] : []),
    ...(options.extraArgs ?? []),
  ];
}

/** The first reserved argument in `args` (case-insensitive), or undefined. */
export function findReservedArg(args: readonly string[]): string | undefined {
  const reserved = new Set(RESERVED_TEST_ARGS.map(a => a.toLowerCase()));
  return args.find(a => reserved.has(a.toLowerCase()));
}


function tail(log: string, lines: number): string[] {
  return log.split(/\r?\n/).filter(l => l.trim() !== '').slice(-lines);
}

function readLog(file: string): string {
  try {
    return fs.readFileSync(file, 'utf-8');
  } catch {
    return '';
  }
}

/**
 * Run the tests: refuses a project another editor has open, starts the editor in batch mode, waits for it (killing it
 * after `timeoutSeconds`), and reads the report it wrote. The verdict comes from the report, never from the editor's
 * exit code alone.
 */
export async function runTests(options: RunTestsOptions): Promise<RunTestsResult> {
  const projectPath = canonicalPath(options.projectPath);
  const reserved = findReservedArg(options.extraArgs ?? []);
  if (reserved) {
    return { kind: 'failure', reason: 'usage', message: `${reserved} is managed by the test command; remove it from the arguments after --.` };
  }
  if (!fs.existsSync(projectPath)) {
    return { kind: 'failure', reason: 'usage', message: `Project path does not exist: ${projectPath}` };
  }

  // Process discovery alone races with another call's asynchronous editor lookup.
  // Serialize the entire run, including artifact cleanup and report consumption.
  const lockName = 'tests.lock';
  const lock = new MachineCredentialLock(path.join(projectPath, SESSION_DIR_NAME), {
    lockFileName: lockName,
    heartbeat: true,
    onWait: () => options.onStatus?.('Another test run is active for this project; waiting...'),
    onWarning: message => options.onStatus?.(message),
  });
  try {
    ensureAiGameDevGitignore(projectPath, [lockName, takeoverFileName(lockName)]);
    await lock.acquire();
    return await runTestsLocked(options, projectPath);
  } catch (err) {
    return {
      kind: 'failure',
      reason: err instanceof CredentialLockBusyError ? 'project-open' : 'no-verdict',
      message: err instanceof CredentialLockBusyError
        ? 'Another test run is active for this project. Retry when it has finished.'
        : `Could not run Unity tests: ${err instanceof Error ? err.message : String(err)}`,
    };
  } finally {
    lock.release();
  }
}

async function runTestsLocked(options: RunTestsOptions, projectPath: string): Promise<RunTestsResult> {
  const deps: RunTestsDeps = { ...defaultDeps, ...options.deps };

  // A warm editor the CLI itself left (exec / compile / run-tool) is ours to close: it saves and quits, the run goes on.
  // An editor the user opened is never touched.
  let openPid = deps.findOpenEditor(projectPath);
  if (openPid !== undefined) {
    const closedPid = await deps.closeOwnedEditor(projectPath);
    if (closedPid !== undefined) {
      options.onStatus?.(`Closed the headless editor the CLI had started (PID ${closedPid}) so the test run can open the project.`);
      openPid = deps.findOpenEditor(projectPath);
    }
  }
  if (openPid !== undefined) {
    return {
      kind: 'failure',
      reason: 'project-open',
      message: `The project is open in a running Unity Editor${openPid > 0 ? ` (PID ${openPid})` : ''}: a second editor cannot open it.`,
    };
  }

  let editorPath: string;
  if (options.editorPath !== undefined) {
    try {
      editorPath = validateEditorPath(options.editorPath);
    } catch (err) {
      return { kind: 'failure', reason: 'editor-not-found', message: err instanceof Error ? err.message : String(err) };
    }
  } else {
    const version = options.unityVersion ?? getProjectEditorVersion(projectPath) ?? undefined;
    const found = await deps.findEditor(version);
    if (!found) {
      return {
        kind: 'failure',
        reason: 'editor-not-found',
        message: version ? `Unity Editor ${version} is not installed.` : 'No Unity Editor found.',
      };
    }
    editorPath = found;
  }

  const output = path.resolve(options.output ?? path.join(projectPath, 'Logs', 'test-results.xml'));
  const logFile = path.resolve(options.logFile ?? output.replace(/\.xml$/i, '') + '.log');
  const paths: RunTestsPaths = {
    editorPath, output, logFile, ...(options.junitOutput ? { junitOutput: path.resolve(options.junitOutput) } : {}),
  };
  fs.mkdirSync(path.dirname(output), { recursive: true });
  fs.mkdirSync(path.dirname(logFile), { recursive: true });
  // A report left by an earlier run must never pass for this run's.
  fs.rmSync(output, { force: true });
  // Nor may an earlier run's log explain a run that never wrote one.
  fs.rmSync(logFile, { force: true });

  const args = buildTestArgs(projectPath, options, paths);
  options.onStatus?.(`Starting Unity in batch mode (${options.mode ?? 'EditMode'} tests)...`);
  const timeoutMs = (options.timeoutSeconds ?? DEFAULT_TEST_TIMEOUT_SECONDS) * 1000;

  const outcome = await new Promise<{ code: number | null; timedOut: boolean; error?: Error }>((resolve) => {
    let child: ChildProcess;
    try {
      child = deps.spawn(editorPath, args);
    } catch (err) {
      resolve({ code: null, timedOut: false, error: err instanceof Error ? err : new Error(String(err)) });
      return;
    }
    let timedOut = false;
    let interrupted = false;
    let giveUp: NodeJS.Timeout | undefined;
    const kill = async (): Promise<void> => {
      const killed = child.pid !== undefined && await deps.killTree(child.pid);
      if (!killed) child.kill('SIGKILL');
    };
    // Ctrl+C or a cancelled CI step ends this process: take the editor down with it, or it keeps the project open and
    // the next run refuses it as already open. The run then never reports a verdict: the signal ends the process.
    const signals: NodeJS.Signals[] = ['SIGINT', 'SIGTERM', 'SIGHUP'];
    const onSignal = (signal: NodeJS.Signals) => {
      interrupted = true;
      cleanup();
      // Windows cannot raise SIGHUP on itself.
      void kill().finally(() => process.kill(process.pid, process.platform === 'win32' && signal === 'SIGHUP' ? 'SIGTERM' : signal));
    };
    for (const s of signals) process.once(s, onSignal);
    const cleanup = () => { for (const s of signals) process.removeListener(s, onSignal); };
    const finish = (result: { code: number | null; timedOut: boolean; error?: Error }) => {
      clearTimeout(timer);
      if (giveUp) clearTimeout(giveUp);
      cleanup();
      if (!interrupted) resolve(result);
    };
    const timer = setTimeout(() => {
      timedOut = true;
      options.onStatus?.(`Timed out after ${timeoutMs / 1000} s; stopping the editor...`);
      void kill();
      // An editor the kill cannot reach (stuck in the kernel) must not hold the CLI past its timeout.
      giveUp = setTimeout(() => finish({ code: null, timedOut: true }), KILL_GRACE_MS);
    }, timeoutMs);
    child.once('error', err => finish({ code: null, timedOut, error: err }));
    child.once('exit', code => finish({ code, timedOut }));
    options.onStatus?.('Running tests...');
  });

  if (outcome.error) {
    return { kind: 'failure', reason: 'no-verdict', message: `Could not start Unity: ${outcome.error.message}`, paths, editorExitCode: null };
  }
  if (outcome.timedOut) {
    return {
      kind: 'failure', reason: 'timeout', message: `The test run did not finish within ${timeoutMs / 1000} seconds.`,
      paths, editorExitCode: outcome.code, logTail: tail(readLog(logFile), 20),
    };
  }

  const report = fs.existsSync(output) ? parseNUnitReport(fs.readFileSync(output, 'utf-8')) : undefined;
  if (!report) {
    const log = readLog(logFile);
    const compilerErrors = parseCompilerMessages(log).filter(m => m.severity === 'error');
    return {
      kind: 'failure',
      reason: 'no-verdict',
      message: compilerErrors.length > 0
        ? `The run produced no test report: the project has ${compilerErrors.length} compile error(s).`
        : `The run produced no test report (editor exit code ${outcome.code ?? 'unknown'}). See the editor log: ${logFile}`,
      paths,
      editorExitCode: outcome.code,
      compilerErrors,
      logTail: tail(log, 20),
    };
  }

  if (paths.junitOutput) {
    fs.mkdirSync(path.dirname(paths.junitOutput), { recursive: true });
    fs.writeFileSync(paths.junitOutput, toJUnitXml(report, `${path.basename(projectPath)} ${options.mode ?? 'EditMode'}`));
  }
  const { summary } = report;
  const completed = { kind: 'completed', report, paths, editorExitCode: outcome.code } as const;
  // A run Unity marked Failed (an aborted run, a failing [OneTimeSetUp]) is a failure even with no failed test.
  const runFailed = summary.result.toLowerCase().startsWith('failed');
  if (runFailed && summary.failed === 0) return { ...completed, verdict: 'failed' };
  if (summary.failed === 0 && summary.passed === 0) {
    return { ...completed, verdict: 'no-tests', message: noTestsMessage(options, summary.total) };
  }
  return { ...completed, verdict: summary.failed > 0 ? 'failed' : 'passed' };
}

/** Why a run verified nothing, with the selection echoed so the caller can correct it. */
export function noTestsMessage(options: Pick<RunTestsOptions, 'mode' | 'filter' | 'category' | 'assemblies'>, total: number): string {
  const filters = [
    options.filter ? `filter "${options.filter}"` : '',
    options.category ? `category "${options.category}"` : '',
    options.assemblies ? `assembly "${options.assemblies}"` : '',
  ].filter(Boolean);
  const selection = `${options.mode ?? 'EditMode'} tests${filters.length > 0 ? ` with ${filters.join(' ')}` : ''}`;
  if (total > 0) return `No tests ran, so nothing was verified: all ${total} ${selection} were skipped or ignored.`;
  return filters.length > 0
    ? `No tests ran, so nothing was verified: no ${selection} matched. Check the filters and the mode.`
    : `No tests ran, so nothing was verified: the project has no ${selection} (is the test assembly listed in "testables" when it lives in a package?).`;
}
