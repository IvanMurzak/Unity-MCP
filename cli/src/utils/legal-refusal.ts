// A free account that has not accepted the new Terms: the server answers each call with HTTP 451 and a text that has the
// link and ends with (LEGAL_ACCEPTANCE_REQUIRED). Only its owner can lift that: no sign-in, retry or other editor does.

import { classifyToolFailure as classifyShared, serverErrorText, type ToolFailureClass, type ToolFailureLike } from '@baizor/gamedev-cli-core';
import type { ExitCodeValue } from './exit-codes.js';

/**
 * Exit code and error code of this refusal. The shared table has them (`ExitCode.LegalAcceptanceRequired`) from the
 * cli-core release after 0.14.0; TODO: read them from there, and drop this file's `classifyToolFailure`, with that pin.
 */
export const LEGAL_REFUSAL = { exitCode: 4, code: 'LEGAL_ACCEPTANCE_REQUIRED' } as const;

/** Any other 451 (a country block, a proxy) is an ordinary HTTP error. */
export function isLegalRefusal(httpStatus: number | undefined, serverText: string | undefined): boolean {
  return httpStatus === 451 && /\bLEGAL_ACCEPTANCE_REQUIRED\b/.test(serverText ?? '');
}

export interface ToolFailureKind {
  exitCode: ExitCodeValue;
  code: ToolFailureClass['code'] | typeof LEGAL_REFUSAL.code;
  httpStatus?: number;
}

/** The shared table of all three engine CLIs, with this refusal also when the installed cli-core does not know it. */
export function classifyToolFailure(failed: ToolFailureLike): ToolFailureKind {
  const refused = failed.reason === 'http-error' && isLegalRefusal(failed.httpStatus, serverErrorText(failed.data) ?? failed.message);
  return refused ? { ...LEGAL_REFUSAL, httpStatus: failed.httpStatus } : classifyShared(failed);
}
