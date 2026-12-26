import { classifyHttpFailure, describeErrorWithCause, networkFailureReason, serverErrorText } from '@baizor/gamedev-cli-core';
import { verbose } from './ui.js';
import { CLOUD_SERVER_URL, isCloudMode, readConfig, PLUGIN_DEFAULT_CONNECTION_MODE } from './config.js';
import { generatePortFromDirectory } from './port.js';
import { ExitCode, type ExitCodeValue } from './exit-codes.js';
import type { CommandOutput, EnvelopeError } from './output.js';
import type { ConnectionOptions, EditorConnection } from './connection.js';
import { type CloudCredentialProviderOptions, cloudTokenWithin, refreshCloudAccessToken } from './cloud-credentials.js';
import { isBatchModeEditor, type UnityProcess } from './unity-process.js';
import { isLoopbackUrl } from '../lib/editor-session.js';
import { isUnityProjectDir } from '../lib/open.js';

export const PING_ENDPOINT = '/api/system-tools/ping';

export interface ProbeSuccess {
  ok: true;
  baseUrl: string;
  data: unknown;
}

/**
 * Why the ping got no `pong`. Every state but `unreachable` means the server answered.
 * `no-editor`: the server is fine, no Unity Editor is connected to it. `sign-in-refused`: 401 / 403.
 * `server-error`: any other HTTP error (a busy server, a proxy, a wrong URL), or a 200 that is not a ping answer.
 */
export type ProbeFailureState = 'unreachable' | 'no-editor' | 'sign-in-refused' | 'server-error';

export interface ProbeFailure {
  ok: false;
  baseUrl: string;
  state: ProbeFailureState;
  /** Short cause: `HTTP 503`, `connection refused`, `timed out`. */
  reason: string;
  /** The status of the server's answer (absent when `unreachable`). */
  httpStatus?: number;
  /** The server's own error text, when it sent one. */
  serverText?: string;
}

export type ProbeResult = ProbeSuccess | ProbeFailure;

/** A server to ask: the project's local one, or (when it is another) the one its connection settings or `--url` name. */
export interface ProbeTarget {
  kind: 'local' | 'config';
  url: string;
  token: string | undefined;
}

const TIMED_OUT = 'timed out';

/**
 * The token for the project's local server when the connection is `conn`. The token of a remote server or the ai-game.dev
 * sign-in is not for whatever listens on localhost: the project's own local token is used then. A `--token` without
 * `--url` in Cloud mode names no server, and a local one the user started with it answers only to it.
 */
function localToken(projectPath: string, conn: Pick<EditorConnection, 'url' | 'token'>, options: Pick<ConnectionOptions, 'url' | 'token'>): string | undefined {
  if (isLoopbackUrl(conn.url)) return conn.token;
  const config = readConfig(projectPath);
  const cloud = isCloudMode({ connectionMode: config?.connectionMode ?? PLUGIN_DEFAULT_CONNECTION_MODE });
  if (cloud && options.token !== undefined && options.url === undefined) return options.token;
  // The config's token belongs to its `host`.
  const token = config?.host && !isLoopbackUrl(config.host) ? undefined : config?.token;
  return isSendable(token) ? token : undefined;
}

/** The project's servers, the local one first. The commands that call tools use the one at `conn.url`. */
export function probeTargets(
  projectPath: string,
  conn: Pick<EditorConnection, 'url' | 'token' | 'localFallback'>,
  options: Pick<ConnectionOptions, 'url' | 'token'> = {},
): ProbeTarget[] {
  const localUrl = `http://localhost:${generatePortFromDirectory(projectPath)}`;
  const targets: ProbeTarget[] = [{ kind: 'local', url: localUrl, token: localToken(projectPath, conn, options) }];
  // Cloud mode without a sign-in: the connection fell back to the local server, whose token is not for ai-game.dev.
  if (conn.localFallback) targets.push({ kind: 'config', url: CLOUD_SERVER_URL, token: undefined });
  else if (conn.url !== localUrl) targets.push({ kind: 'config', url: conn.url, token: conn.token });
  return targets;
}

/** Fail as a usage error on a token that HTTP cannot carry: `fetch` would quote it in its error message. */
export function requireSendableToken(out: CommandOutput, token: string | undefined): void {
  if (!isSendable(token)) {
    out.fail(ExitCode.Usage, { code: 'USAGE', message: 'The token cannot be sent: it contains a line break or another character that is not allowed in an HTTP header.' });
  }
}

function isSendable(token: string | undefined): boolean {
  try {
    new Headers(probeHeaders(token));
    return true;
  } catch {
    return false;
  }
}

function probeHeaders(token: string | undefined): Record<string, string> {
  return { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) };
}

/**
 * Probe an MCP server's ping endpoint. Returns structured result.
 */
