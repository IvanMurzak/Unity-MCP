import { describe, it, expect, beforeAll, afterAll, beforeEach, afterEach, vi } from 'vitest';
import * as fs from 'fs';
import * as path from 'path';
import http from 'http';
import type { AddressInfo } from 'net';
import { spawn } from 'child_process';
import { pathToFileURL } from 'url';
import { MachineCredentialLock } from '@baizor/gamedev-cli-core';
import { cloudTokenWithin, refreshCloudAccessToken, settleCloudTokens } from '../src/utils/cloud-credentials.js';
import { MachineCredentialStore } from '../src/utils/machine-credentials.js';
import { createProber, describeProbeFailure as describeFailure, probe, probeServerData, probeTargets, type ProbeFailure } from '../src/utils/probe.js';
import { CLOUD_SERVER_URL } from '../src/utils/config.js';
import { SIGNED_IN_BUT_UNUSABLE_MESSAGE } from '../src/utils/connection.js';
import { generatePortFromDirectory } from '../src/utils/port.js';
import { CLI_PATH } from './helpers/cli.js';
import { closedPort } from './helpers/closed-port.js';
import { createTempHome, type TempHome } from './helpers/temp-home.js';

const NO_EDITOR = 'No engine plugin is connected to this session, so the request was not sent. Open the project in its engine editor.';
const PONG = '{"status":"success","structured":{"result":"pong"}}';
const WINDOW = { commandLine: '/opt/Unity/Editor/Unity -projectPath /p' };
const BATCH = { commandLine: '/opt/Unity/Editor/Unity -batchmode -projectPath /p' };
const CUSTOM = { localFallback: false, overrideUrl: undefined };
/** The advice for the temp home, made a Unity project, or for `projectPath`. */
const describeProbeFailure = (
  failed: ProbeFailure, conn: Parameters<typeof describeFailure>[1], proc: { commandLine: string } | null, projectPath = home.dir,
): ReturnType<typeof describeFailure> => describeFailure(failed, conn, proc, projectPath);
const json = (error: string): string => JSON.stringify({ error });

/** What the stub answers next. */
let answer: [status: number, body: string] = [200, '{}'];
let server: http.Server;
let url: string;
let deadUrl: string;
let home: TempHome;

const listen = (s: http.Server, port = 0): Promise<string> => new Promise((resolve, reject) => {
  s.once('error', reject);
  s.listen(port, '127.0.0.1', () => resolve(`http://127.0.0.1:${(s.address() as AddressInfo).port}`));
});
const stub = (reply: () => [number, string]): http.Server => http.createServer((req, res) => {
  req.resume();
  req.on('end', () => {
    const [status, body] = reply();
    res.writeHead(status);
    res.end(body);
  });
});

beforeAll(async () => {
  home = createTempHome();
  for (const dir of ['Assets', 'ProjectSettings']) fs.mkdirSync(path.join(home.dir, dir));
  fs.writeFileSync(path.join(home.dir, 'ProjectSettings', 'ProjectVersion.txt'), 'm_EditorVersion: 6000.3.27f1\n');
  server = stub(() => answer);
  url = await listen(server);
  deadUrl = `http://127.0.0.1:${await closedPort()}`;
});

afterAll(async () => {
  await new Promise((r) => server.close(r));
  home.dispose();
});

async function failure(status: number, body: string): Promise<ProbeFailure> {
  answer = [status, body];
  return failureAt(url);
}

async function failureAt(target: string, timeoutMs = 5000): Promise<ProbeFailure> {
  const result = await probe({ url: target, token: undefined }, timeoutMs);
  if (result.ok) throw new Error('expected a failure');
  return result;
}

/** A Custom-mode project of the temp home whose connection is `host`. */
function project(name: string, config: object): string {
  const dir = path.join(home.dir, name);
  fs.mkdirSync(path.join(dir, 'Assets'), { recursive: true });
  fs.mkdirSync(path.join(dir, 'UserSettings'));
  fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'), JSON.stringify(config));
  return dir;
}

