// Unity editor sessions on cli-core's `EditorSession` (Code-Exec plan §4.6), shared by `exec`, `open` and `close`.
// A lease (`<project>/.ai-game-dev/session.json`) marks an editor this CLI started, a file lock lets only one call
// start an editor per project, and only a leased editor is ever closed. Library-safe: no console output, no exit.

import { lookup } from 'dns/promises';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import {
  EditorSession,
  EditorSessionError,
  DEFAULT_SESSION_READY_TIMEOUT_MS,
  defaultSessionProcessOps,
  readSessionLease,
  isLoopbackHost,
  probeMcpServer,
  unityAdapter,
  type EditorLaunchSpec,
  type SessionLease,
  type SessionProcessOps,
} from '@baizor/gamedev-cli-core';
import { editorLaunchArgs, findEditorPath, getProjectEditorVersion } from '../utils/unity-editor.js';
import { findUnityHub } from '../utils/unity-hub.js';
import { clearCachedEditorPath } from '../utils/editor-cache.js';
import { credentialsOf, resolveConnection, resolveProbeUrls, type ServerCredential } from '../utils/connection.js';
import { CLOUD_SERVER_URL } from '../utils/config.js';
import { batchRunMessage, canonicalPath, findUnityProcess, isBatchJob } from '../utils/unity-process.js';
import { sendGracefulShutdown } from '../utils/unity-shutdown.js';
import { runSystemTool } from './run-tool.js';
import { readToolResponse } from './exec.js';

/**
 * Plugin system tool that quits an editor started by a CLI session: it checks the lease nonce, saves like the idle
 * shutdown and exits. Needed because the OS polite quit (`taskkill` without `/F`) never reaches a windowless editor.
 */
export const SESSION_QUIT_TOOL = 'editor-session-quit';

const QUIT_CALL_TIMEOUT_MS = 15_000;

const PROBE_TIMEOUT_MS = 2_000;

/**
 * Default wait for an editor the CLI did not start (the user's GUI) to answer. Shorter than the start timeout: such an
 * editor may never answer here (plugin disconnected, or connected to the cloud), so the call fails with a clear hint.
 */
const DEFAULT_FOREIGN_READY_TIMEOUT_MS = 60_000;

export interface UnitySessionDeps {
  /** The PID of a Unity Editor process that has the project open; undefined when none. Throws when a batch job has it. */
  findEditorPid: (projectPath: string) => number | undefined;
  /** Ask the plugin at `url` to quit (`SESSION_QUIT_TOOL`); true when it accepted. */
  quitViaPlugin: (url: string, token: string | undefined, nonce: string) => Promise<boolean>;
  /** The OS polite quit; true when delivered. */
  requestOsClose: (pid: number) => boolean;
  findEditor: (version: string | undefined) => Promise<string | null>;
  /** Drop the cached editor path of `version` (it failed to start), so the next call resolves it again. */
  forgetEditor: (version: string | undefined) => void;
  /** Unity Hub's executable; null when it is not installed (a windowed editor then starts without the Hub arguments). */
  findHub: () => string | null;
  processOps?: Partial<SessionProcessOps>;
  /** Whether the host of the URL is an address of this machine. */
  isThisMachine: (url: string) => Promise<boolean>;
  fetchImpl?: typeof fetch;
}

export interface UnitySessionOptions {
  projectPath: string;
  /**
   * The project's server URLs. A loopback one answering means the editor is up; a remote (cloud) one answers whether
   * or not this editor runs, so it counts only while a Unity process has the project open.
   */
  urls: string[];
  /** Bearer for every one of `urls`; with `credentialFor` not used. */
  token?: string;
  /** What each server gets, when they do not share one token. */
  credentialFor?: (url: string) => ServerCredential;
  /**
   * The server URL a started editor connects to; recorded in the session lease, so `close` reaches the editor's plugin
   * there without resolving the connection again.
   */
  serverUrl?: string;
  /** Extra environment for a started editor (`UNITY_MCP_*` connection settings). */
  env?: Record<string, string>;
  /** Explicit editor executable; default: the installed editor of the project's (or `unityVersion`) version. */
  editorPath?: string;
  unityVersion?: string;
  /** A started editor quits after this many seconds without tool calls; 0 = never. Default 300. */
  idleSeconds?: number;
  /** Extra arguments for a started editor (after `-batchmode -projectPath`). */
  extraArgs?: readonly string[];
  readyTimeoutMs?: number;
  /** Wait for an editor the CLI did not start. Default `DEFAULT_FOREIGN_READY_TIMEOUT_MS` (at most `readyTimeoutMs`). */
  foreignReadyTimeoutMs?: number;
  onStatus?: (message: string) => void;
  /**
   * The caller sends a tool call next, which reports a refusal: when the remote server answers 451, `ensure` ends with its
   * URL and starts no editor. Without it (`open --headless`) the editor is started whatever the server answers.
   */
  callFollows?: boolean;
  /** Called once this session has started an editor process (not when it reuses one). */
  onLaunched?: (pid: number) => void;
  deps?: Partial<UnitySessionDeps>;
}

