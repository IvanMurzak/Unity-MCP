import * as fs from 'fs';
import * as path from 'path';
import { verbose } from './ui.js';
import { generatePortFromDirectory } from './port.js';
import { readConfig, resolveConnectionFromConfig, isCloudMode, CLOUD_SERVER_URL, PLUGIN_DEFAULT_CONNECTION_MODE } from './config.js';
import { readCloudAccessToken, type CloudCredentialProviderOptions } from './cloud-credentials.js';
import { SIGN_IN_READ_TIMEOUT_MESSAGE, savedSignInStatus } from './sign-in-store.js';
import * as ui from './ui.js';
import { findUnityProcess, isBatchJob } from './unity-process.js';
import { activeCommandOutput, decideLocalFallback, signedInButUnusableMessage } from '@baizor/gamedev-cli-core';
import { hasLiveSessionLease, isLoopbackUrl } from '../lib/editor-session.js';
import { ExitCode } from './exit-codes.js';

export interface ConnectionOptions {
  path?: string;
  url?: string;
  token?: string;
}

/**
 * Returns true if the given directory looks like a Unity project (has an Assets subfolder).
 */
export function isUnityProject(dir: string): boolean {
  return fs.existsSync(path.join(dir, 'Assets'));
}

/** No project at the path: exit 2 NOT_FOUND (in the envelope when a json / ndjson command runs), as in the other CLIs. */
function failNotFound(message: string, hint?: string): never {
  activeCommandOutput()?.record('NOT_FOUND', message);
  ui.error(message);
  if (hint) ui.info(hint);
  process.exit(ExitCode.Usage);
}

/**
 * Resolve the project path from positional arg, --path option, or cwd.
 */
export function resolveProjectPath(positionalPath: string | undefined, options: ConnectionOptions): string {
  const resolved = path.resolve(positionalPath ?? options.path ?? process.cwd());
  if ((positionalPath !== undefined || options.path !== undefined) && !fs.existsSync(resolved)) {
    failNotFound(`Project path does not exist: ${resolved}`);
  }
  return resolved;
}

/**
 * Resolve the project path and validate it is a Unity project.
 * Skips validation when --url is provided (explicit server override).
 */
export function resolveAndValidateProjectPath(positionalPath: string | undefined, options: ConnectionOptions): string {
  const resolved = resolveProjectPath(positionalPath, options);

  // Skip Unity project validation when --url is explicitly provided
  if (options.url) {
    return resolved;
  }

  if (!isUnityProject(resolved)) {
    failNotFound(`Not a Unity project (missing Assets folder): ${resolved}`,
      'Provide a Unity project path as an argument, or use --url to connect to a server directly.');
  }

  return resolved;
}

/**
 * Resolve the server URL and auth token.
 *
 * URL priority:
 *   1. --url flag (explicit override)
 *   2. Config file connectionMode → Custom: host, Cloud: hardcoded cloud URL
 *   3. Deterministic port from project path
 *
 * Token priority:
 *   1. --token flag (explicit override)
 *   2. Config file token (Custom mode; with --url only when it is the server of that token, `isTokenFor`) / shared
 *      machine credential store (Cloud mode)
 */
export interface ResolveConnectionDeps {
  /**
   * Injection point for the Cloud-mode machine-store credential read. Forwarded to
   * `resolveConnectionFromConfig`; defaults to `readCloudAccessToken` — cli-core's
   * `MachineCredentialProvider` (proactive refresh under the cross-process lock, never a raw
   * on-disk read). Tests inject a deterministic value.
   */
  readCloudToken?: (report: Pick<CloudCredentialProviderOptions, 'onReadTimeout'>) => Promise<string | undefined> | string | undefined;
  /** Whether an editor the CLI did not start has the project open (`resolveEditorConnection`). */
  userEditorOpen?: (projectPath: string) => boolean;
  /**
   * State of the machine's ai-game.dev credential store (`resolveEditorConnection`): `missing` = never signed in on
   * this machine; anything else = a sign-in exists (it may be expired, revoked, unreadable or momentarily busy).
   */
  credentialState?: () => 'ok' | 'missing' | 'unreadable';
}

/** An editor has the project open and no live session lease says the CLI started it. */
function userEditorOpen(projectPath: string): boolean {
  const running = findUnityProcess(projectPath);
  return running !== null && !isBatchJob(running.commandLine) && !hasLiveSessionLease(projectPath);
}