function runCli(args: string[], env: NodeJS.ProcessEnv = home.env): Promise<{ stdout: string; stderr: string; exitCode: number }> {
  return new Promise((resolve) => {
    const child = spawn('node', [CLI_PATH, ...args], { stdio: 'pipe', env });
    let stdout = '';
    let stderr = '';
    const timer = setTimeout(() => child.kill(), 25_000);
    child.stdout.on('data', (d: Buffer) => (stdout += d.toString()));
    child.stderr.on('data', (d: Buffer) => (stderr += d.toString()));
    child.on('close', (code) => {
      clearTimeout(timer);
      resolve({ stdout, stderr, exitCode: code ?? 1 });
    });
  });
}

describe('probe: why the ping failed', () => {
  it('a ping answer is ready', async () => {
    answer = [200, PONG];
    expect(await probe({ url, token: 't' }, 5000)).toMatchObject({ ok: true, baseUrl: url });
  });

  it.each([
    [503, json(NO_EDITOR)],
    [503, json('No game engine is connected for your account. To set up: call enroll_engine_plugin.')],
    [503, json('The engine for this project is not connected — open the project in your editor.')],
    [500, json('No connected clients')],
    [503, NO_EDITOR],
  ])('HTTP %i %s: no editor', async (status, body) => {
    expect(await failure(status, body)).toMatchObject({ state: 'no-editor', httpStatus: status });
  });

  it.each([
    ['an empty body', 503, ''],
    ['a proxy page', 503, '<html><body>No engine plugin is connected</body></html>'],
    ['an overloaded server', 503, json('Too many requests in flight.')],
    ['a bad gateway', 502, 'Bad Gateway'],
    ['a plugin lost after the send', 502, json('The connection to the plugin was lost.')],
    ['another web server', 404, 'Not Found'],
  ])('%s is a server error, not a missing editor', async (_name, status, body) => {
    expect(await failure(status, body)).toMatchObject({ state: 'server-error', reason: `HTTP ${status}` });
  });

  it.each([401, 403])('HTTP %i: sign-in refused', async (status) => {
    expect((await failure(status, '')).state).toBe('sign-in-refused');
  });

  it.each([['a web page', '<html></html>'], ['an empty body', ''], ['an error status', '{"status":"error"}'], ['another API', json('no such route')], ['an empty object', '{}'], ['null', 'null']])(
    'HTTP 200 with %s is not a connected editor', async (_name, body) => {
      expect(await failure(200, body)).toMatchObject({ state: 'server-error', httpStatus: 200 });
    });

  it('a body that never comes: the server answered', async () => {
    const stalled = http.createServer((_req, res) => { res.writeHead(503, { 'Content-Length': '10' }); res.write('{'); });
    try {
      expect(await failureAt(await listen(stalled), 500)).toMatchObject({ state: 'server-error', reason: 'HTTP 503, timed out', httpStatus: 503 });
    } finally {
      stalled.closeAllConnections();
      await new Promise((r) => stalled.close(r));
    }
  });

  it('nothing answers: unreachable', async () => {
    expect(await failureAt(deadUrl)).toMatchObject({ state: 'unreachable', reason: 'connection refused' });
    const silent = http.createServer(() => undefined);
    try {
      expect(await failureAt(await listen(silent), 200)).toMatchObject({ state: 'unreachable', reason: 'timed out' });
    } finally {
      silent.closeAllConnections();
      await new Promise((r) => silent.close(r));
    }
  });
});

