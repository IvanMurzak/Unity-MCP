import { execFileSync, execSync } from 'child_process';
import * as fs from 'fs';
import { platform } from 'os';
import * as path from 'path';
import { verbose } from './ui.js';

/**
 * `ps` prints what its locale cannot show as `?` (the C locale of a service, an agent's shell or an app macOS started), so
 * a project in a folder named in another script was never found.
 */
const PS_ENV: NodeJS.ProcessEnv = { ...process.env, LC_ALL: platform() === 'darwin' ? 'en_US.UTF-8' : 'C.UTF-8' };
/** Windows PowerShell writes its own code page, which loses the same names: ask for UTF-8 first. */
const POWERSHELL_UTF8 = '[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); ';

export interface UnityProcess {
  pid: number;
  projectPath: string;
  commandLine: string;
}

/**
 * Check if a Unity Editor process is running with the given project path.
 * Returns process info if found, null otherwise.
 */
export function findUnityProcess(projectPath: string): UnityProcess | null {
  const isWindows = platform() === 'win32';
  const key = (p: string): string => (isWindows ? p.toLowerCase() : p);
  const processes = listUnityProcesses();
  // Plain paths first: realpath does I/O, and an offline network share can block it for the SMB timeout.
  const resolvedTarget = key(path.resolve(projectPath));
  const realTarget = key(canonicalPath(projectPath));
  for (const pass of ['resolved', 'real'] as const) {
    for (const proc of processes) {
      const match = pass === 'resolved'
        ? key(proc.projectPath) === resolvedTarget
        : !proc.projectPath.startsWith('\\\\') && key(canonicalPath(proc.projectPath)) === realTarget;
      if (match) {
        verbose(`Found Unity process PID ${proc.pid} with project: ${proc.projectPath}`);
        return proc;
      }
    }
  }

  verbose(`No Unity process found for project: ${projectPath}`);
  return null;
}

/**
 * The absolute path with symlinks resolved, so `/tmp/x` and `/private/tmp/x` (macOS) or a junction and its target name
 * the same project. A path that does not exist (or cannot be read) stays as `path.resolve` gives it.
 */
export function canonicalPath(p: string): string {
  const resolved = path.resolve(p);
  try {
    return fs.realpathSync.native(resolved);
  } catch {
    return resolved;
  }
}

/** A command line with the options quoted by themselves written plainly: Unity 6 quotes every argument of its workers. */
function plainOptions(commandLine: string): string {
  return commandLine.replace(/(\s)"(-[^"\s]*)"(?=\s|$)/g, '$1$2');
}

/**
 * Unity's background asset-import workers run the same Unity binary with the same `-projectPath`
 * (`-batchMode -name AssetImportWorker0 ... -parentPid <editor>`); they are not the Editor.
 */
export function isAssetImportWorker(commandLine: string): boolean {
  return /-name\s+"?AssetImportWorker/i.test(plainOptions(commandLine));
}

/**
 * A `-batchmode` run: a build, a test run or a headless editor. It has no window (and shows no dialog), and Unity locks
 * the project for it, so it is never the editor a person has open, and no editor can open beside it.
 */
export function isBatchModeEditor(commandLine: string): boolean {
  return /(^|\s)-batchmode(\s|$)/i.test(plainOptions(commandLine));
}

/**
 * A batch run with a job of its own that ends by itself: a build, a test run, a script (`-quit`, `-executeMethod`,
 * `-runTests`, `-build…Player`, `-buildTarget` with `-quit`). Unlike a headless editor it serves nobody, and it is not
 * the CLI's to end.
 */
export function isBatchJob(commandLine: string): boolean {
  return isBatchModeEditor(commandLine) && /(^|\s)-(?:quit|executeMethod|runTests|build\w*Player)(\s|$)/i.test(plainOptions(commandLine));
}

/** Why a command cannot work on the project while Unity runs it in batch mode. */
export function batchRunMessage(pid: number): string {
  return `Unity is running this project in batch mode (PID ${pid}), so the editor cannot open it now. ` +
    'Wait for that run to finish (or stop it), then open the editor again.';
}

/**
 * List all running Unity Editor processes with their project paths (asset-import workers excluded).
 */
function listUnityProcesses(): UnityProcess[] {
  const os = platform();
  const results: UnityProcess[] = [];

  try {
    let lines: string[];

    if (os === 'win32') {
      const psCommand = "Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | Select-Object ProcessId,CommandLine | ForEach-Object { $_.ProcessId.ToString() + '|||' + $_.CommandLine }";
      const output = execFileSync(
        'powershell.exe',
        ['-NoProfile', '-Command', POWERSHELL_UTF8 + psCommand],
        { encoding: 'utf-8', timeout: 10000, stdio: ['pipe', 'pipe', 'pipe'] }
      );
      lines = output.split('\n').filter(l => l.trim().length > 0);

      for (const line of lines) {
        const sepIdx = line.indexOf('|||');
        if (sepIdx === -1) continue;

        const pid = parseInt(line.substring(0, sepIdx).trim(), 10);
        const commandLine = line.substring(sepIdx + 3).trim();

        if (!Number.isFinite(pid) || pid === 0) continue;
        if (isAssetImportWorker(commandLine)) continue;

        const projectPathMatch = plainOptions(commandLine).match(/-projectPath\s+"([^"]+)"/i)
          ?? plainOptions(commandLine).match(/-projectPath\s+(\S+)/i);

        if (projectPathMatch) {
          results.push({
            pid,
            projectPath: path.resolve(projectPathMatch[1].trim()),
            commandLine,
          });
        }
      }
    } else {
      // macOS / Linux
      const output = execSync(
        "ps -eo pid,args | grep -i '[U]nity' || true",
        { encoding: 'utf-8', env: PS_ENV, timeout: 5000, stdio: ['pipe', 'pipe', 'pipe'] }
      );
      lines = output.split('\n').filter(l => l.trim().length > 0);

      for (const line of lines) {
        const match = line.trim().match(/^(\d+)\s+(.*)$/);
        if (!match) continue;

        const pid = parseInt(match[1], 10);
        const commandLine = match[2];

        if (!commandLine.includes('-projectPath')) continue;
        if (isAssetImportWorker(commandLine)) continue;

        const projectPathMatch = plainOptions(commandLine).match(/-projectPath\s+"([^"]+)"/)
          ?? plainOptions(commandLine).match(/-projectPath\s+(\S+)/);

        if (projectPathMatch) {
          results.push({
            pid,
            projectPath: path.resolve(projectPathMatch[1].trim()),
            commandLine,
          });
        }
      }
    }
  } catch (err) {
    verbose(`Failed to list Unity processes: ${err instanceof Error ? err.message : String(err)}`);
  }

  verbose(`Found ${results.length} Unity process(es)`);
  return results;
}
