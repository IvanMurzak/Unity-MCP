import { describe, it, expect, vi } from 'vitest';
import { EditorSessionError, type EnsureResult } from '@baizor/gamedev-cli-core';
import {
  buildCSharpExecInput,
  DEFAULT_EXEC_TIMEOUT_MS,
  execCode,
  readToolResponse,
  type ExecCodeOptions,
} from '../src/lib.js';
import type { ExecDeps } from '../src/lib/exec.js';
import type { UnitySessionOptions } from '../src/lib/editor-session.js';
import { buildOpenEnv } from '../src/lib/open.js';
import { waitForReady } from '../src/lib/wait-for-ready.js';
import { resolveProbeUrls } from '../src/utils/connection.js';
import type { RunToolResult } from '../src/lib/types.js';
import { runTool } from '../src/lib/run-tool.js';

const LOCAL = 'http://localhost:1';
const CALLED: RunToolResult = { kind: 'success', success: true, endpoint: `${LOCAL}/api/tools/csharp-exec`, httpStatus: 200, data: { status: 'success', content: [] } };

function deps(ensure: () => Promise<EnsureResult<string>> = async () => ({ ready: LOCAL, source: 'running' })) {
  const ensureMock = vi.fn(ensure);
  const session = vi.fn((_: UnitySessionOptions) => ({ ensure: ensureMock }));
  return { session, invoke: vi.fn(async (): Promise<RunToolResult> => CALLED), ensure: ensureMock };
}

function options(d: ExecDeps, extra: Partial<ExecCodeOptions> = {}): ExecCodeOptions {
  return { projectPath: '/proj', code: '1 + 2', probeUrls: [LOCAL], deps: d, ...extra };
}

function sessionOptions(d: ReturnType<typeof deps>): UnitySessionOptions {
  return d.session.mock.calls[0][0];
}

