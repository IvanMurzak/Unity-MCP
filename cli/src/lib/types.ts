// Shared public types for the unity-mcp-cli library API.
//
// This file is re-exported from `lib.ts` — consumers should import
// from `unity-mcp-cli` (the package root), NOT from deep paths.
//
// No top-level side effects, no runtime deps beyond TypeScript types.

// Type-only import: erased at compile time, so this adds no runtime dependency
// and cannot introduce a side effect. `ExtensionDescriptor` is the catalogue entry
// shape, needed by `InstallExtensionOptions.catalog`.
import type { ExtensionDescriptor } from '../utils/extensions-catalog.js';
import type { UnitySessionOptions } from './editor-session.js';
import type {
  EditorSession,
  ProjectKeyResolver,
  SetupMcpCredential,
  SetupMcpResult as CoreSetupMcpResult,
} from '@baizor/gamedev-cli-core';

// ---------------------------------------------------------------------------
// Progress events
// ---------------------------------------------------------------------------

/**
 * Discriminated union describing every progress event the library can
 * emit to the optional `onProgress` callback.
 *
 * Consumers can narrow on `event.phase` to decide what to render.
 */
export type ProgressEvent =
  | { phase: 'start'; message: string }
  | { phase: 'manifest-patched'; message: string; manifestPath: string }
  | { phase: 'dependencies-resolved'; message: string; version: string }
  // openProject phases
  | { phase: 'detecting-editor-version'; message: string }
  | { phase: 'editors-located'; message: string; found: boolean }
  | { phase: 'editor-resolved'; message: string; editorPath: string; version?: string }
  | {
      phase: 'connection-details';
      message: string;
      projectPath: string;
      editorPath: string;
      envVars: Record<string, string>;
    }
  | { phase: 'launching-editor'; message: string; editorPath: string; projectPath: string }
  // createProject phase — fires right before the editor binary is
  // invoked with `-createProject`.
  | {
      phase: 'creating-project';
      message: string;
      projectPath: string;
      editorPath: string;
      version: string;
    }
  | { phase: 'editor-launched'; message: string; pid?: number }
  | {
      phase: 'launch-errors-dismissed';
      message: string;
      /** Button label that was clicked (e.g. `Ignore`). */
      button: string;
      /** Platform on which the dismiss was performed (`win32` | `darwin` | `linux`). */
      platform: string;
    }
  // openProject `headless`: editor-session progress ("Starting the editor (headless)...").
  | { phase: 'session-status'; message: string }
  // installUnityEditor phases, in order (`already-installed` ends the run early).
  | { phase: 'hub-located'; message: string; hubPath: string }
  | { phase: 'already-installed'; message: string; version: string; editorPath: string }
  | { phase: 'resolving-changeset'; message: string; version: string }
  /** Emitted each time the Hub reports a new download percentage (0–100). */
  | { phase: 'downloading'; message: string; version: string; percent: number }
  | { phase: 'validating'; message: string; version: string }
  | { phase: 'installing'; message: string; version: string }
  | { phase: 'installed'; message: string; version: string; editorPath: string }
  | { phase: 'done'; message: string };

export type ProgressCallback = (event: ProgressEvent) => void;

// ---------------------------------------------------------------------------
// Result discriminator
// ---------------------------------------------------------------------------

/**
 * Discriminator literal for every library result type. Consumers should
 * narrow on `result.kind === 'success'` (or `=== 'failure'`) to access
 * variant-specific fields with full TypeScript type safety.
 *
 * Wire-compatible note: every result object also carries a `success`
 * boolean that satisfies `success === (kind === 'success')` so existing
 * consumers reading `result.success` continue to work without changes.
 *
 * Exported for consumer ergonomics (e.g. mapping a `ResultKind` to a UI
 * label). DO NOT use as a field type on a result variant — every variant
 * MUST inline the literal (`kind: 'success'` / `kind: 'failure'`) so
 * TypeScript's discriminated-union narrowing works. Declaring
 * `kind: ResultKind` on a variant silently collapses narrowing.
 */
export type ResultKind = 'success' | 'failure';

// ---------------------------------------------------------------------------
// install-plugin
// ---------------------------------------------------------------------------

export interface InstallPluginOptions {
  /** Absolute or relative path to the Unity project's root. */
  unityProjectPath: string;
  /**
   * Plugin version to install. When omitted, the latest version is
   * resolved from OpenUPM.
   */
  version?: string;
  /**
   * Optional progress callback — fires for `start`,
   * `dependencies-resolved` (when the version was auto-resolved),
   * `manifest-patched`, and `done`.
   */
  onProgress?: ProgressCallback;
}

