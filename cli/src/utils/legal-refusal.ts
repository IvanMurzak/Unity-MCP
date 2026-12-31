// A free account that has not accepted the new Terms: the server answers each call with HTTP 451 and a text that has the
// link and ends with (LEGAL_ACCEPTANCE_REQUIRED). Only its owner can lift that: no sign-in, retry or other editor does.

import { ExitCode, classifyHttpFailure } from '@baizor/gamedev-cli-core';

/** Exit code and error code of this refusal, as in the shared table (`classifyToolFailure`). */
export const LEGAL_REFUSAL = { exitCode: ExitCode.LegalAcceptanceRequired, code: 'LEGAL_ACCEPTANCE_REQUIRED' } as const;

/** Any other 451 (a country block, a proxy) is an ordinary HTTP error. */
export function isLegalRefusal(httpStatus: number | undefined, serverText: string | undefined): boolean {
  return httpStatus !== undefined && classifyHttpFailure(httpStatus, serverText).code === LEGAL_REFUSAL.code;
}
