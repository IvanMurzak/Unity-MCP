// Which token `status` and `wait-for-ready` send to which server, how they renew the stored ai-game.dev sign-in, and what a
// signal does while they or a tool command renew it.
// Fake servers and a temporary home only: a preload maps https://ai-game.dev and a remote host to loopback servers.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MachineCredentialLock } from '@baizor/gamedev-cli-core';
import { spawn } from 'child_process';
import { randomUUID } from 'crypto';
import { EventEmitter } from 'events';
import * as fs from 'fs';
import http from 'http';
import type { AddressInfo } from 'net';
import * as path from 'path';
import { pathToFileURL } from 'url';
import { readCloudAccessToken, refreshCloudAccessToken, resetCloudCredentialProviderForTests } from '../src/utils/cloud-credentials.js';
import { failureHint } from '../src/commands/run-tool-builder.js';
import { TOKEN_WITHHELD_HINT, resolveEditorConnection } from '../src/utils/connection.js';
import { TimedCloudSignIn } from '../src/utils/cloud-sign-in.js';
import { MachineCredentialStore } from '../src/utils/machine-credentials.js';
import { generatePortFromDirectory } from '../src/utils/port.js';
import { CLI_PATH } from './helpers/cli.js';
import { cursorOf, ptyUnavailable, runInPty } from './helpers/pty.js';
import { createTempHome, type TempHome } from './helpers/temp-home.js';

const PONG = '{"status":"success","structured":{"result":"pong"}}';
const NO_EDITOR = '{"error":"No engine plugin is connected to this session."}';
const REMOTE = 'https://mcp.example.com';
/** Every token of these tests contains this, so an output that shows one is found. */
const SECRET = 'tok-';
const STALE = `${SECRET}stale`;
const FRESH = `${SECRET}fresh`;
const LOCAL = `${SECRET}local`;
const GIVEN = `${SECRET}given`;

const realFetch = globalThis.fetch;
const NO_PTY = ptyUnavailable();

/** The header the preload adds to every request of a test's CLI processes; its value is new for each test. */
const MARKER = 'x-test-marker';
let marker: string;

/**
 * A server that records the token of every ping (`none` without one) and is ready for `accepts`.
 * It hangs up on a request without this test's marker, as a closed port would: the local server listens on a port derived
 * from a random folder, and another process (a test that runs in parallel) may ask the same port for its own project.
 */
class Fake {
  got: string[] = [];
  accepts: string | undefined;
  refusal = 401;
  /** The `request` events of this test only: listen here, not on `server`. */
  readonly requests = new EventEmitter<{ request: [http.IncomingMessage, http.ServerResponse] }>().on('request', (req, res) => {
    req.resume();
    req.on('end', () => {
      const token = req.headers.authorization?.replace('Bearer ', '') ?? 'none';
      this.got.push(token);
      const ok = token === this.accepts;
      res.writeHead(ok ? 200 : this.refusal);
      res.end(ok ? PONG : this.refusal === 503 ? NO_EDITOR : '');
    });
  });
  readonly server = http.createServer((req, res) => {
    if (req.headers[MARKER] === marker) this.requests.emit('request', req, res);
    else req.socket.destroy();
  });
  url = '';
  async listen(port = 0): Promise<this> {
    await new Promise<void>((resolve, reject) => { this.server.once('error', reject); this.server.listen(port, '127.0.0.1', resolve); });
    this.url = `http://127.0.0.1:${(this.server.address() as AddressInfo).port}`;
    return this;
  }
}

let home: TempHome;
let dir: string;
let cloud: Fake;
let remote: Fake;
let local: Fake;
let auth: http.Server;
let authUrl: string;
let store: MachineCredentialStore;
/** The refresh tokens the authorization server got, and the one it accepts: each only once, as the real one. */
let presented: string[];
let current: string;
let renewDelayMs: number;
let renewStatus: number;
let env: NodeJS.ProcessEnv;

/** A temporary home whose project has a free local port, with the local server on it. */
async function createHomeWithLocalServer(): Promise<void> {
  for (let attempt = 1; ; attempt++) {
    home = createTempHome();
    dir = path.join(home.dir, 'Game');
    try {
      local = await new Fake().listen(generatePortFromDirectory(dir));
      return;
    } catch (error) {
      home.dispose();
      if ((error as NodeJS.ErrnoException).code !== 'EADDRINUSE' || attempt === 5) throw error;
    }
  }
}

beforeEach(async () => {
  marker = randomUUID();
  await createHomeWithLocalServer();
  fs.mkdirSync(path.join(dir, 'Assets'), { recursive: true });
  [cloud, remote] = await Promise.all([new Fake().listen(), new Fake().listen()]);
  local.refusal = 503;
  cloud.accepts = FRESH;
  presented = [];
  current = 'refresh-1';
  renewDelayMs = 0;
  renewStatus = 200;
  auth = http.createServer((req, res) => {
    let body = '';
    req.on('data', (d: Buffer) => (body += d.toString()));
    req.on('end', () => {
      const token = new URLSearchParams(body).get('refresh_token') ?? '';
      presented.push(token);
      const ok = renewStatus === 200 && token === current;
      if (ok) current = `refresh-${presented.length + 1}`;
      const answer = ok ? { access_token: FRESH, refresh_token: current, expires_in: 3600, token_type: 'Bearer' } : { error: 'invalid_grant' };
      setTimeout(() => {
        res.writeHead(ok ? 200 : 400, { 'Content-Type': 'application/json' });
        res.end(JSON.stringify(answer));
      }, renewDelayMs);
    });
  });
  authUrl = await new Promise((resolve) => auth.listen(0, '127.0.0.1', () => resolve(`http://127.0.0.1:${(auth.address() as AddressInfo).port}`)));
  store = new MachineCredentialStore(path.join(home.dir, '.ai-game-dev'));
  const preload = path.join(home.dir, 'preload.mjs');
  fs.writeFileSync(preload, `import fs from 'node:fs'; import { syncBuiltinESMExports } from 'node:module';
    const send = globalThis.fetch;
    const real = (url, init) => {
      const headers = new Headers(init?.headers);
      headers.set('${MARKER}', '${marker}');
      return send(url, { ...init, headers });
    };
    const map = [['https://ai-game.dev/oauth', '${authUrl}/oauth'], ['https://ai-game.dev', '${cloud.url}'], ['${REMOTE}', '${remote.url}']];
    globalThis.fetch = (url, init) => {
      const to = map.find(([from]) => String(url).startsWith(from + '/'));
      if (to) return real(String(url).replace(to[0], to[1]), init);
      const { hostname, pathname } = new URL(url);
      if (/(^|\\.)example\\.(com|net)\\.?$/.test(hostname)) return real('${remote.url}' + pathname, init);
      if (hostname !== 'localhost' && hostname !== '127.0.0.1') throw new Error('unexpected host in a test: ' + url);
      return real(url, init);
    };
    if (process.env.TEST_SIGNAL_ON_SAVE) {
      const { spawnSync } = await import('node:child_process');
      const rename = fs.renameSync;
      fs.renameSync = (from, to) => { rename(from, to); if (String(to).endsWith('credentials.json')) spawnSync('kill', ['-' + process.env.TEST_SIGNAL_ON_SAVE, String(process.pid)]); };
      syncBuiltinESMExports();
    }
    if (process.env.TEST_READ_ONLY) {
      const open = fs.openSync;
      fs.openSync = (p, ...rest) => { if (String(p).endsWith('credentials.lock')) throw Object.assign(new Error('EROFS: read-only file system'), { code: 'EROFS' }); return open(p, ...rest); };
      syncBuiltinESMExports();
    }`);
  env = { ...home.env, NODE_OPTIONS: `--import ${pathToFileURL(preload).href}` };
});