/** Successful `installPlugin` outcome. Narrow with `kind === 'success'`. */
export interface InstallSuccess {
  kind: 'success';
  /** Always `true` for the success variant. Wire-compatible alias for `kind === 'success'`. */
  success: true;
  /** Final plugin version in the manifest. */
  installedVersion: string;
  /** Absolute path to the manifest.json that was inspected / written. */
  manifestPath: string;
  /** Non-fatal warnings collected during the run (e.g. skipped downgrade). */
  warnings: string[];
  /** Suggested next steps for the caller to surface to a human user. */
  nextSteps: string[];
}

/** Failed `installPlugin` outcome. Narrow with `kind === 'failure'`. */
export interface InstallFailure {
  kind: 'failure';
  /** Always `false` for the failure variant. Wire-compatible alias for `kind === 'failure'`. */
  success: false;
  /** Manifest path may be known even on failure (e.g. when validation reaches the manifest). */
  manifestPath?: string;
  /** Non-fatal warnings collected before the failure. */
  warnings: string[];
  /** Suggested next steps the caller may surface to a human user. */
  nextSteps: string[];
  /** The captured error. Never thrown past this boundary. */
  error: Error;
}

export type InstallResult = InstallSuccess | InstallFailure;

// ---------------------------------------------------------------------------
// install-extension
// ---------------------------------------------------------------------------

/**
 * What `installExtension` actually did. Distinguished from `changed` because a
 * caller usually wants to say "installed" vs "updated" vs "nothing to do" in its
 * UI, and `changed` alone cannot tell the first two apart.
 */
export type InstallExtensionOutcome = 'added' | 'updated' | 'already-up-to-date';

export interface InstallExtensionOptions {
  /** Absolute or relative path to the Unity project's root. */
  unityProjectPath: string;
  /**
   * Extension to install — either the OpenUPM package id
   * (`com.ivanmurzak.unity.mcp.tilemap`) or the catalogue display name
   * (`Tilemap`). Matched case-insensitively, package id first.
   */
  extensionId: string;
  /**
   * Version to install. When omitted, the version OpenUPM publishes for the
   * plugin release in the project's manifest is resolved live at install time
   * (an extension works with exactly one plugin release; without a plugin
   * release there, `dist-tags.latest`) — which is the normal path, because every
   * catalogue entry is unpinned (`version: null`). Supplying a value also permits
   * a downgrade, mirroring `installPlugin`'s explicit-version semantics.
   */
  version?: string;
  /**
   * Catalogue override, for tests and for callers that carry their own list.
   * Defaults to the built-in `EXTENSIONS_CATALOG`.
   */
  catalog?: readonly ExtensionDescriptor[];
  /**
   * Optional progress callback — fires for `start`, `dependencies-resolved`
   * (when the version was auto-resolved), `manifest-patched`, and `done`.
   */
  onProgress?: ProgressCallback;
}

/** Successful `installExtension` outcome. Narrow with `kind === 'success'`. */
export interface InstallExtensionSuccess {
  kind: 'success';
  /** Always `true` for the success variant. */
  success: true;
  /** What happened — see {@link InstallExtensionOutcome}. */
  outcome: InstallExtensionOutcome;
  /** `true` when `manifest.json` was written. `false` for `already-up-to-date`. */
  changed: boolean;
  /** The `extensionId` as supplied by the caller. */
  extensionId: string;
  /** The resolved OpenUPM package id that was written to the manifest. */
  packageId: string;
  /** Version present before the call, or `null` when the extension was absent. */
  fromVersion: string | null;
  /** Version present after the call. */
  toVersion: string;
  /** Absolute path to the `Packages/manifest.json` that was inspected / written. */
  manifestPath: string;
  /** Human-readable summary the caller may surface directly. */
  message: string;
  /** Non-fatal warnings collected during the run. */
  warnings: string[];
  /** Suggested next steps for the caller to surface to a human user. */
  nextSteps: string[];
}

