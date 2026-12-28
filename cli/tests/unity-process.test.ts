import { describe, it, expect, afterEach, beforeEach, vi } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

describe('findUnityProcess', () => {
  afterEach(() => {
    vi.doUnmock('child_process');
    vi.doUnmock('os');
    vi.resetModules();
  });

  it('uses direct powershell execution on Windows and parses quoted project paths with spaces', async () => {
    const projectPath = 'E:\\Game Projects\\Demo';
    const commandLine = `"D:\\Program Files\\Unity Hub\\Editors\\6000.5.0b8\\Editor\\Unity.exe" -projectpath "${projectPath}"`;
    const execFileSyncMock = vi.fn(() => `107820|||${commandLine}\n`);
    const execSyncMock = vi.fn();

    vi.doMock('os', async (importOriginal) => {
      const actual = await importOriginal<typeof import('os')>();
      return {
        ...actual,
        platform: () => 'win32',
      };
    });
    vi.doMock('child_process', () => ({
      execFileSync: execFileSyncMock,
      execSync: execSyncMock,
    }));

    const { findUnityProcess } = await import('../src/utils/unity-process.js');
    const result = findUnityProcess(projectPath);

    expect(result).not.toBeNull();
    expect(result?.pid).toBe(107820);
    expect(result?.projectPath).toBe(path.resolve(projectPath));
    expect(result?.commandLine).toBe(commandLine);
    expect(execSyncMock).not.toHaveBeenCalled();
    expect(execFileSyncMock).toHaveBeenCalledWith(
      'powershell.exe',
      expect.arrayContaining(['-NoProfile', '-Command']),
      expect.objectContaining({ timeout: 10000 }),
    );
  });

  it('skips asset-import workers of the same project and returns the Editor (macOS / Linux)', async () => {
    const projectPath = '/Users/dev/Game';
    const unity = '/Applications/Unity/Hub/Editor/6000.6.3f1/Unity.app/Contents/MacOS/Unity';
    const worker = `24435 ${unity} -adb2 -batchMode -noUpm -name AssetImportWorkerHW2 -projectPath ${projectPath} -logFile Logs/AssetImportWorkerHW2.log -parentPid 33383`;
    const editor = `33383 ${unity} -projectPath ${projectPath}`;
    const execSyncMock = vi.fn(() => `${worker}\n${editor}\n`);

    vi.doMock('os', async (importOriginal) => {
      const actual = await importOriginal<typeof import('os')>();
      return { ...actual, platform: () => 'darwin' };
    });
    vi.doMock('child_process', () => ({ execFileSync: vi.fn(), execSync: execSyncMock }));

    const { findUnityProcess } = await import('../src/utils/unity-process.js');
    expect(findUnityProcess(projectPath)?.pid).toBe(33383);
  });

  it('skips asset-import workers on Windows', async () => {
    const projectPath = 'E:\\Game';
    const exe = '"C:\\Unity\\Editor\\Unity.exe"';
    const execFileSyncMock = vi.fn(() =>
      `100|||${exe} -batchMode -name AssetImportWorker0 -projectPath "${projectPath}" -parentPid 200\n` +
      `200|||${exe} -projectPath "${projectPath}"\n`);

    vi.doMock('os', async (importOriginal) => {
      const actual = await importOriginal<typeof import('os')>();
      return { ...actual, platform: () => 'win32' };
    });
    vi.doMock('child_process', () => ({ execFileSync: execFileSyncMock, execSync: vi.fn() }));

    const { findUnityProcess } = await import('../src/utils/unity-process.js');
    expect(findUnityProcess(projectPath)?.pid).toBe(200);
  });
});

/** The module on `platform`, its process list being `rows` and `ps -p` / the CIM query of one PID answering `one`. */
async function unityProcesses(platform: string, rows: string[], one = '') {
  vi.resetModules();
  vi.doMock('os', async (original) => ({ ...(await original<typeof import('os')>()), platform: () => platform }));
  vi.doMock('child_process', () => ({
    execFileSync: vi.fn((_file: string, args: string[]) => (args.join(' ').includes("Name='Unity.exe'") ? rows.join('\n') : one)),
    execSync: vi.fn(() => rows.join('\n')),
  }));
  return import('../src/utils/unity-process.js');
}

