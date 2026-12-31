// Library-safe `listTools`: the AI tools the project's Unity Editor offers, with their input schemas and behaviour
// hints — read over the MCP protocol itself (`tools/list` on the server's `/mcp` endpoint), plus the hidden tools
// (callable by name) from the plugin's `unity-tool-list`. The result is cached in the project's session folder
// (`tools.json`, git-ignored) so an agent can read it while the editor is closed. No console output, no `process.exit`.

import * as fs from 'fs';
import * as path from 'path';
import { ensureAiGameDevGitignore, networkFailureReason, serverErrorText, SESSION_DIR_NAME, writeFileAtomicSync, type ToolFailureLike } from '@baizor/gamedev-cli-core';
import { isLegalRefusal } from '../utils/legal-refusal.js';
import { isLoopbackUrl } from './editor-session.js';
import { parseJsonOrText, runTool } from './run-tool.js';
import { readToolResponse } from './exec.js';
import type { RunToolOptions, RunToolResult } from './types.js';

export const TOOL_LIST_TOOL = 'unity-tool-list';

const HINT_KEYS = ['readOnlyHint', 'destructiveHint', 'idempotentHint', 'openWorldHint'] as const;

/** The MCP behaviour hints a tool declares in `tools/list` `annotations`; a hint it does not declare is absent. */
export type ToolAnnotations = Partial<Record<(typeof HINT_KEYS)[number], boolean>>;

export interface ToolInfo {
  name: string;
  description: string;
  /** JSON Schema of the tool's input (`--input`). */
  inputSchema: Record<string, unknown>;
  /**
   * Behaviour hints from MCP `tools/list`, or `readOnlyHint` / `destructiveHint` from `unity-tool-list` through the cloud;
   * absent when the tool declares none or the editor's plugin predates them (DEV-369).
   */
  annotations?: ToolAnnotations;
}

/** The boolean behaviour hints of a `tools/list` entry's `annotations`, or undefined when it has none. */
export function pickAnnotations(annotations: unknown): ToolAnnotations | undefined {
  if (typeof annotations !== 'object' || annotations === null) return undefined;
  const picked: ToolAnnotations = {};
  for (const key of HINT_KEYS) {
    const value = (annotations as Record<string, unknown>)[key];
    if (typeof value === 'boolean') picked[key] = value;
  }
  return Object.keys(picked).length > 0 ? picked : undefined;
}

/**
 * One word for what a tool does to the project, from its hints: `read-only`, `destructive` (may delete or overwrite),
 * `modifies` (changes the project, never destroys), or undefined when it declares neither `readOnlyHint` nor
 * `destructiveHint`. As in the MCP spec, a tool that is not read-only is destructive unless it says `destructiveHint: false`.
 */
export function behaviourLabel(annotations: ToolAnnotations | undefined): string | undefined {
  if (annotations?.readOnlyHint === undefined && annotations?.destructiveHint === undefined) return undefined;
  if (annotations.readOnlyHint === true) return 'read-only';
  return annotations.destructiveHint === false ? 'modifies' : 'destructive';
}

export interface ToolCatalog {
  /** Tools offered to MCP clients, with their schemas. */
  tools: ToolInfo[];
  /** Hidden tools: not offered to MCP clients, still callable by name with `run-tool`. */
  hidden: string[];
  /** ISO time the catalog was read from the editor. */
  readAt: string;
}

const CACHE_FILE_NAME = 'tools.json';

export function toolCachePath(projectPath: string): string {
  return path.join(projectPath, SESSION_DIR_NAME, CACHE_FILE_NAME);
}

/** The cached catalog, or undefined when absent or unreadable. */
export function readToolCache(projectPath: string): ToolCatalog | undefined {
  try {
    const parsed = JSON.parse(fs.readFileSync(toolCachePath(projectPath), 'utf-8')) as ToolCatalog;
    return Array.isArray(parsed.tools) && Array.isArray(parsed.hidden) ? parsed : undefined;
  } catch {
    return undefined;
  }
}