/** Failed `installExtension` outcome. Narrow with `kind === 'failure'`. */
export interface InstallExtensionFailure {
  kind: 'failure';
  /** Always `false` for the failure variant. */
  success: false;
  /** The `extensionId` as supplied by the caller. */
  extensionId: string;
  /** Resolved package id, when catalogue lookup succeeded before the failure. */
  packageId?: string;
  /** Manifest path may be known even on failure (e.g. a validation failure that reached it). */
  manifestPath?: string;
  /** Non-fatal warnings collected before the failure. */
  warnings: string[];
  /** Suggested next steps the caller may surface to a human user. */
  nextSteps: string[];
  /** The captured error. Never thrown past this boundary. */
  error: Error;
}

export type InstallExtensionResult = InstallExtensionSuccess | InstallExtensionFailure;

// ---------------------------------------------------------------------------
// remove-plugin
// ---------------------------------------------------------------------------

export interface RemovePluginOptions {
  unityProjectPath: string;
  onProgress?: ProgressCallback;
}

export interface RemoveSuccess {
  kind: 'success';
  success: true;
  /** `true` when the plugin dependency was present and has been removed. */
  removed: boolean;
  manifestPath: string;
  warnings: string[];
}

export interface RemoveFailure {
  kind: 'failure';
  success: false;
  manifestPath?: string;
  warnings: string[];
  error: Error;
}

export type RemoveResult = RemoveSuccess | RemoveFailure;

// ---------------------------------------------------------------------------
// configure
// ---------------------------------------------------------------------------

/** Action applied to a set of MCP features (tools, prompts, or resources). */
export interface FeatureAction {
  /** Explicit names to enable. */
  enableNames?: string[];
  /** Explicit names to disable. */
  disableNames?: string[];
  /** Enable every feature already present in the config. */
  enableAll?: boolean;
  /** Disable every feature already present in the config. */
  disableAll?: boolean;
}

export interface ConfigureOptions {
  unityProjectPath: string;
  /** Whether to apply changes to tools. Omit to leave tools untouched. */
  tools?: FeatureAction;
  prompts?: FeatureAction;
  resources?: FeatureAction;
  onProgress?: ProgressCallback;
}

export interface McpFeatureSnapshot {
  name: string;
  /** Listed to MCP clients (tools/list). A hidden tool still runs when called by name. */
  visible: boolean;
  /** @deprecated Old name of {@link McpFeatureSnapshot.visible} (same value), kept for library callers. */
  enabled: boolean;
}

export interface ConfigureSnapshot {
  host?: string;
  keepConnected?: boolean;
  transportMethod?: string;
  authOption?: string;
  tools: McpFeatureSnapshot[];
  prompts: McpFeatureSnapshot[];
  resources: McpFeatureSnapshot[];
}

export interface ConfigureSuccess {
  kind: 'success';
  success: true;
  /** Absolute path to the `AI-Game-Developer-Config.json` that was written. */
  configPath: string;
  /** A read-only snapshot of the post-write config. */
  snapshot: ConfigureSnapshot;
  warnings: string[];
}

export interface ConfigureFailure {
  kind: 'failure';
  success: false;
  warnings: string[];
  error: Error;
}

export type ConfigureResult = ConfigureSuccess | ConfigureFailure;

// ---------------------------------------------------------------------------
// setup-mcp
// ---------------------------------------------------------------------------

export type McpTransport = 'stdio' | 'http';

export interface SetupMcpOptions {
  /**
   * Agent to configure. Use `listAgentIds()` to discover valid values
   * (e.g. `'claude-code'`, `'cursor'`, `'codex'`, …).
   */
  agentId: string;
  /** Optional Unity project path. Defaults to `process.cwd()` if omitted. */
  unityProjectPath?: string;
  /** Transport to write — defaults to `'http'`. */
  transport?: McpTransport;
  /** Explicit server URL override (for http transport). */
  url?: string;
  /**
   * Explicit PAT opt-in (`--token`). The ONLY input that writes a static credential into the config
   * (auth-fixes M7); a credential is never emitted merely because the server requires auth.
   */
  token?: string;
  /**
   * `--oauth`: write a URL-only Cloud config (the client signs in with its own OAuth) instead of the
   * project key, removing any previous `Authorization` header.
   */
  oauth?: boolean;
  /**
   * `--regenerate-key`: mint a fresh project key (overwriting the cached one), rewrite the config, then
   * revoke the previous key. Cloud http only; fails without a login.
   */
  regenerateKey?: boolean;
  /** Machine name recorded on a minted project key; defaults to the host name. */
  machineName?: string;
  /**
   * Resolves the Cloud project key. Defaults to cli-core's resolver over the machine credential store
   * and `~/.ai-game-dev/project-keys.json`; injectable for tests and for hosts that own a credential
   * provider already.
   */
  projectKeyResolver?: ProjectKeyResolver;
  /**
   * `--no-pin` escape hatch (auth-fixes T4/B4). By default the http URL is pinned to this project's
   * routing segment (`<base>/mcp/p/<pin-v2>`) and the stdio config carries a `project=<pin>` arg, so
   * the config routes strictly to this project's engine instance. Set `true` to write an unpinned URL
   * / omit the `project=` arg.
   */
  noPin?: boolean;
  onProgress?: ProgressCallback;
}