describe('a process list without quotes (macOS, Linux)', () => {
  const UNITY = '/opt/unity/Editor/Unity';
  let root: string;
  beforeEach(() => { root = fs.mkdtempSync(path.join(os.tmpdir(), 'unity process ')); });
  afterEach(() => {
    vi.doUnmock('child_process'); vi.doUnmock('os'); vi.resetModules(); vi.unstubAllEnvs();
    fs.rmSync(root, { recursive: true, force: true });
  });
  const folder = (name: string) => { const dir = path.join(root, name); fs.mkdirSync(dir, { recursive: true }); return dir; };

  it('finds a project in a folder with spaces, and the option in any case', async () => {
    const game = folder('My Game'), copy = folder('My Game - Copy');
    const rows = [`10 ${UNITY} -projectPath ${game} -useHub -hubIPC`, `11 ${UNITY} -batchmode -projectpath ${copy}`];
    const { findUnityProcess } = await unityProcesses('linux', rows);
    expect(findUnityProcess(game)?.pid).toBe(10);
    expect(findUnityProcess(copy)?.pid).toBe(11);
  });

  it('a non-editor process naming the project is not the editor', async () => {
    const game = folder('Game');
    // `ps | grep -i Unity` also lists Unity Hub and this CLI itself; either
    // naming the project with -projectPath must not read as a running editor
    // (open would skip its launch, run-tests would refuse the project).
    const rows = [
      `20 /Applications/Unity Hub.app/Contents/MacOS/Unity Hub -projectPath ${game}`,
      `21 node /work/unity-mcp-cli/bin.js open -projectPath ${game}`,
    ];
    const { findUnityProcess } = await unityProcesses('linux', rows);
    expect(findUnityProcess(game)).toBeNull();
  });

  it('a quoted editor path with option-like text, and UNITY.EXE in any case, are the editor (Windows)', async () => {
    const game = 'E:\\Game';
    const rows = [
      `30|||"C:\\Editors - 6000\\Editor\\Unity.exe" -projectPath "${game}"`,
      `31|||C:\\Unity\\Editor\\UNITY.EXE -projectPath "${game}"`,
      `32|||"C:\\Program Files\\Unity Hub\\Unity Hub.exe" -projectPath "${game}"`,
    ];
    const { findUnityProcess } = await unityProcesses('win32', rows);
    expect(findUnityProcess(game)?.pid).toBe(30);
    const { findUnityProcess: findUpper } = await unityProcesses('win32', rows.slice(1));
    expect(findUpper(game)?.pid).toBe(31);
    const { findUnityProcess: findHub } = await unityProcesses('win32', rows.slice(2));
    expect(findHub(game)).toBeNull();
  });

  it('an unquoted editor path with spaces and option-like folders is the editor', async () => {
    const game = folder('Game');
    // `ps` drops the quotes: the program path itself may hold spaces and a
    // ` - ` folder; only a real option token ends it. Hub/CLI stay excluded.
    const rows = [
      `40 /opt/Editors - 6000/Editor/Unity -projectPath ${game}`,
      `41 /opt/My Unity/Editor/Unity -projectPath ${game}`,
      `42 /Applications/Unity Hub.app/Contents/MacOS/Unity Hub -projectPath ${game}`,
      `43 node /work/unity-mcp-cli/bin.js open -projectPath ${game}`,
    ];
    const { findUnityProcess } = await unityProcesses('linux', rows);
    expect(findUnityProcess(game)?.pid).toBe(40);
    const { findUnityProcess: findSpaced } = await unityProcesses('linux', rows.slice(1));
    expect(findSpaced(game)?.pid).toBe(41);
    const { findUnityProcess: findHub } = await unityProcesses('linux', rows.slice(2));
    expect(findHub(game)).toBeNull();
    const gameWin = 'E:\\Game';
    const winRows = [`44|||C:\\Editors - 6000\\Editor\\Unity.exe -projectPath "${gameWin}"`];
    const { findUnityProcess: findWin } = await unityProcesses('win32', winRows);
    expect(findWin(gameWin)?.pid).toBe(44);
  });

  it('words of the project path are no options', async () => {
    const odd = folder('My -batchmode -quit game');
    const { isBatchModeEditor, isBatchJob } = await unityProcesses('linux', []);
    expect(isBatchModeEditor(`${UNITY} -projectPath ${odd} -useHub`)).toBe(false);
    expect(isBatchJob(`${UNITY} -batchmode -projectPath ${odd}`)).toBe(false);
    expect(isBatchModeEditor('"C:\\Unity.exe" -projectPath "D:\\My -batchmode game"')).toBe(false);
    expect(isBatchJob('"C:\\Unity.exe" -batchmode -projectPath "D:\\My -quit game"')).toBe(false);
  });

  it("ps runs in the user's locale when it is UTF-8, in ours otherwise", async () => {
    const localeFor = async (locale: Record<string, string>) => {
      for (const name of ['LC_ALL', 'LC_CTYPE', 'LANG']) vi.stubEnv(name, locale[name] ?? '');
      (await unityProcesses('linux', [])).findUnityProcess('/p');
      const { execSync } = await import('child_process');
      return (vi.mocked(execSync).mock.calls[0]![1] as { env: NodeJS.ProcessEnv }).env.LC_ALL;
    };
    expect(await localeFor({ LANG: 'de_DE.UTF-8' })).toBe('');
    expect(await localeFor({ LANG: 'C' })).toBe('C.UTF-8');
  });

  it("the lockfile's process is judged by its own command line", async () => {
    const project = folder('Game'), other = folder('Other');
    const kind = async (commandLine: string) => (await unityProcesses('linux', [], commandLine)).lockHolderKind(77, project);
    expect(await kind(`${UNITY} -projectPath ${project}`)).toBe('editor');
    expect(await kind(`${UNITY} -projectPath ./Game`)).toBe('editor');
    expect(await kind('')).toBe('editor'); // unreadable
    expect(await kind(`${UNITY} -batchmode -quit -projectPath ${project} -executeMethod Build.All`)).toBe('job');
    expect(await kind(`${UNITY} -projectPath ${other}`)).toBe('other');
    expect(await kind(`node /work/unity-mcp-cli/bin.js status ${project}`)).toBe('other');
  });

  it('close never takes the build the lockfile names for an editor, even when the process list has none', async () => {
    const project = folder('Game');
    fs.mkdirSync(path.join(project, 'Temp'));
    const pid = Buffer.alloc(4);
    pid.writeUInt32LE(process.pid);
    fs.writeFileSync(path.join(project, 'Temp', 'UnityLockfile'), pid);
    const resolve = async (rows: string[], one = '') => { await unityProcesses('linux', rows, one); return (await import('../src/commands/close.js')).resolveProjectUnity(project, 'linux'); };
    expect(await resolve([], `${UNITY} -batchmode -quit -projectPath ${project}`)).toEqual({ kind: 'batch', pid: process.pid });
    expect(await resolve([], `${UNITY} -projectPath ${project}`)).toEqual({ kind: 'editor', pid: process.pid });
    expect(await resolve([], '/usr/bin/vim notes.txt')).toBeNull();
    expect(await resolve([`12 ${UNITY} -batchmode -runTests -projectPath ${project}`])).toEqual({ kind: 'batch', pid: 12 });
    expect(await resolve([`13 ${UNITY} -projectPath ${project}`])).toEqual({ kind: 'editor', pid: 13 });
  });
});

