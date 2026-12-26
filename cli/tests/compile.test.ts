import { describe, it, expect, vi } from 'vitest';

vi.mock('../src/utils/cloud-credentials.js', async (original) => ({ ...(await original<object>()), refreshCloudAccessToken: async () => 'renewed' }));

import { formatCompilerMessage, parseCompilerMessage, parseCompilerMessages } from '../src/utils/compiler-messages.js';
import { COMPILE_STATUS_SNIPPET, parseCompileStatus, REFRESH_SNIPPET } from '../src/lib/compile-snippets.js';
import { compileProject, type CompileDeps } from '../src/lib/compile.js';
import type { EnsureEditorResult } from '../src/lib/ensure-editor.js';
import type { RunToolOptions, RunToolResult } from '../src/lib/types.js';
import { createServer } from 'http';

describe('compiler messages', () => {
  it('parses Unity\'s diagnostic lines (backslashes normalized)', () => {
    expect(parseCompilerMessage('Assets\\Scripts\\Player.cs(12,5): error CS0103: The name \'x\' does not exist in the current context')).toEqual({
      severity: 'error', file: 'Assets/Scripts/Player.cs', line: 12, column: 5, code: 'CS0103',
      message: 'The name \'x\' does not exist in the current context',
    });
    expect(parseCompilerMessage('Packages/com.x/Foo.cs(1,2): warning CS0168: The variable \'e\' is declared but never used')?.severity).toBe('warning');
    expect(parseCompilerMessage('Refreshing native plugins compatible for Editor')).toBeUndefined();
  });

  it('collects each diagnostic once (Unity logs them more than once)', () => {
    const log = [
      'Assets/A.cs(1,1): error CS1002: ; expected',
      'noise',
      'Assets/A.cs(1,1): error CS1002: ; expected',
      'Assets/B.cs(3,4): warning CS0414: unused',
    ].join('\r\n');
    expect(parseCompilerMessages(log).map(formatCompilerMessage)).toEqual([
      'Assets/A.cs(1,1): error CS1002: ; expected',
      'Assets/B.cs(3,4): warning CS0414: unused',
    ]);
  });
});

describe('compile snippets', () => {
  it('the status snippet ends with the expression that is its result', () => {
    expect(COMPILE_STATUS_SNIPPET.trimEnd().endsWith('sb.ToString()')).toBe(true);
    expect(REFRESH_SNIPPET).toContain('AssetDatabase.Refresh()');
  });

  it('parses the status answer', () => {
    expect(parseCompileStatus('state:busy\n')).toEqual({ state: 'busy', messages: [] });
    expect(parseCompileStatus('state:failed\nAssets/A.cs(1,1): error CS1002: ; expected\n')?.messages).toHaveLength(1);
    expect(parseCompileStatus('something else')).toBeUndefined();
  });

  it('unwraps the typed answer of csharp-exec (System.String: "<json>")', () => {
    // Exactly what the plugin returned in a live run: the value as JSON after its type name.
    expect(parseCompileStatus(String.raw`System.String: "state:ok\r\n"`)).toEqual({ state: 'ok', messages: [] });
    expect(parseCompileStatus(String.raw`System.String: "state:failed\r\nAssets\\A.cs(1,1): error CS1002: ; expected\r\n"`)?.messages[0].file)
      .toBe('Assets/A.cs');
  });
});

const URL = 'http://localhost:1';

function ok(text: string): RunToolResult {
  return { kind: 'success', success: true, endpoint: URL, httpStatus: 200, data: { status: 'success', structured: { result: text } } };
}

function refused(): RunToolResult {
  return { kind: 'failure', success: false, endpoint: URL, reason: 'connection-refused', message: 'refused' };
}

function deps(answers: RunToolResult[], ensured?: Partial<Extract<EnsureEditorResult, { kind: 'ready' }>>) {
  let clock = 0;
  const closeIfStarted = vi.fn(async () => 7);
  const invoke = vi.fn(async (_: RunToolOptions) => answers.shift() ?? ok('state:ok\n'));
  const d: Partial<CompileDeps> = {
    ensure: vi.fn(async () => ({ kind: 'ready' as const, baseUrl: URL, source: 'running' as const, closeIfStarted, ...ensured })),
    invoke,
    sleep: async (ms: number) => { clock += ms; },
    now: () => clock,
  };
  return { d, invoke, closeIfStarted };
}