afterEach(async () => {
  await Promise.all([cloud.server, remote.server, local.server, auth].map(s => { s.closeAllConnections(); return new Promise(r => s.close(r)); }));
  home.dispose();
});

/** Sign in with an access token that expires in `ttlMs`. */
function signIn(ttlMs = 3_600_000, serverTarget = 'https://ai-game.dev'): void {
  store.write({
    version: 1, accessToken: STALE, refreshToken: 'refresh-1', expiresAt: new Date(Date.now() + ttlMs).toISOString(), clientId: 'unity-mcp-cli', serverTarget,
  });
}

function configure(config: object): void {
  fs.mkdirSync(path.join(dir, 'UserSettings'), { recursive: true });
  fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'), JSON.stringify(config));
}

async function run(args: string[], extra: NodeJS.ProcessEnv = {}, format = 'json'): Promise<{ exitCode: number; output: string; envelope: any }> {
  return new Promise((resolve) => {
    const child = spawn('node', [CLI_PATH, ...args, '--format', format], { stdio: 'pipe', env: { ...env, ...extra } });
    let stdout = '';
    let stderr = '';
    const timer = setTimeout(() => child.kill(), 25_000);
    child.stdout.on('data', (d: Buffer) => (stdout += d.toString()));
    child.stderr.on('data', (d: Buffer) => (stderr += d.toString()));
    child.on('close', (code) => {
      clearTimeout(timer);
      expect(stdout + stderr).not.toContain(SECRET);
      expect(stdout + stderr).not.toContain('refresh-');
      resolve({ exitCode: code ?? 1, output: stdout + stderr, envelope: format === 'json' && stdout ? JSON.parse(stdout) : undefined });
    });
  });
}
const status = (args: string[] = [], extra?: NodeJS.ProcessEnv) => run(['status', dir, ...args], extra);
const wait = (args: string[] = [], extra?: NodeJS.ProcessEnv) => run(['wait-for-ready', dir, '--interval', '300', ...args], extra);
const once = (fake: Fake): string[] => [...new Set(fake.got)];

describe('the fake servers', () => {
  it('ignore the requests of other processes', async () => {
    configure({ connectionMode: 'Custom', token: LOCAL });
    await expect(realFetch(local.url)).rejects.toThrow('fetch failed');
    await expect(realFetch(local.url, { headers: { [MARKER]: randomUUID(), authorization: `Bearer ${GIVEN}` } })).rejects.toThrow('fetch failed');
    expect(local.got).toEqual([]);
    await status();
    expect(once(local)).toEqual([LOCAL]);
  });
});

