// Library-safe `compileProject`: "does my C# compile?" against the project's editor (started headless when none
// runs, then kept warm): refresh assets so changed scripts compile, wait for the compile and its domain reload, and
// read the compiler diagnostics from the editor's Console. No console output, no `process.exit`.

import { COMPILE_STATUS_SNIPPET, parseCompileStatus, REFRESH_SNIPPET, type CompileState } from './compile-snippets.js';
import { ensureEditor, type EnsureEditorOptions, type EnsureEditorFailure } from './ensure-editor.js';
import { readToolResponse, invokeCSharpExec, buildCSharpExecInput, RELOAD_PENDING_TEXT, type CSharpExecToolState } from './exec.js';
import { runTool } from './run-tool.js';
import type { RunToolFailure, RunToolOptions, RunToolResult } from './types.js';
import type { CompilerMessage } from '../utils/compiler-messages.js';

/** Default wait for the compile and the domain reload after it. */
export const DEFAULT_COMPILE_TIMEOUT_MS = 180_000;

/** One tool call's timeout while polling (a reloading editor answers late or not at all). */
const POLL_CALL_TIMEOUT_MS = 30_000;
const POLL_INTERVAL_MS = 1_000;
/** Settled answers in a row before the state counts: a compile may start a moment after the refresh. */
const SETTLED_POLLS = 2;

export interface CompileProjectOptions extends Omit<EnsureEditorOptions, 'onStatus' | 'session'> {
  /** Overall wait for the compile, default `DEFAULT_COMPILE_TIMEOUT_MS`. */
  timeoutMs?: number;
  /** Close the editor afterwards when this call started it. */
  once?: boolean;
  tokenFromCloudStore?: boolean;
  onStatus?: (message: string) => void;
  deps?: Partial<CompileDeps>;
}

export interface CompileDeps {
  ensure: typeof ensureEditor;
  invoke: (options: RunToolOptions) => Promise<RunToolResult>;
  sleep: (ms: number) => Promise<void>;
  now: () => number;
}

export interface CompileProjectSuccess {
  kind: 'completed';
  /** `failed`: the editor reports a failed script compile. */
  state: Exclude<CompileState, 'busy'>;
  errors: CompilerMessage[];
  warnings: CompilerMessage[];
  baseUrl: string;
  editorSource?: string;
  closedPid?: number;
}

export interface CompileProjectFailure {
  kind: 'failure';
  /** `unreachable`: no editor could be started or reached; `timeout`: the compile never settled; `tool-failed`. */
  reason: 'unreachable' | 'timeout' | 'tool-failed';
  message: string;
  editorFailure?: EnsureEditorFailure;
  toolFailure?: RunToolFailure;
  closedPid?: number;
}

export type CompileProjectResult = CompileProjectSuccess | CompileProjectFailure;

/** A call failure a reloading editor produces: retry it until the deadline. */
function transient(failure: RunToolFailure): boolean {
  return failure.reason === 'connection-refused' || failure.reason === 'connection-reset' || failure.reason === 'network-error'
    || failure.reason === 'timeout'
    // While the domain reloads the server answers 503 (not executed), 502 (connection lost), 504 or 500 (its retries).
    || (failure.reason === 'http-error' && [500, 502, 503, 504].includes(failure.httpStatus ?? 0))
    || failure.message.includes(RELOAD_PENDING_TEXT);
}

