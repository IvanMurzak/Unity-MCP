import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { EventEmitter } from 'events';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { fork, type ChildProcess } from 'child_process';
import { fileURLToPath } from 'url';
import { MachineCredentialLock, CredentialLockBusyError } from '@baizor/gamedev-cli-core';
import { buildTestArgs, findReservedArg, runTests, type RunTestsDeps } from '../src/lib/run-tests.js';

const PASSING = '<test-run result="Passed" total="2" passed="2" failed="0" skipped="0" inconclusive="0" duration="0.5">'
  + '<test-case fullname="A.T.One" name="One" result="Passed" duration="0.1"/><test-case fullname="A.T.Two" name="Two" result="Passed" duration="0.1"/></test-run>';
const FAILING = '<test-run result="Failed" total="1" passed="0" failed="1" skipped="0" duration="0.5">'
  + '<test-case fullname="A.T.One" name="One" result="Failed"><failure><message><![CDATA[boom]]></message></failure></test-case></test-run>';

let dir: string;
beforeEach(() => { dir = fs.mkdtempSync(path.join(os.tmpdir(), 'unity-mcp-run-tests-')); });
afterEach(() => { fs.rmSync(dir, { recursive: true, force: true }); });

/** A fake editor process: on spawn it writes `report`/`log` (when given) and exits with `code` (never, when undefined). */
function fakeEditor(opts: { report?: string; log?: string; code?: number }) {
  const spawned: Array<{ command: string; args: string[] }> = [];
  const killTree = vi.fn(async () => true);
  let child: EventEmitter & { pid: number; kill: () => boolean };
  const deps: Partial<RunTestsDeps> = {
    findEditor: async () => '/fake/Unity',
    findOpenEditor: () => undefined,
    closeOwnedEditor: async () => undefined,
    killTree: async (pid: number) => { await killTree(pid); setImmediate(() => child.emit('exit', null)); return true; },
    spawn: (command, args) => {
      spawned.push({ command, args });
      child = Object.assign(new EventEmitter(), { pid: 4242, kill: () => true });
      const out = args[args.indexOf('-testResults') + 1];
      const log = args[args.indexOf('-logFile') + 1];
      setImmediate(() => {
        if (opts.report !== undefined) fs.writeFileSync(out, opts.report);
        if (opts.log !== undefined) fs.writeFileSync(log, opts.log);
        if (opts.code !== undefined) child.emit('exit', opts.code);
      });
      return child as unknown as ChildProcess;
    },
  };
  return { deps, spawned, killTree };
}

describe('buildTestArgs / findReservedArg', () => {
  it('builds the batch-mode test invocation', () => {
    const args = buildTestArgs('/proj', { projectPath: '/proj', mode: 'PlayMode', filter: 'A.B', noGraphics: true, extraArgs: ['-foo'] },
      { editorPath: '/u', output: '/r.xml', logFile: '/r.log' });
    expect(args).toEqual([
      '-batchmode', '-nographics', '-projectPath', path.resolve('/proj'), '-runTests', '-testPlatform', 'PlayMode',
      '-testResults', '/r.xml', '-logFile', '/r.log', '-testFilter', 'A.B', '-foo',
    ]);
    expect(args).not.toContain('-quit'); // -runTests quits by itself once the report is written
  });

  it('finds a reserved argument whatever its case', () => {
    expect(findReservedArg(['-x', '-BatchMode'])).toBe('-BatchMode');
    expect(findReservedArg(['-x'])).toBeUndefined();
  });
});

