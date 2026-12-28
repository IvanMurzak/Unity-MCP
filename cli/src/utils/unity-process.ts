import { execFileSync, execSync } from 'child_process';
import * as fs from 'fs';
import { platform } from 'os';
import * as path from 'path';
import { commandLineFlagValues, samePath } from '@baizor/gamedev-cli-core';
import { verbose } from './ui.js';

/** The user's locale when it is a UTF-8 one (on macOS also the bare `UTF-8` Terminal sets), else a UTF-8 one of ours. */
function psEnv(env: NodeJS.ProcessEnv, mac: boolean): NodeJS.ProcessEnv {
  const locale = env.LC_ALL || env.LC_CTYPE || env.LANG || '';
  return (mac ? /utf-?8/i : /\.utf-?8/i).test(locale) ? env : { ...env, LC_ALL: mac ? 'en_US.UTF-8' : 'C.UTF-8' };
}
/**
 * Windows PowerShell writes its own code page, which loses the names in another script: ask for UTF-8 first. Always with
 * `windowsHide` (a console of its own): the setting outlives PowerShell in a shared one, so the user's would stay on UTF-8.
 */
const POWERSHELL_UTF8 = '[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); ';

function powershell(command: string): string {
  return execFileSync('powershell.exe', ['-NoProfile', '-Command', POWERSHELL_UTF8 + command],
    { encoding: 'utf-8', timeout: 10000, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
}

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

/**
 * The `-projectPath` as the command line writes it, from cli-core's candidates for its value. A `ps` line has no quotes, so
 * the value may run on into the next arguments (`-projectPath /p/My Game -logFile x`): the longest start of it that exists
 * is the one meant. Undefined when the command line names no project.
 */
function projectArgument(commandLine: string): string | undefined {
  const values = commandLineFlagValues(commandLine, '-projectPath');
  const [first] = values;
  if (first === undefined || commandLine.includes(`"${first}"`)) return first?.trim();
  // Windows quotes a path with a space: no disk read there (an offline network share would block it).
  if (platform() === 'win32') return first.split(/\s/, 1)[0];
  const longest = values.reduce((a, b) => (b.length > a.length ? b : a));
  for (let value = longest; value; value = value.replace(/\s*\S+$/, '')) if (fs.existsSync(value)) return value;
  return first.trim();
}

/** Options quoted by themselves written plainly: Unity 6 quotes every argument of the processes it starts. */
function plainOptions(commandLine: string): string {
  return commandLine.replace(/(\s)"(-[^"\s]*)"(?=\s|$)/g, '$1$2');
}

/** Unity's options of a command line: no quoted value and no project path, whose words may look like options. */
function unityOptions(commandLine: string): string {
  const project = projectArgument(commandLine);
  return plainOptions(project && /\s/.test(project) ? commandLine.split(project).join(' ') : commandLine).replace(/"[^"]*"/g, ' ');
}

/**
 * Unity's background asset-import workers run the same Unity binary with the same `-projectPath`
 * (`-batchMode -name AssetImportWorker0 ... -parentPid <editor>`); they are not the Editor.
 */
export function isAssetImportWorker(commandLine: string): boolean {
  return /-name\s+"?AssetImportWorker/i.test(plainOptions(commandLine));
}

const BATCH_MODE = /(?:^|\s)-batchmode(?=\s|$)/i;
const BATCH_JOB = /(?:^|\s)-(?:quit|executeMethod|runTests|runEditorTests|build|build\w*Player)(?=\s|$)/i;

/**
 * A `-batchmode` run: a build, a test run or a headless editor. It has no window (and shows no dialog), and Unity locks
 * the project for it, so it is never the editor a person has open, and no editor can open beside it.
 */
export function isBatchModeEditor(commandLine: string): boolean {
  return BATCH_MODE.test(unityOptions(commandLine));
}

/**
 * A batch run with a job of its own that ends by itself: a build (`-build…Player`, Unity 6 `-build <path>`), a test run
 * (`-runTests`, the older `-runEditorTests`), a script (`-executeMethod`) or anything with `-quit`. Unlike a headless
 * editor it serves nobody, and it is not the CLI's to end.
 */
export function isBatchJob(commandLine: string): boolean {
  const options = unityOptions(commandLine);
  return BATCH_MODE.test(options) && BATCH_JOB.test(options);
}

/** The program of a command line (before its first option) is the Unity editor. */
// `Unity Hub` is not the editor: after the program name must come an option (or nothing), never another word.
// A quoted program is parsed as one path, so option-like text inside it (`C:\Editors - 6000\Editor\Unity.exe`)
// does not reject a genuine editor; the `.exe` name matches in any case, as Windows runs the same file.
// Unquoted (`ps` drops the quotes), spaces in the path are allowed too: only a real option token ends the
// program — a `-` attached to a word with no path separator in it (`-projectPath`), never a folder named
// `Editors - 6000` or `-6000` on the way to the editor binary.
const UNITY_PROGRAM = /^\s*(?:"(?:[^"]*[\\/])?(?:Unity|[Uu][Nn][Ii][Tt][Yy]\.[Ee][Xx][Ee])"|(?:(?:(?!\s-(?!\s)[^\s\\/]*(?:\s|$))[^"])*[\\/])?(?:Unity|[Uu][Nn][Ii][Tt][Yy]\.[Ee][Xx][Ee]))(?=(?:["\s]+-)|["\s]*$)/;

/**
 * Whether the live process `pid`, which the project's lockfile names but the process list did not match to the project, is
 * `editor` (or may be: its command line cannot be read), a batch `job`, or `other`: an import worker, another project's
 * editor, or a program that got the PID of an editor that is gone.
 */
export function lockHolderKind(pid: number, projectPath: string): 'editor' | 'job' | 'other' {
  let commandLine: string;
  try {
    commandLine = (platform() === 'win32'
      ? powershell(`(Get-CimInstance Win32_Process -Filter "ProcessId=${pid}").CommandLine`)
      : execFileSync('ps', ['-ww', '-o', 'args=', '-p', String(pid)], { encoding: 'utf-8', env: psEnv(process.env, platform() === 'darwin'), timeout: 5000, stdio: ['pipe', 'pipe', 'pipe'] })).trim();
  } catch (err) {
    verbose(`Could not read the command line of PID ${pid}: ${err instanceof Error ? err.message : String(err)}`);
    return 'editor';
  }
  if (!commandLine) return 'editor';
  if (!UNITY_PROGRAM.test(commandLine) || isAssetImportWorker(commandLine)) return 'other';
  const project = projectArgument(commandLine);
  if (project !== undefined && path.isAbsolute(project) && !samePath(project, projectPath)) return 'other';
  return isBatchJob(commandLine) ? 'job' : 'editor';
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

  const add = (pid: number, commandLine: string): void => {
    // The POSIX list is `ps | grep -i Unity`, which also names Unity Hub and
    // this CLI itself; only the editor program counts (as in lockHolderKind),
    // or a Hub/CLI process naming the project reads as a running editor.
    if (!Number.isFinite(pid) || pid === 0 || !UNITY_PROGRAM.test(commandLine) || isAssetImportWorker(commandLine)) return;
    const project = projectArgument(commandLine);
    if (project) results.push({ pid, projectPath: path.resolve(project), commandLine });
  };

  try {
    if (os === 'win32') {
      const output = powershell("Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | Select-Object ProcessId,CommandLine | ForEach-Object { $_.ProcessId.ToString() + '|||' + $_.CommandLine }");
      for (const line of output.split('\n')) {
        const sepIdx = line.indexOf('|||');
        if (sepIdx !== -1) add(parseInt(line.substring(0, sepIdx).trim(), 10), line.substring(sepIdx + 3).trim());
      }
    } else {
      // macOS / Linux
      const output = execSync(
        "ps -eo pid,args | grep -i '[U]nity' || true",
        { encoding: 'utf-8', env: psEnv(process.env, os === 'darwin'), timeout: 5000, stdio: ['pipe', 'pipe', 'pipe'] }
      );
      for (const line of output.split('\n')) {
        const match = line.trim().match(/^(\d+)\s+(.*)$/);
        if (match) add(parseInt(match[1], 10), match[2]);
      }
    }
  } catch (err) {
    verbose(`Failed to list Unity processes: ${err instanceof Error ? err.message : String(err)}`);
  }

  verbose(`Found ${results.length} Unity process(es)`);
  return results;
}
