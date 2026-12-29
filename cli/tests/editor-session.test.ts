import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { EditorSessionError, SESSION_ENV, readSessionLease, type SessionProcessOps } from '@baizor/gamedev-cli-core';
import {
  createProjectSession, createUnitySession, hasLiveSessionLease, sessionErrorMessage, SESSION_QUIT_TOOL, type UnitySessionDeps,
} from '../src/lib/editor-session.js';
import { CLOUD_SERVER_URL } from '../src/utils/config.js';
import { credentialsOf } from '../src/utils/connection.js';
import { resetCloudCredentialProviderForTests } from '../src/utils/cloud-credentials.js';

const LOCAL = 'http://localhost:53101';
const REMOTE = 'https://ai-game.dev/mcp';

/** A fake machine: editor processes, a server that answers once `up`, and the plugin's quit tool. */
function fakeWorld() {
  const alive = new Set<number>();
  const world = {
    alive,
    serverUp: false,
    /** The PID of a Unity process that has the project open (ours or the user's). */
    editorPid: undefined as number | undefined,
    nextPid: 4242,
    quitAccepted: true,
    spawned: [] as Array<{ command: string; args: readonly string[]; env: NodeJS.ProcessEnv; hideWindow: boolean }>,
  };
  const processOps: Partial<SessionProcessOps> = {
    spawnDetached: async (command, args, options) => {
      world.spawned.push({ command, args, env: options.env, hideWindow: options.hideWindow });
      const pid = world.nextPid++;
      alive.add(pid);
      world.editorPid = pid;
      world.serverUp = true;
      return pid;
    },
    isAlive: pid => alive.has(pid),
    processStart: async pid => (alive.has(pid) ? `start-${pid}` : undefined),
    requestClose: async () => false,
    forceKill: async pid => { alive.delete(pid); return true; },
    sleep: () => new Promise(resolve => setTimeout(resolve, 1)),
  };
  const fetchImpl = vi.fn(async (input: string | URL | Request) => {
    if (!world.serverUp) throw new TypeError('fetch failed');
    return new Response(JSON.stringify({ status: 'success', url: String(input) }), { status: 200 });
  }) as unknown as typeof fetch;
  const exit = (pid: number) => { alive.delete(pid); world.editorPid = undefined; world.serverUp = false; };
  /** The user's editor (not started by a session) opens the project. */
  const userEditor = (pid = 1111) => { alive.add(pid); world.editorPid = pid; };
  const deps: Partial<UnitySessionDeps> = {
    findEditorPid: () => world.editorPid,
    quitViaPlugin: vi.fn(async (_url: string, _token: string | undefined, _nonce: string) => {
      if (!world.quitAccepted) return false;
      for (const pid of [...alive]) exit(pid);
      return true;
    }),
    requestOsClose: vi.fn(() => false),
    findEditor: vi.fn(async () => '/opt/Unity/Editor/Unity'),
    findHub: () => null,
    processOps,
    fetchImpl,
  };
  return { world, deps, exit, userEditor };
}

