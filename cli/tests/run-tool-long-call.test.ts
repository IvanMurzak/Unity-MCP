import { createServer, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { runTool } from '../src/lib/run-tool.js';

interface Dispatcher {
  dispatch(options: object, handler: object): boolean;
}
const slots = globalThis as unknown as Record<symbol, Dispatcher | undefined>;
const KEYS = [Symbol.for('undici.globalDispatcher.1'), Symbol.for('undici.globalDispatcher.2')];

/** Longer than the 100 ms limit below plus the one-second steps of undici's timers. */
const ANSWER_AFTER_MS = 3_000;

describe('a tool call longer than the time limits of Node\'s fetch', () => {
  let server: Server;
  let url: string;
  let saved: (Dispatcher | undefined)[];
  let dispatched: number;

  beforeEach(async () => {
    server = createServer((req, res) => {
      req.resume();
      const answer = () => res.end('{"status":"success"}');
      if (req.url?.endsWith('/slow-body')) res.writeHead(200).write(' ');
      if (!req.url?.endsWith('/never')) setTimeout(answer, ANSWER_AFTER_MS);
    });
    await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
    url = `http://127.0.0.1:${(server.address() as AddressInfo).port}`;
    await fetch('data:,'); // Node creates the global dispatcher with its first fetch

    // The 300 s limits as 100 ms, unless the request sets its own.
    dispatched = 0;
    saved = KEYS.map((key) => slots[key]);
    KEYS.forEach((key, i) => {
      const original = saved[i];
      if (!original) return;
      slots[key] = {
        dispatch: (options, handler) => {
          dispatched++;
          return original.dispatch({ headersTimeout: 100, bodyTimeout: 100, ...options }, handler);
        },
      };
    });
  });

  afterEach(async () => {
    KEYS.forEach((key, i) => {
      if (saved[i]) slots[key] = saved[i];
    });
    server.closeAllConnections();
    await new Promise<void>((resolve) => server.close(() => resolve()));
  });

  it('control: a plain fetch is cut off by them', async () => {
    const err = await fetch(`${url}/never`, { method: 'POST', body: '{}' }).then(() => undefined, (e: unknown) => e as Error);
    expect((err?.cause as { code?: string } | undefined)?.code).toBe('UND_ERR_HEADERS_TIMEOUT');
  }, 15_000);

  it('returns an answer with slow headers or a slow body, through the global dispatcher', async () => {
    const results = await Promise.all(['slow-headers', 'slow-body'].map((toolName) => runTool({ toolName, url, timeoutMs: 15_000 })));
    for (const result of results) expect(result).toMatchObject({ kind: 'success', data: { status: 'success' } });
    expect(dispatched).toBe(2);
  }, 20_000);

  it('still ends at its own timeout', async () => {
    const result = await runTool({ toolName: 'never', url, timeoutMs: 1_500 });
    expect(result).toMatchObject({ kind: 'failure', reason: 'timeout', message: 'Tool call timed out after 1500ms.' });
  }, 15_000);
});
