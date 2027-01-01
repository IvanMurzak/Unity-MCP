import { Command } from 'commander';
import * as ui from '../utils/ui.js';
import { verbose } from '../utils/ui.js';
import { resolveAndValidateProjectPath, resolveEditorConnection } from '../utils/connection.js';
import { SIGN_IN_READ_LIMIT_MS } from '../utils/sign-in-store.js';
import { TimedCloudSignIn } from '../utils/cloud-sign-in.js';
import { findUnityProcess, isBatchJob, isBatchModeEditor } from '../utils/unity-process.js';
import { describeProbeFailure, probeAndRenew, probeServerData, probeTargets, requireSendableToken, withoutToken, type ProbeResult, type ProbeTarget } from '../utils/probe.js';
import { listEditorDialogs, type EditorDialog } from '../utils/editor-dialogs.js';
import { ExitCode } from '../utils/exit-codes.js';
import { CommandOutput, FORMAT_OPTION_DESCRIPTION, parseFormat } from '../utils/output.js';
import { awaitingInputError, describeDialog } from '../utils/awaiting-input.js';
import { canStartEditor } from './run-tool-builder.js';
import { parsePositiveIntFlagValue } from '../utils/input.js';

interface StatusOptions {
  path?: string;
  url?: string;
  token?: string;
  timeout?: string;
  format?: string;
}

/** The one-line text result of a server that is not ready. */
const STATE_TEXT = { 'unreachable': 'Not available', 'sign-in-refused': 'Sign-in refused', 'legal-acceptance-required': 'New Terms to accept', 'server-error': 'Answered with an error' };

export const statusCommand = new Command('status')
  .description('Check Unity Editor and MCP server connection status')
  .argument('[path]', 'Unity project path (used for config and auto port detection)')
  .option('--path <path>', 'Unity project path (config and auto port detection)')
  .option('--url <url>', 'Direct server URL override (bypasses config)')
  .option('--token <token>', 'Bearer token override (bypasses config)')
  .option('--timeout <ms>', 'Probe timeout in milliseconds (default: 5000)', '5000')
  .option('--format <format>', FORMAT_OPTION_DESCRIPTION, 'text')
  .addHelpText('after', '\nExit codes: 0 ready for tool calls, 4 the account must accept the new Terms first, 6 the server refused the sign-in, 7 no editor is connected to the server, or it is not reachable or answers with an error, 18 the editor is blocked by a modal dialog (Windows, macOS, Linux).')
  .action(async (positionalPath: string | undefined, options: StatusOptions, command: Command) => {
    // Explicitly typed: `out.fail` returns `never`, which narrows only through a declared type.
    const out: CommandOutput = new CommandOutput('status', parseFormat(options.format));
    const human = !out.machine;
    const timeoutMs = parsePositiveIntFlagValue(options.timeout ?? '5000');
    if (timeoutMs === null) {
      out.fail(ExitCode.Usage, { code: 'USAGE', message: `Invalid --timeout value: "${options.timeout}". Must be a positive integer (milliseconds).` });
    }

    const projectPath = resolveAndValidateProjectPath(positionalPath, options);
    // The default is for a server's answer: too short for a PowerShell that starts slowly.
    const signInMs = command.getOptionValueSource('timeout') === 'default' ? SIGN_IN_READ_LIMIT_MS : timeoutMs;
    const signIn = new TimedCloudSignIn(() => signInMs, {}, timeoutMs);
    // The connection the tool commands use: it decides whose failure is reported when no server is ready.
    const conn = await resolveEditorConnection(projectPath, options, { readCloudToken: (report) => signIn.read(report) });
    requireSendableToken(out, conn.token);

    if (human) {
      ui.heading('Unity-MCP Status');
      ui.label('Project', projectPath);
      ui.divider();
    }

    // 1. Unity process detection
    const proc = findUnityProcess(projectPath);
    // A build, a test run or a headless editor: it has the project, but no window a person could use.
    const batchMode = proc !== null && isBatchModeEditor(proc.commandLine);
    if (human) {
      ui.heading('Unity Editor Process');
      if (proc) ui.success(`Unity is running${batchMode ? ' in batch mode, without a window' : ''} (PID: ${proc.pid})`);
      else ui.warn('Unity is not running with this project');
    }

    // 2. Modal dialogs: a dialog blocks every tool call until a human answers it.
    const listed = proc && !batchMode ? await listEditorDialogs([proc.pid]) : undefined;
    if (listed?.kind === 'error') out.warn(`Could not check the editor for modal dialogs: ${listed.message}`);
    const dialogs: EditorDialog[] = listed?.kind === 'ok' ? listed.dialogs : [];
    if (human && dialogs.length > 0) {
      ui.heading('Modal Dialogs');
      for (const d of dialogs) ui.warn(describeDialog(d));
    }

    // 3. The local server, then the config-resolved one (if different from local)
    const probed: { target: ProbeTarget; result: ProbeResult }[] = [];
    for (const target of probeTargets(projectPath, conn, options)) {
      let spinner: ReturnType<typeof ui.startSpinner> | null = null;
      if (human) {
        ui.heading(target.kind === 'local' ? 'Local MCP Server' : 'Config Server');
        ui.label('URL', target.url);
        spinner = ui.startSpinner(`Probing ${target.url}...`);
      }
      const result = await probeAndRenew(target, timeoutMs, conn, signIn);
      probed.push({ target, result });
      if (result.ok) {
        spinner?.success('Connected');
        verbose(`Server response: ${withoutToken(JSON.stringify(result.data), target.token)}`);
      } else if (result.state === 'no-editor') {
        spinner?.warning('Running, no Unity Editor connected');
      } else {
        spinner?.error(`${STATE_TEXT[result.state]} (${result.reason})`);
      }
    }

    if (human) ui.divider();

    // Summary — reuse probe results, no duplicate calls
    const used = probed.find(({ target }) => target.url === conn.url)!.result;
    const ready = used.ok || probed.some(({ result }) => result.ok);
    const data = {
      projectPath,
      editor: proc ? { running: true, pid: proc.pid, ...(batchMode ? { batchMode: true } : {}) } : { running: false },
      dialogs: listed === undefined ? [] : listed.kind === 'ok' ? dialogs : null,
      ...(listed && listed.kind !== 'ok' ? { dialogDetection: listed.kind === 'unsupported' ? 'unsupported-platform' : listed.message } : {}),
      servers: probed.map(({ target, result }) => probeServerData(target, result)),
      ready,
    };

    if (dialogs.length > 0) {
      // Reachable or not, calls wait for the dialog: say so instead of "ready".
      out.fail(ExitCode.AwaitingInput, awaitingInputError(dialogs), data);
    }
    if (ready) {
      if (human) ui.success('MCP server is reachable — ready for tool calls');
      out.succeed(data);
      process.exit(ExitCode.Success);
    }
    const { exitCode, error } = describeProbeFailure(used, conn, proc, projectPath);
    let hint: string | undefined;
    if (used.state === 'no-editor' || used.state === 'unreachable') {
      if (proc) {
        if (!isBatchJob(proc.commandLine)) hint = 'Wait for it with `unity-mcp-cli wait-for-ready`.';
      }
      // Nothing to fix: the editor commands start one themselves.
      else if (!conn.signInRequired && canStartEditor(projectPath, options.url)) {
        hint = 'No need to open it for a tool call: `tools`, `run-tool`, `exec` and `compile` start a headless editor when none runs (`test` needs none).';
      }
    }
    out.fail(exitCode, error, data, hint);
  });
