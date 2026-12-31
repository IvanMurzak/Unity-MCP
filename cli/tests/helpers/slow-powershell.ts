// A machine whose PowerShell never answers, for the CLI as a child process: `NODE_OPTIONS` of a preload in which every
// read of the saved sign-in ends at its time limit, as on Windows. It prints each limit; a read that blocks prints too.
import * as fs from 'fs';
import * as path from 'path';
import { fileURLToPath, pathToFileURL } from 'url';

const CORE = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..', 'node_modules/@baizor/gamedev-cli-core/dist/index.js');

/** `capMs`: no read takes longer than this, so that a test of a long limit is quick; `working`: how many reads work before. */
export function slowPowerShell(dir: string, nodeOptions = '', capMs = 60_000, working = 0): string {
  const preload = path.join(dir, 'slow-powershell.mjs');
  fs.writeFileSync(preload, `import { MachineCredentialStore } from '${pathToFileURL(CORE).href}';
    const late = { status: 'unreadable', reason: 'read timeout', codecFailure: 'timeout' };
    let working = ${working};
    const read = MachineCredentialStore.prototype.readState;
    MachineCredentialStore.prototype.readStateAsync = async function ({ timeoutMs = 120000 } = {}) {
      if (working-- > 0) return read.call(this);
      process.stderr.write('[read limit ' + Math.round(timeoutMs) + ']\\n');
      await new Promise((resolve) => setTimeout(resolve, Math.min(timeoutMs, ${capMs})));
      return late;
    };
    if (!working) MachineCredentialStore.prototype.readState = () => { process.stderr.write('[blocking read]\\n'); return late; };`);
  return `${nodeOptions} --import ${pathToFileURL(preload).href}`;
}

/** The limits of the reads, in the order they began. */
export const readLimits = (output: string): number[] => [...output.matchAll(/\[read limit (\d+)\]/g)].map((m) => Number(m[1]));