export interface SetupMcpSuccess {
  kind: 'success';
  success: true;
  /** The agent whose config file was written. */
  agentId: string;
  /** Absolute path to the agent's primary config file (the first of {@link configPaths}). */
  configPath: string;
  /**
   * Every agent config file that was written. One entry for most agents; Antigravity writes BOTH of
   * its candidate locations (`~/.gemini/config/mcp_config.json` and
   * `~/.gemini/antigravity/mcp_config.json`).
   */
  configPaths: string[];
  /**
   * `regenerateKey` only: the OTHER agent configs of this project that carried the previous project
   * key and were moved to the new one before it was revoked.
   */
  rewrittenConfigPaths?: string[];
  /** Transport actually written. */
  transport: McpTransport;
  /** Which credential the written config carries: an explicit PAT, the project key, or none (URL-only). */
  credential: SetupMcpCredential;
  /** Server-side id of the project key written (`credential === 'project-key'` only). */
  projectKeyId?: string;
  /** Whether the project key was reused from the local cache or freshly minted. */
  projectKeySource?: Extract<CoreSetupMcpResult, { kind: 'success' }>['projectKeySource'];
  warnings: string[];
  nextSteps: string[];
}

export interface SetupMcpFailure {
  kind: 'failure';
  success: false;
  warnings: string[];
  nextSteps: string[];
  error: Error;
}

export type SetupMcpResult = SetupMcpSuccess | SetupMcpFailure;

// ---------------------------------------------------------------------------
// open-project
// ---------------------------------------------------------------------------

/** Auth option propagated to the Editor as `UNITY_MCP_AUTH_OPTION`. */
export type OpenProjectAuthOption = 'none' | 'required';

/** Transport propagated to the Editor as `UNITY_MCP_TRANSPORT`. */
export type OpenProjectTransport = 'streamableHttp' | 'stdio';