describe('probeTargets', () => {
  const local = `http://localhost:${generatePortFromDirectory('/proj')}`;

  it('lists the local server, then the one of the connection when it is another', () => {
    expect(probeTargets('/proj', { url: local, token: 't', localFallback: false })).toEqual([{ kind: 'local', url: local, token: 't' }]);
    expect(probeTargets('/proj', { url: 'http://127.0.0.1:1', token: 't', localFallback: false }))
      .toEqual([{ kind: 'local', url: local, token: 't' }, { kind: 'config', url: 'http://127.0.0.1:1', token: 't' }]);
  });

  it('sends the token of a remote server or the cloud sign-in to that server only', () => {
    const sent = (dir: string, url: string, options = {}): (string | undefined)[] =>
      probeTargets(dir, { url, token: 'remote', localFallback: false }, options).map(t => t.token);
    const remote = 'https://mcp.example.com';
    const cloud = project('Cloud', { connectionMode: 'Cloud', token: 'local-tok' });
    expect(sent(cloud, CLOUD_SERVER_URL)).toEqual(['local-tok', 'remote']);
    expect(sent(cloud, remote, { url: remote, token: 'remote' })).toEqual(['local-tok', 'remote']);
    expect(sent('/proj', CLOUD_SERVER_URL)).toEqual([undefined, 'remote']);
    // The config's token is the remote host's own.
    expect(sent(project('Remote', { connectionMode: 'Custom', host: remote, token: 'remote' }), remote)).toEqual([undefined, 'remote']);
    // A token fetch would quote in its error is not sent at all.
    expect(sent(project('Bad', { connectionMode: 'Cloud', token: 'a\nb' }), CLOUD_SERVER_URL)).toEqual([undefined, 'remote']);
    // --token alone names no server: a local editor started with it must stay ready.
    expect(sent(cloud, CLOUD_SERVER_URL, { token: 'remote' })).toEqual(['remote', 'remote']);
  });

  it('never sends the local token to ai-game.dev', () => {
    expect(probeTargets('/proj', { url: local, token: 'local-tok', localFallback: true }))
      .toEqual([{ kind: 'local', url: local, token: 'local-tok' }, { kind: 'config', url: CLOUD_SERVER_URL, token: undefined }]);
  });
});

