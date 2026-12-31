// What to say, and how long to wait, when the saved ai-game.dev sign-in cannot be read or written. Windows encrypts it
// through PowerShell, which may be slow, blocked or missing. The same file in unity-mcp-cli, godot-cli and unreal-mcp-cli.

import * as fs from 'fs';
import {
  MachineCredentialStore,
  MachineCredentialStoreUnwritableError,
  getOrMintProjectKey,
  regenerateProjectKey,
  type CredentialCodecFailure,
  type CredentialStatus,
  type MachineCredentialProvider,
  type ProjectKeyResolver,
} from '@baizor/gamedev-cli-core';

/**
 * How long a command without a time limit of its own waits for PowerShell to read the sign-in. The first start of
 * PowerShell after a boot takes more than 20 s on some computers.
 */
export const SIGN_IN_READ_LIMIT_MS = 60_000;

/**
 * The least time for reading the sign-in once more after its token was read. The command's own time may be over by then (a
 * renewal, or the wait for the lock), and the token must not be lost for that.
 */
export const SIGN_IN_RECHECK_MS = 5_000;

/** The read ended at its time limit: this says nothing about the sign-in, so never advise to sign in again. */
export const SIGN_IN_READ_TIMEOUT_MESSAGE = 'The saved ai-game.dev sign-in could not be read in time (PowerShell did not answer). '
  + 'This does not mean that you are signed out: retry the command, with a longer --timeout if it has one.';

/** Whether cli-core's error or result says that the saved sign-in could not be read in time. */
export function isReadTimeout(failure: unknown): boolean {
  return !(failure instanceof MachineCredentialStoreUnwritableError)
    && (failure as { codecFailure?: CredentialCodecFailure } | null | undefined)?.codecFailure === 'timeout';
}

/** The warning of a config written without a project key for that reason. */
export const NO_KEY_READ_TIMEOUT_WARNING = `No project key written: the config is URL-only. ${SIGN_IN_READ_TIMEOUT_MESSAGE}`;

/**
 * Whether the store holds a sign-in, usable or not: cli-core's `machineCredentialStatus` without decrypting it, which would
 * block for up to 20 s when PowerShell does not answer.
 */
export function savedSignInStatus(store: MachineCredentialStore = new MachineCredentialStore()): CredentialStatus {
  try {
    return fs.statSync(store.credentialsPath).size > 0 ? 'ok' : 'missing';
  } catch (err) {
    return ['ENOENT', 'ENOTDIR'].includes((err as NodeJS.ErrnoException).code ?? '') ? 'missing' : 'unreadable';
  }
}

/** cli-core's `createProjectKeyResolver`, with a limit for reading the sign-in. */
export function createKeyResolver(credentials: MachineCredentialProvider): ProjectKeyResolver {
  return ({ regenerate, ...request }) =>
    (regenerate ? regenerateProjectKey : getOrMintProjectKey)({ ...request, credentials, readTimeoutMs: SIGN_IN_READ_LIMIT_MS });
}

const NOT_SAVED: Record<CredentialCodecFailure, string> = {
  no_host: 'PowerShell, which Windows needs to encrypt it, could not be started. Add %SystemRoot%\\System32\\WindowsPowerShell\\v1.0 '
    + 'to PATH, or set AIGD_DPAPI_POWERSHELL to the full path of powershell.exe (or pwsh.exe), then try again.',
  timeout: 'PowerShell, which Windows needs to encrypt it, did not answer in time. Close other programs and try again. If that '
    + 'does not help, restart the computer.',
  refused: 'A security policy or an antivirus on this computer blocks PowerShell, which Windows needs to encrypt it. Allow '
    + 'PowerShell (on a managed computer, ask the administrator), then try again.',
  other: 'Windows could not encrypt it. Restart the computer and try again.',
};

/** The error of a failed sign-in; one that could not be saved gets the one reason and what to do about it. */
export function signInError(err: unknown): Error {
  if (err instanceof MachineCredentialStoreUnwritableError) {
    return new Error(`The sign-in could not be saved on this computer. ${NOT_SAVED[err.codecFailure]}`);
  }
  return err instanceof Error ? err : new Error(String(err));
}