export interface OpenProjectOptions {
  /**
   * Path to the Unity project to open. Absolute or relative; defaults
   * to `process.cwd()` if omitted.
   */
  projectPath?: string;
  /** Specific Unity Editor version to use (e.g. `"2022.3.62f3"`). */
  unityVersion?: string;
  /**
   * Explicit Unity Editor executable path. When provided, editor
   * discovery via Unity Hub / common install locations is skipped.
   * Useful for custom Windows installs such as
   * `D:\Program Files\Unity Hub\Editors\<version>\Editor\Unity.exe`.
   */
  editorPath?: string;
  /**
   * If `true`, skip wiring the MCP connection environment variables
   * onto the spawned editor process. Mirrors the CLI's `--no-connect`
   * flag semantics. Defaults to `false`.
   */
  noConnect?: boolean;
  /** MCP server URL — sets `UNITY_MCP_HOST` on the editor process. */
  url?: string;
  /** Auth token — sets `UNITY_MCP_TOKEN` on the editor process. */
  token?: string;
  /** Auth option — sets `UNITY_MCP_AUTH_OPTION` on the editor process. */
  auth?: OpenProjectAuthOption;
  /** Comma-separated list of tool names — sets `UNITY_MCP_TOOLS`. */
  tools?: string;
  /**
   * If `true`, sets `UNITY_MCP_KEEP_CONNECTED=true`. Auto-enabled by
   * Cloud-mode auto-detection when a `cloudToken` is present in the
   * project's config.
   */
  keepConnected?: boolean;
  /** Transport — sets `UNITY_MCP_TRANSPORT`. */
  transport?: OpenProjectTransport;
  /**
   * If set, sets `UNITY_MCP_START_SERVER=true|false`. Use a boolean to
   * avoid the CLI's stringly-typed `"true"`/`"false"` parse step.
   */
  startServer?: boolean;
  /**
   * Launch the editor without a window (`-batchmode`, graphics kept so camera screenshots still render) and wait
   * until its MCP server answers. Implies `keepConnected`. A running editor of the project is reused; one started
   * here is recorded in the project's session lease (`.ai-game-dev/session.json`), so `close --owned-only` may close
   * it, and parallel calls start only one editor.
   *
   * Without `headless`, a headless editor this CLI started for the project is closed first (it saves), so the
   * window can open.
   */
  headless?: boolean;
  /**
   * Quit the editor after this many seconds without an MCP tool call. Headless: sent as
   * `AIGD_SESSION_IDLE_SECONDS`; with a window: as `UNITY_MCP_IDLE_TIMEOUT`. Meant for an editor the CLI starts for
   * itself (e.g. `exec`); an editor opened by the user is never given one.
   */
  idleTimeoutSeconds?: number;
  /** `headless` only: how long to wait for the MCP server. Default 300000. */
  readyTimeoutMs?: number;
  /** Test seam: builds the project's editor session (default `createUnitySession`). */
  sessionFactory?: (options: UnitySessionOptions) => EditorSession<string>;
  /**
   * If `true` (the default), poll for the Unity Editor's
   * "compile errors at launch" dialog after the editor process has
   * been spawned and click `Ignore` (or the platform-equivalent
   * button) so the editor finishes initialising. Set to `false` to
   * disable the polling loop entirely — corresponds to the CLI's
   * `--no-auto-dismiss-launch-errors` flag.
   *
   * The polling loop runs concurrently with the existing wait-for-
   * ready logic (which is the authoritative ready signal); when no
   * dialog appears, behaviour is unchanged from the pre-feature
   * baseline (no spurious clicks, no extra delay).
   */
  autoDismissLaunchErrors?: boolean;
  /**
   * Overall timeout (milliseconds) for the launch-errors dismissal
   * polling loop. The loop ticks every
   * `launchDismissPollIntervalMs` until either the dialog is
   * dismissed, this timeout elapses, or `openProject` returns. Default
   * `30000` (30 s).
   */
  launchDismissTimeoutMs?: number;
  /**
   * Polling tick interval (milliseconds) for the launch-errors
   * dismissal loop. Default `1500`.
   */
  launchDismissPollIntervalMs?: number;
  /**
   * Optional abort signal that, when fired, stops the launch-errors
   * dismissal polling loop early. Intended for callers that have an
   * authoritative "Unity is ready" signal in scope (e.g. a parallel
   * `wait-for-ready` poll) so the dismissal loop does not keep
   * ticking after Unity has finished initialising.
   *
   * When omitted, the loop falls back to a grace window after the
   * editor process is spawned: if no dialog has been observed within
   * ~15s of polling, the loop exits early on the assumption that the
   * dialog is not going to appear for this launch. The grace window
   * has to cover Unity's full startup phase (process spawn → Package
   * Manager connect → first compile pass) because the launch-errors
   * dialog (`"Enter Safe Mode?"` on Unity 2020.2+) appears at the end
   * of that phase, not the start of it (issue #737).
   */
  launchDismissAbortSignal?: AbortSignal;
  /**
   * Starts the editor in place of the default detached `child_process.spawn` (an embedder that launches processes
   * its own way). Not used by `headless`. See {@link EditorSpawnImpl}.
   */
  spawnImpl?: EditorSpawnImpl;
  /**
   * Optional progress callback — fires for `start`,
   * `detecting-editor-version`, `editors-located`, `editor-resolved`,
   * `connection-details`, `launching-editor`, `editor-launched`,
   * `launch-errors-dismissed` (only when a dialog was actually
   * dismissed), and `done`.
   */
  onProgress?: ProgressCallback;
}

/**
 * Starts the editor for `openProject`: `editorPath` with `args`, detached, in `env` (the full environment:
 * `process.env` plus the MCP variables). Returns the started process (its `pid` is read once) or a promise of the
 * editor's pid, which `openProject` waits for before it reports `editor-launched` and returns `editorPid`
 * (`undefined`: started, pid unknown). A rejection, or a throw, fails the open: the editor did not start.
 * The promise must settle: `openProject` sets no deadline of its own, the implementation owns it.
 */
export type EditorSpawnImpl = (
  editorPath: string,
  args: string[],
  env: NodeJS.ProcessEnv,
) => { pid?: number } | Promise<number | undefined>;