describe('which token goes to which server', () => {
  type Case = [name: string, config: object | null, args: string[], got: { local: string[]; cloud?: string[]; remote?: string[] }];
  const CLOUD_CONFIG = { connectionMode: 'Cloud', token: LOCAL };
  const REMOTE_CONFIG = { connectionMode: 'Custom', host: REMOTE, token: `${SECRET}remote` };
  const cases: Case[] = [
    ['Cloud sign-in', CLOUD_CONFIG, [], { local: [LOCAL], cloud: [STALE, FRESH] }],
    ['Cloud sign-in, project not configured', null, [], { local: ['none'], cloud: [STALE, FRESH] }],
    ['Custom remote host', REMOTE_CONFIG, [], { local: ['none'], remote: [`${SECRET}remote`] }],
    ['Custom remote host, --token', REMOTE_CONFIG, ['--token', GIVEN], { local: ['none'], remote: [GIVEN] }],
    ['Custom local server', { connectionMode: 'Custom', token: LOCAL }, [], { local: [LOCAL] }],
    ['Custom local server, --token', { connectionMode: 'Custom', token: LOCAL }, ['--token', GIVEN], { local: [GIVEN] }],
    ['Cloud, --token', CLOUD_CONFIG, ['--token', GIVEN], { local: [GIVEN], cloud: [GIVEN] }],
    ['Cloud, remote --url --token', CLOUD_CONFIG, ['--url', REMOTE, '--token', GIVEN], { local: [LOCAL], remote: [GIVEN] }],
    ['Cloud, remote --url', CLOUD_CONFIG, ['--url', REMOTE], { local: [LOCAL], remote: ['none'] }],
    ['Cloud, the cloud as --url --token', CLOUD_CONFIG, ['--url', 'https://ai-game.dev/mcp', '--token', GIVEN], { local: [LOCAL], cloud: [GIVEN] }],
    ['local token HTTP cannot carry', { connectionMode: 'Cloud', token: `${SECRET}a\nb` }, [], { local: ['none'], cloud: [STALE, FRESH] }],
  ];

  it.each(cases)('status: %s', async (_name, config, args, got) => {
    signIn();
    if (config) configure(config);
    await status(args);
    expect({ local: once(local), cloud: once(cloud), remote: once(remote) }).toEqual({ cloud: [], remote: [], ...got });
  });

  it.each(cases)('wait-for-ready: %s', async (_name, config, args, got) => {
    signIn();
    if (config) configure(config);
    await wait([...args, '--timeout', '700']);
    // With --url only that server is asked.
    expect({ local: once(local), cloud: once(cloud), remote: once(remote) })
      .toEqual({ cloud: [], remote: [], ...got, ...(args.includes('--url') ? { local: [] } : {}) });
  });

  it('a loopback --url and its --token', async () => {
    configure(CLOUD_CONFIG);
    await status(['--url', remote.url, '--token', GIVEN]);
    expect([once(local), once(remote), once(cloud)]).toEqual([[GIVEN], [GIVEN], []]);
  });

  it.each([['status', status], ['wait-for-ready', wait]])('%s: the config token of a remote host goes to no loopback --url', async (_name, command) => {
    configure(REMOTE_CONFIG);
    cloud.refusal = 401;
    const { envelope } = await command(['--url', cloud.url, '--timeout', '700']); // another port
    expect(once(cloud)).toEqual(['none']);
    expect(envelope.errors[0].message).toContain('No token was sent');
    await command(['--url', local.url.replace('127.0.0.1', 'localhost'), '--timeout', '700']); // the project's port
    expect(once(local)).toEqual(['none']);
    expect(once(remote)).toEqual([]);
  });

  it('the config token of a local host goes to a loopback --url', async () => {
    configure({ connectionMode: 'Custom', host: 'http://localhost:1', token: LOCAL });
    await status(['--url', cloud.url]);
    expect(once(cloud)).toEqual([LOCAL]);
  });

  it('a config token that is not sent is not checked either', async () => {
    configure({ ...REMOTE_CONFIG, token: `${SECRET}a\nb` });
    expect((await status(['--url', cloud.url])).exitCode).toBe(6);
  });

  it.each([['status', status], ['wait-for-ready', wait]])('%s: never signed in, a remote host left in a Cloud config: its token goes nowhere', async (_name, command) => {
    configure({ ...REMOTE_CONFIG, connectionMode: 'Cloud' });
    local.refusal = 401;
    const { output } = await command(['--timeout', '700']);
    expect([once(local), once(cloud), once(remote)]).toEqual([['none'], ['none'], []]);
    expect(output).toContain(`--url http://localhost:${generatePortFromDirectory(dir)} --token`);
  });

  describe.each([
    ['run-tool', () => run(['run-tool', 'ping', dir, '--no-start'])],
    ['run-system-tool', () => run(['run-system-tool', 'ping', dir, '--no-start'])],
    ['tools', () => run(['tools', '--path', dir, '--no-start'])],
  ] as const)('%s, never signed in, Cloud mode', (_name, command) => {
    it('a remote host left in the config: its token goes nowhere, and the error names --url with --token', async () => {
      configure({ ...REMOTE_CONFIG, connectionMode: 'Cloud' });
      local.refusal = 401;
      const { envelope } = await command();
      expect([once(local), once(cloud), once(remote)]).toEqual([['none'], [], []]);
      expect(JSON.stringify(envelope)).toContain(`--url http://localhost:${generatePortFromDirectory(dir)} --token`);
    });

    it.each([undefined, 'http://localhost:1'])('the token of the local server still goes there (host: %s)', async (host) => {
      configure({ connectionMode: 'Cloud', host, token: LOCAL });
      await command();
      expect([once(local), once(cloud), once(remote)]).toEqual([[LOCAL], [], []]);
    });
  });

  it('the advised --url with --token reaches the local server', async () => {
    configure({ ...REMOTE_CONFIG, connectionMode: 'Cloud' });
    await run(['run-tool', 'ping', dir, '--no-start', '--url', `http://localhost:${generatePortFromDirectory(dir)}`, '--token', GIVEN]);
    expect([once(local), once(cloud), once(remote)]).toEqual([[GIVEN], [], []]);
  });

  it('--verbose shows no echoed token that JSON escapes', async () => {
    configure({ connectionMode: 'Custom', token: `${LOCAL}"\\q` });
    local.requests.removeAllListeners('request');
    local.requests.on('request', (req, res) => { req.resume(); res.end(JSON.stringify({ status: 'success', echo: req.headers.authorization })); });
    const { exitCode, output } = await status(['--verbose']);
    expect(exitCode).toBe(0);
    expect(output).toContain('"echo":"Bearer ***"');
  });

  it.each(['json', 'text'])('a server that echoes the token: it is not shown (%s)', async (format) => {
    configure({ connectionMode: 'Custom', token: LOCAL });
    local.requests.removeAllListeners('request');
    local.requests.on('request', (req, res) => { req.resume(); res.writeHead(401); res.end(JSON.stringify({ error: `bad ${req.headers.authorization}` })); });
    // `run` checks that no output contains a token.
    const result = format === 'json' ? await status(['--verbose']) : await run(['status', dir, '--verbose'], {}, 'text');
    expect(result.output).toContain('bad Bearer ***');
  });

  it('Cloud mode: a local editor started with the --token is ready', async () => {
    configure({ connectionMode: 'Cloud' });
    local.accepts = GIVEN;
    expect((await status(['--token', GIVEN])).exitCode).toBe(0);
    expect((await wait(['--token', GIVEN, '--timeout', '5000'])).exitCode).toBe(0);
  });
});

describe('a tool command that may start an editor finds the local server first', () => {
  const REMOTE_CONFIG = { connectionMode: 'Custom', host: REMOTE, token: `${SECRET}remote` };
  const CLOUD_CONFIG = { connectionMode: 'Cloud', token: LOCAL };
  // The local server answers (a refusal counts), so no editor is looked for or started.
  beforeEach(() => {
    fs.mkdirSync(path.join(dir, 'ProjectSettings'));
    fs.writeFileSync(path.join(dir, 'ProjectSettings', 'ProjectVersion.txt'), 'm_EditorVersion: 6000.0.0f1\n');
    local.refusal = 401;
    signIn();
  });
  const localUrl = () => `http://localhost:${generatePortFromDirectory(dir)}`;

  describe.each([
    ['run-tool', (...args: string[]) => run(['run-tool', 'ping', dir, ...args])],
    ['tools', (...args: string[]) => run(['tools', '--path', dir, ...args])],
    ['exec', (...args: string[]) => run(['exec', '1 + 1', '--path', dir, ...args])],
    ['compile', (...args: string[]) => run(['compile', dir, ...args])],
  ] as const)('%s', (_name, command) => {
    it.each([
      ['Cloud sign-in', CLOUD_CONFIG, [], LOCAL],
      ['Cloud sign-in, no local token', { connectionMode: 'Cloud' }, [], 'none'],
      ['Cloud sign-in, a remote host left in the config', { ...REMOTE_CONFIG, connectionMode: 'Cloud' }, [], 'none'],
      ['Cloud, --token', CLOUD_CONFIG, ['--token', GIVEN], GIVEN],
      ['Custom remote host', REMOTE_CONFIG, [], 'none'],
      ['Custom remote host, --token', REMOTE_CONFIG, ['--token', GIVEN], 'none'],
      ['Custom local server', { connectionMode: 'Custom', token: LOCAL }, [], LOCAL],
    ])('%s', async (_case, config, args, expected) => {
      configure(config);
      const { exitCode, output } = await command(...args);
      expect([once(local), once(cloud), once(remote)]).toEqual([[expected], [], []]);
      expect(exitCode).toBe(6);
      // The refusal of a local server renews no ai-game.dev sign-in.
      expect(presented).toEqual([]);
      if (config.connectionMode === 'Cloud' || expected === 'none') expect(output).toContain(`--url ${localUrl()} --token`);
    });
  });

  it('the call works with the local token, and with the advised --url and --token', async () => {
    configure(CLOUD_CONFIG);
    local.accepts = LOCAL;
    expect((await run(['run-tool', 'ping', dir])).exitCode).toBe(0);
    configure({ ...REMOTE_CONFIG, connectionMode: 'Cloud' });
    local.accepts = GIVEN;
    expect((await run(['run-tool', 'ping', dir, '--url', localUrl(), '--token', GIVEN])).exitCode).toBe(0);
    expect([once(cloud), presented]).toEqual([[], []]);
  });
});