/** What to do when the server refuses a call that had no token because of `tokenWithheld`. */
export const TOKEN_WITHHELD_HINT = 'No token was sent: the one in the project\'s settings is for another server. Pass the token of this server with --token.';

/**
 * What to do when the server at `calledUrl` (default: the one of the connection) refuses a call; undefined when there is
 * nothing to add. In Cloud mode a `--token` alone goes to ai-game.dev, and an editor started with authorization on serves
 * with the `token` of the config, whatever its `host`: hence `--url`, and where to look.
 */
export function refusedHint(conn: Pick<EditorConnection, 'url' | 'localFallback' | 'tokenWithheld'>, calledUrl: string = conn.url): string | undefined {
  const ownToken = 'a server started by the project\'s editor may expect the `token` of UserSettings/AI-Game-Developer-Config.json';
  if (isLoopbackUrl(calledUrl) && !`${calledUrl}/`.startsWith(`${withoutSlash(conn.url)}/`)) {
    const { origin } = new URL(calledUrl);
    return `This is the project's local server, not ${conn.url}. Pass its own token `
      + `with --url ${origin} --token <token>; ${ownToken}. Or close that editor (\`unity-mcp-cli close\`) to use ${conn.url}.`;
  }
  if (!conn.tokenWithheld) return undefined;
  return conn.localFallback
    ? `No token was sent: the one in the project's settings was saved for another host. Pass the token of this server with --url ${conn.url} `
      + `--token <token>; ${ownToken}. Or close that editor and run \`unity-mcp-cli login\` to use Cloud mode.`
    : TOKEN_WITHHELD_HINT;
}

const withoutSlash = (url: string) => url.replace(/\/+$/, '');

/** Scheme, host and effective port; undefined when it is no http(s) URL (a host without a scheme, for example). */
function originOf(url: string): string | undefined {
  try {
    const { protocol, origin } = new URL(url);
    return protocol === 'http:' || protocol === 'https:' ? origin : undefined;
  } catch {
    return undefined;
  }
}

/** Whether the project's token, which belongs to its `host` (unset: its local server), is for the server at `url`. */
function isTokenFor(url: string, host: string | undefined): boolean {
  if (isLoopbackUrl(url) && (!host || isLoopbackUrl(host))) return true;
  const origin = originOf(url);
  return origin !== undefined && host !== undefined && origin === originOf(host);
}

/** Whether HTTP can carry the token: `fetch` would quote a bad one in its error message. */
export function isSendable(token: string | undefined): boolean {
  try {
    new Headers({ Authorization: `Bearer ${token ?? ''}` });
    return true;
  } catch {
    return false;
  }
}

/**
 * The token for the project's local server when the connection is another server. The token of a remote server or the
 * ai-game.dev sign-in is not for whatever listens on localhost: the project's own local token is used, or none.
 * A `--token` goes to localhost with a local `--url`, and without `--url` unless the project is set to a remote server:
 * in Cloud mode it may be the token a local editor was started with.
 */
export function localToken(projectPath: string, options: Pick<ConnectionOptions, 'url' | 'token'>): string | undefined {
  const config = readConfig(projectPath);
  // The config's `token` belongs to its `host`; without one that is the project's local server.
  const localHost = !config?.host || isLoopbackUrl(config.host);
  if (options.token !== undefined) {
    const cloud = isCloudMode({ connectionMode: config?.connectionMode ?? PLUGIN_DEFAULT_CONNECTION_MODE });
    if (options.url !== undefined ? isLoopbackUrl(options.url) : cloud || localHost) return options.token;
  }
  return localHost && isSendable(config?.token) ? config?.token : undefined;
}

/** What to send to one server. */
export interface ServerCredential {
  token?: string;
  /** The token is the machine's ai-game.dev sign-in, renewed once when the server refuses it. */
  tokenFromCloudStore?: boolean;
}

/** The credential of each server a command may ask: the connection's for its own server, the local one for localhost, else none. */
export function credentialsOf(
  projectPath: string,
  conn: Pick<EditorConnection, 'url' | 'token' | 'tokenFromCloudStore'>,
  options: Pick<ConnectionOptions, 'url' | 'token'>,
): (url: string) => ServerCredential {
  let local = localToken(projectPath, options);
  return url => {
    if (withoutSlash(url) === withoutSlash(conn.url)) return { token: conn.token, tokenFromCloudStore: conn.tokenFromCloudStore };
    if (!isLoopbackUrl(url)) return {};
    try {
      local = localToken(projectPath, options);
    } catch {
      // The editor is writing the config right now: the token read before.
    }
    return { token: local };
  };
}

