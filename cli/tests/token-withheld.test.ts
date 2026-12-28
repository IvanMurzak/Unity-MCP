// `exec` and `compile` need a running editor before they call a server; here the call itself is replaced by a refusal.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as fs from 'fs';
import * as path from 'path';
import { compileCommand } from '../src/commands/compile.js';
import { execCommand } from '../src/commands/exec.js';
import { compileProject } from '../src/lib/compile.js';
import { execCode } from '../src/lib/exec.js';
import { TOKEN_WITHHELD_HINT } from '../src/utils/connection.js';
import { CommandOutput } from '../src/utils/output.js';
import { createTempHome, type TempHome } from './helpers/temp-home.js';

vi.mock('../src/lib/exec.js', async (original) => ({ ...await original<object>(), execCode: vi.fn() }));
vi.mock('../src/lib/compile.js', async (original) => ({ ...await original<object>(), compileProject: vi.fn() }));

const toolFailure = { kind: 'failure', success: false, endpoint: 'e', reason: 'http-error', httpStatus: 401, message: 'Unauthorized', error: new Error('Unauthorized') };

describe('a refused call without the project token', () => {
  let home: TempHome;
  let dir: string;
  beforeEach(() => {
    home = createTempHome();
    home.redirect();
    dir = path.join(home.dir, 'Game');
    for (const folder of ['Assets', 'UserSettings']) fs.mkdirSync(path.join(dir, folder), { recursive: true });
    fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'),
      JSON.stringify({ connectionMode: 'Custom', host: 'https://mcp.example.com', token: 'project-token' }));
    vi.mocked(execCode).mockResolvedValue({ kind: 'failure', success: false, reason: 'tool-failed', message: 'Unauthorized', toolFailure } as never);
    vi.mocked(compileProject).mockResolvedValue({ kind: 'failure', reason: 'tool-failed', message: 'Unauthorized', toolFailure } as never);
  });
  afterEach(() => {
    vi.restoreAllMocks();
    home.dispose();
  });

  it.each([
    ['exec', execCommand, ['1 + 1'], execCode], ['compile', compileCommand, [], compileProject],
  ] as const)('%s says to pass --token, and only then', async (_name, command, args, call) => {
    const messages: string[] = [];
    vi.spyOn(CommandOutput.prototype, 'fail').mockImplementation((_code, errors) => {
      for (const { message } of [errors].flat()) messages.push(message);
      throw new Error('exit');
    });
    for (const url of ['https://other.example.com', 'https://mcp.example.com']) {
      await expect(command.parseAsync([...args, '--path', dir, '--format', 'json', '--url', url], { from: 'user' })).rejects.toThrow('exit');
    }
    expect(vi.mocked(call).mock.calls.map(([options]) => options.credentialFor!(options.probeUrls[0]).token)).toEqual([undefined, 'project-token']);
    expect(messages[0]).toContain(TOKEN_WITHHELD_HINT);
    expect(messages[1]).not.toContain(TOKEN_WITHHELD_HINT);
  });

  it.each([
    ['exec', execCommand, ['1 + 1'], execCode], ['compile', compileCommand, [], compileProject],
  ] as const)('%s, Cloud mode never signed in: the token of a remote host is not used', async (_name, command, args, call) => {
    fs.writeFileSync(path.join(dir, 'UserSettings', 'AI-Game-Developer-Config.json'),
      JSON.stringify({ connectionMode: 'Cloud', host: 'https://mcp.example.com', token: 'project-token' }));
    vi.mocked(call).mockClear();
    let message = '';
    vi.spyOn(CommandOutput.prototype, 'fail').mockImplementation((_code, errors) => {
      message = [errors].flat()[0].message;
      throw new Error('exit');
    });
    await expect(command.parseAsync([...args, '--path', dir, '--format', 'json'], { from: 'user' })).rejects.toThrow('exit');
    expect(vi.mocked(call).mock.calls.map(([options]) => options.credentialFor!(options.probeUrls[0]).token)).toEqual([undefined]);
    expect(message).toMatch(/--url http:\/\/localhost:\d+ --token/);
  });
});