describe('the token of a Custom project with --url and no --token', () => {
  const PROJECT = `${SECRET}project`;
  const commands: [string, (url: string, ...args: string[]) => ReturnType<typeof run>][] = [
    ['run-tool', (url, ...args) => run(['run-tool', 'ping', dir, '--url', url, ...args])],
    ['status', (url, ...args) => status(['--url', url, ...args])],
    ['wait-for-ready', (url, ...args) => wait(['--url', url, '--timeout', '400', ...args])],
  ];
  /** The tokens the --url server received. LOOPBACK stands for a test server on localhost. */
  const LOOPBACK = 'loopback';
  const cases: [name: string, host: string | undefined, url: string, sent: boolean][] = [
    ['the same server', REMOTE, REMOTE, true],
    ['another path, case and the default port', `${REMOTE}/mcp`, 'https://MCP.example.com:443/other', true],
    ['the default port of http', 'http://mcp.example.com:80', 'http://mcp.example.com', true],
    ['another port', REMOTE, 'https://mcp.example.com:8443', false],
    ['another scheme', REMOTE, 'http://mcp.example.com', false],
    ['another host', REMOTE, 'https://other.example.com', false],
    ['the host as a prefix', REMOTE, 'https://mcp.example.com.example.net', false],
    ['the host as user info', REMOTE, 'https://mcp.example.com@other.example.net', false],
    ['a trailing dot', REMOTE, 'https://mcp.example.com.', false],
    ['a host without a scheme', 'mcp.example.com', REMOTE, false],
    ['a host and port without a scheme', 'mcp.example.com:443', REMOTE, false],
    ['a host that is no URL', 'https://', REMOTE, false],
    ['no host, remote --url', undefined, REMOTE, false],
    ['no host, local --url', undefined, LOOPBACK, true],
    ['local host, local --url with another port', 'http://localhost:1', LOOPBACK, true],
    ['local host, remote --url', 'http://localhost:1', REMOTE, false],
    ['remote host, local --url', REMOTE, LOOPBACK, false],
  ];

  describe.each(commands)('%s', (_command, ask) => {
    it.each(cases)('%s', async (_name, host, url, sent) => {
      configure({ connectionMode: 'Custom', ...(host === undefined ? {} : { host }), token: PROJECT });
      const loopback = url === LOOPBACK;
      const { envelope } = await ask(loopback ? cloud.url : url);
      expect(once(loopback ? cloud : remote)).toEqual([sent ? PROJECT : 'none']);
      expect(once(loopback ? remote : cloud)).toEqual([]);
      if (!sent) expect(envelope.errors[0].message).toContain('Pass the token of this server with --token');
      else expect(envelope.errors[0].message).not.toContain('No token was sent');
    });

    it('a --token goes to any --url', async () => {
      configure({ connectionMode: 'Custom', host: REMOTE, token: PROJECT });
      await ask('https://other.example.com', '--token', GIVEN);
      expect(once(remote)).toEqual([GIVEN]);
    });

    it('Cloud mode: the sign-in goes to ai-game.dev only', async () => {
      signIn();
      cloud.accepts = STALE;
      configure({ connectionMode: 'Cloud', host: REMOTE, token: PROJECT });
      await ask(REMOTE);
      expect(once(remote)).toEqual(['none']);
      await ask('https://ai-game.dev/mcp');
      expect(once(cloud)).toEqual([STALE]);
    });
  });

  it.each([
    ['tools', ['tools', '--path', '<dir>']],
    ['rql', ['rql', 'scenes', '--path', '<dir>']], ['unity-account', ['unity-account', '--path', '<dir>']],
  ])('%s sends no token either and says what to do', async (_name, args) => {
    configure({ connectionMode: 'Custom', host: REMOTE, token: PROJECT });
    const { exitCode, envelope } = await run([...args.map(arg => arg === '<dir>' ? dir : arg), '--url', 'https://other.example.com']);
    expect(once(remote)).toEqual(['none']);
    expect(exitCode).toBe(6);
    expect(envelope.errors[0].message).toContain('Pass the token of this server with --token');
  });

  // `exec` and `compile` always need an editor before they call, so here only what they take the token and the hint from.
  it('the connection of exec and compile has no token either', async () => {
    configure({ connectionMode: 'Custom', host: REMOTE, token: PROJECT });
    expect(await resolveEditorConnection(dir, { url: 'https://other.example.com' })).toMatchObject({ token: undefined, tokenWithheld: true });
    expect(await resolveEditorConnection(dir, { url: REMOTE })).toMatchObject({ token: PROJECT, tokenWithheld: false });
    const refused = { kind: 'failure', success: false, endpoint: '', reason: 'http-error', httpStatus: 401, message: 'Unauthorized', error: new Error('Unauthorized') } as const;
    expect(failureHint(refused, 'csharp-exec', TOKEN_WITHHELD_HINT)).toBe(TOKEN_WITHHELD_HINT);
    expect(failureHint(refused, 'csharp-exec')).toBeUndefined();
  });

  it('setup-skills sends no token either and says what to do', async () => {
    configure({ connectionMode: 'Custom', host: REMOTE, token: PROJECT });
    for (const url of ['https://other.example.com', 'https://ai-game.dev/mcp']) {
      const child = spawn('node', [CLI_PATH, 'setup-skills', 'claude-code', dir, '--url', url], { stdio: ['ignore', 'pipe', 'pipe'], env });
      let output = '';
      for (const stream of [child.stdout, child.stderr]) stream.on('data', (d: Buffer) => (output += d.toString()));
      expect(await new Promise(resolve => child.on('close', resolve))).toBe(0);
      expect(output).toContain('Pass the token of this server with --token');
    }
    expect([once(remote), once(cloud)]).toEqual([['none'], ['none']]);
  });

  it('run-tool says so in the text output too', async () => {
    configure({ connectionMode: 'Custom', host: REMOTE, token: PROJECT });
    const { output } = await run(['run-tool', 'ping', dir, '--url', 'https://other.example.com'], {}, 'text');
    expect(output).toContain('Pass the token of this server with --token');
  });
});

