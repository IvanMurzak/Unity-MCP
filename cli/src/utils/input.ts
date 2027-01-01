import * as fs from 'fs';
import * as path from 'path';
import * as ui from './ui.js';
import { verbose } from './ui.js';
import { parseJsonStrict, JsonParseError } from '@baizor/gamedev-cli-core';
import { ExitCode } from './exit-codes.js';

/**
 * A `--timeout <ms>` style flag value as a positive integer, or null when it is not
 * written as one. Strict, like `parsePositiveIntFlag`: `5s`, `1.5`, `1e3` and `+5`
 * are usage errors, not 5, 1, 1000 and 5 — `parseInt` would silently truncate them
 * into a timeout the caller never asked for.
 */
export function parsePositiveIntFlagValue(raw: string): number | null {
  const trimmed = raw.trim();
  if (!/^\d+$/.test(trimmed)) return null;
  const parsed = Number(trimmed);
  return Number.isSafeInteger(parsed) && parsed > 0 ? parsed : null;
}

export interface InputOptions {
  input?: string;
  inputFile?: string;
  /** `key=value` pairs (`--arg`), merged over `--input`: a value that parses as JSON is taken as JSON, else as text. */
  arg?: string[];
}

/** Merge `key=value` pairs into a JSON object body. Exported for tests. */
export function mergeArgs(body: string, args: string[]): string {
  if (args.length === 0) return body;
  const parsed: unknown = JSON.parse(body);
  if (parsed === null || typeof parsed !== 'object' || Array.isArray(parsed)) {
    throw new Error('--arg needs the tool input to be a JSON object');
  }
  const merged = parsed as Record<string, unknown>;
  for (const pair of args) {
    const eq = pair.indexOf('=');
    if (eq <= 0) throw new Error(`--arg must be key=value (got: "${pair}")`);
    const value = pair.slice(eq + 1);
    let typed: unknown = value;
    try {
      typed = JSON.parse(value);
    } catch {
      // plain text
    }
    merged[pair.slice(0, eq)] = typed;
  }
  return JSON.stringify(merged);
}

/**
 * Parse tool input from --input, --input-file, or stdin.
 *
 * - `--input-file -` or `--input-file /dev/stdin` reads from stdin (cross-platform).
 * - `--input-file <path>` reads from a file.
 * - `--input <json>` parses inline JSON.
 * - Falls back to `{}` if nothing provided.
 */
export function parseInput(options: InputOptions): string {
  const body = parseInputBody(options);
  try {
    return mergeArgs(body, options.arg ?? []);
  } catch (err) {
    ui.error(err instanceof Error ? err.message : String(err));
    process.exit(ExitCode.Usage);
  }
}

function parseInputBody(options: InputOptions): string {
  if (options.inputFile) {
    const isStdin = options.inputFile === '-' || options.inputFile === '/dev/stdin';
    let content: string;

    if (isStdin) {
      verbose('Reading input from stdin...');
      try {
        content = fs.readFileSync(0, 'utf-8');
      } catch {
        ui.error('Failed to read from stdin.');
        process.exit(ExitCode.Usage);
      }
      if (!content.trim()) {
        ui.error('No input received from stdin.');
        process.exit(ExitCode.Usage);
      }
    } else {
      const filePath = path.resolve(options.inputFile);
      if (!fs.existsSync(filePath)) {
        ui.error(`Input file does not exist: ${filePath}`);
        process.exit(ExitCode.Usage);
      }
      content = fs.readFileSync(filePath, 'utf-8');
    }

    try {
      parseJsonStrict(content);
    } catch (err) {
      const source = isStdin ? 'stdin' : options.inputFile;
      if (err instanceof JsonParseError) {
        ui.error(`--input-file content from '${source}' must be valid JSON\n${err.message}`);
      } else {
        ui.error(`--input-file content from '${source}' must be valid JSON`);
      }
      process.exit(ExitCode.Usage);
    }

    return content;
  }

  if (options.input) {
    try {
      const result = parseJsonStrict(options.input);
      return result.raw;
    } catch (err) {
      if (err instanceof JsonParseError) {
        ui.error(`--input must be valid JSON\n${err.message}`);
      } else {
        ui.error('--input must be valid JSON');
      }
      process.exit(ExitCode.Usage);
    }
  }

  return '{}';
}