describe('execCode', () => {
  it('runs on the editor the session provides', async () => {
    const d = deps();
    const result = await execCode(options(d));
    expect(d.ensure).toHaveBeenCalledWith({ mode: 'headless' });
    expect(result).toEqual({ kind: 'success', success: true, baseUrl: LOCAL, data: CALLED.data, editorSource: 'running' });
  });

  it('with once, closes an editor this call started after the call', async () => {
    const closeOwned = vi.fn(async () => ({ kind: 'closed' as const, pid: 42, forced: false }));
    const ensure = vi.fn(async (): Promise<EnsureResult<string>> => ({ ready: LOCAL, source: 'started' }));
    const d = { session: vi.fn(() => ({ ensure, closeOwned })), invoke: vi.fn(async (): Promise<RunToolResult> => CALLED) };
    const result = await execCode(options(d, { once: true }));
    expect(closeOwned).toHaveBeenCalledTimes(1);
    expect(result).toMatchObject({ kind: 'success', editorSource: 'started', closedPid: 42 });
  });

  it('with once, closes an editor this call started that never became ready', async () => {
    const closeOwned = vi.fn(async () => ({ kind: 'closed' as const, pid: 42, forced: true }));
    const ensure = vi.fn(async (): Promise<EnsureResult<string>> => {
      throw new EditorSessionError('not-ready', 'never answered', { source: 'started' });
    });
    const d = { session: vi.fn(() => ({ ensure, closeOwned })), invoke: vi.fn(async (): Promise<RunToolResult> => CALLED) };
    const result = await execCode(options(d, { once: true }));
    expect(result).toMatchObject({ kind: 'failure', reason: 'not-ready' });
    expect(closeOwned).toHaveBeenCalledTimes(1);
    expect(d.invoke).not.toHaveBeenCalled();
  });

  it('without once, leaves a started editor that never became ready to its idle timeout', async () => {
    const closeOwned = vi.fn(async () => ({ kind: 'closed' as const, pid: 42, forced: true }));
    const ensure = vi.fn(async (): Promise<EnsureResult<string>> => {
      throw new EditorSessionError('not-ready', 'never answered', { source: 'started' });
    });
    await execCode(options({ session: vi.fn(() => ({ ensure, closeOwned })), invoke: vi.fn(async (): Promise<RunToolResult> => CALLED) }));
    expect(closeOwned).not.toHaveBeenCalled();
  });

  it('with once, leaves an editor alone whose lease another call has since rewritten', async () => {
    const closeOwned = vi.fn(async () => ({ kind: 'closed' as const, pid: 42, forced: false }));
    const lease = { pid: 1, startedAt: 'x', nonce: 'ours', hostId: 'h' } as unknown as NonNullable<EnsureResult<string>['lease']>;
    const ensure = vi.fn(async (): Promise<EnsureResult<string>> => ({ ready: LOCAL, source: 'started', lease }));
    const readLease = vi.fn(() => ({ ...lease, nonce: 'theirs' }));
    const d = { session: vi.fn(() => ({ ensure, closeOwned, readLease })), invoke: vi.fn(async (): Promise<RunToolResult> => CALLED) };
    const result = await execCode(options(d, { once: true }));
    expect(closeOwned).not.toHaveBeenCalled();
    expect(result).not.toHaveProperty('closedPid');
  });

  it('with once, never closes an editor it reused', async () => {
    const closeOwned = vi.fn(async () => ({ kind: 'closed' as const, pid: 42, forced: false }));
    const ensure = vi.fn(async (): Promise<EnsureResult<string>> => ({ ready: LOCAL, source: 'foreign' }));
    const d = { session: vi.fn(() => ({ ensure, closeOwned })), invoke: vi.fn(async (): Promise<RunToolResult> => CALLED) };
    const result = await execCode(options(d, { once: true }));
    expect(closeOwned).not.toHaveBeenCalled();
    expect(result).not.toHaveProperty('closedPid');
  });

  it('hands the session the probe URLs, token, idle timeout and a connected-plugin env', async () => {
    const d = deps();
    await execCode(options(d, { token: 'tk', readyTimeoutMs: 5000 }));
    expect(sessionOptions(d)).toMatchObject({
      projectPath: '/proj', urls: [LOCAL], token: 'tk', serverUrl: LOCAL, idleSeconds: 300, readyTimeoutMs: 5000,
      env: { UNITY_MCP_KEEP_CONNECTED: 'true' },
    });
  });

  it('records an explicit url as the server of a started editor', async () => {
    const d = deps();
    await execCode(options(d, { overrideUrl: 'http://127.0.0.1:5000/', foreignReadyTimeoutMs: 1000 }));
    expect(sessionOptions(d)).toMatchObject({ serverUrl: 'http://127.0.0.1:5000', foreignReadyTimeoutMs: 1000 });
  });

  it('explains a user editor that never answered', async () => {
    const d = deps(async () => { throw new EditorSessionError('not-ready', 'no answer in 60s', { source: 'foreign' }); });
    const result = await execCode(options(d, { probeUrls: ['https://ai-game.dev/mcp', LOCAL] }));
    expect(result).toMatchObject({ kind: 'failure', reason: 'not-ready', sessionReason: 'not-ready', editorSource: 'foreign' });
    expect(result.kind === 'failure' && result.message).toContain('Cloud mode');
    expect(d.invoke).not.toHaveBeenCalled();
  });

  it('passes an idle timeout of 0 through (never quit)', async () => {
    const d = deps();
    await execCode(options(d, { idleTimeoutSeconds: 0 }));
    expect(sessionOptions(d).idleSeconds).toBe(0);
  });

  it('starts a windowed editor with window: true', async () => {
    const d = deps();
    await execCode(options(d, { window: true }));
    expect(d.ensure).toHaveBeenCalledWith({ mode: 'window' });
  });

  it('hands an explicit local url to the new editor and asks it to start the server', async () => {
    const d = deps();
    await execCode(options(d, { overrideUrl: 'http://127.0.0.1:5000', overrideToken: 't' }));
    expect(sessionOptions(d).env).toMatchObject({
      UNITY_MCP_HOST: 'http://127.0.0.1:5000', UNITY_MCP_TOKEN: 't', UNITY_MCP_START_SERVER: 'true',
      // the plugin does not start a local server for a project saved on stdio unless http is asked for
      UNITY_MCP_TRANSPORT: 'streamableHttp',
    });
  });

  it('does not start a server for a remote url', async () => {
    const d = deps();
    await execCode(options(d, { overrideUrl: 'https://example.com' }));
    expect(sessionOptions(d).env).not.toHaveProperty('UNITY_MCP_START_SERVER');
    expect(sessionOptions(d).env).not.toHaveProperty('UNITY_MCP_TRANSPORT');
  });

  it('calls csharp-exec on the URL that answered, with the cloud-store flag', async () => {
    const d = deps(async () => ({ ready: 'http://other:2', source: 'started' }));
    await execCode(options(d, { usings: ['MyGame'], token: 'tk', tokenFromCloudStore: true }));
    expect(d.invoke).toHaveBeenCalledWith(expect.objectContaining({
      toolName: 'csharp-exec',
      url: 'http://other:2',
      token: 'tk',
      tokenFromCloudStore: true,
      input: { csharpCode: '1 + 2', usings: ['MyGame'] },
    }));
  });

  it.each([
    ['no-editor-binary', 'launch-failed'],
    ['launch-failed', 'launch-failed'],
    ['lock-busy', 'launch-failed'],
    ['exited', 'not-ready'],
    ['not-ready', 'not-ready'],
  ] as const)('maps a %s session failure to %s without calling the tool', async (sessionReason, reason) => {
    const d = deps(async () => { throw new EditorSessionError(sessionReason, 'boom'); });
    expect(await execCode(options(d))).toMatchObject({ kind: 'failure', reason, sessionReason, message: 'boom' });
    expect(d.invoke).not.toHaveBeenCalled();
  });

  it.each(['selected-server-token', undefined])('uses only the ready server credential (%s)', async token => {
    const readyUrl = 'https://ready.example.com';
    const d = deps(async () => ({ ready: readyUrl, source: 'running' }));
    const credentialFor = vi.fn(() => ({ token, tokenFromCloudStore: false }));

    await execCode(options(d, { token: 'another-server-token', tokenFromCloudStore: true, credentialFor }));

    expect(credentialFor).toHaveBeenCalledWith(readyUrl);
    const [call] = d.invoke.mock.calls[0] as unknown as [{ url: string; token?: string; tokenFromCloudStore?: boolean }];
    expect(call.url).toBe(readyUrl);
    expect(call.token).toBe(token);
    expect(call.tokenFromCloudStore).toBe(false);
    expect(sessionOptions(d).credentialFor).toBe(credentialFor);
  });

  it('waits longer than the server tool-timeout by default, and honours an explicit timeout', async () => {
    // The server gives a tool call `tool-timeout` (default 300000, McpPlugin 8.11.0+); the CLI must not give up first.
    expect(DEFAULT_EXEC_TIMEOUT_MS).toBeGreaterThan(300_000);
    const d = deps();
    await execCode(options(d));
    expect(d.invoke).toHaveBeenCalledWith(expect.objectContaining({ timeoutMs: DEFAULT_EXEC_TIMEOUT_MS }));

    const explicit = deps();
    await execCode(options(explicit, { timeoutMs: 5_000 }));
    expect(explicit.invoke).toHaveBeenCalledWith(expect.objectContaining({ timeoutMs: 5_000 }));
  });

  it('calls a plugin from before the rename by the old name, script-execute (DEV-314)', async () => {
    const notFound: RunToolResult = {
      kind: 'failure', success: false, endpoint: 'e', reason: 'http-error', httpStatus: 404, message: 'Not Found',
      data: { error: "Tool with Name 'csharp-exec' not found." },
    };
    const d = deps();
    d.invoke.mockResolvedValueOnce(notFound);
    expect(await execCode(options(d))).toMatchObject({ kind: 'success', data: CALLED.data });
    expect(d.invoke.mock.calls.map(([call]) => (call as { toolName: string }).toolName)).toEqual(['csharp-exec', 'script-execute']);
  });

  it('does not re-send a snippet whose own answer mentions a missing csharp-exec', async () => {
    const answer: RunToolResult = {
      kind: 'success', success: true, endpoint: 'e', httpStatus: 200,
      data: { status: 'error', content: [{ type: 'text', text: "Tool with Name 'csharp-exec' not found." }] },
    };
    const d = deps();
    d.invoke.mockResolvedValueOnce(answer);
    await execCode(options(d));
    expect(d.invoke).toHaveBeenCalledTimes(1);
  });

  it('passes a failed tool call through', async () => {
    const failure: RunToolResult = { kind: 'failure', success: false, endpoint: 'e', reason: 'http-error', httpStatus: 500, message: 'boom' };
    const d = deps();
    d.invoke.mockResolvedValue(failure);
    expect(await execCode(options(d))).toMatchObject({ kind: 'failure', reason: 'tool-failed', toolFailure: failure });
  });

  it('preserves a tool error mentioning reload after user code already ran', async () => {
    let mutations = 0;
    const answer: RunToolResult = {
      ...CALLED,
      data: { status: 'error', content: [{ type: 'text', text: 'Already modified the scene, then threw: Scripts are compiling and reload next' }] },
    };
    const d = { ...deps(), sleep: vi.fn(async () => {}) };
    d.invoke.mockImplementation(async () => ++mutations === 1 ? answer : CALLED);
    expect(await execCode(options(d))).toMatchObject({ data: answer.data });
    expect(mutations).toBe(1);
    expect(d.sleep).not.toHaveBeenCalled();
  });

  it.each([422, 503])('preserves the final HTTP %i error through runTool', async status => {
    // DirectToolCallEndpoints returns { error }, without not-executed metadata.
    const body = { error: 'Scripts are compiling and reload next, so this snippet was not run' };
    const fetchImpl = vi.fn(async () => new Response(JSON.stringify(body), {
      status, statusText: status === 503 ? 'Service Unavailable' : 'Unprocessable Content',
    }));
    const d = { ...deps(), sleep: vi.fn(async () => {}) };
    d.invoke.mockImplementation(opts => runTool({ ...opts, fetchImpl }));
    expect(await execCode(options(d))).toMatchObject({ kind: 'failure', toolFailure: { httpStatus: status, data: body } });
    expect(fetchImpl).toHaveBeenCalledTimes(1);
    expect(d.sleep).not.toHaveBeenCalled();
  });

  it('does not treat a transport error message as permission to repeat user code', async () => {
    const failure: RunToolResult = {
      kind: 'failure', success: false, endpoint: 'e', reason: 'http-error', httpStatus: 422,
      message: 'Scripts are compiling and reload next',
    };
    const d = { ...deps(), sleep: vi.fn(async () => { throw new Error('Unexpected retry'); }) };
    d.invoke.mockResolvedValue(failure);
    expect(await execCode(options(d))).toMatchObject({ kind: 'failure', toolFailure: failure });
    expect(d.invoke).toHaveBeenCalledTimes(1);
    expect(d.sleep).not.toHaveBeenCalled();
  });
});