export async function probe({ url: baseUrl, token }: Pick<ProbeTarget, 'url' | 'token'>, timeoutMs: number): Promise<ProbeResult> {
  const endpoint = `${baseUrl}${PING_ENDPOINT}`;
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);

  let response: Response | undefined;
  try {
    response = await fetch(endpoint, {
      method: 'POST',
      headers: probeHeaders(token),
      body: '{}',
      signal: controller.signal,
    });

    const text = await response.text();
    const { status: httpStatus } = response;
    let data: unknown;
    try { data = JSON.parse(text); } catch { data = text; }
    if (response.ok) {
      // Another web server on this URL also answers 200: only the tool's own answer means an editor.
      if ((data as { status?: unknown } | null)?.status === 'success') return { ok: true, baseUrl, data };
      verbose(`[${baseUrl}] HTTP ${httpStatus} without a ping answer`);
      return { ok: false, baseUrl, state: 'server-error', reason: `HTTP ${httpStatus} without a ping answer`, httpStatus };
    }

    const failure = httpFailure(baseUrl, httpStatus, serverErrorText(data));
    verbose(`[${baseUrl}] ${failure.reason} — ${failure.state}`);
    return failure;
  } catch (err) {
    const reason = transportReason(err);
    verbose(`[${baseUrl}] probe failed: ${reason}`);
    // The headers came, the body did not: the server did answer.
    if (response) return { ok: false, baseUrl, state: 'server-error', reason: `HTTP ${response.status}, ${reason}`, httpStatus: response.status };
    return { ok: false, baseUrl, state: 'unreachable', reason };
  } finally {
    clearTimeout(timer);
  }
}

/**
 * A prober that treats a stored ai-game.dev sign-in as the tool commands do: when the server answers 401 to it, renew it
 * once and ask again. `renewalMs`: the time left for that (see `cloudTokenWithin`); without a new token the 401 stands.
 */
export function createProber(
  timeoutMs: number,
  renewalMs: () => number,
  credentials?: CloudCredentialProviderOptions,
): (target: ProbeTarget, conn: Pick<EditorConnection, 'url' | 'tokenFromCloudStore'>) => Promise<ProbeResult> {
  let renewed = false;
  return async (target, conn) => {
    const result = await probe(target, timeoutMs);
    if (result.ok || result.httpStatus !== 401 || renewed || !conn.tokenFromCloudStore || target.url !== conn.url) return result;
    renewed = true;
    const token = await cloudTokenWithin(refreshCloudAccessToken, renewalMs(), credentials);
    return token ? probe({ url: target.url, token }, timeoutMs) : result;
  };
}

function httpFailure(baseUrl: string, httpStatus: number, serverText: string | undefined): ProbeFailure {
  // By the server's text, not the status: a proxy or an overloaded server also answers 503. The shared contract knows
  // the texts of every server version; it calls each 502 UNREACHABLE too, so the text is classified as a 503.
  const noEditor = httpStatus !== 422 && classifyHttpFailure(503, serverText).code === 'UNREACHABLE';
  const state = noEditor ? 'no-editor' : httpStatus === 401 || httpStatus === 403 ? 'sign-in-refused' : 'server-error';
  return { ok: false, baseUrl, state, reason: `HTTP ${httpStatus}`, httpStatus, ...(serverText ? { serverText } : {}) };
}

const NETWORK_REASON_TEXT = {
  'connection-refused': 'connection refused',
  'connection-reset': 'connection reset',
  'network-error': 'host not found or unreachable',
} as const;

function transportReason(err: unknown): string {
  if (err instanceof Error && err.name === 'AbortError') return TIMED_OUT;
  const known = networkFailureReason(err);
  return known ? NETWORK_REASON_TEXT[known] : describeErrorWithCause(err);
}

/** The server's text as part of a one-line message; an HTML error page or a long body is left out. */
function quotedServerText(text: string | undefined): string {
  if (!text || text.startsWith('<') || text.length > 300) return '';
  return `: ${text.replace(/\s+/g, ' ')}`;
}

/** An entry of `data.servers` in the `status` / `wait-for-ready` envelope. */
export function probeServerData({ kind, url }: ProbeTarget, result: ProbeResult): Record<string, unknown> {
  if (result.ok) return { kind, url, ok: true, reachable: true, state: 'ready' };
  return {
    kind,
    url,
    ok: false,
    reachable: result.state !== 'unreachable',
    state: result.state,
    reason: result.reason,
    ...(result.httpStatus !== undefined ? { httpStatus: result.httpStatus } : {}),
  };
}

export interface ProbeFailureReport {
  exitCode: ExitCodeValue;
  error: EnvelopeError;
}