const defaultDeps: UnitySessionDeps = {
  findEditorPid: projectPath => {
    const proc = findUnityProcess(projectPath);
    // A build or a test run serves no calls and no editor can start beside it: waiting for it as for an editor only times out.
    if (proc && isBatchJob(proc.commandLine) && !hasLiveSessionLease(projectPath)) throw new Error(batchRunMessage(proc.pid));
    return proc?.pid;
  },
  quitViaPlugin: async (url, token, nonce) => {
    const result = await runSystemTool({
      toolName: SESSION_QUIT_TOOL,
      url,
      ...(token ? { token } : {}),
      input: { nonce },
      timeoutMs: QUIT_CALL_TIMEOUT_MS,
    });
    return result.kind === 'success' && readToolResponse(result.data).ok;
  },
  requestOsClose: pid => sendGracefulShutdown(pid),
  findEditor: version => findEditorPath(version),
  forgetEditor: version => clearCachedEditorPath(version),
  findHub: () => findUnityHub(),
  isThisMachine: async url => {
    try {
      const { address } = await lookup(new URL(url).hostname.replace(/^\[|\]$/g, ''));
      return isLoopbackHost(address) || Object.values(os.networkInterfaces()).flat().some(own => own?.address === address);
    } catch {
      return false;
    }
  },
};

export function isLoopbackUrl(url: string): boolean {
  try {
    const host = new URL(url).hostname;
    return host === 'localhost' || isLoopbackHost(host);
  } catch {
    return false;
  }
}

