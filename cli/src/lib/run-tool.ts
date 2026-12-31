// Library-safe `runTool` / `runSystemTool` implementations.
//
// Constraints (same contract as the rest of `lib/*.ts`):
// - No commander, no spinners, no process.exit, no console output.
// - Errors are returned in `{ kind: 'failure', success: false, ... }`,
//   never thrown past the public boundary.

import { readConfig, resolveConnectionFromConfig, isCloudMode } from '../utils/config.js';
import { readCloudAccessToken, refreshCloudAccessToken } from '../utils/cloud-credentials.js';
import { SIGN_IN_READ_TIMEOUT_MESSAGE } from '../utils/sign-in-store.js';
import { isSendable } from '../utils/connection.js';
import { CALLER_DEADLINE_ONLY } from '../utils/long-call.js';
import { generatePortFromDirectory } from '../utils/port.js';
import { requireProjectPath } from './validation.js';
import { networkFailureReason } from '@baizor/gamedev-cli-core';
import type {
  RunToolFailure,
  RunToolFailureReason,
  RunToolOptions,
  RunToolResult,
  RunToolSuccess,
} from './types.js';

const DEFAULT_TIMEOUT_MS = 60_000;

/**
 * Invoke a regular MCP tool over the Unity plugin's HTTP API.
 *
 * URL/token resolution priority: explicit override → project config →
 * deterministic localhost port. POSTs to `/api/tools/{name}`. No
 * console output, no `process.exit`; errors are returned in the
 * `kind: 'failure'` variant.
 */
export async function runTool(opts: RunToolOptions): Promise<RunToolResult> {
  return invokeTool('/api/tools', opts);
}

/**
 * Invoke a system tool (internal tool not exposed to MCP clients) over
 * the Unity plugin's HTTP API. POSTs to `/api/system-tools/{name}`.
 */
export async function runSystemTool(opts: RunToolOptions): Promise<RunToolResult> {
  return invokeTool('/api/system-tools', opts);
}

async function invokeTool(routePrefix: string, opts: RunToolOptions): Promise<RunToolResult> {
  const validationFailure = validateOptions(opts);
  if (validationFailure) return validationFailure;

  const fetchImpl = opts.fetchImpl ?? globalThis.fetch;
  const timeoutMs =
    typeof opts.timeoutMs === 'number' && opts.timeoutMs > 0 ? opts.timeoutMs : DEFAULT_TIMEOUT_MS;

  // Wire the abort/timeout plumbing BEFORE the first await so an external abort issued right
  // after the call is never lost (connection resolution below may itself await a token refresh).
  const deadline = Date.now() + timeoutMs;
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  const externalAbort = (): void => controller.abort();
  if (opts.signal) {
    if (opts.signal.aborted) controller.abort();
    else opts.signal.addEventListener('abort', externalAbort, { once: true });
  }

  let endpoint = '';
  try {
    const resolved = await resolveConnection(opts, timeoutMs);
    if (resolved.kind === 'failure') return resolved;
    const { url, token } = resolved;
    if (!isSendable(token)) {
      // `fetch` would quote it in its error.
      return makeFailure({ endpoint: '', reason: 'invalid-input', message: 'The token contains a line break or another character that is not allowed in an HTTP header.' });
    }

    const body = serializeInput(opts.input);
    if ('error' in body) {
      return makeFailure({
        endpoint: '',
        reason: 'invalid-input',
        message: body.error.message,
        error: body.error,
      });
    }

    endpoint = `${url}${routePrefix}/${encodeURIComponent(opts.toolName)}`;

    // Reactive-refresh loop (unified-machine-auth 04 §3 rule 1): when the Bearer came from the
    // shared machine credential store and the server answers 401 — revocation or clock skew the
    // proactive expiry check could not see — refresh the plugin family once under the
    // cross-process lock and retry the call with the rotated token. At most ONE reactive attempt
    // per invocation; an explicit --token / --url override is never refreshed. Both attempts
    // share one timeout.
    let bearer = token;
    let attemptedReactiveRefresh = false;
    let signInReadTimedOut = false;

    for (;;) {
      // Mirror fetch's contract for an ALREADY-aborted signal (an external abort may land while
      // connection resolution above is awaiting): reject up front instead of relying on the
      // 'abort' event, which has already fired.
      if (controller.signal.aborted) {
        throw new DOMException('The operation was aborted', 'AbortError');
      }

      const headers: Record<string, string> = { 'Content-Type': 'application/json' };
      if (bearer) headers['Authorization'] = `Bearer ${bearer}`;

      const response = await fetchImpl(endpoint, {
        method: 'POST',
        headers,
        body: body.json,
        signal: controller.signal,
        ...CALLER_DEADLINE_ONLY,
      });

      // A connection dropped mid-body throws here and is classified as such, never read as an empty answer.
      const text = await response.text();
      const data = parseJsonOrText(text);

      if (!response.ok) {
        if (
          response.status === 401 &&
          resolved.tokenFromCloudStore &&
          !attemptedReactiveRefresh
        ) {
          attemptedReactiveRefresh = true;
          const fresh = await (opts.refreshCloudToken ?? refreshCloudAccessToken)({
            readTimeoutMs: deadline - Date.now(),
            onReadTimeout: () => { signInReadTimedOut = true; },
          });
          if (fresh) {
            bearer = fresh;
            continue;
          }
        }
        return makeFailure({
          endpoint,
          reason: 'http-error',
          httpStatus: response.status,
          data,
          message: response.statusText || `HTTP ${response.status}`,
          ...(signInReadTimedOut ? { signInReadTimedOut } : {}),
        });
      }

      const success: RunToolSuccess = {
        kind: 'success',
        success: true,
        endpoint,
        httpStatus: response.status,
        data,
      };
      return success;
    }
  } catch (err) {
    return classifyFetchError(err, endpoint, timeoutMs);
  } finally {
    clearTimeout(timer);
    opts.signal?.removeEventListener('abort', externalAbort);
  }
}