describe('buildCSharpExecInput', () => {
  it('omits empty usings and include', () => {
    expect(buildCSharpExecInput('x', [], [])).toEqual({ csharpCode: 'x' });
    expect(buildCSharpExecInput('x', ['A'], ['lib/'])).toEqual({ csharpCode: 'x', usings: ['A'], include: ['lib/'] });
  });
});

describe('readToolResponse', () => {
  it('joins text content and reads the status', () => {
    expect(readToolResponse({ status: 'success', content: [{ type: 'text', text: 'a' }, { type: 'text', text: 'b' }] }))
      .toEqual({ ok: true, text: 'a\nb' });
    expect(readToolResponse({ status: 'error', content: [{ type: 'text', text: 'boom' }] }))
      .toEqual({ ok: false, text: 'boom' });
  });

  it('prints the structured result of a value-returning tool', () => {
    expect(readToolResponse({ status: 'success', structured: { result: { typeName: 'System.Int32', value: 3 } } }))
      .toEqual({ ok: true, text: '{"typeName":"System.Int32","value":3}' });
    expect(readToolResponse({ status: 'success', structured: { result: 'hi' } })).toEqual({ ok: true, text: 'hi' });
  });

  it('falls back to JSON when there is no text content', () => {
    expect(readToolResponse({ status: 'success', content: [] })).toEqual({ ok: true, text: '{"status":"success","content":[]}' });
    expect(readToolResponse('plain')).toEqual({ ok: true, text: 'plain' });
  });
});