describe('createProber', () => {
  let secured: http.Server;
  let auth: http.Server;
  let conn: { url: string; tokenFromCloudStore: boolean };
  let asked: (string | undefined)[] = [];
  let renewals = 0;
  let renew: (res: http.ServerResponse) => void;
  let credentials: { store: MachineCredentialStore; serverBaseUrl: string };
  const target = () => ({ kind: 'config', url: conn.url, token: 'stale' }) as const;
  const grant = (token: string) => (res: http.ServerResponse): void => {
    res.setHeader('Content-Type', 'application/json');
    res.end(JSON.stringify({ access_token: token, refresh_token: 'rotated', expires_in: 3600, token_type: 'Bearer' }));
  };
  const stored = () => credentials.store.read();

  beforeEach(async () => {
    asked = [];
    renewals = 0;
    renew = grant('fresh');
    secured = http.createServer((req, res) => {
      asked.push(req.headers.authorization);
      const ok = req.headers.authorization === 'Bearer fresh';
      res.writeHead(ok ? 200 : 401);
      res.end(ok ? PONG : '');
    });
    auth = http.createServer((req, res) => {
      req.resume();
      req.on('end', () => { renewals++; renew(res); });
    });
    conn = { url: await listen(secured), tokenFromCloudStore: true };
    const serverBaseUrl = await listen(auth);
    const store = new MachineCredentialStore(fs.mkdtempSync(path.join(home.dir, 'store-')));
    store.write({
      version: 1, accessToken: 'stale', refreshToken: 'first', expiresAt: new Date(Date.now() + 3_600_000).toISOString(),
      clientId: 'unity-mcp-cli', serverTarget: serverBaseUrl,
    });
    credentials = { store, serverBaseUrl };
  });

  afterEach(async () => {
    for (const s of [secured, auth]) {
      s.closeAllConnections();
      await new Promise((r) => s.close(r));
    }
  });

  it('renews a stored sign-in on a 401 and asks again', async () => {
    expect(await createProber(5000, () => 5000, credentials)(target(), conn)).toMatchObject({ ok: true });
    expect(asked).toEqual(['Bearer stale', 'Bearer fresh']);
    expect(stored()?.refreshToken).toBe('rotated');
  });

  it('renews once, and only the sign-in of the connection', async () => {
    renew = grant('still-refused');
    const probeIt = createProber(5000, () => 5000, credentials);
    for (let i = 0; i < 3; i++) expect(await probeIt(target(), conn)).toMatchObject({ state: 'sign-in-refused' });
    expect(renewals).toBe(1);
    for (const other of [{ ...conn, tokenFromCloudStore: false }, { ...conn, url: 'https://elsewhere' }]) {
      expect(await createProber(5000, () => 5000, credentials)(target(), other)).toMatchObject({ state: 'sign-in-refused' });
    }
    expect(renewals).toBe(1);
  });

  it('a credential store that throws leaves the 401', async () => {
    const file = path.join(home.dir, 'a-file');
    fs.writeFileSync(file, '');
    // ENOTDIR from the lock: not one of the errors cli-core knows.
    credentials.store = Object.create(credentials.store, { baseDirectory: { value: path.join(file, 'dir') } });
    await expect(refreshCloudAccessToken(credentials)).rejects.toThrow('ENOTDIR');
    expect(await createProber(5000, () => 5000, credentials)(target(), conn)).toMatchObject({ state: 'sign-in-refused', httpStatus: 401 });
  });

  it('a store locked by another process: the 401 at the time limit, and nothing is sent afterwards', async () => {
    const lock = new MachineCredentialLock(credentials.store.baseDirectory);
    await lock.acquire();
    const started = Date.now();
    expect(await createProber(5000, () => 200, credentials)(target(), conn)).toMatchObject({ state: 'sign-in-refused' });
    expect(Date.now() - started).toBeLessThan(2000);
    lock.release();
    await new Promise((r) => setTimeout(r, 1200)); // the abandoned call gets the lock now
    expect(renewals).toBe(0);
    expect(stored()?.refreshToken).toBe('first');
  });

  it('a renewal already sent is saved, past the time limit', async () => {
    renew = (res) => void setTimeout(() => grant('fresh')(res), 800);
    expect(await createProber(5000, () => 100, credentials)(target(), conn)).toMatchObject({ ok: true });
    expect(stored()?.refreshToken).toBe('rotated');
  });

  it('settleCloudTokens waits for a renewal that was sent, not for one that was not', async () => {
    renew = (res) => void setTimeout(() => grant('fresh')(res), 500);
    const sent = cloudTokenWithin(refreshCloudAccessToken, 60_000, credentials);
    await vi.waitFor(() => expect(renewals).toBe(1));
    await settleCloudTokens();
    expect(stored()?.refreshToken).toBe('rotated');
    expect(await sent).toBe('fresh');

    const lock = new MachineCredentialLock(credentials.store.baseDirectory);
    await lock.acquire();
    const waiting = cloudTokenWithin(refreshCloudAccessToken, 60_000, credentials);
    await settleCloudTokens();
    expect(await waiting).toBeUndefined();
    lock.release();
  });

  it('a server that never answers a renewal is left after the settle time', async () => {
    renew = () => undefined;
    const started = Date.now();
    expect(await cloudTokenWithin(refreshCloudAccessToken, 100, credentials, 300)).toBeUndefined();
    expect(Date.now() - started).toBeLessThan(3000);
  });
});

