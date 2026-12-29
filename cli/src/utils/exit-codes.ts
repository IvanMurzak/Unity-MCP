// Process exit codes, shared by unity-mcp-cli, unreal-mcp-cli and godot-cli: the contract lives in
// @baizor/gamedev-cli-core, so a script or an agent can tell "fix the command line" from "the editor failed" from
// "the tests failed" without reading messages.

import type { ExitCodeValue as SharedExitCodeValue } from '@baizor/gamedev-cli-core';

export { ExitCode, EXIT_CODES as EXIT_CODE_DESCRIPTIONS } from '@baizor/gamedev-cli-core';

/** 4: `LEGAL_REFUSAL` (legal-refusal.ts), which cli-core 0.14.0 does not have yet. */
export type ExitCodeValue = SharedExitCodeValue | 4;