/** Successful `openProject` outcome. Narrow with `kind === 'success'`. */
export interface OpenProjectSuccess {
  kind: 'success';
  /** Always `true` for the success variant. */
  success: true;
  /** Absolute path to the Unity Editor binary that was launched. */
  editorPath: string;
  /**
   * PID of the spawned editor process. May be `undefined` if the OS
   * has not yet reported a PID by the time the call returns (rare;
   * the value is captured asynchronously from the child process's
   * `spawn` event).
   */
  editorPid?: number;
  /** Editor version string used (e.g. `"2022.3.62f3"`), if known. */
  unityVersion?: string;
  /** Resolved absolute project path. */
  projectPath: string;
  /** Non-fatal warnings collected during the run. */
  warnings: string[];
  /**
   * `true` when an existing Unity Editor process was already running
   * with this project and a launch was therefore skipped. The
   * `editorPid` will be the existing process's PID in that case.
   */
  alreadyRunning?: boolean;
  /** `headless` only: the server URL that answered. */
  baseUrl?: string;
}

/** Failed `openProject` outcome. Narrow with `kind === 'failure'`. */
export interface OpenProjectFailure {
  kind: 'failure';
  /** Always `false` for the failure variant. */
  success: false;
  /** Resolved absolute project path, if it could be determined. */
  projectPath?: string;
  /** Editor path, if locating the editor succeeded. */
  editorPath?: string;
  /** Editor version, if it could be detected before failure. */
  unityVersion?: string;
  /** Non-fatal warnings collected before the failure. */
  warnings: string[];
  /** Human-readable error message — never thrown past the public boundary. */
  errorMessage: string;
  /** The captured error. */
  error: Error;
}

export type OpenProjectResult = OpenProjectSuccess | OpenProjectFailure;

/**
 * Subset of `OpenProjectOptions` consumed by `buildOpenEnv` — every
 * field on this interface is potentially mapped to a `UNITY_MCP_*`
 * environment variable. Declared as a dedicated interface (rather
 * than a `Pick<OpenProjectOptions, …>` re-listed inline) so adding a
 * new env-bearing option to `OpenProjectOptions` is a one-step change
 * here that `buildOpenEnv` picks up by signature, with no risk of the
 * Pick list silently drifting.
 */
export interface OpenEnvInputs {
  noConnect?: OpenProjectOptions['noConnect'];
  url?: OpenProjectOptions['url'];
  token?: OpenProjectOptions['token'];
  auth?: OpenProjectOptions['auth'];
  tools?: OpenProjectOptions['tools'];
  keepConnected?: OpenProjectOptions['keepConnected'];
  transport?: OpenProjectOptions['transport'];
  startServer?: OpenProjectOptions['startServer'];
  idleTimeoutSeconds?: OpenProjectOptions['idleTimeoutSeconds'];
  headless?: OpenProjectOptions['headless'];
}

// ---------------------------------------------------------------------------
// create-project
// ---------------------------------------------------------------------------

/**
 * Installed Unity Editor entry as surfaced by Unity Hub. Structurally
 * identical to the internal `InstalledEditor` shape returned by the
 * unity-hub utilities; declared here so the public library surface
 * does not reach into `utils/`.
 */
export interface CreateProjectEditorInfo {
  /** Unity Editor version string (e.g. `"2022.3.62f3"`). */
  version: string;
  /** Editor install path as reported by Unity Hub. */
  path: string;
}