describe('describeProbeFailure', () => {
  it('a refused sign-in: the login command only for ai-game.dev', async () => {
    const refused = await failure(401, json('invalid_token'));
    const custom = describeProbeFailure(refused, CUSTOM, null);
    expect(custom).toMatchObject({ exitCode: 6, error: { code: 'NOT_AUTHENTICATED', httpStatus: 401 } });
    expect(custom.error.message).toContain('HTTP 401: invalid_token');
    expect(custom.error.message).toContain('--token');
    expect(custom.error.message).not.toContain('login');
    const cloud = { ...refused, baseUrl: CLOUD_SERVER_URL };
    expect(describeProbeFailure(cloud, CUSTOM, null).error.message).toContain('`unity-mcp-cli login --force`');
    expect(describeProbeFailure(cloud, { ...CUSTOM, signInRequired: SIGNED_IN_BUT_UNUSABLE_MESSAGE }, null).error.message)
      .toContain(SIGNED_IN_BUT_UNUSABLE_MESSAGE);
    expect(SIGNED_IN_BUT_UNUSABLE_MESSAGE).toContain('`unity-mcp-cli login --force`');
  });

  it('quotes the server text, never an HTML page', async () => {
    expect(describeProbeFailure(await failure(503, json('Reloading\r\nC#')), CUSTOM, null).error.message).toContain('(HTTP 503: Reloading C#)');
    expect(describeProbeFailure(await failure(503, '<html>x</html>'), CUSTOM, null).error.message).toContain('(HTTP 503)');
  });

  it('suggests a retry for a busy server and a URL check otherwise', async () => {
    expect(describeProbeFailure(await failure(503, ''), CUSTOM, null).error.message).toContain('try again');
    expect(describeProbeFailure(await failure(404, ''), CUSTOM, null).error.message).toContain('Check that this is the URL');
  });

  it('no editor: says whether Unity runs with the project', async () => {
    const noEditor = await failure(503, json(NO_EDITOR));
    const message = (proc: { commandLine: string } | null): string => describeProbeFailure(noEditor, CUSTOM, proc).error.message;
    expect(message(null)).toContain('Unity is not running with this project. Open it with `unity-mcp-cli open "' + home.dir + '" --keep-connected`');
    expect(message(WINDOW)).toContain('Unity is running with this project: check in Window > AI Game Dev');
    expect(message(BATCH)).toContain('batch mode');
  });

  it('nothing answers: how this server is started', async () => {
    const dead = await failureAt(deadUrl);
    const message = (conn: Parameters<typeof describeProbeFailure>[1], proc: { commandLine: string } | null = null, failed = dead): string =>
      describeProbeFailure(failed, conn, proc).error.message;
    expect(message(CUSTOM)).toContain(`\`unity-mcp-cli open "${home.dir}" --keep-connected --start-server true\``);
    expect(message(CUSTOM, WINDOW)).toContain('press Start');
    expect(message({ ...CUSTOM, overrideUrl: deadUrl })).toContain(`\`unity-mcp-cli open "${home.dir}" --url ${deadUrl} --keep-connected --start-server true\``);
    // `open` would dial ai-game.dev, not this server.
    expect(message({ localFallback: true, overrideUrl: deadUrl })).toContain('`unity-mcp-cli login`');
    expect(message({ localFallback: true, overrideUrl: deadUrl })).not.toContain('unity-mcp-cli open');
    expect(message({ localFallback: true, overrideUrl: deadUrl }, BATCH)).toContain('`unity-mcp-cli login`');
    // With --url the folder may be no Unity project: `open` would refuse it.
    expect(describeProbeFailure(dead, CUSTOM, null, project('No Version', {})).error.message).not.toContain('unity-mcp-cli open');
    expect(describeProbeFailure(dead, { ...CUSTOM, overrideUrl: deadUrl }, null, '/no/project').error.message).not.toContain('unity-mcp-cli open');
    expect(message(CUSTOM, null, { ...dead, baseUrl: 'https://mcp.example.com' })).toContain('Check the URL and your network connection');
    expect(message(CUSTOM, null, { ...dead, reason: 'timed out' })).toContain('did not answer in time');
  });

  it('server data: reachable is true whenever the server answered', async () => {
    const target = { kind: 'config', url, token: 'secret' } as const;
    expect(probeServerData(target, await failure(503, json(NO_EDITOR))))
      .toEqual({ kind: 'config', url, ok: false, reachable: true, state: 'no-editor', reason: 'HTTP 503', httpStatus: 503 });
    expect(probeServerData(target, await failureAt(deadUrl)))
      .toEqual({ kind: 'config', url, ok: false, reachable: false, state: 'unreachable', reason: 'connection refused' });
    expect(probeServerData(target, { ok: true, baseUrl: url, data: {} })).toEqual({ kind: 'config', url, ok: true, reachable: true, state: 'ready' });
  });
});