describe('buildOpenEnv headless and idle timeout', () => {
  it('sets UNITY_MCP_IDLE_TIMEOUT', () => {
    expect(buildOpenEnv({ idleTimeoutSeconds: 300 })).toEqual({ UNITY_MCP_IDLE_TIMEOUT: '300' });
  });

  it('rejects a non-positive or fractional idle timeout', () => {
    expect(() => buildOpenEnv({ idleTimeoutSeconds: 0 })).toThrow();
    expect(() => buildOpenEnv({ idleTimeoutSeconds: 1.5 })).toThrow();
  });

  it('headless keeps the plugin connected and refuses noConnect', () => {
    expect(buildOpenEnv({ headless: true })).toEqual({ UNITY_MCP_KEEP_CONNECTED: 'true' });
    expect(() => buildOpenEnv({ headless: true, noConnect: true })).toThrow();
  });
});

describe('resolveProbeUrls', () => {
  it('adds the local port unless the URL was given explicitly', () => {
    const urls = resolveProbeUrls('/proj', 'https://ai-game.dev/mcp', undefined);
    expect(urls[0]).toBe('https://ai-game.dev/mcp');
    expect(urls[1]).toMatch(/^http:\/\/localhost:\d+$/);
    expect(resolveProbeUrls('/proj', 'http://x:1', 'http://x:1')).toEqual(['http://x:1']);
  });
});