/** The project's Unity editor session. The readiness value is the server URL that answered. */
export function createUnitySession(options: UnitySessionOptions): EditorSession<string> {
  const deps: UnitySessionDeps = { ...defaultDeps, ...options.deps };
  const projectPath = path.resolve(options.projectPath);
  // The token was resolved for this call's URLs: never hand it to another remote server.
  const tokenFor = (url: string) => options.credentialFor
    ? options.credentialFor(url).token
    : options.urls.includes(url) || isLoopbackUrl(url) ? options.token : undefined;
  /** Asks all `urls` at once, each with its own token: the first that is ready, else one that refused the call (401 / 403, or 451: the account must accept the new Terms), else one that answered. */
  const probe = (urls: string[]) => {
    const targets = urls.map(url => ({ url, token: tokenFor(url) }));
    return async (): Promise<{ url: string; state: 'ready' | 'refused' | 'not-ready'; status?: number } | undefined> => {
      const losers = new AbortController();
      let other: { url: string; state: 'refused' | 'not-ready'; status?: number } | undefined;
      try {
        return await new Promise(resolve => {
          void Promise.all(targets.map(async ({ url, token }) => {
            const result = await probeMcpServer(url, { token, timeoutMs: PROBE_TIMEOUT_MS, signal: losers.signal, fetchImpl: deps.fetchImpl });
            if (result.ok) resolve({ url, state: 'ready' });
            else if (result.status === 401 || result.status === 403 || result.status === 451) { if (other?.state !== 'refused') other = { url, state: 'refused', status: result.status }; }
            else if (result.status !== undefined) other ??= { url, state: 'not-ready' };
          })).then(() => resolve(other));
        });
      } finally {
        losers.abort();
      }
    };
  };
  const probeLocal = probe(options.urls.filter(isLoopbackUrl));
  const remoteUrls = options.urls.filter(url => !isLoopbackUrl(url));
  const probeRemote = probe(remoteUrls);
  // The process scan is slow (PowerShell on Windows): once an editor was seen, polling does not rescan.
  let editorSeen = false;
  const editorRunning = () => (editorSeen ||= deps.findEditorPid(projectPath) !== undefined);
  // A refusal means that the editor is up: the call then reports it. But a local server that refuses may be the configured
  // one under its other name (this machine's LAN name), whose token is only for that name: what it answers there counts.
  // Never ai-game.dev instead, nor another machine while no editor runs here: the call could reach an editor with another project.
  let sameMachine: Promise<boolean> | undefined;
  const mayAskRemote = async (localRefused: boolean): Promise<boolean> => {
    const [configured] = remoteUrls;
    if (configured === undefined || (localRefused && configured === CLOUD_SERVER_URL)) return false;
    return editorRunning() || (localRefused && await (sameMachine ??= deps.isThisMachine(configured)));
  };
  const probeReady = async (): Promise<string | undefined> => {
    const local = await probeLocal();
    if (local?.state === 'ready') return local.url;
    const refused = local?.state === 'refused';
    const mayAsk = await mayAskRemote(refused);
    let remote = mayAsk || (options.callFollows && !refused) ? await probeRemote() : undefined;
    // Before an editor is started for a call, one answer of the remote server counts: 451, it refuses the account whatever
    // editor runs. Then the call reports that, instead of an editor being started for a call that cannot work.
    if (!mayAsk && remote?.status !== 451) remote = undefined;
    const server = remote ?? (refused ? local : undefined);
    return server?.state === 'not-ready' ? undefined : server?.url;
  };

  const editor: EditorLaunchSpec = {
    ...unityAdapter.editor!,
    // A windowed editor opens the way `open` starts it, through Unity Hub, so it has the Hub's Unity sign-in.
    args: (root, mode) => mode === 'window' ? editorLaunchArgs(root, deps.findHub()) : unityAdapter.editor!.args(root, mode),
    // The PID lets the session notice cheaply when the user's editor exits while it waits for it.
    findRunningEditor: async root => {
      const pid = deps.findEditorPid(root);
      editorSeen ||= pid !== undefined; // spares probeReady a second scan while the session waits for it
      return pid ?? false;
    },
    // `lease` is the verified lease naming `pid` (cli-core never passes a dead one): the plugin is asked at the server it
    // was started against, then at whichever of this call's URLs answers.
    requestClose: async (pid, _root, lease) => {
      if (lease) {
        const asked = new Set<string>();
        const quit = async (url: string | undefined): Promise<boolean> => {
          if (url === undefined || asked.has(url)) return false;
          asked.add(url);
          return deps.quitViaPlugin(url, tokenFor(url), lease.nonce);
        };
        if (await quit(lease.serverUrl) || await quit(await probeReady())) return true;
      }
      return deps.requestOsClose(pid);
    },
  };

  // Set when the binary came from discovery (and so maybe from the editor-path cache), not from `editorPath`.
  let discovered: { version: string | undefined } | undefined;
  const spawnDetached = deps.processOps?.spawnDetached ?? defaultSessionProcessOps.spawnDetached;
  const processOps: Partial<SessionProcessOps> = {
    ...deps.processOps,
    // A discovered binary that fails to start (corrupt, wrong arch, permissions) leaves the cache, as `open` does.
    spawnDetached: async (command, args, spawnOptions) => {
      try {
        const pid = await spawnDetached(command, args, spawnOptions);
        options.onLaunched?.(pid);
        return pid;
      } catch (err) {
        if (discovered) deps.forgetEditor(discovered.version);
        throw err;
      }
    },
  };

  const readyTimeoutMs = options.readyTimeoutMs ?? DEFAULT_SESSION_READY_TIMEOUT_MS;
  return new EditorSession<string>({
    adapter: { ...unityAdapter, editor },
    projectRoot: projectPath,
    probeReady,
    editorBinary: async () => {
      if (options.editorPath !== undefined) return validateEditorPath(options.editorPath);
      const version = options.unityVersion ?? getProjectEditorVersion(projectPath) ?? undefined;
      const found = await deps.findEditor(version);
      if (!found) throw new Error(version ? `Unity Editor ${version} is not installed.` : 'No Unity Editor found.');
      discovered = { version };
      return found;
    },
    ...(options.env ? { env: options.env } : {}),
    ...(options.serverUrl !== undefined
      ? { serverUrl: options.serverUrl, connectionMode: options.serverUrl === CLOUD_SERVER_URL ? 'Cloud' : 'Custom' }
      : {}),
    ...(options.idleSeconds !== undefined ? { idleSeconds: options.idleSeconds } : {}),
    ...(options.extraArgs ? { extraArgs: options.extraArgs } : {}),
    readyTimeoutMs,
    foreignReadyTimeoutMs: options.foreignReadyTimeoutMs ?? Math.min(DEFAULT_FOREIGN_READY_TIMEOUT_MS, readyTimeoutMs),
    ...(options.onStatus ? { onStatus: options.onStatus } : {}),
    processOps,
  });
}