describe('status / wait-for-ready with a server that answers an error', () => {
  it.each([
    [503, json(NO_EDITOR), 7, 'NO_EDITOR_CONNECTED', 'no-editor'],
    [401, '', 6, 'NOT_AUTHENTICATED', 'sign-in-refused'],
    [502, '', 7, 'SERVER_ERROR', 'server-error'],
    [200, '<html></html>', 7, 'SERVER_ERROR', 'server-error'],
  ])('status --format json: HTTP %i %s exits %i %s', async (status, body, exit, code, state) => {
    answer = [status, body];
    const { stdout, exitCode } = await runCli(['status', home.dir, '--url', url, '--format', 'json']);
    expect(exitCode).toBe(exit);
    const envelope = JSON.parse(stdout);
    expect(envelope.errors).toMatchObject([{ code, httpStatus: status }]);
    expect(envelope.data).toMatchObject({ ready: false, servers: [{ kind: 'local', state: 'unreachable' }, { kind: 'config', url, reachable: true, state, httpStatus: status }] });
  });

  it('status and wait-for-ready are ready on a ping answer', async () => {
    answer = [200, PONG];
    const status = await runCli(['status', home.dir, '--url', url, '--format', 'json']);
    expect(status.exitCode).toBe(0);
    expect(JSON.parse(status.stdout).data).toMatchObject({ ready: true, servers: [{}, { ok: true, reachable: true, state: 'ready' }] });
    const wait = await runCli(['wait-for-ready', home.dir, '--url', url, '--timeout', '5000', '--format', 'json']);
    expect(wait.exitCode).toBe(0);
    expect(JSON.parse(wait.stdout).data).toMatchObject({ baseUrl: url, ready: true });
  });

  it('status reports the server of the connection, not the local one that also failed', async () => {
    const dir = project('Custom', { connectionMode: 'Custom', host: url, token: 'tok' });
    const local = stub(() => [401, '']);
    await listen(local, generatePortFromDirectory(dir));
    try {
      answer = [503, json(NO_EDITOR)];
      const { stdout, exitCode } = await runCli(['status', dir, '--format', 'json']);
      expect(exitCode).toBe(7);
      const envelope = JSON.parse(stdout);
      expect(envelope.errors).toMatchObject([{ code: 'NO_EDITOR_CONNECTED' }]);
      expect(envelope.errors[0].message).toContain(url);
      expect(envelope.data.servers).toMatchObject([{ kind: 'local', state: 'sign-in-refused' }, { kind: 'config', state: 'no-editor' }]);
    } finally {
      await new Promise((r) => local.close(r));
    }
  });

  it('a token HTTP cannot carry is a usage error that does not print it', async () => {
    for (const command of ['status', 'wait-for-ready']) {
      const { stdout, stderr, exitCode } = await runCli([command, home.dir, '--url', url, '--token', 'SECRET\nline', '--format', 'json']);
      expect(exitCode).toBe(2);
      expect(JSON.parse(stdout).errors[0].code).toBe('USAGE');
      expect(stdout + stderr).not.toContain('SECRET');
    }
  });

  it('status in text says the server runs and the editor is missing', async () => {
    answer = [503, json(NO_EDITOR)];
    const { stdout, stderr } = await runCli(['status', home.dir, '--url', url]);
    expect(stdout + stderr).toContain('is running, but no Unity Editor is connected');
    expect(stdout + stderr).toContain('Unity is not running with this project');
    expect(stdout + stderr).not.toContain('is not reachable');
  });

  it.each([
    [503, json(NO_EDITOR), 'no-editor', 'no Unity Editor is connected'],
    [401, '', 'sign-in-refused', 'refused the sign-in'],
    [200, '<html></html>', 'server-error', 'without a ping answer'],
  ])('wait-for-ready keeps waiting on HTTP %i %s and names it on timeout', async (status, body, state, text) => {
    answer = [status, body];
    const { stdout, exitCode } = await runCli(['wait-for-ready', home.dir, '--url', url, '--timeout', '800', '--interval', '400', '--format', 'json']);
    expect(exitCode).toBe(14);
    const envelope = JSON.parse(stdout);
    expect(envelope.errors[0].code).toBe('TIMEOUT');
    expect(envelope.errors[0].message).toContain(text);
    expect(envelope.data).toMatchObject({ ready: false, servers: [{ kind: 'config', url, reachable: true, state }] });
    expect(envelope.data.elapsedMs).toBeGreaterThanOrEqual(800);
  });

  it('wait-for-ready uses a token saved during the wait', async () => {
    const secured = http.createServer((req, res) => {
      const ok = req.headers.authorization === 'Bearer new';
      if (!ok) save('new'); // the user fixes the token after the first refusal
      res.writeHead(ok ? 200 : 401);
      res.end(ok ? PONG : '');
    });
    const host = await listen(secured);
    const dir = project('Token', { connectionMode: 'Custom', host, token: 'old' });
    const save = (token: string): void =>
      fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'), JSON.stringify({ connectionMode: 'Custom', host, token }));
    try {
      const { stdout, exitCode } = await runCli(['wait-for-ready', dir, '--timeout', '10000', '--interval', '300', '--format', 'json']);
      expect(exitCode).toBe(0);
      expect(JSON.parse(stdout).data).toMatchObject({ baseUrl: host, ready: true });
    } finally {
      await new Promise((r) => secured.close(r));
    }
  });

  describe('Cloud mode', () => {
    /** The CLI's environment with `code` run first; ai-game.dev is always answered here, with 401. */
    function cloudEnv(name: string, code = ''): NodeJS.ProcessEnv {
      const preload = path.join(home.dir, `${name}.mjs`);
      fs.writeFileSync(preload, `import fs from 'node:fs'; import { syncBuiltinESMExports } from 'node:module';
        const real = globalThis.fetch;
        globalThis.fetch = async (url, init) => String(url).startsWith('https://ai-game.dev') ? new Response('', { status: 401 }) : real(url, init);
        ${code}`);
      const dir = path.join(home.dir, `home-${name}`);
      fs.mkdirSync(dir);
      return { ...home.env, HOME: dir, USERPROFILE: dir, NODE_OPTIONS: `--import ${pathToFileURL(preload).href}` };
    }

    it('never signed in: the local server is reported, with the login command', async () => {
      const env = cloudEnv('never');
      const dir = project('Never Signed In', { connectionMode: 'Cloud' });
      const status = await runCli(['status', dir, '--format', 'json'], env);
      expect(status.exitCode).toBe(7);
      const envelope = JSON.parse(status.stdout);
      expect(envelope.errors).toMatchObject([{ code: 'UNREACHABLE' }]);
      expect(envelope.errors[0].message).toContain('run `unity-mcp-cli login`');
      expect(envelope.data.servers).toMatchObject([{ kind: 'local', state: 'unreachable' }, { kind: 'config', url: CLOUD_SERVER_URL, state: 'sign-in-refused' }]);
      const wait = await runCli(['wait-for-ready', dir, '--timeout', '800', '--interval', '400', '--format', 'json'], env);
      expect(wait.exitCode).toBe(14);
      expect(JSON.parse(wait.stdout).errors[0].message).toContain('run `unity-mcp-cli login`');
    });

    it.each([['valid', 3_600_000], ['expired', -60_000]])('a %s sign-in on a read-only disk: the refusal, no raw error', async (kind, ttl) => {
      const env = cloudEnv(kind, `const open = fs.openSync;
        fs.openSync = (p, ...rest) => { if (String(p).endsWith('credentials.lock')) throw Object.assign(new Error('EROFS: read-only'), { code: 'EROFS' }); return open(p, ...rest); };
        syncBuiltinESMExports();`);
      new MachineCredentialStore(path.join(env['HOME']!, '.ai-game-dev')).write({
        version: 1, accessToken: 'stale', refreshToken: 'first', expiresAt: new Date(Date.now() + ttl).toISOString(), clientId: 'unity-mcp-cli', serverTarget: 'https://ai-game.dev',
      });
      const dir = project(`Signed In ${kind}`, { connectionMode: 'Cloud' });
      const status = await runCli(['status', dir, '--format', 'json'], env);
      expect(status.exitCode).toBe(6);
      expect(JSON.parse(status.stdout).errors).toMatchObject([{ code: 'NOT_AUTHENTICATED' }]);
      expect(status.stderr).not.toContain('EROFS');
      const wait = await runCli(['wait-for-ready', dir, '--timeout', '800', '--interval', '400', '--format', 'json'], env);
      expect(wait.exitCode).toBe(14);
      expect(JSON.parse(wait.stdout).errors[0].message).toContain('refused the sign-in');
      expect(wait.stderr).not.toContain('EROFS');
    });
  });
});
