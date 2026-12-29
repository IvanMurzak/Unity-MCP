// The account must accept the new Terms (HTTP 451, LEGAL_ACCEPTANCE_REQUIRED): each command prints the server's text and
// exits 4, without a renewal of the sign-in, a wait or a new editor. Passes with a cli-core that knows the code or not.
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { spawn } from 'child_process';
import * as fs from 'fs';
import http from 'http';
import type { AddressInfo } from 'net';
import * as path from 'path';
import { pathToFileURL } from 'url';
import { failureHint } from '../src/commands/run-tool-builder.js';
import { listTools } from '../src/lib/list-tools.js';
import { classifyToolFailure } from '../src/utils/legal-refusal.js';
import { MachineCredentialStore } from '../src/utils/machine-credentials.js';
import { CLI_PATH } from './helpers/cli.js';
import { createTempHome, type TempHome } from './helpers/temp-home.js';

const TOKEN = 'tok-stored';
const LINK = 'https://ai-game.dev/legal/accept';
// Longer than the 300 characters that the other states quote of a server's text.
const TEXT = `The Terms have changed. ${'An owner of the account must accept them. '.repeat(8)}Open ${LINK} (LEGAL_ACCEPTANCE_REQUIRED)`;
const BODY = JSON.stringify({ error: TEXT, code: 'LEGAL_ACCEPTANCE_REQUIRED', url: LINK });

let home: TempHome;
let dir: string;
let server: http.Server;
let url: string;
let requests: string[];
let body: string;
let env: NodeJS.ProcessEnv;
let credentials: string;

beforeEach(async () => {
  home = createTempHome();
  dir = path.join(home.dir, 'Game');
  for (const folder of ['Assets', 'ProjectSettings', 'UserSettings']) fs.mkdirSync(path.join(dir, folder), { recursive: true });
  // The CLI may start an editor for this project; there is none, so an attempt fails with another exit code.
  fs.writeFileSync(path.join(dir, 'ProjectSettings', 'ProjectVersion.txt'), 'm_EditorVersion: 1.2.3f4\n');
  fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'), JSON.stringify({ connectionMode: 'Cloud' }));
  requests = [];
  body = BODY;
  server = http.createServer((req, res) => {
    requests.push(req.url!);
    req.resume();
    req.on('end', () => {
      res.writeHead(451, { 'Content-Type': 'application/json' });
      res.end(body);
    });
  });
  url = await new Promise((resolve) => server.listen(0, '127.0.0.1', () => resolve(`http://127.0.0.1:${(server.address() as AddressInfo).port}`)));
  const store = new MachineCredentialStore(path.join(home.dir, '.ai-game-dev'));
  store.write({
    version: 1, accessToken: TOKEN, refreshToken: 'refresh-1', expiresAt: new Date(Date.now() + 3_600_000).toISOString(), clientId: 'unity-mcp-cli',
    serverTarget: 'https://ai-game.dev',
  });
  credentials = path.join(home.dir, '.ai-game-dev', 'credentials.json');
  const preload = path.join(home.dir, 'preload.mjs');
  fs.writeFileSync(preload, `const real = globalThis.fetch;
    globalThis.fetch = (url, init) => {
      const to = String(url).replace('https://ai-game.dev/', '${url}/');
      if (!/^http:\\/\\/(localhost|127\\.0\\.0\\.1):/.test(to)) throw new Error('unexpected host in a test: ' + url);
      return real(to, init);
    };`);
  env = { ...home.env, NODE_OPTIONS: `--import ${pathToFileURL(preload).href}` };
});

afterEach(async () => {
  server.closeAllConnections();
  await new Promise((r) => server.close(r));
  home.dispose();
});

function run(args: string[]): Promise<{ exitCode: number | null; stdout: string; output: string }> {
  return new Promise((resolve) => {
    const child = spawn('node', [CLI_PATH, ...args], { stdio: 'pipe', env });
    let stdout = '';
    let output = '';
    const timer = setTimeout(() => child.kill(), 25_000);
    child.stdin.end();
    child.stdout.on('data', (d: Buffer) => { stdout += d.toString(); output += d.toString(); });
    child.stderr.on('data', (d: Buffer) => (output += d.toString()));
    child.on('close', (exitCode) => {
      clearTimeout(timer);
      resolve({ exitCode, stdout, output });
    });
  });
}

const COMMANDS: [string, (project: string) => string[]][] = [
  ['run-tool', (p) => ['run-tool', 'rql-query', p]],
  ['run-system-tool', (p) => ['run-system-tool', 'ping', p]],
  ['rql', (p) => ['rql', 'scenes', '--path', p]],
  ['exec', (p) => ['exec', '1 + 1', '--path', p]],
  ['compile', (p) => ['compile', p]],
  ['tools', (p) => ['tools', '--path', p]],
  ['status', (p) => ['status', p]],
  ['wait-for-ready', (p) => ['wait-for-ready', p, '--timeout', '20000']],
];