/**
 * Whether the project has a session lease whose editor process may still run. Cheap (no process start-time check): a
 * dead lease, which an editor leaves behind when it exits, does not count; the session removes it. Neither does a lease
 * written for another folder (the project was copied with its `.ai-game-dev`): its editor has the original open.
 */
export function hasLiveSessionLease(projectPath: string, isAlive: (pid: number) => boolean = defaultSessionProcessOps.isAlive): boolean {
  const lease = readSessionLease(projectPath);
  if (lease === undefined) return false;
  // A lease of another machine (a shared folder) cannot be checked here: count it.
  if (lease.hostId !== os.hostname()) return true;
  return isAlive(lease.pid) && leaseNamesProject(lease, projectPath);
}

/**
 * False when the lease names another project folder. cli-core records the folder (`projectRoot`) since 0.12 and keeps
 * it in `readSessionLease`; with an older cli-core, or a lease written before, nothing rules the lease out here (the
 * session itself then checks the editor's command line). TODO: cli-core's `sessionLeaseNamesProject` once it is >= 0.12.
 */
function leaseNamesProject(lease: SessionLease, projectPath: string): boolean {
  const { projectRoot } = lease as SessionLease & { projectRoot?: unknown };
  if (typeof projectRoot !== 'string') return true;
  const key = (p: string) => (process.platform === 'win32' || process.platform === 'darwin' ? p.toLowerCase() : p);
  return key(path.resolve(projectRoot)) === key(path.resolve(projectPath))
    || key(canonicalPath(projectRoot)) === key(canonicalPath(projectPath));
}

/**
 * The message for a session failure. cli-core already explains an editor the CLI did not start that never answered;
 * in Cloud mode (`serverUrl` is the cloud) the CLI reaches that editor only through ai-game.dev, which gets a hint.
 */
export function sessionErrorMessage(err: Error, serverUrl: string | undefined): string {
  const { message } = err;
  const foreignNotReady = err instanceof EditorSessionError && err.source === 'foreign' && err.reason === 'not-ready';
  if (!foreignNotReady || serverUrl !== CLOUD_SERVER_URL) return message;
  return `${message}. The project is in Cloud mode: the CLI reaches this editor only while its plugin is connected to ` +
    'ai-game.dev. Connect it, switch its connection to Custom (a local server), or pass --url <server url>.';
}

/**
 * The project's editor session, reaching its server the way the other commands resolve it (explicit url / token,
 * then the project config, then the project's local port).
 */
export async function createProjectSession(
  projectPath: string,
  connection: { url?: string; token?: string },
  extra: Partial<UnitySessionOptions> = {},
  factory: (options: UnitySessionOptions) => EditorSession<string> = createUnitySession,
): Promise<EditorSession<string>> {
  let given = connection;
  let conn = await resolveConnection(projectPath, given);
  // The plugin uses `open --token` for a local or Custom server only. In Cloud mode no server gets it.
  if (given.token !== undefined && conn.url === CLOUD_SERVER_URL) {
    given = { ...given, token: undefined };
    conn = await resolveConnection(projectPath, given);
  }
  return factory({
    projectPath, urls: resolveProbeUrls(projectPath, conn.url, connection.url), credentialFor: credentialsOf(projectPath, conn, given),
    serverUrl: conn.url, ...extra,
  });
}

/**
 * An explicit editor path, resolved and checked to be a file. Checked before `path.resolve`: an empty string would
 * resolve to the working directory.
 */
export function validateEditorPath(editorPath: string): string {
  const trimmed = typeof editorPath === 'string' ? editorPath.trim() : '';
  if (trimmed.length === 0) throw new Error('Explicit Unity Editor path is empty or whitespace-only.');
  const resolved = path.resolve(trimmed);
  let stat: fs.Stats;
  try {
    stat = fs.statSync(resolved);
  } catch {
    throw new Error(`Unity Editor path does not exist: ${resolved}`);
  }
  if (!stat.isFile()) throw new Error(`Unity Editor path is not a file: ${resolved}`);
  return resolved;
}