describe('runTests', () => {
  it('serializes separate CLI processes so a refused run cannot consume its peer report', async () => {
    const children: ChildProcess[] = [];
    function start(role: string) {
      const messages: Array<{ event: string; admitted?: boolean; result?: unknown }> = [];
      const child = fork(fileURLToPath(new URL('./helpers/test-run-process.mjs', import.meta.url)), [dir, role], {
        stdio: ['ignore', 'ignore', 'pipe', 'ipc'], windowsHide: true,
      });
      children.push(child);
      child.on('message', message => messages.push(message as typeof messages[number]));
      return { child, messages };
    }
    try {
      const first = start('writer');
      await vi.waitFor(() => expect(first.messages.some(m => m.admitted === true)).toBe(true));
      const second = start('refused');
      await vi.waitFor(() => expect(second.messages.some(m => m.event === 'admission')).toBe(true));
      const overlapped = second.messages.some(m => m.admitted === true);
      first.child.send('finish');
      await vi.waitFor(() => expect(first.messages.some(m => m.event === 'result')).toBe(true));
      await vi.waitFor(() => expect(second.messages.some(m => m.admitted === true)).toBe(true));
      second.child.send('finish');
      await vi.waitFor(() => expect(second.messages.some(m => m.event === 'result')).toBe(true));
      expect(overlapped).toBe(false);
      expect(first.messages.find(m => m.event === 'result')?.result).toMatchObject({ kind: 'completed', verdict: 'passed' });
      expect(second.messages.find(m => m.event === 'result')?.result).toMatchObject({ kind: 'failure', reason: 'no-verdict', editorExitCode: 1 });
      expect(fs.existsSync(path.join(dir, '.ai-game-dev', 'tests.lock'))).toBe(false);
    } finally {
      for (const child of children) if (child.exitCode === null) child.kill();
    }
  }, 10_000);

  it('returns a busy failure without touching reports or starting an editor if acquisition expires', async () => {
    const output = path.join(dir, 'r.xml');
    fs.writeFileSync(output, 'active-run-report');
    const acquire = vi.spyOn(MachineCredentialLock.prototype, 'acquire')
      .mockRejectedValue(new CredentialLockBusyError('tests.lock', 75_000));
    const { deps, spawned } = fakeEditor({ code: 0 });
    try {
      expect(await runTests({ projectPath: dir, output, deps })).toMatchObject({ kind: 'failure', reason: 'project-open' });
      expect(spawned).toHaveLength(0);
      expect(fs.readFileSync(output, 'utf8')).toBe('active-run-report');
    } finally { acquire.mockRestore(); }
  });

  it('releases the lock after a failed launch so a later run can succeed', async () => {
    const { deps } = fakeEditor({ report: PASSING, code: 0 });
    const failure = await runTests({ projectPath: dir, deps: { ...deps, spawn: () => { throw new Error('launch failed'); } } });
    expect(failure).toMatchObject({ kind: 'failure', reason: 'no-verdict' });
    expect(fs.existsSync(path.join(dir, '.ai-game-dev', 'tests.lock'))).toBe(false);
    expect(await runTests({ projectPath: dir, deps })).toMatchObject({ kind: 'completed', verdict: 'passed' });
  });

  it('does not block a different project while this project has an active run', async () => {
    const held = fakeEditor({});
    const first = runTests({ projectPath: dir, deps: held.deps });
    await vi.waitFor(() => expect(held.spawned).toHaveLength(1));
    try {
      const other = fakeEditor({ report: PASSING, code: 0 });
      fs.mkdirSync(path.join(dir, 'other'));
      expect(await runTests({ projectPath: path.join(dir, 'other'), deps: other.deps }))
        .toMatchObject({ kind: 'completed', verdict: 'passed' });
    } finally {
      await held.deps.killTree!(4242);
      await first;
    }
  });

  it('does not create a missing project directory to hold its lock', async () => {
    const missing = path.join(dir, 'missing');
    expect(await runTests({ projectPath: missing })).toMatchObject({ kind: 'failure', reason: 'usage' });
    expect(fs.existsSync(missing)).toBe(false);
  });

  it('passes when the report has no failure, and writes JUnit', async () => {
    const { deps, spawned } = fakeEditor({ report: PASSING, code: 0 });
    const junit = path.join(dir, 'junit.xml');
    const result = await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), junitOutput: junit, deps });
    expect(result).toMatchObject({ kind: 'completed', verdict: 'passed', editorExitCode: 0 });
    expect(spawned[0].command).toBe('/fake/Unity');
    expect(fs.readFileSync(junit, 'utf-8')).toContain('<testsuite name="A.T" tests="2" failures="0"');
  });

  it('fails when a test failed, even with editor exit code 0', async () => {
    const { deps } = fakeEditor({ report: FAILING, code: 0 });
    const result = await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), deps });
    expect(result).toMatchObject({ kind: 'completed', verdict: 'failed' });
  });

  it('has no verdict without a report, and names the compile errors from the log', async () => {
    const { deps } = fakeEditor({ log: 'x\nAssets/A.cs(3,1): error CS1002: ; expected\n', code: 1 });
    const result = await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), deps });
    expect(result).toMatchObject({ kind: 'failure', reason: 'no-verdict', editorExitCode: 1 });
    if (result.kind === 'failure') expect(result.compilerErrors?.map(e => e.file)).toEqual(['Assets/A.cs']);
  });

  it('never reads a report an earlier run left behind', async () => {
    const output = path.join(dir, 'r.xml');
    fs.writeFileSync(output, PASSING);
    const { deps } = fakeEditor({ code: 1 });
    expect(await runTests({ projectPath: dir, output, deps })).toMatchObject({ kind: 'failure', reason: 'no-verdict' });
  });

  it('kills the editor tree on timeout', async () => {
    const { deps, killTree } = fakeEditor({});
    const result = await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), timeoutSeconds: 0.05, deps });
    expect(result).toMatchObject({ kind: 'failure', reason: 'timeout' });
    expect(killTree).toHaveBeenCalledWith(4242);
    expect(fs.existsSync(path.join(dir, '.ai-game-dev', 'tests.lock'))).toBe(false);
  });

  it('gives up on an editor the kill cannot reach instead of hanging past the timeout', async () => {
    vi.useFakeTimers();
    try {
      const { deps } = fakeEditor({});
      const run = runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), timeoutSeconds: 1, deps: { ...deps, killTree: async () => false } });
      await vi.advanceTimersByTimeAsync(1_000 + 30_000 + 10);
      expect(await run).toMatchObject({ kind: 'failure', reason: 'timeout' });
    } finally {
      vi.useRealTimers();
    }
  });

  it('closes a headless editor the CLI started, then runs', async () => {
    const { deps, spawned } = fakeEditor({ report: PASSING, code: 0 });
    let open = true;
    const closeOwnedEditor = vi.fn(async () => { open = false; return 77; });
    const status: string[] = [];
    const result = await runTests({
      projectPath: dir, output: path.join(dir, 'r.xml'), onStatus: m => status.push(m),
      deps: { ...deps, findOpenEditor: () => (open ? 77 : undefined), closeOwnedEditor },
    });
    expect(result).toMatchObject({ kind: 'completed', verdict: 'passed' });
    expect(closeOwnedEditor).toHaveBeenCalledTimes(1);
    expect(spawned).toHaveLength(1);
    expect(status.join('\n')).toContain('PID 77');
  });

  it('refuses a project an editor has open', async () => {
    const { deps, spawned } = fakeEditor({ report: PASSING, code: 0 });
    const result = await runTests({ projectPath: dir, deps: { ...deps, findOpenEditor: () => 99 } });
    expect(result).toMatchObject({ kind: 'failure', reason: 'project-open' });
    expect(spawned).toHaveLength(0);
  });

  it('rejects reserved editor arguments before starting anything', async () => {
    const { deps, spawned } = fakeEditor({ report: PASSING, code: 0 });
    expect(await runTests({ projectPath: dir, extraArgs: ['-quit'], deps })).toMatchObject({ kind: 'failure', reason: 'usage' });
    expect(spawned).toHaveLength(0);
  });

  it('reports a missing editor', async () => {
    const { deps } = fakeEditor({});
    expect(await runTests({ projectPath: dir, deps: { ...deps, findEditor: async () => null } })).toMatchObject({ kind: 'failure', reason: 'editor-not-found' });
  });

  it('has the no-tests verdict, echoing the filter, when no test matched', async () => {
    const { deps } = fakeEditor({ report: '<test-run result="Passed" total="0" passed="0" failed="0"/>', code: 0 });
    const result = await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), filter: 'Nope', deps });
    expect(result).toMatchObject({ kind: 'completed', verdict: 'no-tests' });
    expect(result.kind === 'completed' && result.verdict === 'no-tests' && result.message).toBe(
      'No tests ran, so nothing was verified: no EditMode tests with filter "Nope" matched. Check the filters and the mode.');
  });

  it('fails a run Unity marked Failed although no test failed', async () => {
    const { deps } = fakeEditor({ report: '<test-run result="Failed(Child)" total="0" passed="0" failed="0"/>', code: 0 });
    expect(await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), deps })).toMatchObject({ kind: 'completed', verdict: 'failed' });
  });

  it('has the no-tests verdict when every test was skipped', async () => {
    const { deps } = fakeEditor({ report: '<test-run result="Skipped" total="2" passed="0" failed="0" skipped="2"/>', code: 0 });
    const result = await runTests({ projectPath: dir, output: path.join(dir, 'r.xml'), mode: 'PlayMode', deps });
    expect(result).toMatchObject({ kind: 'completed', verdict: 'no-tests' });
    expect(result.kind === 'completed' && result.verdict === 'no-tests' && result.message).toContain('all 2 PlayMode tests were skipped or ignored');
  });
});