export interface CreateProjectOptions {
  /**
   * Path where the project will be created. Absolute or relative
   * (resolved against `process.cwd()`). Required.
   */
  projectPath: string;
  /**
   * Unity Editor version to use (e.g. `"2022.3.62f3"`). When omitted,
   * the highest installed editor is used.
   */
  editorVersion?: string;
  /**
   * Pre-resolved Unity Hub path. When provided, Hub discovery is
   * skipped — the CLI passes `ensureUnityHub()`'s result here so the
   * auto-install bootstrap stays on the CLI surface while the library
   * itself never installs anything.
   */
  hubPath?: string;
  /**
   * Timeout (milliseconds) for the editor's `-createProject`
   * invocation. Defaults to `120000` (matching the historical CLI
   * behaviour). Only a finite positive integer up to `2147483647`
   * (Node's max timer delay, 2^31-1) is honoured; any other value
   * (`<= 0`, above that ceiling, fractional, `NaN`, or `Infinity`)
   * falls back to the default.
   */
  timeoutMs?: number;
  /**
   * Optional progress callback — fires for `start`, `editors-located`,
   * `editor-resolved`, `creating-project`, and `done`.
   */
  onProgress?: ProgressCallback;
  /**
   * Test injection — Unity Hub discovery. Defaults to the real
   * filesystem probe (`findUnityHub`). Only consulted when `hubPath`
   * is not provided.
   */
  findHubImpl?: () => string | null;
  /**
   * Test injection — installed editors found by reading the Unity Hub
   * editor folders (default root + `secondaryInstallPath.json`), with no
   * Hub process. Defaults to `listEditorsByCommonLocations`. When it
   * holds the requested version (or any editor, when none is requested)
   * the Unity Hub CLI is not started.
   */
  listLocalEditorsImpl?: () => CreateProjectEditorInfo[];
  /**
   * Test injection — installed-editor query used when the editor folders
   * hold no match. Defaults to invoking the Unity Hub CLI
   * (`--headless editors --installed`).
   */
  listEditorsImpl?: (hubPath: string) => CreateProjectEditorInfo[] | Promise<CreateProjectEditorInfo[]>;
  /**
   * Test injection — resolve an editor install path to its executable.
   * Defaults to the cross-platform executable resolution plus an
   * existence check; returns `null` when no executable exists at the
   * resolved location.
   */
  resolveEditorExecutableImpl?: (editorInstallPath: string) => string | null;
  /**
   * Test injection — the editor `-createProject` invocation. Defaults
   * to spawning the real editor binary with
   * `-createProject <path> -quit -batchmode`.
   */
  runEditorImpl?: (editorExePath: string, projectPath: string, timeoutMs: number) => Promise<void>;
}

/** Successful `createProject` outcome. Narrow with `kind === 'success'`. */
export interface CreateProjectSuccess {
  kind: 'success';
  /** Always `true` for the success variant. Wire-compatible alias for `kind === 'success'`. */
  success: true;
  /** Resolved absolute path of the created project. */
  projectPath: string;
  /** Unity Editor version that created the project. */
  editorVersion: string;
  /** Absolute path to the Unity Editor executable that was invoked. */
  editorPath: string;
  /** Non-fatal warnings collected during the run. */
  warnings: string[];
}

/** Failed `createProject` outcome. Narrow with `kind === 'failure'`. */
export interface CreateProjectFailure {
  kind: 'failure';
  /** Always `false` for the failure variant. Wire-compatible alias for `kind === 'failure'`. */
  success: false;
  /** Resolved absolute project path, if resolution happened before the failure. */
  projectPath?: string;
  /** Editor version, if one was resolved before the failure. */
  editorVersion?: string;
  /** Editor executable path, if it was resolved before the failure. */
  editorPath?: string;
  /** Non-fatal warnings collected before the failure. */
  warnings: string[];
  /** Human-readable error message — never thrown past the public boundary. */
  errorMessage: string;
  /** The captured error. */
  error: Error;
}

export type CreateProjectResult = CreateProjectSuccess | CreateProjectFailure;

// ---------------------------------------------------------------------------
// run-tool / run-system-tool
// ---------------------------------------------------------------------------

/**
 * Coarse failure category for {@link RunToolFailure}. Mirrors the
 * branches the CLI's `run-tool` command surfaces in its error path so
 * library consumers can render the same diagnostics without re-deriving
 * them from the underlying `Error`.
 */
export type RunToolFailureReason =
  | 'invalid-input'
  | 'not-authenticated'
  | 'connection-refused'
  | 'connection-reset'
  | 'network-error'
  | 'timeout'
  | 'http-error'
  | 'unknown';

/**
 * Options accepted by both {@link runTool} and {@link runSystemTool}.
 *
 * Either `unityProjectPath` (preferred — resolves URL + token from the
 * project's `UserSettings/AI-Game-Developer-Config.json`, falling back
 * to a deterministic localhost port when the file is absent) or `url`
 * (explicit endpoint override) MUST be provided.
 */