describe('the rows a real Unity 6000.3 gives on Windows', () => {
  afterEach(() => { vi.doUnmock('child_process'); vi.doUnmock('os'); vi.resetModules(); });

  it('the editor with every argument quoted is found, its import workers are not, in a console of its own', async () => {
    const exe = '"C:\\UnityEditor\\6000.3.27f1\\Editor\\Unity.exe"';
    for (const name of ['Игра -game test', 'My -batchmode -quit game']) {
      const worker = `34084|||${exe} "-adb2" "-batchMode" "-noUpm" "-name" "AssetImportWorker0" "-projectPath" "C:/Temp/${name}" "-parentPid" "69140" "-gc-helper-count" "1" "-name" "AssetImport"`;
      const editor = `69140|||${exe} "-batchmode" "-projectPath" "C:\\Temp\\${name}" "-logFile" "C:\\Temp\\unity.log"`;
      const { findUnityProcess, isBatchJob, isBatchModeEditor } = await unityProcesses('win32', [worker, editor]);
      const found = findUnityProcess(`C:\\Temp\\${name}`)!;
      expect(found.pid).toBe(69140);
      expect([isBatchModeEditor(found.commandLine), isBatchJob(found.commandLine)]).toEqual([true, false]);
      const { execFileSync } = await import('child_process');
      // Otherwise the user's own console stays on code page 65001.
      expect((vi.mocked(execFileSync).mock.calls[0] as unknown[])[2]).toMatchObject({ windowsHide: true });
    }
  });
});