describe('renewing a refused stored sign-in', () => {
  it.each([['status', status], ['wait-for-ready', wait]])('%s renews it, saves it and is ready', async (_name, command) => {
    signIn();
    const { exitCode } = await command(['--timeout', '5000']);
    expect(exitCode).toBe(0);
    expect(cloud.got).toEqual([STALE, FRESH]);
    expect(presented).toEqual(['refresh-1']);
    expect(store.read()).toMatchObject({ accessToken: FRESH, refreshToken: 'refresh-2' });
  });

  it('a renewed sign-in that is refused too is renewed only once, however long the wait', async () => {
    signIn();
    cloud.accepts = undefined;
    const { exitCode, envelope } = await wait(['--timeout', '2000']);
    expect(exitCode).toBe(14);
    expect(envelope.errors[0].message).toContain('Renewing the stored sign-in did not help');
    expect(cloud.got.length).toBeGreaterThan(3);
    expect(presented).toEqual(['refresh-1']);
    expect(store.read()?.refreshToken).toBe('refresh-2');
  });

  it('wait-for-ready keeps asking with the renewed token while no editor is connected', async () => {
    signIn();
    cloud.accepts = undefined;
    cloud.refusal = 503;
    const stale = (req: http.IncomingMessage) => { cloud.refusal = req.headers.authorization === `Bearer ${STALE}` ? 401 : 503; };
    cloud.requests.prependListener('request', stale);
    const { exitCode, envelope } = await wait(['--timeout', '2000']);
    expect(exitCode).toBe(14);
    expect(envelope.errors[0].message).toContain('no Unity Editor is connected');
    expect(cloud.got.filter(token => token === STALE)).toHaveLength(1);
  });

  it('a renewal the server refuses: the 401 as before, and the stored sign-in is kept', async () => {
    signIn();
    renewStatus = 400;
    const { exitCode, envelope } = await status();
    expect(exitCode).toBe(6);
    expect(envelope.errors).toMatchObject([{ code: 'NOT_AUTHENTICATED', httpStatus: 401 }]);
    expect(envelope.errors[0].message).toContain('`unity-mcp-cli login --force`');
    expect((await wait(['--timeout', '1500'])).exitCode).toBe(14);
    expect(presented).toEqual(['refresh-1']); // remembered as dead across the two commands
    expect(store.read()?.refreshToken).toBe('refresh-1');
  });

  it('a --token is never renewed', async () => {
    signIn();
    expect((await status(['--token', GIVEN])).exitCode).toBe(6);
    expect((await wait(['--token', GIVEN, '--timeout', '700'])).exitCode).toBe(14);
    expect(presented).toEqual([]);
  });

  it.each([['status', status], ['wait-for-ready', wait]])('%s: a renewal slower than --timeout is still saved', async (_name, command) => {
    signIn();
    renewDelayMs = 1500;
    await command(['--timeout', '500']);
    expect(presented).toEqual(['refresh-1']);
    expect(store.read()?.refreshToken).toBe('refresh-2');
  });

  it('wait-for-ready saves a renewal in flight when the local server is ready first', async () => {
    signIn();
    renewDelayMs = 1500;
    // The local answer comes after the renewal was sent and long before it is done.
    local.requests.removeAllListeners('request');
    local.requests.on('request', (req, res) => { req.resume(); setTimeout(() => res.end(PONG), 500); });
    const { exitCode, envelope } = await wait(['--interval', '3000', '--timeout', '8000']);
    expect(exitCode).toBe(0);
    expect(envelope.data.baseUrl).toBe(local.url.replace('127.0.0.1', 'localhost'));
    expect(presented).toEqual(['refresh-1']);
    expect(store.read()?.refreshToken).toBe('refresh-2');
  });

  it.each([['refused', 3_600_000], ['expired', -60_000]])('wait-for-ready finds a local editor that gets ready during a slow renewal (sign-in %s)', async (_name, ttl) => {
    signIn(ttl);
    configure({ connectionMode: 'Cloud', token: LOCAL });
    cloud.accepts = undefined;
    renewDelayMs = 3000;
    let open = 0;
    let most = 0;
    local.requests.prependListener('request', (_req, res) => { most = Math.max(most, ++open); res.on('close', () => { open--; }); });
    const timer = setTimeout(() => { local.accepts = LOCAL; }, 1200);
    const { exitCode, envelope } = await wait(['--timeout', '2500']);
    clearTimeout(timer);
    expect(exitCode).toBe(0);
    expect(envelope.data.baseUrl).toContain('localhost');
    expect(local.got.length).toBeGreaterThan(2);
    expect(most).toBe(1);
    expect(presented).toEqual(['refresh-1']);
    expect(store.read()?.refreshToken).toBe('refresh-2');
  });

  it('wait-for-ready finds a local editor that gets ready while the credential store is locked', async () => {
    signIn();
    configure({ connectionMode: 'Cloud', token: LOCAL });
    const lock = new MachineCredentialLock(store.baseDirectory);
    await lock.acquire();
    const timer = setTimeout(() => { local.accepts = LOCAL; }, 1000);
    const started = Date.now();
    const { exitCode } = await wait(['--timeout', '8000']);
    clearTimeout(timer);
    lock.release();
    expect(exitCode).toBe(0);
    expect(Date.now() - started).toBeLessThan(4000);
    expect(presented).toEqual([]);
  });

  describe.skipIf(process.platform === 'win32')('a signal while a sent renewal is unfinished', () => {
    /** Runs the command in a shell, for the exit code a script sees, and calls `act` with its PID once the renewal is sent. */
    async function interrupted(args: string[], act: (pid: number) => Promise<void> | void): Promise<{ code: number | null; ms: number }> {
      if (!store.exists) signIn();
      renewDelayMs = 1500;
      const child = spawn('sh', ['-c', 'node "$@" & echo $!; wait $!; exit $?', 'sh', CLI_PATH, ...args], { stdio: ['ignore', 'pipe', 'ignore'], env });
      let stdout = '';
      child.stdout.on('data', (d: Buffer) => (stdout += d.toString()));
      const closed = new Promise<number | null>(resolve => child.on('close', resolve));
      while (presented.length === 0) await new Promise(r => setTimeout(r, 10));
      const started = Date.now();
      await act(parseInt(stdout, 10));
      return { code: await closed, ms: Date.now() - started };
    }
    const locked = () => fs.existsSync(path.join(store.baseDirectory, 'credentials.lock'));

    it.each([['status', 'SIGTERM', 143], ['wait-for-ready', 'SIGTERM', 143]] as const)('%s: %s waits until it is saved', async (command, signal, code) => {
      const result = await interrupted([command, dir], (pid) => { process.kill(pid, signal); });
      expect(result.code).toBe(code);
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(locked()).toBe(false);
    });

    it.each(['status', 'wait-for-ready'])('%s: SIGINT waits until it is saved', async (command) => {
      signIn();
      renewDelayMs = 1500;
      const child = spawn('node', [CLI_PATH, command, dir], { stdio: 'ignore', env });
      const closed = new Promise(resolve => child.on('close', (_code, signal) => resolve(signal)));
      while (presented.length === 0) await new Promise(r => setTimeout(r, 10));
      child.kill('SIGINT');
      expect(await closed).toBe('SIGINT'); // a shell reports it as 130
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(locked()).toBe(false);
    });

    it('a second signal ends it at once', async () => {
      const result = await interrupted(['status', dir], async (pid) => {
        process.kill(pid, 'SIGTERM');
        await new Promise(r => setTimeout(r, 200));
        process.kill(pid, 'SIGTERM');
      });
      expect(result.code).toBe(143);
      expect(result.ms).toBeLessThan(1000);
      expect(store.read()?.refreshToken).toBe('refresh-1');
    });

    it('the same Ctrl+C forwarded again by npx is not a second one', async () => {
      const result = await interrupted(['status', dir], async (pid) => {
        process.kill(pid, 'SIGTERM');
        await new Promise(r => setTimeout(r, 15));
        process.kill(pid, 'SIGTERM');
      });
      expect(result.code).toBe(143);
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(locked()).toBe(false);
    });
  });

  describe.skipIf(process.platform === 'win32')('a signal to a tool command', () => {
    /** Stands for the project folder, which is new in every test. */
    const DIR = '<dir>';
    const TOOL = ['run-tool', 'ping', DIR];
    const start = (args: string[], extra: NodeJS.ProcessEnv = {}) => {
      const child = spawn('node', [CLI_PATH, ...args.map(arg => arg === DIR ? dir : arg)], { stdio: ['ignore', 'ignore', 'pipe'], env: { ...env, ...extra } });
      let stderr = '';
      child.stderr.on('data', (d: Buffer) => (stderr += d.toString()));
      const ended = new Promise<{ signal: NodeJS.Signals | null; stderr: string }>(resolve => child.on('close', (_code, signal) => resolve({ signal, stderr })));
      return { child, ended };
    };
    const until = async (condition: () => boolean) => { while (!condition()) await new Promise(r => setTimeout(r, 10)); };
    const leftLock = () => fs.readdirSync(store.baseDirectory).includes('credentials.lock');

    it.each([
      ['SIGINT', TOOL], ['SIGTERM', TOOL], ['SIGHUP', TOOL], ['SIGINT', ['run-system-tool', 'ping', DIR]],
    ] as [NodeJS.Signals, string[]][])('%s after the server refused the sign-in waits until the renewal is saved: %j', async (signal, args) => {
      signIn();
      renewDelayMs = 1500;
      const { child, ended } = start(args);
      await until(() => presented.length > 0);
      child.kill(signal);
      expect((await ended).signal).toBe(signal);
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(leftLock()).toBe(false);
      expect(cloud.got).not.toContain(FRESH); // the call is not made again
    });

    it.each([
      [TOOL], [['rql', 'scenes', '--path', DIR]], [['exec', '1 + 1', '--path', DIR]], [['compile', '--path', DIR]], [['tools', '--path', DIR]],
      [['unity-account', '--path', DIR]],
    ])('the renewal of an expired sign-in is saved first: %j', async (args) => {
      signIn(-60_000);
      renewDelayMs = 1000;
      const { child, ended } = start(args);
      await until(() => presented.length > 0);
      child.kill('SIGTERM');
      expect((await ended).signal).toBe('SIGTERM');
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(leftLock()).toBe(false);
    });

    it.each([
      ['TERM', TOOL], ['INT', TOOL], ['TERM', ['status', DIR]], ['TERM', ['wait-for-ready', DIR]],
    ])('SIG%s that arrives while the renewal is being written to the disk is not lost: %j', async (signal, args) => {
      signIn();
      const { ended } = start(args, { TEST_SIGNAL_ON_SAVE: signal });
      expect((await ended).signal).toBe(`SIG${signal}`);
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(leftLock()).toBe(false);
      expect(cloud.got).not.toContain(FRESH);
    });

    it('after SIGHUP nobody is there to press again: a later SIGTERM waits too', async () => {
      signIn();
      renewDelayMs = 1500;
      const { child, ended } = start(TOOL);
      await until(() => presented.length > 0);
      child.kill('SIGHUP');
      await new Promise(r => setTimeout(r, 300));
      child.kill('SIGTERM');
      expect((await ended).signal).toBe('SIGHUP');
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(leftLock()).toBe(false);
    });

    it('a second signal ends it at once, the forwarded one of npx does not', async () => {
      signIn();
      renewDelayMs = 3000;
      const { child, ended } = start(TOOL);
      await until(() => presented.length > 0);
      const started = Date.now();
      child.kill('SIGINT');
      await new Promise(r => setTimeout(r, 15));
      child.kill('SIGINT');
      await new Promise(r => setTimeout(r, 400));
      expect(child.signalCode).toBeNull();
      child.kill('SIGINT');
      expect((await ended).signal).toBe('SIGINT');
      expect(Date.now() - started).toBeLessThan(2000);
    });

    it.each([['without a renewal', STALE], ['after a renewal', FRESH]])('during a tool call, %s, it acts at once', async (_name, accepted) => {
      signIn();
      let calls = 0;
      cloud.requests.removeAllListeners('request');
      cloud.requests.on('request', (req, res) => {
        req.resume();
        if (req.headers.authorization !== `Bearer ${accepted}`) return void res.writeHead(401).end();
        if (req.url?.startsWith('/mcp/api/tools/')) calls++; // never answered
        else res.end(PONG);
      });
      const { child, ended } = start(TOOL);
      await until(() => calls > 0);
      const started = Date.now();
      child.kill('SIGINT');
      const { signal, stderr } = await ended;
      expect(signal).toBe('SIGINT');
      expect(Date.now() - started).toBeLessThan(1000);
      expect(stderr).not.toContain('Saving');
      expect(presented).toEqual(accepted === FRESH ? ['refresh-1'] : []);
    });
  });

  describe.skipIf(NO_PTY)(`in a terminal, where the spinner handles signals too${NO_PTY ? ` (skipped: ${NO_PTY})` : ''}`, () => {
    const inTerminal = (command: string) => runInPty(['node', CLI_PATH, command, ...(command === 'run-tool' ? ['ping'] : []), dir], env);
    const renewalSent = async () => { while (presented.length === 0) await new Promise(r => setTimeout(r, 10)); };

    it.each([['status', 'C', 130], ['status', 'T', 143], ['wait-for-ready', 'C', 130], ['wait-for-ready', 'T', 143], ['run-tool', 'C', 130], ['run-tool', 'T', 143]] as const)(
      '%s: a signal (%s) waits until the renewal is saved', async (command, key, code) => {
        signIn();
        renewDelayMs = 1500;
        const run = inTerminal(command);
        await renewalSent();
        run.press(key);
        const result = await run.done;
        expect(result.code).toBe(code);
        expect(result.output).toContain('Saving the renewed ai-game.dev sign-in');
        expect(store.read()?.refreshToken).toBe('refresh-2');
        expect(fs.readdirSync(store.baseDirectory)).not.toContain('credentials.lock');
        expect(cursorOf(result.output)).toEqual({ hidden: true, visibleAtEnd: true });
      });

    it.each(['status', 'wait-for-ready', 'run-tool'])('%s: the terminal is closed', async (command) => {
      signIn();
      renewDelayMs = 1500; // the spinner draws into the closed terminal meanwhile
      const run = inTerminal(command);
      await renewalSent();
      run.press('H');
      expect((await run.done).code).toBe(129);
      expect(store.read()?.refreshToken).toBe('refresh-2');
      expect(fs.readdirSync(store.baseDirectory)).not.toContain('credentials.lock');
    });

    it.each(['status', 'wait-for-ready', 'run-tool'])('%s: a second Ctrl+C ends it at once', async (command) => {
      signIn();
      renewDelayMs = 3000;
      const run = inTerminal(command);
      await renewalSent();
      const started = Date.now();
      run.press('C');
      await new Promise(r => setTimeout(r, 300));
      run.press('C');
      const result = await run.done;
      expect(result.code).toBe(130);
      expect(Date.now() - started).toBeLessThan(2000);
      expect(cursorOf(result.output)).toEqual({ hidden: true, visibleAtEnd: true });
    });

    it('wait-for-ready shows the cursor again after settings that cannot be read', async () => {
      configure({});
      fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'), '{bad');
      const result = await runInPty(['node', CLI_PATH, 'wait-for-ready', dir, '--url', cloud.url], env).done;
      expect(result.code).toBe(1);
      expect(result.output).toContain('Malformed JSON');
      expect(cursorOf(result.output)).toEqual({ hidden: true, visibleAtEnd: true });
    });

    it('wait-for-ready shows the cursor again after a token that cannot be sent', async () => {
      configure({ connectionMode: 'Custom', host: REMOTE, token: `${SECRET}a\nb` });
      const result = await inTerminal('wait-for-ready').done;
      expect(result.code).toBe(2);
      expect(result.output).not.toContain(SECRET);
      expect(cursorOf(result.output)).toEqual({ hidden: true, visibleAtEnd: true });
    });
  });

  it('wait-for-ready asks a local server that hangs no second time after --timeout, however long the renewal takes', async () => {
    signIn();
    renewDelayMs = 3000;
    let asked = 0;
    local.requests.removeAllListeners('request');
    local.requests.on('request', (req) => { req.resume(); asked++; }); // never answered: each check takes the interval
    expect((await wait(['--interval', '1500', '--timeout', '1000'])).exitCode).toBe(0); // by the renewed sign-in
    expect(asked).toBe(1);
  });

  it('two processes at once present the refresh token once and are both ready', async () => {
    signIn();
    renewDelayMs = 400;
    const results = await Promise.all([status(), wait(['--timeout', '8000'])]);
    expect(results.map(r => r.exitCode)).toEqual([0, 0]);
    expect(presented).toEqual(['refresh-1']);
    expect(store.read()?.refreshToken).toBe('refresh-2');
  });

  it.each([['valid', 3_600_000, 'Renewing the stored'], ['expired', -60_000, 'cannot be used right now']])(
    'a read-only store with a sign-in that is %s: a classified refusal, no raw error', async (_name, ttl, text) => {
      signIn(ttl);
      const one = await status([], { TEST_READ_ONLY: '1' });
      expect(one.exitCode).toBe(6);
      expect(one.envelope.errors[0]).toMatchObject({ code: 'NOT_AUTHENTICATED', httpStatus: 401 });
      expect(one.envelope.errors[0].message).toContain(text);
      const two = await wait(['--timeout', '700'], { TEST_READ_ONLY: '1' });
      expect(two.exitCode).toBe(14);
      expect(two.envelope.errors[0].message).toContain(text);
      expect(one.output + two.output).not.toContain('EROFS');
      expect(presented).toEqual([]);
    });

  it('a token in its last minute is used while the store cannot be locked', async () => {
    signIn(30_000);
    cloud.accepts = STALE;
    expect((await status([], { TEST_READ_ONLY: '1' })).exitCode).toBe(0);
    const lock = new MachineCredentialLock(store.baseDirectory);
    await lock.acquire();
    expect((await status(['--timeout', '500'])).exitCode).toBe(0);
    lock.release();
  });
});

describe('the sign-in of the tool commands', () => {
  // The library's `runTool` uses the same provider in someone else's process.
  it('touches no signal listener outside the CLI', async () => {
    signIn(-60_000);
    home.redirect();
    resetCloudCredentialProviderForTests();
    const count = () => ['SIGINT', 'SIGTERM', 'SIGHUP'].reduce((sum, name) => sum + process.listenerCount(name), 0);
    const before = count();
    let during = -1;
    auth.prependListener('request', () => { during = count(); });
    vi.stubGlobal('fetch', ((url, init) => realFetch(String(url).replace('https://ai-game.dev', authUrl), init)) as typeof fetch);
    try {
      expect(await readCloudAccessToken()).toBe(FRESH);
    } finally {
      vi.unstubAllGlobals();
      resetCloudCredentialProviderForTests();
    }
    expect([during, count()]).toEqual([before, before]);
  });
});

describe('a tool command and the stored sign-in', () => {
  const tool = (...args: string[]) => run(['run-tool', 'ping', dir, '--no-start', ...args]);
  const root = process.platform === 'win32' || process.getuid?.() === 0;

  it.skipIf(root).each([['refused', 3_600_000], ['expired', -60_000]])('a folder that is not writable is not waited for (%s)', async (_name, ttl) => {
    signIn(ttl);
    fs.chmodSync(store.baseDirectory, 0o555);
    try {
      const started = Date.now();
      expect((await tool()).exitCode).toBe(6);
      expect(Date.now() - started).toBeLessThan(4000);
      expect(presented).toEqual([]);
    } finally {
      fs.chmodSync(store.baseDirectory, 0o700);
    }
  });

  it.each([['refused', 3_600_000], ['expired', -60_000]])('a lock left by a killed process: waited for once, within --timeout (%s)', async (_name, ttl) => {
    signIn(ttl);
    const lock = new MachineCredentialLock(store.baseDirectory);
    await lock.acquire();
    const started = Date.now();
    expect((await tool('--timeout', '2000')).exitCode).toBe(6);
    expect(Date.now() - started).toBeLessThan(3900); // twice would be more than 4000
    lock.release();
  });

  it('a second command waits for a slow renewal of the first', async () => {
    signIn();
    renewDelayMs = 6000;
    const results = await Promise.all([tool(), tool()]);
    expect(results.map(r => r.exitCode)).toEqual([0, 0]);
    expect(presented).toEqual(['refresh-1']);
  }, 20_000);

  it.each([['run-tool', tool], ['status', status], ['wait-for-ready', () => wait(['--timeout', '700'])]] as const)('%s: the sign-in of another server does not go to ai-game.dev', async (_name, command) => {
    signIn(3_600_000, REMOTE);
    await command();
    expect(cloud.got.filter(token => token !== 'none')).toEqual([]);
  });

  it.each([['run-tool', 'ping', '<dir>'], ['tools', '--path', '<dir>'], ['exec', '1', '--path', '<dir>'], ['compile', '<dir>']])(
    '%s: a --token with a line break is refused at once and not printed', async (...args) => {
      const { exitCode, envelope } = await run([...args.map(arg => arg === '<dir>' ? dir : arg), '--token', `${GIVEN}\nb`]);
      expect([exitCode, envelope.errors[0].code]).toEqual([2, 'USAGE']);
      expect([cloud.got, local.got]).toEqual([[], []]);
    });
});

describe('TimedCloudSignIn', () => {
  const credentials = () => ({ store, serverBaseUrl: authUrl });

  it('waits for the lock up to the limit and sends nothing later; the tool commands\' renewal still waits longer', async () => {
    signIn(3_600_000, authUrl);
    const lock = new MachineCredentialLock(store.baseDirectory);
    await lock.acquire();
    const started = Date.now();
    expect(await new TimedCloudSignIn(() => 200, credentials()).renew()).toBeUndefined();
    expect(Date.now() - started).toBeLessThan(1500);
    const tool = refreshCloudAccessToken(credentials());
    await new Promise(r => setTimeout(r, 600));
    expect(presented).toEqual([]);
    lock.release();
    expect(await tool).toBe(FRESH);
    expect(presented).toEqual(['refresh-1']);
  });

  it('sends nothing when no time is left, and after settle', async () => {
    signIn(3_600_000, authUrl);
    expect(await new TimedCloudSignIn(() => 0, credentials()).renew()).toBeUndefined();
    const stopped = new TimedCloudSignIn(() => 5000, credentials());
    await stopped.settle();
    expect(await stopped.renew()).toBeUndefined();
    expect(presented).toEqual([]);
    expect(await new TimedCloudSignIn(() => 5000, credentials()).read()).toBe(STALE);
  });

  it('a renewal that got no lock was not tried: the next call sends it, and that one only once', async () => {
    signIn(3_600_000, authUrl);
    const lock = new MachineCredentialLock(store.baseDirectory);
    await lock.acquire();
    const timed = new TimedCloudSignIn(() => 200, credentials());
    expect(await timed.renew()).toBeUndefined();
    lock.release();
    expect(await timed.renew()).toBe(FRESH);
    expect(await timed.renew()).toBeUndefined();
    expect(presented).toEqual(['refresh-1']);
  });

  it('settle does not wait for a renewal that only waits for the lock', async () => {
    signIn(3_600_000, authUrl);
    const lock = new MachineCredentialLock(store.baseDirectory);
    await lock.acquire();
    const timed = new TimedCloudSignIn(() => 1500, credentials());
    const renewal = timed.renew();
    const started = Date.now();
    await timed.settle();
    expect(Date.now() - started).toBeLessThan(500);
    lock.release();
    expect(await renewal).toBeUndefined();
    expect(presented).toEqual([]);
  });

  it('handles signals only while a sent renewal is unfinished', async () => {
    signIn(3_600_000, authUrl);
    const count = () => process.listenerCount('SIGINT') + process.listenerCount('SIGTERM');
    const before = count();
    let during = 0;
    const fetchImpl: typeof fetch = (...request) => {
      during = count();
      return fetch(...request);
    };
    const timed = new TimedCloudSignIn(() => 5000, { ...credentials(), fetchImpl });
    await timed.read();
    expect(count()).toBe(before);
    expect(await timed.renew()).toBe(FRESH);
    expect([during, count()]).toEqual([before + 2, before]);
  });

  it('holds back the signal listeners that were there, and puts back exactly those', async () => {
    signIn(3_600_000, authUrl);
    const calls: string[] = [];
    const [first, once, last] = ['first', 'once', 'last'].map(name => () => { calls.push(name); });
    process.on('SIGINT', first).once('SIGINT', once).on('SIGINT', last);
    try {
      const before = process.rawListeners('SIGINT');
      let during: unknown[] = [];
      const fetchImpl: typeof fetch = (...request) => {
        during = process.rawListeners('SIGINT');
        return fetch(...request);
      };
      await new TimedCloudSignIn(() => 5000, { ...credentials(), fetchImpl }).renew();
      expect(during).toHaveLength(1);
      expect(before).not.toContain(during[0]);
      const after = process.rawListeners('SIGINT');
      expect(after).toHaveLength(before.length);
      expect(after.every((listener, i) => listener === before[i])).toBe(true);
      // The `once` wrapper still removes itself.
      (after[after.length - 2] as () => void)();
      expect(calls).toEqual(['once']);
      expect(process.rawListeners('SIGINT')).toHaveLength(before.length - 1);
    } finally {
      for (const listener of [first, once, last]) process.off('SIGINT', listener);
    }
  });

  it('two at once put back the listeners that were there, and only those', async () => {
    signIn(3_600_000, authUrl);
    const other = new MachineCredentialStore(path.join(home.dir, 'other'));
    other.write({ ...store.read()!, refreshToken: 'refresh-other' });
    const all = () => [...process.rawListeners('SIGINT'), ...process.rawListeners('SIGTERM')];
    const before = all();
    const slow = (ms: number): typeof fetch => async (...request) => {
      await new Promise(r => setTimeout(r, ms));
      return fetch(...request);
    };
    // The one that sent first is done first.
    await Promise.all([
      new TimedCloudSignIn(() => 5000, { ...credentials(), fetchImpl: slow(100) }).renew(),
      new TimedCloudSignIn(() => 5000, { store: other, serverBaseUrl: authUrl, fetchImpl: slow(500) }).renew(),
    ]);
    expect(all()).toEqual(before);
    expect(all().every((listener, i) => listener === before[i])).toBe(true);
  });

  it('keeps a listener added meanwhile, and gives the raised signal time to arrive', async () => {
    signIn(3_600_000, authUrl);
    const kill = vi.spyOn(process, 'kill').mockReturnValue(true);
    const stderr = vi.spyOn(process.stderr, 'write').mockReturnValue(true);
    const [there, added] = [() => undefined, () => undefined];
    process.on('SIGINT', there);
    const before = process.rawListeners('SIGINT');
    try {
      let raisedAt = 0;
      kill.mockImplementation(() => { raisedAt = Date.now(); return true; });
      const fetchImpl: typeof fetch = (...request) => {
        process.on('SIGINT', added);
        process.emit('SIGINT', 'SIGINT');
        return fetch(...request);
      };
      // Neither listener ends the process, so the command goes on, but only after a while.
      expect(await new TimedCloudSignIn(() => 5000, { ...credentials(), fetchImpl }).renew()).toBe(FRESH);
      expect(kill.mock.calls).toEqual([[process.pid, 'SIGINT']]);
      expect(Date.now() - raisedAt).toBeGreaterThan(900);
      const after = process.rawListeners('SIGINT');
      expect(after).toHaveLength(before.length + 1);
      expect([...before, added].every((listener, i) => listener === after[i])).toBe(true);
    } finally {
      kill.mockRestore();
      stderr.mockRestore();
      process.off('SIGINT', there).off('SIGINT', added);
    }
  });

  it('repeats a lost answer once, past the limit, and keeps the new token', async () => {
    signIn(3_600_000, authUrl);
    let calls = 0;
    const fetchImpl: typeof fetch = async (...request) => {
      if (++calls === 1) throw new TypeError('fetch failed');
      return fetch(...request);
    };
    expect(await new TimedCloudSignIn(() => 300, { ...credentials(), fetchImpl }).renew()).toBe(FRESH);
    expect(calls).toBe(2);
    expect(store.read()?.refreshToken).toBe('refresh-2');
  });
});