export async function compileProject(options: CompileProjectOptions): Promise<CompileProjectResult> {
  const deps: CompileDeps = {
    ensure: ensureEditor,
    invoke: runTool,
    sleep: ms => new Promise(resolve => setTimeout(resolve, ms)),
    now: () => Date.now(),
    ...options.deps,
  };
  const { timeoutMs, once, tokenFromCloudStore: _fromStore, deps: _deps, ...ensureOptions } = options;
  const ensured = await deps.ensure({ ...ensureOptions, closeOnFailure: once });
  if (ensured.kind === 'failure') return { kind: 'failure', reason: 'unreachable', message: ensured.message, editorFailure: ensured };

  const deadline = deps.now() + (timeoutMs ?? DEFAULT_COMPILE_TIMEOUT_MS);
  const remaining = () => Math.max(0, deadline - deps.now());
  const expired = () => remaining() === 0;
  const pause = () => deps.sleep(Math.min(POLL_INTERVAL_MS, remaining()));
  const { token, tokenFromCloudStore } = options.credentialFor?.(ensured.baseUrl) ?? options;
  const tool: CSharpExecToolState = {};
  const call = (code: string) => invokeCSharpExec(async callOptions => {
    // Recompute for every HTTP invocation, including the legacy-name fallback.
    // Never pass zero: runTool treats a non-positive timeout as its default.
    const budget = remaining();
    if (budget === 0) {
      return { kind: 'failure', success: false, endpoint: '', reason: 'timeout', message: 'The compile deadline expired.' };
    }
    const requestBudget = Math.min(POLL_CALL_TIMEOUT_MS, budget);
    const controller = new AbortController();
    let timer: NodeJS.Timeout | undefined;
    // runTool can await credential refresh before observing its own aborted
    // signal. Bound the await too, without allowing a late reply to win.
    const timedOut = new Promise<RunToolResult>(resolve => {
      timer = setTimeout(() => {
        controller.abort();
        resolve({ kind: 'failure', success: false, endpoint: '', reason: 'timeout', message: 'The compile tool call timed out.' });
      }, requestBudget);
    });
    try {
      return await Promise.race([
        deps.invoke({ ...callOptions, timeoutMs: requestBudget, signal: controller.signal }),
        timedOut,
      ]);
    } finally {
      clearTimeout(timer);
    }
  }, {
    url: ensured.baseUrl,
    ...(token ? { token } : {}),
    tokenFromCloudStore,
    input: buildCSharpExecInput(code, [], []),
  }, tool);
  const finish = async <T extends CompileProjectResult>(result: T): Promise<T> => {
    const closedPid = once ? await ensured.closeIfStarted() : undefined;
    return closedPid !== undefined ? { ...result, closedPid } : result;
  };
  const timeout = (phase: 'refresh' | 'compile', failure?: RunToolFailure) => finish({
    kind: 'failure', reason: 'timeout',
    message: phase === 'refresh'
      ? 'The editor did not accept the refresh before the timeout.'
      : `The compile did not finish within ${Math.round((timeoutMs ?? DEFAULT_COMPILE_TIMEOUT_MS) / 1000)} seconds.`,
    ...(failure ? { toolFailure: failure } : {}),
  });

  // 1. Refresh: changed scripts compile (and the editor reloads its domain after a successful compile).
  options.onStatus?.('Refreshing assets...');
  for (;;) {
    if (expired()) return timeout('refresh');
    const refreshed = await call(REFRESH_SNIPPET);
    if (expired()) return timeout('refresh', refreshed.kind === 'failure' ? refreshed : undefined);
    if (refreshed.kind === 'failure') {
      if (!transient(refreshed)) return finish({ kind: 'failure', reason: 'tool-failed', message: refreshed.message, toolFailure: refreshed });
    } else {
      const response = readToolResponse(refreshed.data);
      if (response.ok) break;
      if (!response.text.includes(RELOAD_PENDING_TEXT)) return finish({ kind: 'failure', reason: 'tool-failed', message: response.text });
    }
    await pause();
  }

  // 2. Poll until the compile (and reload) settled, then read the diagnostics.
  options.onStatus?.('Compiling...');
  let settled = 0;
  let lastFailure: RunToolFailure | undefined;
  for (;;) {
    if (expired()) return timeout('compile', lastFailure);
    await pause();
    if (expired()) return timeout('compile', lastFailure);
    const polled = await call(COMPILE_STATUS_SNIPPET);
    if (expired()) return timeout('compile', polled.kind === 'failure' ? polled : lastFailure);
    if (polled.kind === 'failure') {
      if (!transient(polled)) return finish({ kind: 'failure', reason: 'tool-failed', message: polled.message, toolFailure: polled });
      lastFailure = polled;
      settled = 0;
      options.onStatus?.('Waiting for the editor to reload...');
    } else {
      const response = readToolResponse(polled.data);
      const status = response.ok ? parseCompileStatus(response.text) : undefined;
      if (!response.ok && !response.text.includes(RELOAD_PENDING_TEXT)) {
        return finish({ kind: 'failure', reason: 'tool-failed', message: response.text });
      }
      if (status && status.state !== 'busy') {
        settled += 1;
        if (settled >= SETTLED_POLLS) {
          return finish({
            kind: 'completed',
            state: status.state,
            errors: status.messages.filter(m => m.severity === 'error'),
            warnings: status.messages.filter(m => m.severity === 'warning'),
            baseUrl: ensured.baseUrl,
            ...(ensured.source ? { editorSource: ensured.source } : {}),
          });
        }
      } else {
        settled = 0;
      }
    }
  }
}