describe('isBatchModeEditor', () => {
  it('a build, a test run and a headless editor are; an editor with a window is not', async () => {
    const { isBatchModeEditor } = await import('../src/utils/unity-process.js');
    expect(isBatchModeEditor('/opt/Unity -batchmode -quit -projectPath /p -executeMethod Build.All')).toBe(true);
    expect(isBatchModeEditor('"C:\\Unity\\Unity.exe" -projectPath "D:\\p" -batchMode')).toBe(true);
    expect(isBatchModeEditor('/opt/Unity -projectPath /p -useHub -hubIPC')).toBe(false);
    expect(isBatchModeEditor('/opt/Unity -projectPath /games/my-batchmode-game')).toBe(false);
    // Unity 6 on Windows quotes every argument of the processes it starts.
    expect(isBatchModeEditor('"C:\\Unity\\Unity.exe" "-batchMode" "-projectPath" "D:/p"')).toBe(true);
    const { isAssetImportWorker } = await import('../src/utils/unity-process.js');
    expect(isAssetImportWorker('"C:\\Unity\\Unity.exe" "-batchMode" "-name" "AssetImportWorkerHW0" "-projectPath" "D:/p"')).toBe(true);
    const { isBatchJob } = await import('../src/utils/unity-process.js');
    for (const job of ['-quit', '-executeMethod Build.All', '-runTests -testPlatform EditMode', '-buildWindows64Player out.exe', '-runEditorTests', '-activeBuildProfile Assets/P.asset -build /out']) expect(isBatchJob(`/opt/Unity -batchmode -projectPath /p ${job}`)).toBe(true);
    // A headless editor (a CLI session, or someone's own) may serve tools.
    expect(isBatchJob('/opt/Unity -batchmode -projectPath /p -logFile -')).toBe(false);
    expect(isBatchJob('/opt/Unity -batchmode -projectPath /p -buildTarget Android')).toBe(false);
    expect(isBatchJob('/opt/Unity -projectPath /p -quit')).toBe(false);
  });
});

describe('canonicalPath', () => {
  it('resolves a symlinked directory to its target, and keeps a missing path as resolved', async () => {
    const fs = await import('fs');
    const os = await import('os');
    const { canonicalPath } = await import('../src/utils/unity-process.js');
    const root = fs.realpathSync.native(fs.mkdtempSync(path.join(os.tmpdir(), 'unity-mcp-canon-')));
    try {
      const target = path.join(root, 'Project');
      fs.mkdirSync(target);
      const link = path.join(root, 'Link');
      // Like macOS /tmp → /private/tmp. A junction needs no privilege on Windows.
      fs.symlinkSync(target, link, 'junction');
      expect(canonicalPath(link)).toBe(target);
      expect(canonicalPath(path.join(root, 'missing'))).toBe(path.join(root, 'missing'));
    } finally {
      fs.rmSync(root, { recursive: true, force: true });
    }
  });
});
