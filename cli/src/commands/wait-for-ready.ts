import { setTimeout as sleep } from 'timers/promises';
import { waitForReady } from '@baizor/gamedev-cli-core';
import { Command } from 'commander';
import * as ui from '../utils/ui.js';
import { verbose } from '../utils/ui.js';
import { resolveAndValidateProjectPath, resolveEditorConnection } from '../utils/connection.js';
import { describeProbeFailure, localTarget, probe, probeAndRenew, probeServerData, probeTargets, requireSendableToken, type ProbeFailure, type ProbeResult, type ProbeTarget } from '../utils/probe.js';
import type { ReadReport } from '../utils/cloud-credentials.js';
import { TimedCloudSignIn } from '../utils/cloud-sign-in.js';
import { findUnityProcess } from '../utils/unity-process.js';
import { MAX_PROBE_TIMEOUT_MS } from '../lib/wait-for-ready.js';
import { ExitCode } from '../utils/exit-codes.js';
import { CommandOutput, FORMAT_OPTION_DESCRIPTION, parseFormat } from '../utils/output.js';
import { failIfAwaitingInput } from '../utils/awaiting-input.js';
import { parsePositiveIntFlagValue } from '../utils/input.js';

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
  .addHelpText('after', '\nExit codes: 0 ready, 4 the account must accept the new Terms first (not waited for), 14 timed out (the message says what the server last answered), 18 a modal dialog blocks the editor (Windows, macOS, Linux).')
  .action(async (positionalPath: string | undefined, options: WaitForReadyOptions) => {
    // Explicitly typed: `out.fail` returns `never`, which narrows only through a declared type.
    const out: CommandOutput = new CommandOutput('wait-for-ready', parseFormat(options.format));
    const projectPath = resolveAndValidateProjectPath(positionalPath, options);
    const timeoutMs = parsePositiveIntFlagValue(options.timeout ?? '120000');
    const intervalMs = parsePositiveIntFlagValue(options.interval ?? '3000');

    if (timeoutMs === null) {
      out.fail(ExitCode.Usage, { code: 'USAGE', message: `Invalid --timeout value: "${options.timeout}". Must be a positive integer (milliseconds).` });
    }
    if (intervalMs === null) {
      out.fail(ExitCode.Usage, { code: 'USAGE', message: `Invalid --interval value: "${options.interval}". Must be a positive integer (milliseconds).` });
    }

    const deadline = Date.now() + timeoutMs;
    const remainingMs = () => Math.max(0, deadline - Date.now());
    // The wait for the store's lock is short, as a probe: a round asks ai-game.dev only after this.
    const signIn = new TimedCloudSignIn(remainingMs, {}, MAX_PROBE_TIMEOUT_MS);
    const readCloudToken = (report: ReadReport) => signIn.read(report);
    // The process scan for a user's editor is slow and changes only the message: it waits for the timeout.
    const connect = async () => {
      const conn = await resolveEditorConnection(projectPath, options, { readCloudToken, userEditorOpen: () => false });
      requireSendableToken(out, conn.token, spinner);
      // With an explicit --url only that server; otherwise whichever answers first wins.
      return { conn, targets: probeTargets(projectPath, conn, options).filter(target => !options.url || target.url === conn.url) };
    };
    requireSendableToken(out, options.token);
    // Without --url the project's local server is asked from the start: reading or renewing the sign-in may take long.
    let local = options.url ? undefined : localTarget(projectPath, options);
    const spinner = out.machine ? null : ui.startSpinner('Waiting for Unity Editor and MCP server...');
    let connected = connect();

    const last = new Map<string, ProbeResult>();
    const refused = () => [...last.values()].some(answer => !answer.ok && answer.state === 'sign-in-refused');
    // Waiting does not lift it, so it ends the wait, unless the project's local server was ready in the same round.
    const legalRefusal = async (): Promise<ProbeFailure | undefined> => {
      const answer = last.get((await connected).conn.url);
      return answer && !answer.ok && answer.state === 'legal-acceptance-required' ? answer : undefined;
    };
    const probeTimeoutMs = Math.min(intervalMs, MAX_PROBE_TIMEOUT_MS);
    // Unlike the library's `waitForReady`, a refused sign-in is not "ready": tools cannot be called.
    const round = () => new Promise<string | undefined>((resolve, reject) => {
      const answered = (target: ProbeTarget, result: ProbeResult) => {
        last.set(target.url, result);
        if (result.ok) resolve(target.url);
        return result.ok;
      };
      const askConnection = async () => {
        // A sign-in or a token saved during the wait is used from the next round on.
        // A config being written or a credential store that cannot be read now: ask as before.
        if (refused()) {
          const before = connected;
          connected = connect().catch(() => before);
        }
        const { conn, targets } = await connected;
        if (local) local = targets.find(target => target.kind === 'local');
        const target = targets.find(({ kind }) => options.url || kind === 'config');
        if (target) answered(target, await probeAndRenew(target, probeTimeoutMs, conn, signIn));
      };
      let done = false;
      const connection = askConnection().finally(() => { done = true; });
      // Once a round, and again at every interval while the connection takes longer; the last time when the wait ends.
      const askLocal = async () => {
        for (let target = local; target; target = local) {
          if (answered(target, await probe(target, probeTimeoutMs)) || remainingMs() <= 0) return;
          await Promise.race([connection, sleep(Math.min(intervalMs, remainingMs()))]);
          if (done) return;
        }
      };
      Promise.all([connection, askLocal()]).then(() => resolve(undefined), reject);
    });
    // `waitForReady` takes a probe that fails for "not ready": the first connection is the one that must work.
    const failed = connected.then(({ targets }) => {
      for (const target of targets) verbose(`Probe target: ${target.url}`);
      verbose(`Timeout: ${timeoutMs}ms, Interval: ${intervalMs}ms`);
      return new Promise<never>(() => {});
    }, (err: unknown) => {
      spinner?.stop();
      throw err;
    });
    const result = await Promise.race([failed, waitForReady<string | ProbeFailure>({
      probe: async () => {
        const remaining = Math.ceil(remainingMs() / 1000);
        out.progress(`Waiting for Unity Editor and MCP server (${remaining}s remaining)`);
        if (spinner) spinner.text = `Waiting for Unity Editor and MCP server... (${remaining}s remaining)`;
        return (await round()) ?? legalRefusal();
      },
      timeoutMs: remainingMs(),
      intervalMs,
    })]);
    // One server may be ready while the refused sign-in for the other is being renewed.
    await signIn.settle();
    const elapsedMs = Date.now() - (deadline - timeoutMs);

    if (result.kind === 'ready' && typeof result.value === 'string') {
      spinner?.success(`MCP server is ready at ${result.value} (connected in ${(elapsedMs / 1000).toFixed(1)}s)`);
      out.succeed({ baseUrl: result.value, elapsedMs, ready: true });
      process.exit(ExitCode.Success);
    }
    spinner?.stop();
    const { conn, targets } = await connected;
    const data = { elapsedMs, ready: false, servers: targets.flatMap(target => {
      const answer = last.get(target.url);
      return answer ? [probeServerData(target, answer)] : [];
    }) };
    if (result.kind === 'ready') {
      const { exitCode, error } = describeProbeFailure(result.value as ProbeFailure, conn, null, projectPath);
      out.fail(exitCode, error, data);
    }
    await failIfAwaitingInput(out, projectPath, ExitCode.Timeout, data);
    // Without a sign-in, an editor the user has open is reached only through the cloud.
    const now = conn.localFallback ? await resolveEditorConnection(projectPath, options, { readCloudToken }).catch(() => conn) : conn;
    const used = now.signInRequired ? now : conn;
    const answer = last.get(used.url);
    const reason = answer && !answer.ok ? ` ${describeProbeFailure(answer, used, findUnityProcess(projectPath), projectPath).error.message}` : '';
    out.fail(ExitCode.Timeout, { code: 'TIMEOUT', message: `Timed out after ${(timeoutMs / 1000).toFixed(1)}s waiting for MCP server.${reason}` }, data);
  });