export function writeToolCache(projectPath: string, catalog: ToolCatalog): void {
  try {
    fs.mkdirSync(path.dirname(toolCachePath(projectPath)), { recursive: true });
    // Atomic: two parallel `tools` calls never leave a torn file.
    writeFileAtomicSync(toolCachePath(projectPath), Buffer.from(JSON.stringify(catalog, null, 1), 'utf-8'));
    // Machine-local, like the session files: never committed.
    ensureAiGameDevGitignore(projectPath, [CACHE_FILE_NAME]);
  } catch {
    // A cache is a convenience: a read-only project still gets its live answer.
  }
}

/** The MCP endpoint of a server base URL (the cloud URL already is one). */
export function mcpEndpoint(baseUrl: string): string {
  const trimmed = baseUrl.replace(/\/$/, '');
  return trimmed.endsWith('/mcp') ? trimmed : `${trimmed}/mcp`;
}

/** The JSON-RPC message of a streamable-HTTP answer: plain JSON, or the `data:` line of an SSE event. */
export function parseMcpMessage(text: string): { result?: unknown; error?: { message?: string } } | undefined {
  const trimmed = text.trim();
  const candidates = trimmed.startsWith('{') ? [trimmed] : trimmed.split(/\r?\n/).filter(l => l.startsWith('data:')).map(l => l.slice(5).trim());
  for (const c of candidates) {
    try {
      return JSON.parse(c) as { result?: unknown; error?: { message?: string } };
    } catch {
      // next line
    }
  }
  return undefined;
}

/**
 * Tools from `unity-tool-list` called with descriptions, inputs and hints: `{$type:ToolInfoWithHintsData,Name:x,Visible:true,
 * Description:"…",Inputs:[{Name:a,Description:"…"|null}],ReadOnlyHint:true,DestructiveHint:false}` records, one per line.
 * The inputs carry names and descriptions only (no types). A hint is `null` when the tool does not declare it; a plugin
 * before DEV-369 ignores `includeHints` and writes `{Name:x,…,Inputs:[…]}` without `$type` and hints.
 */
export function parseToolRecords(text: string): Array<ToolInfo & { visible: boolean }> {
  const unquote = (q: string): string => {
    try {
      return JSON.parse(`"${q}"`) as string;
    } catch {
      return q;
    }
  };
  // `true` / `false`; `null` (undeclared) and absent (an older plugin) are dropped by pickAnnotations.
  const hint = (value: string | undefined): unknown => (value === undefined ? undefined : JSON.parse(value));
  const result: Array<ToolInfo & { visible: boolean }> = [];
  for (const line of text.split(/\r?\n/)) {
    const m = /^\{(?:\$type:[^,]+,)?Name:([\w.-]+),Visible:(true|false)(?:,Description:(?:null|"((?:[^"\\]|\\.)*)"))?(?:,Inputs:\[(.*)\])?(?:,ReadOnlyHint:(true|false|null))?(?:,DestructiveHint:(true|false|null))?\}\s*$/.exec(line.trim());
    if (!m) continue;
    const properties: Record<string, { description?: string }> = {};
    for (const input of (m[4] ?? '').matchAll(/\{Name:([\w.-]+),Description:(?:null|"((?:[^"\\]|\\.)*)")\}/g)) {
      properties[input[1]] = input[2] !== undefined ? { description: unquote(input[2]) } : {};
    }
    result.push({
      name: m[1], visible: m[2] === 'true', description: m[3] !== undefined ? unquote(m[3]) : '', inputSchema: { type: 'object', properties },
      annotations: pickAnnotations({ readOnlyHint: hint(m[5]), destructiveHint: hint(m[6]) }),
    });
  }
  return result;
}

/**
 * Names of hidden tools in `unity-tool-list`'s answer: a `Name|Visible` table (`package-add|false` rows), or
 * `{Name:package-add,Visible:false,...}` records when descriptions are included.
 */
