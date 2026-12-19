import { describe, it, expect, afterEach, vi } from 'vitest';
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
    for (const job of ['-quit', '-executeMethod Build.All', '-runTests -testPlatform EditMode', '-buildWindows64Player out.exe']) expect(isBatchJob(`/opt/Unity -batchmode -projectPath /p ${job}`)).toBe(true);
    // A headless editor (a CLI session, or someone's own) may serve tools.
    expect(isBatchJob('/opt/Unity -batchmode -projectPath /p -logFile -')).toBe(false);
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