describe('compileProject', () => {
  it.each(['selected-server-token', undefined])('keeps the ready server credential while budgeting calls (%s)', async token => {
    const { d, invoke } = deps([ok('True'), ok('state:ok'), ok('state:ok')]);
    const credentialFor = vi.fn(() => ({ token, tokenFromCloudStore: false }));

    expect(await compileProject({
      projectPath: '/p', probeUrls: [URL], timeoutMs: 5_000, deps: d,
      token: 'another-server-token', tokenFromCloudStore: true, credentialFor,
    })).toMatchObject({ kind: 'completed' });

    expect(credentialFor).toHaveBeenCalledWith(URL);
    expect(invoke.mock.calls.map(([call]) => call.timeoutMs)).toEqual([5_000, 4_000, 3_000]);
    for (const [call] of invoke.mock.calls) {
      expect(call.token).toBe(token);
      expect(call.tokenFromCloudStore).toBe(false);
    }
  });

  it('rejects a late settled answer and budgets every request from the remaining time', async () => {
    const { d, invoke } = deps([]);
    let clock = 0;
    d.now = () => clock;
    d.sleep = async ms => { clock += ms; };
    invoke.mockImplementation(async () => {
      if (invoke.mock.calls.length === 3) clock += 2_000;
      return ok(invoke.mock.calls.length === 1 ? 'True' : 'state:ok');
    });
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], timeoutMs: 3_000, deps: d }))
      .toMatchObject({ kind: 'failure', reason: 'timeout' });
    expect(invoke.mock.calls.map(([call]) => call.timeoutMs)).toEqual([3_000, 2_000, 1_000]);
  });

  it('stops after a refresh that answers past the deadline', async () => {
    const { d, invoke } = deps([]);
    let clock = 0;
    d.now = () => clock;
    const sleep = vi.fn(async (ms: number) => { clock += ms; });
    d.sleep = sleep;
    invoke.mockImplementation(async () => { clock += 1_500; return ok('True'); });
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], timeoutMs: 1_000, deps: d }))
      .toMatchObject({ kind: 'failure', reason: 'timeout' });
    expect(invoke).toHaveBeenCalledTimes(1);
    expect(sleep).not.toHaveBeenCalled();
  });

  it('caps a polling sleep and sends no call after that sleep exhausts the budget', async () => {
    const { d, invoke, closeIfStarted } = deps([ok('True')], { source: 'started' });
    let clock = 0;
    d.now = () => clock;
    const sleep = vi.fn(async (ms: number) => { clock += ms; });
    d.sleep = sleep;
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], timeoutMs: 500, once: true, deps: d }))
      .toMatchObject({ kind: 'failure', reason: 'timeout', closedPid: 7 });
    expect(clock).toBe(500);
    expect(sleep.mock.calls).toEqual([[500]]);
    expect(invoke).toHaveBeenCalledTimes(1);
    expect(closeIfStarted).toHaveBeenCalledTimes(1);
  });

  it('does not start the legacy-name fallback after the deadline expires', async () => {
    const { d, invoke } = deps([]);
    let clock = 0;
    d.now = () => clock;
    invoke.mockImplementation(async () => {
      clock = 1_000;
      return { kind: 'failure', success: false, endpoint: URL, reason: 'http-error', httpStatus: 404, message: 'Not Found',
        data: { error: "Tool with Name 'csharp-exec' not found." } };
    });
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], timeoutMs: 1_000, deps: d }))
      .toMatchObject({ kind: 'failure', reason: 'timeout' });
    expect(invoke.mock.calls.map(([call]) => call.toolName)).toEqual(['csharp-exec']);
  });

  it('aborts a stalled HTTP refresh at the overall deadline', async () => {
    let requests = 0;
    let disconnected = false;
    const timers: NodeJS.Timeout[] = [];
    const server = createServer((request, response) => {
      request.resume();
      requests++;
      response.once('close', () => { if (!response.writableEnded) disconnected = true; });
      timers.push(setTimeout(() => {
        response.writeHead(200, { 'content-type': 'application/json' });
        response.end(JSON.stringify({ status: 'success', structured: { result: 'state:ok' } }));
      }, 400));
    });
    await new Promise<void>(resolve => server.listen(0, '127.0.0.1', resolve));
    try {
      const address = server.address() as { port: number };
      const url = `http://127.0.0.1:${address.port}`;
      const started = Date.now();
      const result = await compileProject({ projectPath: '/p', probeUrls: [url], timeoutMs: 100, deps: {
        ensure: async () => ({ kind: 'ready', baseUrl: url, source: 'running', closeIfStarted: async () => undefined }),
      } });
      expect(result).toMatchObject({ kind: 'failure', reason: 'timeout' });
      expect(Date.now() - started).toBeLessThan(1_000);
      expect(requests).toBe(1);
      await vi.waitFor(() => expect(disconnected).toBe(true));
    } finally {
      for (const timer of timers) clearTimeout(timer);
      server.closeAllConnections();
      await new Promise<void>(resolve => server.close(() => resolve()));
    }
  });

  it('bounds an invocation still awaiting non-cancellable preparation and aborts its signal', async () => {
    let signal: AbortSignal | undefined;
    const invoke = vi.fn((options: RunToolOptions) => {
      signal = options.signal;
      return new Promise<RunToolResult>(() => {});
    });
    const started = Date.now();
    const result = await compileProject({ projectPath: '/p', probeUrls: [URL], timeoutMs: 100, deps: {
      ensure: async () => ({ kind: 'ready', baseUrl: URL, source: 'running', closeIfStarted: async () => undefined }),
      invoke,
    } });
    expect(result).toMatchObject({ kind: 'failure', reason: 'timeout' });
    expect(Date.now() - started).toBeLessThan(1_000);
    expect(invoke).toHaveBeenCalledTimes(1);
    expect(signal?.aborted).toBe(true);
  });

  it('refreshes, waits for two settled answers and reports the diagnostics', async () => {
    const { d, invoke } = deps([
      ok('True'),
      ok('state:busy'),
      refused(), // the domain reload
      ok('state:failed\nAssets/A.cs(1,1): error CS1002: ; expected\nAssets/B.cs(2,2): warning CS0414: unused'),
      ok('state:failed\nAssets/A.cs(1,1): error CS1002: ; expected\nAssets/B.cs(2,2): warning CS0414: unused'),
    ]);
    const result = await compileProject({ projectPath: '/p', probeUrls: [URL], deps: d });
    expect(result.kind).toBe('completed');
    if (result.kind !== 'completed') return;
    expect(result.state).toBe('failed');
    expect(result.errors.map(e => e.code)).toEqual(['CS1002']);
    expect(result.warnings.map(e => e.code)).toEqual(['CS0414']);
    expect((invoke.mock.calls[0][0].input as { csharpCode: string }).csharpCode).toBe(REFRESH_SNIPPET);
    expect(invoke).toHaveBeenCalledTimes(5);
  });

  it('goes on with the sign-in that the first call renewed', async () => {
    const { d, invoke } = deps([ok('True'), ok('state:ok\n'), ok('state:ok\n')]);
    invoke.mockImplementationOnce(async call => { await call.refreshCloudToken!(); return ok('True'); });
    await compileProject({ projectPath: '/p', probeUrls: [URL], token: 'stored', tokenFromCloudStore: true, deps: d });
    const tokens = invoke.mock.calls.map(([call]) => call.token);
    expect([tokens[0], ...new Set(tokens.slice(1))]).toEqual(['stored', 'renewed']);
  });

  it('keeps calling a plugin from before the rename by the old name once it answered not found (DEV-314)', async () => {
    const notFound: RunToolResult = {
      kind: 'failure', success: false, endpoint: URL, reason: 'http-error', httpStatus: 404, message: 'Not Found',
      data: { error: "Tool with Name 'csharp-exec' not found." },
    };
    const { d, invoke } = deps([notFound, ok('True'), ok('state:ok\n'), ok('state:ok\n')]);
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], deps: d })).toMatchObject({ kind: 'completed' });
    expect(invoke.mock.calls.map(([call]) => call.toolName)).toEqual(['csharp-exec', 'script-execute', 'script-execute', 'script-execute']);
  });

  it('times out when the compile never settles', async () => {
    const { d } = deps(Array.from({ length: 1000 }, (_, i) => (i === 0 ? ok('True') : ok('state:busy'))));
    const result = await compileProject({ projectPath: '/p', probeUrls: [URL], timeoutMs: 5_000, deps: d });
    expect(result).toMatchObject({ kind: 'failure', reason: 'timeout' });
  });

  it('reports an editor that cannot be reached', async () => {
    const d: Partial<CompileDeps> = {
      ensure: vi.fn(async () => ({ kind: 'failure' as const, reason: 'launch-failed' as const, message: 'no editor', error: new Error('no editor') })),
    };
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], deps: d })).toMatchObject({ kind: 'failure', reason: 'unreachable', message: 'no editor' });
  });

  it('stops on a non-transient tool error', async () => {
    const { d } = deps([{ kind: 'failure', success: false, endpoint: URL, reason: 'http-error', httpStatus: 404, message: 'no such tool' }]);
    expect(await compileProject({ projectPath: '/p', probeUrls: [URL], deps: d })).toMatchObject({ kind: 'failure', reason: 'tool-failed' });
  });

  it('with once, closes an editor it started', async () => {
    const { d, closeIfStarted } = deps([ok('False')], { source: 'started' });
    const result = await compileProject({ projectPath: '/p', probeUrls: [URL], once: true, deps: d });
    expect(closeIfStarted).toHaveBeenCalledTimes(1);
    expect(result).toMatchObject({ kind: 'completed', state: 'ok', closedPid: 7 });
  });
});
