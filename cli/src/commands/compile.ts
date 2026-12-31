import { Command } from 'commander';
import { DEFAULT_SESSION_READY_TIMEOUT_MS } from '@baizor/gamedev-cli-core';
import * as ui from '../utils/ui.js';
import { verbose } from '../utils/ui.js';
import { credentialsOf, localFallbackNote, refusedHint, resolveAndValidateProjectPath, resolveEditorConnection, resolveProbeUrls } from '../utils/connection.js';
import { requireSendableToken, withoutToken } from '../utils/probe.js';
import { ExitCode } from '../utils/exit-codes.js';
import { limitSignInWait } from '../utils/cloud-credentials.js';
import { SIGN_IN_READ_TIMEOUT_MESSAGE } from '../utils/sign-in-store.js';
import { LEGAL_REFUSAL } from '../utils/legal-refusal.js';
import { CommandOutput, FORMAT_OPTION_DESCRIPTION, parseFormat } from '../utils/output.js';
import { formatCompilerMessage } from '../utils/compiler-messages.js';
import { escapeAnnotationData, escapeAnnotationProperty } from '../utils/nunit-report.js';
import { compileProject, DEFAULT_COMPILE_TIMEOUT_MS } from '../lib/compile.js';
import { classifyEditorFailure, classifyToolFailure, serverError } from './run-tool-builder.js';
import { failIfAwaitingInput } from '../utils/awaiting-input.js';
import { parsePositiveIntFlag } from './open.js';

interface CompileCliOptions {
  path?: string;
  strict?: boolean;
  timeout?: string;
  readyTimeout?: string;
  once?: boolean;
  url?: string;
  token?: string;
  format?: string;
}

export const compileCommand = new Command('compile')
  .description('Check that the project\'s C# compiles: refresh assets in the editor (started headless when none runs), wait for the compile and report its errors and warnings')
  .argument('[path]', 'Unity project path (default: current directory)')
  .option('--path <path>', 'Unity project path')
  .option('--strict', 'Fail on compiler warnings too')
  .option('--timeout <seconds>', 'How long to wait for the compile and the domain reload', String(DEFAULT_COMPILE_TIMEOUT_MS / 1000))
  .option('--ready-timeout <ms>', 'How long to wait for a started editor to become ready', String(DEFAULT_SESSION_READY_TIMEOUT_MS))
  .option('--once', 'Close the editor afterwards if this call started it')
  .option('--url <url>', 'Direct server URL override (bypasses config)')
  .option('--token <token>', 'Bearer token override (bypasses config)')
  .option('--format <format>', `${FORMAT_OPTION_DESCRIPTION}, or github (GitHub Actions annotations)`, 'text')
  .addHelpText('after', '\nExit codes: 0 compiles, 6 compile errors (or warnings with --strict), 7 no editor could be reached, 14 timeout, 18 a dialog blocks the editor.')
  .action(async (positionalPath: string | undefined, options: CompileCliOptions) => {
    const format = parseFormat(options.format, ['github'] as const);
    // Explicitly typed: `out.fail` returns `never`, which narrows only through a declared type.
    const out: CommandOutput = new CommandOutput('compile', format);
    const timeoutSeconds = parsePositiveIntFlag(options.timeout, '--timeout', DEFAULT_COMPILE_TIMEOUT_MS / 1000);
    if (timeoutSeconds === 0) out.fail(ExitCode.Usage, { code: 'USAGE', message: '--timeout must be greater than 0' });
    const readyTimeoutMs = parsePositiveIntFlag(options.readyTimeout, '--ready-timeout', DEFAULT_SESSION_READY_TIMEOUT_MS);
    const projectPath = resolveAndValidateProjectPath(positionalPath, options);
    limitSignInWait(timeoutSeconds * 1000);
    const conn = await resolveEditorConnection(projectPath, options);
    if (conn.signInRequired) out.fail(ExitCode.CommandFailed, { code: 'NOT_AUTHENTICATED', message: conn.signInRequired });
    requireSendableToken(out, conn.token);
    if (conn.localFallback) out.warn(localFallbackNote(conn.url));

    const spinner = out.machine || format === 'github' ? null : ui.startSpinner('Connecting...');
    const result = await compileProject({
      projectPath,
      probeUrls: resolveProbeUrls(projectPath, conn.url, conn.overrideUrl),
      credentialFor: credentialsOf(projectPath, conn, options),
      overrideUrl: conn.overrideUrl,
      overrideToken: options.token,
      readyTimeoutMs,
      timeoutMs: timeoutSeconds * 1000,
      once: options.once === true,
      onStatus: (message) => {
        verbose(message);
        out.progress(message);
        if (spinner) spinner.text = message;
      },
    });
    spinner?.stop();

    if (result.kind === 'failure') {
      const refusal = result.toolFailure && classifyToolFailure(result.toolFailure);
      const data = result.closedPid !== undefined ? { editor: { closedPid: result.closedPid } } : null;
      if (refusal?.code === LEGAL_REFUSAL.code) {
        out.fail(refusal.exitCode, { ...refusal, message: withoutToken(serverError(result.toolFailure!.data) ?? result.message, conn.token) }, data);
      }
      const { exitCode, code } = result.reason === 'unreachable'
        ? (result.editorFailure ? classifyEditorFailure(result.editorFailure) : { exitCode: ExitCode.Unreachable, code: 'UNREACHABLE' })
        : result.reason === 'timeout'
          ? { exitCode: ExitCode.Timeout, code: 'TIMEOUT' }
          : { exitCode: ExitCode.CommandFailed, code: 'TOOL_FAILED' };
      await failIfAwaitingInput(out, projectPath, exitCode, data ?? {});
      const hint = refusal?.code === 'NOT_AUTHENTICATED'
        ? result.toolFailure!.signInReadTimedOut ? SIGN_IN_READ_TIMEOUT_MESSAGE : refusedHint(conn, result.toolFailure!.endpoint)
        : undefined;
      out.fail(exitCode, { code, message: hint ? `${result.message}. ${hint}` : result.message }, data);
    }

    const failed = result.errors.length > 0 || result.state === 'failed' || (options.strict === true && result.warnings.length > 0);
    const data = {
      compiled: !failed,
      state: result.state,
      errors: result.errors,
      warnings: result.warnings,
      editor: { ...(result.editorSource ? { source: result.editorSource } : {}), ...(result.closedPid !== undefined ? { closedPid: result.closedPid } : {}) },
    };
    if (format === 'github') {
      for (const m of [...result.errors, ...result.warnings]) {
        console.log(`::${m.severity} file=${escapeAnnotationProperty(m.file)},line=${m.line},col=${m.column},title=${m.code}::${escapeAnnotationData(m.message)}`);
      }
    } else if (!out.machine) {
      // Diagnostics on stderr, in the compiler's own spelling that editors link.
      for (const m of [...result.errors, ...result.warnings]) console.error(formatCompilerMessage(m));
    }
    if (failed) {
      const message = result.errors.length > 0
        ? `Compilation failed: ${result.errors.length} error(s), ${result.warnings.length} warning(s).`
        : result.state === 'failed'
          ? 'Compilation failed (the editor reports failed scripts; see its Console).'
          : `--strict: ${result.warnings.length} compiler warning(s).`;
      out.fail(ExitCode.CommandFailed, { code: 'COMPILATION_FAILED', message }, data);
    }
    if (!out.machine) ui.success(`Scripts compile (${result.warnings.length} warning(s)).`);
    out.succeed(data);
  });
