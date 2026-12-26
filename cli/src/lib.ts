// Library entry point for `unity-mcp-cli`.
//
// Constraints (enforced by review — see issue #678):
// - NO top-level side effects. Importing this file must not open
//   sockets, spin up spinners, write to stdout/stderr, or parse argv.
// - NO `commander` import reachable from this file.
// - Every result is a discriminated union keyed on `kind`. Successes are
//   `{ kind: 'success', success: true, ...variant fields }`; failures are
//   `{ kind: 'failure', success: false, error }`. Errors are never thrown
//   past the public boundary. Narrow on `kind` for type-safe access to
//   variant-specific fields; the boolean `success` mirror is preserved
//   for wire compatibility (`success === (kind === 'success')`).
// - Progress is surfaced via an optional `onProgress` callback, not
//   globals or singletons.
//
// Consumers: `import { installPlugin } from 'unity-mcp-cli'` (maps to
// this file via the `exports` field in package.json).

export { installPlugin } from './lib/install-plugin.js';
export { installExtension } from './lib/install-extension.js';
export { updateProject, findUnityProjectRoot } from './lib/update-project.js';
export type { ProjectUpdateItem, ProjectUpdateStatus, UpdateProjectOptions, UpdateProjectResult } from './lib/update-project.js';
export { removePlugin } from './lib/remove-plugin.js';
export { configure } from './lib/configure.js';
export { setupMcp, listAgentIds } from './lib/setup-mcp.js';
export { openProject } from './lib/open.js';
export { createProject } from './lib/create-project.js';
export { installUnityEditor } from './lib/install-editor.js';
export type {
  InstallUnityEditorOptions,
  InstallUnityEditorResult,
  InstallUnityEditorSuccess,
  InstallUnityEditorFailure,
  InstallUnityEditorFailureReason,
} from './lib/install-editor.js';
export { runTool, runSystemTool } from './lib/run-tool.js';
export { waitForReady } from './lib/wait-for-ready.js';
export type { WaitForReadyOptions, WaitForReadyResult, WaitForReadySuccess, WaitForReadyFailure } from './lib/wait-for-ready.js';
export { execCode, buildCSharpExecInput, buildScriptExecuteInput, readToolResponse, DEFAULT_EXEC_TIMEOUT_MS } from './lib/exec.js';
export type { ExecCodeOptions, ExecCodeResult, ExecCodeSuccess, ExecCodeFailure } from './lib/exec.js';
export { ensureEditor } from './lib/ensure-editor.js';
export type { EnsureEditorOptions, EnsureEditorResult, EnsureEditorReady, EnsureEditorFailure } from './lib/ensure-editor.js';
export type { ServerCredential } from './utils/connection.js';
export { runTests, DEFAULT_TEST_TIMEOUT_SECONDS } from './lib/run-tests.js';
export type { RunTestsOptions, RunTestsResult, RunTestsVerdict, RunTestsFailure, TestMode } from './lib/run-tests.js';
export { compileProject, DEFAULT_COMPILE_TIMEOUT_MS } from './lib/compile.js';
export type { CompileProjectOptions, CompileProjectResult, CompileProjectSuccess, CompileProjectFailure } from './lib/compile.js';
export { ExitCode } from './utils/exit-codes.js';
export type { CompilerMessage } from './utils/compiler-messages.js';
export type { TestReport, TestCaseResult, TestRunSummary } from './utils/nunit-report.js';

// The extension catalogue is part of the public library surface: a consumer that
// renders an "install an extension" list (the desktop app) needs the same ten
// entries the CLI installs from, and must not re-declare them.
export {
  EXTENSIONS_CATALOG,
  findExtension,
  hasVersion,
} from './utils/extensions-catalog.js';

export type {
  ExtensionDescriptor,
  ExtensionTool,
} from './utils/extensions-catalog.js';

export type {
  // Shared
  ProgressEvent,
  ProgressCallback,
  ResultKind,
  // install-plugin
  InstallPluginOptions,
  InstallResult,
  InstallSuccess,
  InstallFailure,
  // install-extension
  InstallExtensionOptions,
  InstallExtensionResult,
  InstallExtensionSuccess,
  InstallExtensionFailure,
  InstallExtensionOutcome,
  // remove-plugin
  RemovePluginOptions,
  RemoveResult,
  RemoveSuccess,
  RemoveFailure,
  // configure
  ConfigureOptions,
  ConfigureResult,
  ConfigureSuccess,
  ConfigureFailure,
  ConfigureSnapshot,
  FeatureAction,
  McpFeatureSnapshot,
  // setup-mcp
  SetupMcpOptions,
  SetupMcpResult,
  SetupMcpSuccess,
  SetupMcpFailure,
  McpTransport,
  // open-project
  EditorSpawnImpl,
  OpenProjectOptions,
  OpenProjectResult,
  OpenProjectSuccess,
  OpenProjectFailure,
  OpenProjectAuthOption,
  OpenProjectTransport,
  // create-project
  CreateProjectOptions,
  CreateProjectResult,
  CreateProjectSuccess,
  CreateProjectFailure,
  CreateProjectEditorInfo,
  // run-tool / run-system-tool
  RunToolOptions,
  RunToolResult,
  RunToolSuccess,
  RunToolFailure,
  RunToolFailureReason,
  RunSystemToolOptions,
  RunSystemToolResult,
  RunSystemToolSuccess,
  RunSystemToolFailure,
} from './lib/types.js';