export function parseHiddenToolNames(text: string): string[] {
  const rows = [...text.matchAll(/^([\w.-]+)\|false\s*$/gm)].map(m => m[1]);
  const records = [...text.matchAll(/\{Name:([\w.-]+),Visible:false\b/g)].map(m => m[1]);
  return [...new Set([...rows, ...records])];
}

export interface ListToolsOptions {
  baseUrl: string;
  token?: string;
  timeoutMs?: number;
  fetchImpl?: typeof fetch;
  invoke?: (options: RunToolOptions) => Promise<RunToolResult>;
}

/**
 * A failure carries what the shared failure table reads (`classifyToolFailure` of @baizor/gamedev-cli-core): the
 * server's HTTP answer, or why none came.
 */
export type ListToolsResult =
  | { kind: 'success'; catalog: ToolCatalog }
  | { kind: 'failure'; message: string; failure: ToolFailureLike };

/**
 * Read the catalog from a running server. A local server is asked over MCP (`tools/list`, full input schemas). Through
 * the cloud, MCP would list the cloud's own tools (and maybe another instance's), so the editor's plugin is asked
 * instead (`unity-tool-list`: names, descriptions, input names, `readOnlyHint` / `destructiveHint`).
 */
export async function listTools(options: ListToolsOptions): Promise<ListToolsResult> {
  const result = await (isLoopbackUrl(options.baseUrl) ? listToolsViaMcp(options) : listToolsViaPlugin(options));
  if (result.kind === 'success') return result;
  // The server's own text says what to accept, and where.
  const { data } = result.failure;
  const text = serverErrorText(typeof data === 'string' ? parseJsonOrText(data) : data);
  return text && isLegalRefusal(result.failure.httpStatus, text) ? { ...result, message: text } : result;
}

async function listToolsViaMcp(options: ListToolsOptions): Promise<ListToolsResult> {
  const fetchImpl = options.fetchImpl ?? fetch;
  const endpoint = mcpEndpoint(options.baseUrl);
  const headers: Record<string, string> = {
    'content-type': 'application/json',
    accept: 'application/json, text/event-stream',
    ...(options.token ? { authorization: `Bearer ${options.token}` } : {}),
  };
  const timeout = () => AbortSignal.timeout(options.timeoutMs ?? 30_000);
  try {
    const init = await fetchImpl(endpoint, {
      method: 'POST', headers, signal: timeout(),
      body: JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'initialize', params: { protocolVersion: '2025-03-26', capabilities: {}, clientInfo: { name: 'unity-mcp-cli', version: '1' } } }),
    });
    if (!init.ok) {
      const message = `MCP initialize failed: HTTP ${init.status} at ${endpoint}`;
      return { kind: 'failure', message, failure: { reason: 'http-error', httpStatus: init.status, data: await init.text(), message } }; // a body cut off: the catch below
    }
    await init.text();
    const session = init.headers.get('mcp-session-id');
    const sessionHeaders = session ? { ...headers, 'mcp-session-id': session } : headers;
    let tools: Array<{ name: string; description?: string; inputSchema?: Record<string, unknown>; annotations?: unknown }> | undefined;
    try {
      await fetchImpl(endpoint, { method: 'POST', headers: sessionHeaders, signal: timeout(), body: JSON.stringify({ jsonrpc: '2.0', method: 'notifications/initialized' }) })
        .then(r => r.text()).catch(() => undefined);
      const listed = await fetchImpl(endpoint, { method: 'POST', headers: sessionHeaders, signal: timeout(), body: JSON.stringify({ jsonrpc: '2.0', id: 2, method: 'tools/list' }) });
      const body = await listed.text();
      const message = parseMcpMessage(body);
      tools = (message?.result as { tools?: typeof tools } | undefined)?.tools;
      if (!listed.ok || !tools) {
        const text = message?.error?.message ?? `MCP tools/list failed: HTTP ${listed.status} at ${endpoint}`;
        // Not a JSON-RPC error: the server refused the request itself, with a text of its own.
        const data = message?.error?.message ? { error: text } : body;
        return { kind: 'failure', message: text, failure: listed.ok ? { reason: 'unknown', message: text } : { reason: 'http-error', httpStatus: listed.status, data, message: text } };
      }
    } finally {
      // End the MCP session whatever happened, so the server does not keep it.
      if (session) await fetchImpl(endpoint, { method: 'DELETE', headers: sessionHeaders, signal: timeout() }).then(r => r.text()).catch(() => undefined);
    }

    const invoke = options.invoke ?? runTool;
    const all = await invoke({ toolName: TOOL_LIST_TOOL, url: options.baseUrl, ...(options.token ? { token: options.token } : {}), input: {}, timeoutMs: options.timeoutMs ?? 30_000 });
    const hidden = all.kind === 'success' ? parseHiddenToolNames(readToolResponse(all.data).text) : [];

    return {
      kind: 'success',
      catalog: {
        tools: tools.map((t): ToolInfo => ({ name: t.name, description: t.description ?? '', inputSchema: t.inputSchema ?? {}, annotations: pickAnnotations(t.annotations) }))
          .sort((a, b) => a.name.localeCompare(b.name)),
        hidden: hidden.filter(n => !tools.some(t => t.name === n)).sort(),
        readAt: new Date().toISOString(),
      },
    };
  } catch (err) {
    const message = `Could not read the tool list at ${endpoint}: ${err instanceof Error ? err.message : String(err)}`;
    const timedOut = err instanceof Error && (err.name === 'TimeoutError' || err.name === 'AbortError');
    return { kind: 'failure', message, failure: { reason: timedOut ? 'timeout' : networkFailureReason(err) ?? 'network-error', message } };
  }
}