/** A fetch that answers with `status` for the URLs in `up` and refuses the rest. */
function fetchFor(up: string[], status = 200) {
  return vi.fn(async (input: string | URL | Request) => {
    const url = String(input);
    if (!up.some(base => url.startsWith(base))) throw new TypeError('fetch failed');
    return new Response('{"status":"success"}', { status });
  });
}

describe('waitForReady', () => {
  it('returns the first URL that answers, sending the Bearer', async () => {
    const fetchImpl = fetchFor(['http://b']);
    const result = await waitForReady({ urls: ['http://a', 'http://b'], token: 't', timeoutMs: 1000, intervalMs: 10, fetchImpl });
    expect(result).toMatchObject({ kind: 'success', success: true, baseUrl: 'http://b' });
    expect((fetchImpl.mock.calls[0] as unknown[])[1]).toMatchObject({ headers: { Authorization: 'Bearer t' } });
  });

  it('counts an auth rejection as a server that is up', async () => {
    const result = await waitForReady({ urls: ['http://a'], timeoutMs: 1000, intervalMs: 10, fetchImpl: fetchFor(['http://a'], 401) });
    expect(result).toMatchObject({ kind: 'success', baseUrl: 'http://a' });
  });

  it('fails instead of polling forever on an invalid timeout or interval', async () => {
    const fetchImpl = fetchFor([]);
    expect(await waitForReady({ urls: ['http://a'], timeoutMs: NaN, intervalMs: 10, fetchImpl })).toMatchObject({ kind: 'failure' });
    expect(await waitForReady({ urls: ['http://a'], timeoutMs: 50, intervalMs: 0, fetchImpl })).toMatchObject({ kind: 'failure' });
  });

  it('ends early with the stop reason', async () => {
    const result = await waitForReady({ urls: ['http://a'], timeoutMs: 60_000, intervalMs: 10, fetchImpl: fetchFor([]), stopReason: () => 'gone' });
    expect(result).toMatchObject({ kind: 'failure', error: new Error('gone') });
  });

  it('times out when nothing answers, ticking with the time left', async () => {
    const onTick = vi.fn();
    const result = await waitForReady({ urls: ['http://a'], timeoutMs: 50, intervalMs: 10, fetchImpl: fetchFor([]), onTick });
    expect(result).toMatchObject({ kind: 'failure', success: false });
    expect(onTick).toHaveBeenCalled();
    expect(onTick.mock.calls[0][0]).toBeLessThanOrEqual(50);
  });
});