export async function resolveConnection(
  projectPath: string,
  options: ConnectionOptions,
  deps: ResolveConnectionDeps = {},
): Promise<{
  url: string;
  token: string | undefined;
  cloudAuthMissing: boolean;
  /** True when the Bearer came from the shared machine store (Cloud mode, no --token override). */
  tokenFromCloudStore: boolean;
  /** `--url` is not the server of the token in the project's settings, so there is none. */
  tokenWithheld: boolean;
  /** There is no Bearer because the saved sign-in could not be read in time: retry, do not sign in again. */
  signInReadTimedOut: boolean;
}> {
  const saved = readConfig(projectPath);
  // A project the plugin has not configured yet (no config file, or no connection mode in it) is in the plugin's
  // default mode: resolving it as a local server would start an editor that dials ai-game.dev.
  const config = { ...saved, connectionMode: saved?.connectionMode ?? PLUGIN_DEFAULT_CONNECTION_MODE };
  // The machine's ai-game.dev Bearer goes to ai-game.dev only, never to an explicit --url elsewhere; and with --url plus
  // --token there is nothing to resolve. Either way the credential store (its lock, maybe a refresh call) is skipped.
  const explicitUrl = options.url?.replace(/\/$/, '');
  const skipStore = explicitUrl !== undefined
    && (options.token !== undefined || (isCloudMode(config) && explicitUrl !== CLOUD_SERVER_URL));
  let signInReadTimedOut = false;
  const readCloudToken = () => (deps.readCloudToken ?? readCloudAccessToken)({ onReadTimeout: () => { signInReadTimedOut = true; } });
  const fromConfig = skipStore
    ? { url: undefined, token: undefined }
    : await resolveConnectionFromConfig(config, { readCloudToken });

  verbose(`Config loaded: connectionMode=${saved?.connectionMode ?? `N/A (plugin default: ${PLUGIN_DEFAULT_CONNECTION_MODE})`}, configUrl=${fromConfig.url ?? 'N/A'}, hasToken=${!!fromConfig.token}`);

  let url: string;
  let usingCloudUrl = false;
  if (options.url) {
    url = options.url.replace(/\/$/, '');
    verbose(`Using explicit --url: ${url}`);
  } else if (fromConfig.url) {
    url = fromConfig.url.replace(/\/$/, '');
    usingCloudUrl = isCloudMode(config);
    verbose(`Using URL from config (${config.connectionMode} mode): ${url}`);
  } else {
    const port = generatePortFromDirectory(projectPath);
    url = `http://localhost:${port}`;
    verbose(`Using deterministic port URL: ${url}`);
  }

  const tokenWithheld = !!options.url && options.token === undefined && !!fromConfig.token && !isCloudMode(config)
    && !isTokenFor(url, config.host);
  if (tokenWithheld) verbose('The token in the project settings is for another server than --url: not used');
  const token = options.token ?? (tokenWithheld ? undefined : fromConfig.token);
  if (options.token) {
    verbose('Using explicit --token');
  }

  // Cloud mode resolves its Bearer from the shared machine credential store (see
  // resolveConnectionFromConfig). When the store holds no credential AND the caller overrode
  // neither the endpoint (--url) nor the token (--token), the request would go out unauthenticated —
  // signal this so the run-tool command surfaces an actionable "not logged in" error instead of a
  // silent unauthenticated cloud call (defect E / D11).
  const cloudAuthMissing = usingCloudUrl && !token;
  const tokenFromCloudStore = usingCloudUrl && !options.token && !!token;

  return { url, token, cloudAuthMissing, tokenFromCloudStore, tokenWithheld, signInReadTimedOut };
}

/**
 * Base URLs to probe for readiness. With an explicit --url only that URL; otherwise the config-resolved URL and the
 * deterministic local port (when they differ), so whichever answers first wins.
 */
export function resolveProbeUrls(projectPath: string, resolvedUrl: string, explicitUrl: string | undefined): string[] {
  const urls = [resolvedUrl];
  if (!explicitUrl) {
    const localUrl = `http://localhost:${generatePortFromDirectory(projectPath)}`;
    if (localUrl !== resolvedUrl) {
      urls.push(localUrl);
      verbose(`Will probe both config URL (${resolvedUrl}) and local URL (${localUrl})`);
    }
  }
  return urls;
}

