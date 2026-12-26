import { waitForReady } from '@baizor/gamedev-cli-core';
import { Command } from 'commander';
import * as ui from '../utils/ui.js';
import { verbose } from '../utils/ui.js';
import { resolveAndValidateProjectPath, resolveEditorConnection } from '../utils/connection.js';
import { describeProbeFailure, probe, probeServerData, probeTargets, requireSendableToken, type ProbeResult } from '../utils/probe.js';
import { findUnityProcess } from '../utils/unity-process.js';
import { MAX_PROBE_TIMEOUT_MS } from '../lib/wait-for-ready.js';
import { ExitCode } from '../utils/exit-codes.js';
import { CommandOutput, FORMAT_OPTION_DESCRIPTION, parseFormat } from '../utils/output.js';
import { failIfAwaitingInput } from '../utils/awaiting-input.js';

interface WaitForReadyOptions {
  path?: string;
  url?: string;
  token?: string;
  timeout?: string;
  interval?: string;
  format?: string;
}

export const waitForReadyCommand = new Command('wait-for-ready')
  .description('Wait until Unity Editor and MCP server are ready to accept tool calls')
  .argument('[path]', 'Unity project path (used for config and auto port detection)')
  .option('--path <path>', 'Unity project path (config and auto port detection)')
  .option('--url <url>', 'Direct server URL override (bypasses config)')
  .option('--token <token>', 'Bearer token override (bypasses config)')
  .option('--timeout <ms>', 'Maximum time to wait in milliseconds (default: 120000)', '120000')
  .option('--interval <ms>', 'Polling interval in milliseconds (default: 3000)', '3000')
  .option('--format <format>', FORMAT_OPTION_DESCRIPTION, 'text')
  .addHelpText('after', '\nExit codes: 0 ready, 14 timed out (the message says what the server last answered), 18 a modal dialog blocks the editor (Windows, macOS, Linux).')
  .action(async (positionalPath: string | undefined, options: WaitForReadyOptions) => {
    // Explicitly typed: `out.fail` returns `never`, which narrows only through a declared type.
    const out: CommandOutput = new CommandOutput('wait-for-ready', parseFormat(options.format));
    const projectPath = resolveAndValidateProjectPath(positionalPath, options);
    const conn = await resolveEditorConnection(projectPath, options);
    requireSendableToken(out, conn.token);
    // With an explicit --url only that server; otherwise whichever answers first wins.
    const targets = probeTargets(projectPath, conn).filter(target => !options.url || target.url === conn.url);

    const timeoutMs = parseInt(options.timeout ?? '120000', 10);
    const intervalMs = parseInt(options.interval ?? '3000', 10);

    if (!Number.isFinite(timeoutMs) || timeoutMs <= 0) {
      out.fail(ExitCode.Usage, { code: 'USAGE', message: `Invalid --timeout value: "${options.timeout}". Must be a positive integer (milliseconds).` });
    }
    if (!Number.isFinite(intervalMs) || intervalMs <= 0) {
      out.fail(ExitCode.Usage, { code: 'USAGE', message: `Invalid --interval value: "${options.interval}". Must be a positive integer (milliseconds).` });
    }

    for (const target of targets) {
      verbose(`Probe target: ${target.url}`);
    }
    verbose(`Timeout: ${timeoutMs}ms, Interval: ${intervalMs}ms`);

    const spinner = out.machine ? null : ui.startSpinner('Waiting for Unity Editor and MCP server...');
    const startTime = Date.now();
    const last = new Map<string, ProbeResult>();
    // Unlike the library's `waitForReady`, a refused sign-in is not "ready": tools cannot be called.
    const probeAll = () => new Promise<string | undefined>(resolve => {
      void Promise.all(targets.map(async target => {
        const result = await probe(target, Math.min(intervalMs, MAX_PROBE_TIMEOUT_MS));
        last.set(target.url, result);
        if (result.ok) resolve(target.url);
      })).then(() => resolve(undefined));
    });
    const result = await waitForReady<string>({
      probe: () => {
        const remaining = Math.ceil((timeoutMs - (Date.now() - startTime)) / 1000);
        out.progress(`Waiting for Unity Editor and MCP server (${remaining}s remaining)`);
        if (spinner) spinner.text = `Waiting for Unity Editor and MCP server... (${remaining}s remaining)`;
        return probeAll();
      },
      timeoutMs,
      intervalMs,
    });
    const { elapsedMs } = result;

    if (result.kind === 'ready') {
      spinner?.success(`MCP server is ready at ${result.value} (connected in ${(elapsedMs / 1000).toFixed(1)}s)`);
      out.succeed({ baseUrl: result.value, elapsedMs, ready: true });
      process.exit(ExitCode.Success);
    }
    spinner?.stop();
    const data = { elapsedMs, ready: false, servers: targets.map(target => probeServerData(target, last.get(target.url)!)) };
    await failIfAwaitingInput(out, projectPath, ExitCode.Timeout, data);
    // Without a sign-in the server depends on whether a user's editor is open, and it may have opened during the wait.
    const used = conn.localFallback ? await resolveEditorConnection(projectPath, options) : conn;
    const answer = last.get(used.url);
    const reason = answer && !answer.ok ? ` ${describeProbeFailure(answer, used, findUnityProcess(projectPath)).error.message}` : '';
    out.fail(ExitCode.Timeout, { code: 'TIMEOUT', message: `Timed out after ${(timeoutMs / 1000).toFixed(1)}s waiting for MCP server.${reason}` }, data);
  });
