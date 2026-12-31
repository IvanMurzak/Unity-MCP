import * as fs from 'fs';
import * as path from 'path';
import {
  setupMcp as coreSetupMcp,
  unityAdapter,
  getAgentIds,
  type ProjectKeyResolver,
} from '@baizor/gamedev-cli-core';
import { requireExistingPath } from './validation.js';
import { createCloudCredentialProvider } from '../utils/cloud-credentials.js';
import { readConfig } from '../utils/config.js';
import { NO_KEY_READ_TIMEOUT_WARNING, createKeyResolver, isReadTimeout } from '../utils/sign-in-store.js';
import type {
  SetupMcpOptions,
  SetupMcpResult,
  McpTransport,
} from './types.js';

function isValidTransport(t: string | undefined): t is McpTransport {
  return t === 'stdio' || t === 'http';
}

/**
 * Write MCP configuration for the given AI agent, so it can talk to the Unity MCP hub.
 *
 * This is now a thin adapter over `@baizor/gamedev-cli-core`'s `setupMcp` (auth-fixes T4/M7/M8):
 *   - the http URL is **pinned by default** to `<base>/mcp/p/<pin-v2>` and the stdio config carries a
 *     `project=<pin>` arg, so the config routes strictly to this project's engine instance even when
 *     the account has several (`--no-pin` is the escape hatch);
 *   - a Cloud http config carries this project's **project key** (`Authorization: Bearer agd_pk_…`,
 *     project-keys contract §7) for EVERY client: reused from `~/.ai-game-dev/project-keys.json` or
 *     minted with the machine login. No login / a failed mint ⇒ URL-only (a warning says so, never an
 *     error); `oauth` forces URL-only; `regenerateKey` mints a fresh key and revokes the previous one;
 *     an explicit `token` (PAT) always wins. stdio and local-server configs never carry a project key;
 *   - the config bytes are written by cli-core's golden-vector-gated JSON/TOML writers, so `setup-mcp`
 *     output matches the Unity Editor's Configure output byte-for-byte.
 *
 * Library-safe: no stdout noise, no `process.exit`, no throws past the public boundary. Narrow the
 * returned `SetupMcpResult` with `result.kind === 'success'` / `=== 'failure'`.
 */
export async function setupMcp(opts: SetupMcpOptions): Promise<SetupMcpResult> {
  // This wrapper never accumulates its own warnings/next-steps — cli-core owns the warning channel
  // (`result.warnings`), and `nextSteps` is always empty here. Both fields are written as literals
  // on each return to satisfy the `SetupMcpResult` shape.
  try {
    // Resolve project path. If the caller supplied one explicitly it must exist; otherwise cli-core
    // falls back to cwd (matching the CLI behaviour and closing the "path required" half of B1).
    let projectPath: string | undefined;
    if (opts.unityProjectPath) {
      const validated = requireExistingPath(opts.unityProjectPath);
      if (!validated.ok) {
        return { kind: 'failure', success: false, warnings: [], nextSteps: [], error: validated.error };
      }
      projectPath = validated.projectPath;
    }

    const transport = opts.transport ?? 'http';
    if (!isValidTransport(transport)) {
      return {
        kind: 'failure',
        success: false,
        warnings: [],
        nextSteps: [],
        error: new Error(`Invalid transport: "${transport}". Must be "stdio" or "http".`),
      };
    }

    let readTimedOut = false;
    const resolveKey: ProjectKeyResolver = opts.projectKeyResolver
      ?? ((request) => createKeyResolver(createCloudCredentialProvider({ serverBaseUrl: request.issuer }))(request));
    const result = await coreSetupMcp({
      adapter: unityAdapter,
      agentId: opts.agentId,
      transport,
      projectPath,
      url: opts.url,
      token: opts.token,
      oauth: opts.oauth === true,
      regenerateKey: opts.regenerateKey === true,
      machineName: opts.machineName,
      projectKeyResolver: async (request) => {
        const outcome = await resolveKey(request);
        readTimedOut = isReadTimeout(outcome);
        return outcome;
      },
      noPin: opts.noPin === true,
    });

    if (result.kind === 'failure') {
      return {
        kind: 'failure',
        success: false,
        warnings: result.warnings,
        nextSteps: [],
        error: result.error,
      };
    }

    // cli-core's own warning says to sign in.
    if (readTimedOut) result.warnings = result.warnings.map((w) => (w.startsWith('No project key written') ? NO_KEY_READ_TIMEOUT_WARNING : w));

    // Preserve the historical stdio-server-missing warning (cli-core does not emit it): the plugin
    // downloads the server binary when Unity opens, so a stdio config written before that is valid
    // but not yet runnable.
    if (transport === 'stdio') {
      const root = projectPath ?? path.resolve(process.cwd());
      const serverPath = unityAdapter.serverBinaryPath(root);
      if (!fs.existsSync(serverPath)) {
        result.warnings.push(
          'Server binary not found. Open Unity with the MCP plugin to download it automatically.',
        );
      }
      const warning = stdioTransportMismatchWarning(readPluginTransport(root));
      if (warning) result.warnings.push(warning);
    }

    return {
      kind: 'success',
      success: true,
      agentId: result.agentId,
      configPath: result.configPath,
      configPaths: result.configPaths,
      rewrittenConfigPaths: result.rewrittenConfigPaths,
      transport: result.transport,
      credential: result.credential,
      projectKeyId: result.projectKeyId,
      projectKeySource: result.projectKeySource,
      warnings: result.warnings,
      nextSteps: [],
    };
  } catch (err: unknown) {
    return {
      kind: 'failure',
      success: false,
      warnings: [],
      nextSteps: [],
      error: err instanceof Error ? err : new Error(String(err)),
    };
  }
}

/** The plugin's saved transport, or `undefined` when the settings are missing or unreadable (never throws). */
function readPluginTransport(projectPath: string): string | undefined {
  try {
    return readConfig(projectPath)?.transportMethod;
  } catch {
    return undefined;
  }
}

/**
 * With a stdio config the AI agent launches its own server on the project's port. A project whose
 * plugin settings still say `streamableHttp` makes the Editor start its own server on that port
 * first, and the agent's then fails with "address already in use". Returns the warning for that
 * case, or `null` (stdio already selected, or no settings yet: a missing value is not a conflict
 * the user caused).
 */
export function stdioTransportMismatchWarning(pluginTransport: string | undefined): string | null {
  if (pluginTransport === undefined || pluginTransport === 'stdio') return null;
  return (
    'The Unity plugin in this project is set to the "' + pluginTransport + '" transport, so the Editor ' +
    "starts its own MCP server on the project's port and the agent's stdio server cannot start " +
    '("address already in use"). Switch the transport to stdio in Window > AI Game Dev (saved for ' +
    'this project); `unity-mcp-cli open --transport stdio` also works but only for that one launch.'
  );
}

/**
 * List every agent id known to `setupMcp`. Useful for consumer UIs that want to render a picker.
 */
export function listAgentIds(): string[] {
  return getAgentIds();
}