export interface RunToolOptions {
  /**
   * Tool name to invoke. Forwarded as the `{name}` segment of the
   * route — the function URL-encodes it before issuing the request.
   */
  toolName: string;
  /**
   * Absolute or relative path to the Unity project. Used to read the
   * project's config (host + token) and, as a last resort, to derive
   * the deterministic localhost port mirroring the C# plugin's hash.
   */
  unityProjectPath?: string;
  /** Explicit base URL override (no trailing slash required). */
  url?: string;
  /** Bearer token override. */
  token?: string;
  /**
   * Tool arguments, serialized as the JSON request body. When omitted,
   * the body is `{}`. Anything other than `undefined` / `null` /
   * `object` is rejected with a `kind: 'failure'` result.
   */
  input?: unknown;
  /**
   * Per-request timeout in milliseconds. Defaults to `60000` (matching
   * the CLI command's `--timeout` default). Values <= 0 are treated as
   * the default to keep accidental "0 = disable" mistakes from
   * stalling polling callers.
   */
  timeoutMs?: number;
  /**
   * Optional abort signal. When fired, the in-flight fetch is
   * cancelled and the result resolves to a `kind: 'failure'` with
   * `reason: 'timeout'`.
   */
  signal?: AbortSignal;
  /**
   * Optional injection point so tests can swap the `fetch`
   * implementation. Defaults to the global `fetch`.
   */
  fetchImpl?: typeof fetch;
  /**
   * Optional injection point for the Cloud-mode Bearer credential read from the shared machine
   * credential store. Only consulted when the resolved project config is in Cloud mode and neither
   * `url` nor `token` was supplied. Defaults to cli-core's `MachineCredentialProvider` (proactive
   * refresh under the cross-process lock — never a raw on-disk read); tests inject a deterministic
   * value. Sync or async both work.
   */
  readCloudToken?: () => Promise<string | undefined> | string | undefined;
  /**
   * Optional injection point for the REACTIVE Cloud-mode refresh: invoked at most once per call
   * when the server answers 401 to a machine-store Bearer (revocation / clock skew). Returns the
   * rotated access token, or `undefined` when the credential family is dead (the call then fails
   * with the original 401). Defaults to cli-core's `MachineCredentialProvider.refresh`. Never
   * consulted for an explicit `token` / `url` override.
   */
  refreshCloudToken?: (limit: { readTimeoutMs: number; onReadTimeout: () => void }) => Promise<string | undefined> | string | undefined;
  /**
   * Set when `url` + `token` were resolved by the caller from the shared machine store (Cloud mode): a 401 then
   * refreshes that credential once, as when the lib resolves the connection itself.
   */
  tokenFromCloudStore?: boolean;
}

/** Successful `runTool` / `runSystemTool` outcome. Narrow with `kind === 'success'`. */
export interface RunToolSuccess {
  kind: 'success';
  /** Always `true` for the success variant. Wire-compatible alias for `kind === 'success'`. */
  success: true;
  /** Resolved endpoint URL that was hit (post URL/token resolution). */
  endpoint: string;
  /** HTTP status code returned by the Unity plugin. */
  httpStatus: number;
  /**
   * Parsed response body. The Unity plugin returns
   * `{ status: "success", structured?: <tool output>, content?: <text blocks[]> }`
   * — consumers typically read `data.structured` or `data.content`
   * depending on whether the invoked tool returns structured content.
   * Non-JSON responses surface the raw text string.
   */
  data: unknown;
}

/** Failed `runTool` / `runSystemTool` outcome. Narrow with `kind === 'failure'`. */
export interface RunToolFailure {
  kind: 'failure';
  /** Always `false` for the failure variant. Wire-compatible alias for `kind === 'failure'`. */
  success: false;
  /**
   * Resolved endpoint URL. Empty string when the failure is
   * `reason: 'invalid-input'` and resolution never happened.
   */
  endpoint: string;
  /** Coarse cause — see {@link RunToolFailureReason}. */
  reason: RunToolFailureReason;
  /** HTTP status code when `reason === 'http-error'`. */
  httpStatus?: number;
  /**
   * Response body for diagnostics on `http-error` (parsed JSON when the
   * server returned JSON, otherwise the raw text). Omitted on transport
   * failures where no response was received.
   */
  data?: unknown;
  /** Human-readable failure summary; never thrown past the public boundary. */
  message: string;
  /** Captured error, when applicable. */
  error?: Error;
  /** The server refused the token, and the saved sign-in could not be read in time to renew it: retry, do not sign in again. */
  signInReadTimedOut?: boolean;
}

export type RunToolResult = RunToolSuccess | RunToolFailure;

// `runSystemTool` shares the exact shape of `runTool`; these aliases
// exist purely for naming symmetry at the consumer site.
export type RunSystemToolOptions = RunToolOptions;
export type RunSystemToolResult = RunToolResult;
export type RunSystemToolSuccess = RunToolSuccess;
export type RunSystemToolFailure = RunToolFailure;
