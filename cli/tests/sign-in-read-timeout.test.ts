// PowerShell does not answer, so the saved ai-game.dev sign-in cannot be read: every command ends in its own time and says
// to retry, never to sign in, and no server gets a token.
import { spawn } from 'child_process';
import * as fs from 'fs';
import http from 'http';
import type { AddressInfo } from 'net';
import * as path from 'path';
import { pathToFileURL } from 'url';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { readCloudAccessToken } from '../src/utils/cloud-credentials.js';
import { MachineCredentialStore } from '../src/utils/machine-credentials.js';
import { CLI_PATH } from './helpers/cli.js';
import { readLimits, slowPowerShell } from './helpers/slow-powershell.js';
import { createTempHome, type TempHome } from './helpers/temp-home.js';

const RETRY = 'could not be read in time';
/** The reads of the commands without a time limit of their own end after this, not after 60 s. */
const CAP_MS = 1500;

let home: TempHome;
let dir: string;
let store: MachineCredentialStore;
let cloud: http.Server;
/** The token of every request (`none` without one); the server refuses all. */
let got: string[];
let options: string;
let cloudPreload: string;

beforeEach(async () => {
  home = createTempHome();
  dir = path.join(home.dir, 'Game');
  fs.mkdirSync(path.join(dir, 'Assets'), { recursive: true });
  store = new MachineCredentialStore(path.join(home.dir, '.ai-game-dev'));
  store.write({ version: 1, accessToken: 'tok-stale', refreshToken: 'refresh-1', expiresAt: new Date(Date.now() + 3_600_000).toISOString(), clientId: 'unity-mcp-cli', serverTarget: 'https://ai-game.dev' });
  got = [];
  cloud = http.createServer((req, res) => {
    got.push(req.headers.authorization ?? 'none');
    res.writeHead(401);
    res.end();
  });
  await new Promise<void>((resolve) => cloud.listen(0, '127.0.0.1', resolve));
  const preload = path.join(home.dir, 'cloud.mjs');
  fs.writeFileSync(preload, `const real = globalThis.fetch;
    globalThis.fetch = (url, init) => {
      if (!String(url).startsWith('https://ai-game.dev/')) throw new TypeError('fetch failed');
      return real(String(url).replace('https://ai-game.dev', 'http://127.0.0.1:${(cloud.address() as AddressInfo).port}'), init);
    };`);
  cloudPreload = `--import ${pathToFileURL(preload).href}`;
  options = slowPowerShell(home.dir, cloudPreload, CAP_MS);
});

afterEach(async () => {
  cloud.closeAllConnections();
  await new Promise((resolve) => cloud.close(resolve));
  home.dispose();
});

function run(...args: string[]): Promise<{ exitCode: number | null; output: string }> {
  return new Promise((resolve) => {
    const child = spawn('node', [CLI_PATH, ...args], { stdio: ['ignore', 'pipe', 'pipe'], env: { ...home.env, NODE_OPTIONS: options } });
    let output = '';
    const timer = setTimeout(() => child.kill(), 25_000);
    child.stdout.on('data', (d: Buffer) => (output += d.toString()));
    child.stderr.on('data', (d: Buffer) => (output += d.toString()));
    child.on('close', (exitCode) => { clearTimeout(timer); resolve({ exitCode, output }); });
  });
}

const LIMITED: [string, (dir: string) => string[]][] = [
  ['status', (d) => ['status', d]],
  ['wait-for-ready', (d) => ['wait-for-ready', d]],
  ['run-tool', (d) => ['run-tool', 'ping', d]],
  ['exec', (d) => ['exec', 'return 1;', '--path', d]],
];

it.each(LIMITED)('%s waits no longer than its --timeout', async (_name, args) => {
  const { exitCode, output } = await run(...args(dir), '--timeout', '1000');
  expect(exitCode, output).not.toBe(0);
  expect(output).toContain(RETRY);
  expect(output).not.toMatch(/unity-mcp-cli login|blocking read/);
  expect(readLimits(output).length).toBeGreaterThan(0);
  expect(Math.max(...readLimits(output))).toBeLessThanOrEqual(1000);
  expect(got.filter((token) => token !== 'none')).toEqual([]);
}, 30_000);

it('setup-mcp writes the config without a key and says to retry', async () => {
  const { exitCode, output } = await run('setup-mcp', 'claude-code', dir);
  expect(exitCode, output).toBe(0);
  expect(output).toContain('No project key written');
  expect(output).toContain(RETRY);
  expect(output).not.toMatch(/unity-mcp-cli login|blocking read/);
}, 30_000);

it('login does not claim to be signed in, and starts no new sign-in', async () => {
  const { exitCode, output } = await run('login');
  expect(exitCode, output).toBe(1);
  expect(output).toContain(RETRY);
  expect(output).not.toMatch(/Already signed in|Server|blocking read/);
  expect(got).toEqual([]);
}, 30_000);

it('the reads of one call share its limit', async () => {
  const limits: number[] = [];
  const real = MachineCredentialStore.prototype.readStateAsync;
  const spy = vi.spyOn(MachineCredentialStore.prototype, 'readStateAsync').mockImplementation(async function (this: MachineCredentialStore, options) {
    limits.push(options!.timeoutMs!);
    await new Promise((resolve) => setTimeout(resolve, 100));
    return real.call(this, options);
  });
  try {
    expect(await readCloudAccessToken({ store, readTimeoutMs: 10_000 })).toBe('tok-stale');
    expect(limits.length).toBeGreaterThan(1);
    expect(limits.at(-1)).toBeLessThanOrEqual(10_000 - 90 * (limits.length - 1));
  } finally {
    spy.mockRestore();
  }
});

it.each([LIMITED[0]!, LIMITED[2]!])('%s: the read that times out is the one before the renewal of a refused sign-in', async (_name, args) => {
  options = slowPowerShell(home.dir, cloudPreload, CAP_MS, 2);
  const { output } = await run(...args(dir), '--timeout', '3000');
  expect(output).toContain(RETRY);
  expect(output).not.toMatch(/unity-mcp-cli login/);
  expect(readLimits(output).length).toBeGreaterThan(0);
}, 30_000);

it('setup-skills with --token does not need the saved sign-in', async () => {
  const { output } = await run('setup-skills', 'claude-code', dir, '--token', 'given');
  expect(output).not.toContain(RETRY);
  expect(got).toEqual(['Bearer given']);
}, 30_000);