/** The catalog from the plugin's own `unity-tool-list` (used through the cloud). */
async function listToolsViaPlugin(options: ListToolsOptions): Promise<ListToolsResult> {
  const invoke = options.invoke ?? runTool;
  const answer = await invoke({
    toolName: TOOL_LIST_TOOL, url: options.baseUrl, ...(options.token ? { token: options.token } : {}),
    input: { includeDescription: true, includeInputs: 'InputsWithDescription', includeHints: true }, timeoutMs: options.timeoutMs ?? 30_000,
  });
  if (answer.kind === 'failure') return { kind: 'failure', message: answer.message, failure: answer };
  const records = parseToolRecords(readToolResponse(answer.data).text);
  if (records.length === 0) {
    const message = 'The editor answered unity-tool-list in an unknown format.';
    return { kind: 'failure', message, failure: { reason: 'unknown', message } };
  }
  return {
    kind: 'success',
    catalog: {
      tools: records.filter(r => r.visible).map(({ visible: _visible, ...t }) => t).sort((a, b) => a.name.localeCompare(b.name)),
      hidden: records.filter(r => !r.visible).map(r => r.name).sort(),
      readAt: new Date().toISOString(),
    },
  };
}

/** The first sentence of a description (at most `max` characters), for one-line listings. */
export function summary(description: string, max = 160): string {
  const flat = description.replace(/\s+/g, ' ').trim();
  const sentence = /^(.+?[.!?])(\s|$)/.exec(flat)?.[1] ?? flat;
  return sentence.length > max ? `${sentence.slice(0, max - 1)}…` : sentence;
}

/** `name*: type` for each input property (`*` = required). */
export function describeInputs(schema: Record<string, unknown>): string[] {
  const props = (schema.properties ?? {}) as Record<string, { type?: unknown; description?: string; enum?: unknown[] }>;
  const required = new Set((schema.required as string[] | undefined) ?? []);
  return Object.entries(props).map(([name, p]) => {
    const type = p.enum ? p.enum.map(v => JSON.stringify(v)).join('|') : Array.isArray(p.type) ? p.type.join('|') : String(p.type ?? 'any');
    return `${name}${required.has(name) ? '*' : ''}: ${type}${p.description ? ` — ${summary(p.description, 140)}` : ''}`;
  });
}