function validateOptions(opts: RunToolOptions): RunToolFailure | null {
  if (!opts || typeof opts !== 'object') {
    return makeFailure({
      endpoint: '',
      reason: 'invalid-input',
      message: 'options object is required.',
    });
  }
  if (typeof opts.toolName !== 'string' || opts.toolName.trim().length === 0) {
    return makeFailure({
      endpoint: '',
      reason: 'invalid-input',
      message: 'toolName is required and must be a non-empty string.',
    });
  }
  const hasUrl = typeof opts.url === 'string' && opts.url.length > 0;
  const hasProjectPath =
    typeof opts.unityProjectPath === 'string' && opts.unityProjectPath.trim().length > 0;
  if (!hasUrl && !hasProjectPath) {
    return makeFailure({
      endpoint: '',
      reason: 'invalid-input',
      message: 'Either unityProjectPath or url must be provided.',
    });
  }
  return null;
}

async function resolveConnection(
  opts: RunToolOptions,
  timeoutMs: number,
): Promise<
  | { kind: 'success'; url: string; token: string | undefined; tokenFromCloudStore: boolean }
  | RunToolFailure
> {
  if (opts.url) {
    return {
      kind: 'success',
      url: opts.url.replace(/\/$/, ''),
      token: opts.token,
      tokenFromCloudStore: opts.tokenFromCloudStore === true && opts.token !== undefined,
    };
  }

  // `unityProjectPath` is library-only — does NOT require an `Assets/`
  // folder, unlike the CLI's `resolveAndValidateProjectPath`. The
  // deterministic-port fallback works against the path string alone.
  const validated = requireProjectPath(opts.unityProjectPath);
  if (!validated.ok) {
    return makeFailure({
      endpoint: '',
      reason: 'invalid-input',
      message: validated.error.message,
      error: validated.error,
    });
  }
  const projectPath = validated.projectPath;

  const config = readConfig(projectPath);
  let readTimedOut = false;
  const readStoredToken = () => readCloudAccessToken({ readTimeoutMs: timeoutMs, onReadTimeout: () => { readTimedOut = true; } });
  const fromConfig = config
    ? await resolveConnectionFromConfig(config, {
        readCloudToken: opts.readCloudToken ?? readStoredToken,
      })
    : { url: undefined, token: undefined };

  const url = fromConfig.url
    ? fromConfig.url.replace(/\/$/, '')
    : `http://localhost:${generatePortFromDirectory(projectPath)}`;

  const token = opts.token ?? fromConfig.token;

  // Cloud mode draws its Bearer from the shared machine credential store; when the user is not
  // logged in the token is undefined. Fail actionably rather than issue a silent unauthenticated
  // cloud request (defect E / D11).
  if (config && isCloudMode(config) && !token) {
    return makeFailure({
      endpoint: '',
      reason: 'not-authenticated',
      message: readTimedOut
        ? SIGN_IN_READ_TIMEOUT_MESSAGE
        : 'Not logged in to ai-game.dev. Run `unity-mcp-cli login` to sign in, or pass an explicit --token / --url.',
    });
  }

  const tokenFromCloudStore = !!config && isCloudMode(config) && !opts.token && !!token;
  return { kind: 'success', url, token, tokenFromCloudStore };
}

function serializeInput(input: unknown): { json: string } | { error: Error } {
  if (input === undefined || input === null) return { json: '{}' };
  if (typeof input === 'string') {
    // Validate the round-trip so the server never sees malformed bodies.
    try {
      JSON.parse(input);
      return { json: input };
    } catch (err) {
      return {
        error: new Error(
          `input string is not valid JSON: ${err instanceof Error ? err.message : String(err)}`,
        ),
      };
    }
  }
  if (typeof input !== 'object') {
    return {
      error: new Error('input must be a plain object, JSON string, undefined, or null.'),
    };
  }
  try {
    return { json: JSON.stringify(input) };
  } catch (err) {
    return {
      error: new Error(
        `input could not be serialized to JSON: ${err instanceof Error ? err.message : String(err)}`,
      ),
    };
  }
}

export function parseJsonOrText(text: string): unknown {
  if (text.length === 0) return undefined;
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

function classifyFetchError(
  err: unknown,
  endpoint: string,
  timeoutMs: number,
): RunToolFailure {
  if (err instanceof Error && err.name === 'AbortError') {
    return makeFailure({
      endpoint,
      reason: 'timeout',
      message: `Tool call timed out after ${timeoutMs}ms.`,
      error: err,
    });
  }

  const error = err instanceof Error ? err : new Error(String(err));
  // The transport cause through the error's cause chain (shared with the other engine CLIs): a socket the server
  // closed before or during the answer is `connection-reset` (exit 7), not `unknown`.
  const reason: RunToolFailureReason = networkFailureReason(err) ?? 'unknown';

  return makeFailure({
    endpoint,
    reason,
    message: error.message,
    error,
  });
}

function makeFailure(
  fields: Omit<RunToolFailure, 'kind' | 'success'>,
): RunToolFailure {
  return { kind: 'failure', success: false, ...fields };
}