export interface EditorConnection {
  url: string;
  token: string | undefined;
  tokenFromCloudStore: boolean;
  /**
   * The server URL a started editor must serve. Set to the project's local server when the project is in Cloud mode
   * but nobody is signed in (`localFallback`); otherwise the explicit `--url`.
   */
  overrideUrl: string | undefined;
  /** Cloud mode without a sign-in: the command uses the project's local server instead of refusing. */
  localFallback: boolean;
  /**
   * The cloud is needed but its sign-in cannot be used: the command refuses with NOT_AUTHENTICATED and this message.
   * Set when the machine HAS an ai-game.dev sign-in that cannot be used now (expired, revoked, unreadable, busy) — a
   * signed-in project is never switched to a local server — or when an editor the CLI did not start has the project
   * open (it talks to the cloud, so only a sign-in reaches it).
   */
  signInRequired?: string;
  /** The token in the project's settings was left out: it is for another server (`refusedHint`). */
  tokenWithheld?: boolean;
}

// Plain `login` answers "Already signed in" while the credential file exists.
export const SIGNED_IN_BUT_UNUSABLE_MESSAGE = signedInButUnusableMessage('unity-mcp-cli').replace('`unity-mcp-cli login`', '`unity-mcp-cli login --force`');

export const USER_EDITOR_IN_CLOUD_MESSAGE = 'The project is open in a Unity Editor connected to ai-game.dev (Cloud mode), and you are not signed in. '
  + 'Run `unity-mcp-cli login`, or switch the editor\'s connection to Custom (a local server), or pass --url.';

/**
 * The connection of a command that can start the project's editor itself (`exec`, `run-tool`, `compile`, `tools`).
 * A working sign-in (or an explicit --url / --token) is used as is. On a machine that was NEVER signed in, Cloud mode
 * cannot be reached, but the editor can serve its own local MCP server: an editor the CLI starts is told to (in memory — the project config is not changed), so the command works
 * on a fresh project instead of failing with "not logged in". A user's editor connected to the cloud is still found
 * only through the cloud.
 */
export async function resolveEditorConnection(
  projectPath: string,
  options: ConnectionOptions,
  deps: ResolveConnectionDeps = {},
): Promise<EditorConnection> {
  const resolved = await resolveConnection(projectPath, options, deps);
  if (!resolved.cloudAuthMissing) {
    return {
      url: resolved.url, token: resolved.token, tokenFromCloudStore: resolved.tokenFromCloudStore, overrideUrl: options.url,
      localFallback: false, tokenWithheld: resolved.tokenWithheld,
    };
  }
  const localUrl = `http://localhost:${generatePortFromDirectory(projectPath)}`;
  const refuse = (message: string): EditorConnection => (
    { url: resolved.url, token: undefined, tokenFromCloudStore: false, overrideUrl: undefined, localFallback: false, signInRequired: message });
  if (resolved.signInReadTimedOut) return refuse(SIGN_IN_READ_TIMEOUT_MESSAGE);
  // Only a machine that was never signed in falls back: an existing sign-in is the user's choice of the cloud.
  const decision = decideLocalFallback({ cloudSignInMissing: true, credentialStatus: deps.credentialState ?? savedSignInStatus });
  if (decision === 'refuse-signed-in') return refuse(SIGNED_IN_BUT_UNUSABLE_MESSAGE);
  if ((deps.userEditorOpen ?? userEditorOpen)(projectPath)) return refuse(USER_EDITOR_IN_CLOUD_MESSAGE);
  verbose(`Not signed in to ai-game.dev (Cloud mode): using the project's local server ${localUrl}`);
  // A project switched from a remote Custom server to Cloud still has the token of that server.
  const config = readConfig(projectPath);
  const tokenWithheld = !!config?.token && !isTokenFor(localUrl, config.host);
  return { url: localUrl, token: tokenWithheld ? undefined : config?.token, tokenFromCloudStore: false, overrideUrl: localUrl, localFallback: true, tokenWithheld };
}

/** The note a command shows when it fell back to the local server. */
export function localFallbackNote(url: string): string {
  return `Not signed in to ai-game.dev, so the project's local MCP server (${url}) is used: an editor started now serves it. ` +
    'Run `unity-mcp-cli login` to use Cloud mode.';
}