describe('Cloud mode, signed in, new Terms not accepted', () => {
  it.each(COMMANDS)('%s: the text of the server, exit 4, no renewal, no wait', async (_name, args) => {
    const before = fs.readFileSync(credentials);
    const started = Date.now();
    const [text, json] = await Promise.all([run(args(dir)), run([...args(dir), '--format', 'json'])]);

    expect(text.exitCode).toBe(4);
    expect(text.output).toContain(TEXT);
    expect(text.output).not.toMatch(/\blogin\b/);
    expect(json.exitCode).toBe(4);
    expect(JSON.parse(json.stdout).errors).toEqual([{ code: 'LEGAL_ACCEPTANCE_REQUIRED', message: TEXT, httpStatus: 451 }]);

    expect(requests.filter((r) => !r.startsWith('/mcp/'))).toEqual([]);
    expect(fs.readFileSync(credentials)).toEqual(before);
    expect(Date.now() - started).toBeLessThan(15_000);
  }, 30_000);

  it('status and wait-for-ready name the state', async () => {
    for (const args of [['status', dir], ['wait-for-ready', dir]]) {
      const { servers } = JSON.parse((await run([...args, '--format', 'json'])).stdout).data;
      expect(servers).toContainEqual(expect.objectContaining({ kind: 'config', reachable: true, state: 'legal-acceptance-required', httpStatus: 451 }));
    }
  }, 30_000);

  it('run-tool --raw prints the body of the answer', async () => {
    expect(await run(['run-tool', 'rql-query', dir, '--raw'])).toMatchObject({ exitCode: 4, stdout: BODY });
  }, 30_000);

  it('tools does not show the saved list instead', async () => {
    fs.mkdirSync(path.join(dir, '.ai-game-dev'));
    fs.writeFileSync(path.join(dir, '.ai-game-dev', 'tools.json'), JSON.stringify({ tools: [], hidden: [], readAt: 'before' }));
    expect(await run(['tools', '--path', dir])).toMatchObject({ exitCode: 4, stdout: '' });
  }, 30_000);

  it('setup-skills writes the CLI skill and passes the text on', async () => {
    const { exitCode, output } = await run(['setup-skills', 'claude-code', dir]);
    expect(exitCode).toBe(0);
    expect(output).toContain(TEXT);
    expect(output).toContain('Only the CLI skill was written.');
    expect(output).not.toMatch(/token|\blogin\b/i);
  }, 30_000);

  it('the token is not shown when the server echoes it', async () => {
    body = JSON.stringify({ error: `${TOKEN} refused (LEGAL_ACCEPTANCE_REQUIRED)` });
    for (const args of [['status', dir], ['wait-for-ready', dir], ['tools', '--path', dir], ['compile', dir], ['setup-skills', 'claude-code', dir]]) {
      const { output } = await run(args);
      expect(output).toContain('*** refused (LEGAL_ACCEPTANCE_REQUIRED)');
      expect(output).not.toContain(TOKEN);
    }
  }, 60_000);

  it('any other 451 is an ordinary error', async () => {
    body = JSON.stringify({ error: 'Not available in your country' });
    expect((await run(['run-tool', 'rql-query', dir])).exitCode).toBe(2);
    expect(JSON.parse((await run(['status', dir, '--format', 'json'])).stdout).errors[0]).toMatchObject({ code: 'SERVER_ERROR', httpStatus: 451 });
  }, 30_000);
});

describe('the refusal', () => {
  const failure = (httpStatus: number, error: string) =>
    ({ kind: 'failure', success: false, endpoint: 'e', reason: 'http-error', httpStatus, message: 'm', data: { error } }) as const;

  it('is a 451 with the code in the text of the server, and has no hint', () => {
    expect(classifyToolFailure(failure(451, TEXT))).toEqual({ exitCode: 4, code: 'LEGAL_ACCEPTANCE_REQUIRED', httpStatus: 451 });
    expect(failureHint(failure(451, TEXT), 'rql-query', 'sign in again')).toBeUndefined();
    expect(classifyToolFailure(failure(451, 'other'))).toEqual({ exitCode: 2, code: 'USAGE', httpStatus: 451 });
    expect(classifyToolFailure(failure(401, TEXT))).toEqual({ exitCode: 6, code: 'NOT_AUTHENTICATED', httpStatus: 401 });
  });

  it.each([['initialize', 1], ['tools/list', 3]])('of a local server at MCP %s', async (_method, refusedAt) => {
    let calls = 0;
    const fetchImpl = (async () => (++calls >= refusedAt ? new Response(BODY, { status: 451 }) : new Response('{"result":{}}'))) as typeof fetch;
    const result = await listTools({ baseUrl: 'http://localhost:1', fetchImpl });
    expect(result).toMatchObject({ kind: 'failure', message: TEXT });
    expect(classifyToolFailure((result as Extract<typeof result, { kind: 'failure' }>).failure).code).toBe('LEGAL_ACCEPTANCE_REQUIRED');
  });
});