describe('createUnitySession', () => {
  let project: string;
  const hasLease = () => fs.existsSync(path.join(project, '.ai-game-dev', 'session.json'));

  beforeEach(() => {
    project = fs.mkdtempSync(path.join(os.tmpdir(), 'unity-session-'));
    fs.mkdirSync(path.join(project, 'ProjectSettings'), { recursive: true });
    fs.writeFileSync(path.join(project, 'ProjectSettings', 'ProjectVersion.txt'), 'm_EditorVersion: 2022.3.62f3\n');
  });

  afterEach(() => {
    fs.rmSync(project, { recursive: true, force: true });
  });

  it('reuses an editor whose local server already answers, starting nothing', async () => {
    const { world, deps, userEditor } = fakeWorld();
    world.serverUp = true;
    userEditor();
    const session = createUnitySession({ projectPath: project, urls: [LOCAL], deps });
    expect(await session.ensure()).toEqual({ ready: LOCAL, source: 'running' });
    expect(world.spawned).toHaveLength(0);
  });

  it('starts one headless editor for two parallel cold calls, with the session env', async () => {
    const { world, deps } = fakeWorld();
    const make = () => createUnitySession({
      projectPath: project, urls: [LOCAL], env: { UNITY_MCP_KEEP_CONNECTED: 'true' }, idleSeconds: 120, deps,
    });
    const [a, b] = await Promise.all([make().ensure(), make().ensure()]);

    expect(world.spawned).toHaveLength(1);
    const sources = [a.source, b.source];
    expect(sources.filter(s => s === 'started')).toHaveLength(1);
    expect(['owned', 'running']).toContain(sources.find(s => s !== 'started'));
    expect(a.ready).toBe(LOCAL);
    expect(b.ready).toBe(LOCAL);
    const spawned = world.spawned[0];
    expect(spawned.command).toBe('/opt/Unity/Editor/Unity');
    expect(spawned.args).toEqual(['-batchmode', '-projectPath', path.resolve(project)]);
    expect(spawned.hideWindow).toBe(true);
    expect(spawned.env).toMatchObject({
      UNITY_MCP_KEEP_CONNECTED: 'true',
      [SESSION_ENV.idleSeconds]: '120',
      [SESSION_ENV.owner]: 'cli',
    });
    expect(spawned.env[SESSION_ENV.nonce]).toMatch(/^[0-9a-f]{32}$/);
    expect(hasLease()).toBe(true);
    // The session files stay out of git.
    expect(fs.readFileSync(path.join(project, '.ai-game-dev', '.gitignore'), 'utf-8')).toContain('session.json');
  });

  it('records the server URL and connection mode in the lease', async () => {
    const { deps } = fakeWorld();
    await createUnitySession({ projectPath: project, urls: [LOCAL], serverUrl: LOCAL, deps }).ensure();
    expect(readSessionLease(project)).toMatchObject({ serverUrl: LOCAL, connectionMode: 'Custom' });
  });

  it('opens a window without -batchmode in window mode', async () => {
    const { world, deps } = fakeWorld();
    await createUnitySession({ projectPath: project, urls: [LOCAL], deps }).ensure({ mode: 'window' });
    expect(world.spawned[0].args).toEqual(['-projectPath', path.resolve(project)]);
    expect(world.spawned[0].hideWindow).toBe(false);
  });

  it('opens a window through Unity Hub when the Hub is installed', async () => {
    const { world, deps } = fakeWorld();
    const withHub = { ...deps, findHub: () => '/opt/UnityHub/unityhub' };
    await createUnitySession({ projectPath: project, urls: [LOCAL], deps: withHub }).ensure({ mode: 'window' });
    expect(world.spawned[0].args).toEqual(['-projectPath', path.resolve(project), '-useHub', '-hubIPC']);
  });

  it('starts a headless editor without the Unity Hub arguments', async () => {
    const { world, deps } = fakeWorld();
    const withHub = { ...deps, findHub: () => '/opt/UnityHub/unityhub' };
    await createUnitySession({ projectPath: project, urls: [LOCAL], deps: withHub }).ensure({ mode: 'headless' });
    expect(world.spawned[0].args).toEqual(['-batchmode', '-projectPath', path.resolve(project)]);
  });

  it('waits for a running editor that is not ready yet instead of starting a second one', async () => {
    const { world, deps, userEditor } = fakeWorld();
    userEditor(); // still loading
    setTimeout(() => { world.serverUp = true; }, 20);
    const result = await createUnitySession({ projectPath: project, urls: [LOCAL], deps }).ensure();
    expect(result.source).toBe('foreign');
    expect(world.spawned).toHaveLength(0);
  });

  it('fails fast with a hint when the user editor never answers', async () => {
    const { world, deps, userEditor } = fakeWorld();
    userEditor(); // e.g. its plugin is connected to the cloud only
    const error = await createUnitySession({ projectPath: project, urls: [LOCAL], foreignReadyTimeoutMs: 30, deps })
      .ensure().catch(e => e);
    expect(error).toBeInstanceOf(EditorSessionError);
    expect(error).toMatchObject({ reason: 'not-ready', source: 'foreign' });
    expect(world.spawned).toHaveLength(0);
    expect(sessionErrorMessage(error, REMOTE)).toContain('Cloud mode');
    expect(sessionErrorMessage(error, LOCAL)).toBe(error.message);
    expect(sessionErrorMessage(new Error('boom'), REMOTE)).toBe('boom');
  });

  it('starts its own editor when the user editor exits while it waits', async () => {
    const { world, deps, userEditor, exit } = fakeWorld();
    userEditor();
    setTimeout(() => exit(1111), 20);
    const result = await createUnitySession({ projectPath: project, urls: [LOCAL], deps }).ensure();
    expect(result.source).toBe('started');
    expect(world.spawned).toHaveLength(1);
  });

  it('counts a remote server only while a Unity process has the project open', async () => {
    const { world, deps } = fakeWorld();
    world.serverUp = true; // the cloud answers regardless
    const result = await createUnitySession({ projectPath: project, urls: [REMOTE], deps }).ensure();
    expect(result).toMatchObject({ ready: REMOTE, source: 'started' });
    expect(world.spawned).toHaveLength(1);
  });

  it('closes its own editor through the plugin, with the lease nonce, and removes the lease', async () => {
    const { world, deps } = fakeWorld();
    const session = createUnitySession({ projectPath: project, urls: [LOCAL], token: 'tk', deps });
    const { lease } = await session.ensure();
    expect(lease!.serverUrl).toBeUndefined(); // no recorded URL: the plugin is asked where the probe answers

    expect(await session.closeOwned({ timeoutMs: 1000 })).toEqual({ kind: 'closed', pid: lease!.pid, forced: false });
    expect(deps.quitViaPlugin).toHaveBeenCalledWith(LOCAL, 'tk', lease!.nonce);
    expect(deps.requestOsClose).not.toHaveBeenCalled();
    expect(hasLease()).toBe(false);
    expect(world.alive.size).toBe(0);
  });

  it('asks the plugin at the server URL recorded in the lease', async () => {
    const recorded = 'http://localhost:53999';
    const { deps } = fakeWorld();
    const { lease } = await createUnitySession({ projectPath: project, urls: [LOCAL], serverUrl: recorded, deps }).ensure();
    // A later call (e.g. `close`) that resolved other URLs still reaches the editor where it was started.
    const closing = createUnitySession({ projectPath: project, urls: [LOCAL], token: 'tk', deps });
    expect(await closing.closeOwned({ timeoutMs: 1000 })).toEqual({ kind: 'closed', pid: lease!.pid, forced: false });
    expect(deps.quitViaPlugin).toHaveBeenCalledWith(recorded, 'tk', lease!.nonce);
  });

  it('keeps the token from a remote server it was not resolved for, and falls back to the URL that answers', async () => {
    const recorded = 'http://my-server:8080';
    const { world, deps } = fakeWorld();
    const { lease } = await createUnitySession({ projectPath: project, urls: [LOCAL], serverUrl: recorded, deps }).ensure();
    deps.quitViaPlugin = vi.fn(async (url: string) => {
      if (url !== LOCAL) return false; // the recorded server does not reach the editor (any more)
      for (const pid of [...world.alive]) world.alive.delete(pid);
      return true;
    });
    const closing = createUnitySession({ projectPath: project, urls: [LOCAL], token: 'tk', deps });
    expect(await closing.closeOwned({ timeoutMs: 1000 })).toEqual({ kind: 'closed', pid: lease!.pid, forced: false });
    expect(deps.quitViaPlugin).toHaveBeenNthCalledWith(1, recorded, undefined, lease!.nonce);
    expect(deps.quitViaPlugin).toHaveBeenNthCalledWith(2, LOCAL, 'tk', lease!.nonce);
    expect(deps.requestOsClose).not.toHaveBeenCalled();
  });

  it('gives each server its own token: probing, and asking the plugin to quit', async () => {
    const { world, deps, userEditor } = fakeWorld();
    const sent: Array<[string, string | null]> = [];
    let answers = LOCAL;
    deps.fetchImpl = (async (input: string, init: RequestInit) => {
      sent.push([new URL(input).origin, new Headers(init.headers).get('Authorization')]);
      if (!world.serverUp || !input.startsWith(answers)) throw new TypeError('fetch failed');
      return new Response('{}');
    }) as typeof fetch;
    const credentialFor = (url: string) => ({ token: url === REMOTE ? 'cloud' : url === LOCAL ? 'local' : undefined });
    const make = () => createUnitySession({ projectPath: project, urls: [REMOTE, LOCAL], serverUrl: 'https://old.example.com', credentialFor, deps });
    const { lease } = await make().ensure();
    deps.quitViaPlugin = vi.fn(async (url: string) => {
      if (url !== LOCAL) return false;
      world.alive.clear();
      return true;
    });
    await make().closeOwned({ timeoutMs: 1000 });
    expect(vi.mocked(deps.quitViaPlugin).mock.calls).toEqual([['https://old.example.com', undefined, lease!.nonce], [LOCAL, 'local', lease!.nonce]]);

    answers = REMOTE;
    userEditor();
    world.serverUp = true;
    expect((await make().ensure()).ready).toBe(REMOTE);
    expect(new Set(sent.map(String))).toEqual(new Set(['http://localhost:53101,Bearer local', 'https://ai-game.dev,Bearer cloud']));
  });

  it('createProjectSession (`open`, `close`, `test`): a remote token is not for the local server', async () => {
    fs.mkdirSync(path.join(project, 'UserSettings'), { recursive: true });
    fs.writeFileSync(path.join(project, 'UserSettings', 'AI-Game-Developer-Config.json'),
      JSON.stringify({ connectionMode: 'Custom', host: 'https://mcp.example.com', token: 'remote' }));
    const factory = vi.fn();
    await createProjectSession(project, {}, {}, factory);
    const { urls, credentialFor, token } = factory.mock.calls[0][0];
    expect(urls.map((url: string) => [new URL(url).hostname, credentialFor(url).token])).toEqual([['mcp.example.com', 'remote'], ['localhost', undefined]]);
    expect(token).toBeUndefined();
  });

  describe('a local server that refuses, and the same machine configured by its network name', () => {
    const NAMED = 'http://mybox:53101';
    const make = (named: () => Promise<Response>, editorOpen = true, thisMachine = true) => {
      const { world, deps, userEditor } = fakeWorld();
      deps.isThisMachine = async () => thisMachine;
      const asked: string[] = [];
      if (editorOpen) userEditor();
      else world.editorPid = undefined;
      deps.fetchImpl = (async (input: string) => {
        asked.push(new URL(input).hostname);
        return input.startsWith(LOCAL) ? new Response('', { status: 401 }) : named();
      }) as typeof fetch;
      return { asked, session: createUnitySession({ projectPath: project, urls: [NAMED, LOCAL], credentialFor: url => ({ token: url === NAMED ? 'tk' : undefined }), deps }) };
    };

    it.each([200, 401])('the configured server is used when it answers (%i)', async (status) => {
      expect((await make(async () => new Response('{}', { status })).session.ensure()).ready).toBe(NAMED);
    });

    it('the refusal is the answer when the configured server is down', async () => {
      expect((await make(async () => { throw new TypeError('fetch failed'); }).session.ensure()).ready).toBe(LOCAL);
    });

    it('the configured server is used also when the process scan finds no editor', async () => {
      expect((await make(async () => new Response('{}'), false).session.ensure()).ready).toBe(NAMED);
    });

    it('a server on another machine is not asked while no editor runs here', async () => {
      const { asked, session } = make(async () => new Response('{}'), false, false);
      expect((await session.ensure()).ready).toBe(LOCAL);
      expect(asked).not.toContain('mybox');
    });

    it('knows the addresses of this machine', async () => {
      const { deps } = fakeWorld();
      const own = Object.values(os.networkInterfaces()).flat().find(address => address?.family === 'IPv4' && !address.internal)?.address;
      const ready = async (host: string) => {
        const url = `http://${host}:53101`;
        deps.fetchImpl = (async (input: string) => (input.startsWith(LOCAL) ? new Response('', { status: 401 }) : new Response('{}'))) as typeof fetch;
        return (await createUnitySession({ projectPath: project, urls: [url, LOCAL], deps }).ensure()).ready;
      };
      if (own) expect(await ready(own)).toBe(`http://${own}:53101`);
      expect(await ready('192.0.2.1')).toBe(LOCAL); // reserved for documentation
    });

    it('waits while the configured server says that no editor is connected', async () => {
      let calls = 0;
      const { session } = make(async () => (++calls < 3 ? new Response('{"error":"No engine plugin is connected"}', { status: 503 }) : new Response('{}')));
      expect((await session.ensure()).ready).toBe(NAMED);
      expect(calls).toBe(3);
    });

    it('ai-game.dev is not asked instead: it could pass the call to another project', async () => {
      const { deps, userEditor } = fakeWorld();
      userEditor();
      const asked: string[] = [];
      deps.fetchImpl = (async (input: string) => {
        asked.push(new URL(input).hostname);
        return input.startsWith(LOCAL) ? new Response('', { status: 401 }) : new Response('{}');
      }) as typeof fetch;
      expect((await createUnitySession({ projectPath: project, urls: [CLOUD_SERVER_URL, LOCAL], deps }).ensure()).ready).toBe(LOCAL);
      expect(asked).toEqual(['localhost']);
    });
  });

  describe('ai-game.dev refuses the account until the new Terms are accepted (451)', () => {
    const make = (status: number, editorOpen: boolean, callFollows = true) => {
      const { world, deps, userEditor } = fakeWorld();
      if (editorOpen) userEditor();
      deps.fetchImpl = (async (input: string) => {
        if (input.startsWith(LOCAL)) throw new TypeError('fetch failed');
        return new Response('', { status });
      }) as typeof fetch;
      return { world, session: createUnitySession({ projectPath: project, urls: [CLOUD_SERVER_URL, LOCAL], callFollows, readyTimeoutMs: 200, deps }) };
    };

    it.each([true, false])('the call reports it, no editor is started (one is open: %s)', async (editorOpen) => {
      const { world, session } = make(451, editorOpen);
      expect((await session.ensure()).ready).toBe(CLOUD_SERVER_URL);
      expect(world.spawned).toHaveLength(0);
    });

    it('`open --headless` calls nothing: it still starts the editor', async () => {
      const { world, session } = make(451, false, false);
      expect((await session.ensure()).source).toBe('started');
      expect(world.spawned).toHaveLength(1);
    });

    it('no other answer of ai-game.dev stands in for an editor that does not run', async () => {
      const { world, session } = make(200, false);
      await session.ensure().catch(() => undefined);
      expect(world.spawned).toHaveLength(1);
    });
  });

  it('a server that hangs is not waited for once another is ready', async () => {
    const { deps } = fakeWorld();
    let hanging: AbortSignal | undefined;
    deps.fetchImpl = (async (input: string, init: RequestInit) => {
      if (input.startsWith(LOCAL)) return new Response('{}');
      hanging = init.signal!;
      return new Promise<Response>((_resolve, reject) => { init.signal!.addEventListener('abort', () => reject(new Error('aborted'))); });
    }) as typeof fetch;
    expect((await createUnitySession({ projectPath: project, urls: ['http://localhost:1', LOCAL], deps }).ensure()).ready).toBe(LOCAL);
    expect(hanging!.aborted).toBe(true);
  });

  it('`open --token`: the token goes to the headless editor it replaces only when the new one connects locally, and never to ai-game.dev', async () => {
    const home = fs.mkdtempSync(path.join(os.tmpdir(), 'unity-home-'));
    for (const name of ['HOME', 'USERPROFILE']) vi.stubEnv(name, home);
    resetCloudCredentialProviderForTests();
    try {
      const configFile = path.join(project, 'UserSettings', 'AI-Game-Developer-Config.json');
      fs.mkdirSync(path.dirname(configFile), { recursive: true });
      const local = async (config: object, connection: { url?: string } = {}) => {
        fs.writeFileSync(configFile, JSON.stringify(config));
        const factory = vi.fn();
        await createProjectSession(project, { token: 'given', ...connection }, {}, factory);
        expect(factory.mock.calls[0][0].credentialFor(CLOUD_SERVER_URL).token).toBeUndefined();
        return factory.mock.calls[0][0].credentialFor(LOCAL).token;
      };
      expect(await local({})).toBeUndefined(); // the plugin's default is the cloud
      expect(await local({ connectionMode: 'Cloud' })).toBeUndefined();
      expect(await local({ connectionMode: 'Cloud', token: 'own' })).toBe('own');
      expect(await local({ connectionMode: 'Custom', host: 'https://mcp.example.com' })).toBeUndefined();
      expect(await local({ connectionMode: 'Custom' })).toBe('given');
      expect(await local({ connectionMode: 'Cloud' }, { url: LOCAL })).toBe('given');
    } finally {
      vi.unstubAllEnvs();
      resetCloudCredentialProviderForTests();
      fs.rmSync(home, { recursive: true, force: true });
    }
  });

  it('the token read before is used while the editor writes the config', () => {
    const configFile = path.join(project, 'UserSettings', 'AI-Game-Developer-Config.json');
    fs.mkdirSync(path.dirname(configFile), { recursive: true });
    fs.writeFileSync(configFile, JSON.stringify({ token: 'one' }));
    const credentialFor = credentialsOf(project, { url: REMOTE, token: undefined, tokenFromCloudStore: false }, {});
    fs.writeFileSync(configFile, JSON.stringify({ token: 'two' }));
    expect(credentialFor(LOCAL).token).toBe('two');
    fs.writeFileSync(configFile, '{"tok');
    expect(credentialFor(LOCAL).token).toBe('two');
  });

  it('counts only a lease whose editor may still run as live', async () => {
    expect(hasLiveSessionLease(project)).toBe(false);
    fs.mkdirSync(path.join(project, '.ai-game-dev'), { recursive: true });
    fs.writeFileSync(path.join(project, '.ai-game-dev', 'session.json'), JSON.stringify({
      pid: 999, nonce: 'n', engine: 'unity', mode: 'headless', startedAt: '2026-10-18T00:00:00Z', ownedBy: 'cli',
      hostId: os.hostname(), processStart: 'start-999',
    }));
    expect(hasLiveSessionLease(project, () => false)).toBe(false); // its editor exited: stale
    expect(hasLiveSessionLease(project, pid => pid === 999)).toBe(true);
  });

  it('hasLiveSessionLease: a lease written for another folder (a copied project) does not count', ctx => {
    const lease = {
      pid: 999, nonce: 'n', engine: 'unity', mode: 'headless', startedAt: '2026-10-18T00:00:00Z', ownedBy: 'cli',
      hostId: os.hostname(), processStart: 'start-999',
    };
    const write = (projectRoot: string) => {
      fs.mkdirSync(path.join(project, '.ai-game-dev'), { recursive: true });
      fs.writeFileSync(path.join(project, '.ai-game-dev', 'session.json'), JSON.stringify({ ...lease, projectRoot }));
    };
    write(project);
    // cli-core < 0.12 drops `projectRoot` when it reads a lease: nothing to check yet.
    if ((readSessionLease(project) as { projectRoot?: string } | undefined)?.projectRoot === undefined) ctx.skip();
    expect(hasLiveSessionLease(project, pid => pid === 999)).toBe(true);
    write(`${project} copy`);
    expect(hasLiveSessionLease(project, pid => pid === 999)).toBe(false);
  });

  it('never targets the server URL of a dead lease, even when that URL answers', async () => {
    const other = 'http://localhost:53888'; // now served by another project's editor
    const writeDeadLease = () => {
      fs.mkdirSync(path.join(project, '.ai-game-dev'), { recursive: true });
      fs.writeFileSync(path.join(project, '.ai-game-dev', 'session.json'), JSON.stringify({
        pid: 999, nonce: 'dead', engine: 'unity', mode: 'headless', startedAt: '2026-10-18T00:00:00Z', ownedBy: 'cli',
        hostId: os.hostname(), processStart: 'start-999', serverUrl: other,
      }));
    };
    writeDeadLease();
    const { world, deps } = fakeWorld();
    const probed: string[] = [];
    deps.fetchImpl = (async (input: string | URL | Request) => {
      const url = String(input);
      probed.push(url);
      if (url.startsWith(other) || world.serverUp) return new Response('{}', { status: 200 });
      throw new TypeError('fetch failed');
    }) as typeof fetch;

    const session = createUnitySession({ projectPath: project, urls: [LOCAL], token: 'tk', deps });
    expect(await session.closeOwned({ timeoutMs: 100 })).toEqual({ kind: 'not-owned', staleLeaseRemoved: true });
    expect(deps.quitViaPlugin).not.toHaveBeenCalled();

    writeDeadLease();
    const result = await createUnitySession({ projectPath: project, urls: [LOCAL], deps }).ensure();
    expect(result).toMatchObject({ ready: LOCAL, source: 'started' });
    expect(probed.some(url => url.startsWith(other))).toBe(false);
  });

  it('falls back to the OS polite quit when the plugin refuses', async () => {
    const { world, deps } = fakeWorld();
    world.quitAccepted = false;
    const session = createUnitySession({ projectPath: project, urls: [LOCAL], deps });
    const { lease } = await session.ensure();

    expect(await session.closeOwned({ timeoutMs: 50 })).toEqual({ kind: 'still-running', pid: lease!.pid });
    expect(deps.requestOsClose).toHaveBeenCalledWith(lease!.pid);
    expect(hasLease()).toBe(true);
  });

  it('never closes an editor it did not start', async () => {
    const { world, deps, userEditor } = fakeWorld();
    world.serverUp = true;
    userEditor();
    const session = createUnitySession({ projectPath: project, urls: [LOCAL], deps });
    await session.ensure();

    expect(await session.closeOwned()).toEqual({ kind: 'not-owned', staleLeaseRemoved: false });
    expect(deps.quitViaPlugin).not.toHaveBeenCalled();
    expect(world.alive.has(1111)).toBe(true);
  });

  it('stops our headless editor before a windowed open', async () => {
    const { deps } = fakeWorld();
    const session = createUnitySession({ projectPath: project, urls: [LOCAL], deps });
    const { lease } = await session.ensure();
    expect(await session.prepareWindowOpen({ timeoutMs: 1000 })).toEqual({ kind: 'proceed', stoppedPid: lease!.pid });
    expect(deps.quitViaPlugin).toHaveBeenCalledTimes(1);
  });

  it('reports a missing editor of the project version', async () => {
    const { deps } = fakeWorld();
    deps.findEditor = vi.fn(async () => null);
    const error = await createUnitySession({ projectPath: project, urls: [LOCAL], deps }).ensure().catch(e => e);
    expect(error).toBeInstanceOf(EditorSessionError);
    expect(error).toMatchObject({ reason: 'no-editor-binary' });
    expect(error.message).toContain('Unity Editor 2022.3.62f3 is not installed.');
    expect(deps.findEditor).toHaveBeenCalledWith('2022.3.62f3');
  });

  it('forgets a discovered editor path that fails to start, but never an explicit one', async () => {
    const { deps } = fakeWorld();
    deps.processOps = { ...deps.processOps, spawnDetached: async () => { throw new Error('EACCES'); } };
    deps.forgetEditor = vi.fn();
    const error = await createUnitySession({ projectPath: project, urls: [LOCAL], deps }).ensure().catch(e => e);
    expect(error).toMatchObject({ reason: 'launch-failed' });
    expect(deps.forgetEditor).toHaveBeenCalledWith('2022.3.62f3');

    const explicit = path.join(project, 'Unity');
    fs.writeFileSync(explicit, '');
    deps.forgetEditor = vi.fn();
    await createUnitySession({ projectPath: project, urls: [LOCAL], editorPath: explicit, deps }).ensure().catch(() => {});
    expect(deps.forgetEditor).not.toHaveBeenCalled();
  });

  it('exposes the quit tool name the plugin registers', () => {
    expect(SESSION_QUIT_TOOL).toBe('editor-session-quit');
  });
});