type FailedConnection = Pick<EditorConnection, 'localFallback' | 'overrideUrl' | 'signInRequired'>;

const NOT_SIGNED_IN = 'The project is in Cloud mode and this machine is not signed in to ai-game.dev: run `unity-mcp-cli login` to use '
  + 'the cloud. Until then the tool commands use this local server.';

/** How to get an editor connected to `baseUrl` when none runs; `startServer`: the editor has to start that server too. */
function howToOpen(baseUrl: string, conn: FailedConnection, projectPath: string, startServer: boolean): string {
  // An editor opened now dials ai-game.dev, not this server.
  if (conn.localFallback) return NOT_SIGNED_IN;
  // `open --url` switches the editor to a local server only. With --url the folder may be no project at all.
  if (!isUnityProjectDir(projectPath) || (conn.overrideUrl !== undefined && !isLoopbackUrl(baseUrl))) {
    return 'Open the project in Unity and connect it to this server in Window > AI Game Dev.';
  }
  return `Open it with \`unity-mcp-cli open "${projectPath}"${conn.overrideUrl !== undefined ? ` --url ${baseUrl}` : ''} --keep-connected`
    + `${startServer ? ' --start-server true' : ''}\`.`;
}

/**
 * What a failed ping means and what to do about it: the one source of this wording for `status` and `wait-for-ready`.
 * `conn` is the connection that was asked, `proc` the Unity process of the project.
 */
export function describeProbeFailure(
  failure: ProbeFailure,
  conn: FailedConnection,
  proc: Pick<UnityProcess, 'commandLine'> | null,
  projectPath: string,
): ProbeFailureReport {
  const { baseUrl, state, reason, httpStatus } = failure;
  const answer = `${reason}${quotedServerText(failure.serverText)}`;
  const report = (exitCode: ExitCodeValue, code: EnvelopeError['code'], message: string): ProbeFailureReport =>
    ({ exitCode, error: { code, message, ...(httpStatus !== undefined ? { httpStatus } : {}) } });

  const loopback = isLoopbackUrl(baseUrl);
  // Undefined when an editor window of the project is open: what to check there depends on the state.
  const openAdvice = proc
    ? isBatchModeEditor(proc.commandLine)
      ? 'Unity is running this project in batch mode: a headless editor may still be starting; a build or a test run never connects.'
        + (conn.localFallback ? ` ${NOT_SIGNED_IN}` : '')
      : undefined
    : `Unity is not running with this project. ${howToOpen(baseUrl, conn, projectPath, state === 'unreachable')}`;

  switch (state) {
    case 'no-editor':
      return report(ExitCode.Unreachable, 'NO_EDITOR_CONNECTED',
        `The MCP server at ${baseUrl} is running, but no Unity Editor is connected to it. `
        + (openAdvice
          ?? 'Unity is running with this project: check in Window > AI Game Dev that it is connected to this server. No such menu item? '
          + 'The plugin is not installed (`unity-mcp-cli install-plugin`), or compile errors keep it from loading (see the Unity Console).'));
    case 'sign-in-refused':
      return report(ExitCode.CommandFailed, 'NOT_AUTHENTICATED',
        `The MCP server at ${baseUrl} is running, but it refused the sign-in (${answer}). `
        + (conn.signInRequired
          ?? (baseUrl === CLOUD_SERVER_URL
            ? 'Run `unity-mcp-cli login --force`. If the token is your own (--token, or the one of a project in Custom mode), check it.'
            : 'Pass a valid token of this server with --token, or, in Custom mode, check the token in Window > AI Game Dev.')));
    case 'server-error':
      return report(ExitCode.Unreachable, 'SERVER_ERROR',
        `The server at ${baseUrl} answered with an error (${answer}). `
        + (httpStatus! >= 500 || reason.endsWith(TIMED_OUT) || httpStatus === 408 || httpStatus === 429
          ? 'It may be busy or restarting: try again in a minute.'
          : 'Check that this is the URL of the MCP server and that the plugin is up to date (`unity-mcp-cli update`).'));
    case 'unreachable':
      if (reason === TIMED_OUT) {
        return report(ExitCode.Unreachable, 'UNREACHABLE',
          `The MCP server at ${baseUrl} did not answer in time. It or the editor may be busy or starting: try again, or give `
          + 'each check longer (`status --timeout <ms>`, `wait-for-ready --interval <ms>`).');
      }
      return report(ExitCode.Unreachable, 'UNREACHABLE',
        `The MCP server at ${baseUrl} is not reachable (${reason}). `
        + (!loopback
          ? 'Check the URL and your network connection.'
          : openAdvice
            ?? 'Unity is running with this project: it may still be loading. If it has loaded, press Start at "MCP server" in Window > AI Game Dev (Custom mode).'));
  }
}
