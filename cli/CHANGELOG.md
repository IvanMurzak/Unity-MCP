# Changelog

All notable changes to `unity-mcp-cli` will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

The CLI is released with the plugin, at the same version. A version without a section here has no recorded CLI changes.

## [Unreleased]

## [2.5.0] - 2027-01-02

### Fixed — Windows: a PowerShell that does not answer no longer holds a command past its time

- Reading the saved sign-in ends with the command's `--timeout`, and after 60 s where none is given; it could take 120 s. The command
  then says that the sign-in could not be read in time and to retry, no longer to sign in again. `login` says so too, instead of
  "Already signed in" (DEV-1242).
- When a sign-in cannot be saved, the message names the one reason and what to do about it, not three possible ones (DEV-1044).

### Fixed — the saved sign-in

With `@baizor/gamedev-cli-core` 0.16.0:

- A sign-in on another server replaces the saved one and, where possible, signs it out on its own server; `login` says so. Before, the
  old tokens could be kept and sent to the new server (DEV-1336).
- A project key is no longer cached for the wrong account when someone signs in as another one meanwhile (DEV-1333).
- Library: when the sign-in has to be renewed, two `runTool` calls at once no longer leave one of them without a sign-in (DEV-1327).

## [2.4.1] - 2026-12-30

### Changed — the rest of exit code 4

`commands` lists exit code 4 (an account that must accept the new Terms), and the library's `waitForReady` takes that answer for "the
server is up", as a 401 (DEV-1210).

### Fixed — Windows: a slow PowerShell no longer costs the saved sign-in

- Reading the saved sign-in waits up to 60 s for PowerShell and tries once more; it gave up after 20 s and took the user for signed
  out (DEV-1240). A PowerShell that never answers can therefore hold a command for up to 120 s.
- A renewed sign-in that PowerShell did not save in time is saved again; before, the next command could lose it (DEV-1243).

## [2.4.0] - 2026-12-29

### Changed — an account that must accept the new Terms gets the link and exit code 4

When ai-game.dev refuses an account until it accepts the new Terms (HTTP 451, `LEGAL_ACCEPTANCE_REQUIRED`), `run-tool`,
`run-system-tool`, `rql`, `exec`, `compile`, `tools`, `status` and `wait-for-ready` print the server's text with the link and exit
with the new code `4`; with `--format json` the error is `LEGAL_ACCEPTANCE_REQUIRED` with `httpStatus` 451. They do not renew the
sign-in, wait or start an editor for it, and `tools` does not show the saved list instead. `status` and `wait-for-ready` have the new
state `legal-acceptance-required`. `setup-skills` passes the text on (DEV-1210).

Exit code 4 is in the list that `commands` prints, and the library's `waitForReady` takes this answer for "the server is up" (as a
401), only from the `@baizor/gamedev-cli-core` release after 0.14.0.

## [2.3.0] - 2026-12-27

### Fixed — a tool call may take longer than 5 minutes

`run-tool`, `run-system-tool`, `rql` and `exec` failed with "fetch failed" after 300 seconds, whatever
`--timeout` said (the library functions too, with `timeoutMs`): Node's `fetch` has a limit of its own. Now only the call's timeout
ends it (DEV-1074).

### Changed — `--url` of another server no longer gets the project's token

**Behaviour change:** a command with `--url` and no `--token` sent the token of a Custom project to whatever server the URL named.
It now sends it only to the server the token is for: the URL has the same scheme, host and port as the project's `host`, or both are
local (a project without a `host` uses its local server). Otherwise the command goes on without a token, and when the server
refuses the call it says so. **What to do:** pass the token of that server with `--token`. This applies to `run-tool`,
`run-system-tool`, `rql`, `exec`, `compile`, `tools`, `unity-account`, `setup-skills`, `status`, `wait-for-ready` and to `open`
when it asks a running server. A `--token` and the ai-game.dev sign-in work as before (DEV-981).

The same holds for a project in Cloud mode on a machine that never signed in, where `run-tool`, `run-system-tool`, `rql`, `exec`,
`compile`, `tools` and `unity-account` use the project's local server: they sent it the project's `token` even when `host` is a
remote server (left from Custom mode). Now it is called without a token. **What to do** when it refuses the call: pass the
token of the local server with `--url http://localhost:<port> --token <token>` (the error shows the URL). A server started by
the project's editor with authorization on expects the `token` of `UserSettings/AI-Game-Developer-Config.json`. Or close that
editor and run `login` (DEV-991).

### Fixed — the ai-game.dev sign-in and the token of a remote server no longer go to localhost

Before a call, `run-tool`, `run-system-tool`, `rql`, `exec`, `compile`, `tools` and `unity-account` look for a running editor at
the project's local port, and `open`, `close` and `test` do so for an editor the CLI started. They sent that port the token of
the connection: the ai-game.dev sign-in, or the token of a remote Custom host. Now every server gets its own token only.
Localhost gets the project's `token` when `host` is local or not set, a `--token` in Cloud mode or with a local `--url`, or none. The
call uses the token of the server that answered, and a refusal by the local server no longer renews the sign-in. When the local
server refuses, the error says how to pass its token. When both the local server and the configured one answer and the local one
refuses, what the configured one says counts. Not when that is ai-game.dev, or another machine while no editor runs here: the call could
reach an editor with another project (DEV-997).

Also:

- `open --token` in a Cloud project sends the token to no server when it looks for a running editor: the plugin uses it for a local or
  Custom server only.
- `compile` goes on with the renewed sign-in after ai-game.dev refused the stored one.
- A stored sign-in that another server issued is not sent to ai-game.dev.
- A tool command no longer waits for a sign-in file whose folder is not writable, and at most 40 seconds, or `--timeout` when that is
  shorter, for one that another process has locked. It waited 75 seconds or more in both cases.
- Closing the terminal while the sign-in is renewed no longer loses it, as with Ctrl+C.
- The commands that call a tool refuse a `--token` with a line break before anything starts, and do not print it.

Library: `ensureEditor`, `execCode` and `compileProject` take `credentialFor`, the token per server. Without it `token` goes to
every URL of `probeUrls`, as before.

### Fixed — `status` and `wait-for-ready` say why the server is not ready

`status` printed "MCP server is not reachable" (`HTTP 503`) for a running server with no Unity Editor connected, and the same
for a refused sign-in. It now tells apart no editor connected, a refused sign-in, another HTTP error and a server that does not
answer, each with what to do. When neither the local server nor the configured one is ready, it reports the server that the tool
commands use (the local one in Cloud mode on a machine that was never signed in). `wait-for-ready` names the last of these when it times out (DEV-966).

For scripts:

- The error code of `status` is `NO_EDITOR_CONNECTED`, `SERVER_ERROR` or `UNREACHABLE` (exit `7`; it was always `UNREACHABLE`), or
  `NOT_AUTHENTICATED` with exit `6` (was `7`) when the server refused the sign-in.
  The error has `httpStatus` when the server answered.
- Each entry of `data.servers` also has `reachable` (the server answered), `state` and `httpStatus`. `wait-for-ready` has
  `data.ready`, and `data.servers` on a timeout.
- `wait-for-ready` no longer reports ready on a 401 or 403: tools cannot be called, so it keeps waiting and names the refusal at
  the timeout; a sign-in or a token saved meanwhile is used. The library's `waitForReady` is unchanged.
- An HTTP 200 that is not a ping answer (another web server on the URL) is not ready.
- The project's local server, which both commands check too, no longer gets the token of another server: neither the
  ai-game.dev sign-in, nor the config's token when its `host` is a remote server, nor a `--token` given with a remote `--url` or
  in a project set to a remote Custom host. It is asked with the config's own token when `host` is empty or local, or without
  one. In Cloud mode a `--token` without `--url` still goes to both servers: a local editor may have been started with it
  (DEV-968).
- Both commands renew a stored sign-in that the server refused (401) once, as `run-tool` does; a `--token` is never renewed.
  `--timeout` limits this too, but a renewal already sent is finished and saved, for up to 35 seconds more (longer for an old
  sign-in stored without a client id), so that the sign-in is not lost. Ctrl+C and SIGTERM wait for it as well; pressed or sent
  again after 0.1 seconds, they end the command at once. `wait-for-ready` keeps asking the local server meanwhile (DEV-968).
- A token that the server repeats in its error text is shown as `***` (DEV-968).
- An expired stored sign-in on a read-only disk is a refused sign-in, not a raw `EROFS` error (DEV-968).
- The advice for a sign-in that cannot be used is `login --force`, in the tool commands too: plain `login` does nothing then.
- A token with a line break is a usage error (exit `2`) that does not print the token.

### Fixed — Ctrl+C no longer loses the ai-game.dev sign-in that a tool command renews

`run-tool` and the other commands that use the stored sign-in (`run-system-tool`, `rql`, `exec`, `compile`, `tools`,
`unity-account`, `setup-skills`, `close`) could be ended by Ctrl+C or SIGTERM after the renewal was sent and before it was saved:
the sign-in was lost and `credentials.lock` stayed behind. The first signal now waits until the renewal is saved; pressed or
sent again after 0.1 seconds, it ends the command at once. At any other time, also during a tool call, signals act as before
(DEV-982).

## [2.2.0] - 2026-12-23

### Added — `install-extension AssetLibrary`

The catalogue has an eleventh extension, AI Asset Library (`com.ivanmurzak.unity.mcp.assetlibrary`): find, preview and
import single assets from Unity's Asset Library. It needs Unity 6000.0 or newer. `ExtensionDescriptor` has the optional
`minUnityVersion` for that; `install-extension` (`installExtension`) refuses such an extension in an older project before it
changes anything, and `--list` shows the requirement.

## [2.1.1] - 2026-12-20

### Fixed — `open` no longer calls a batch run "already running"

A `-batchmode` Unity on the project (a build, a test run) was taken for the open editor: `open` (and the library's
`openProject`) reported success and opened nothing. It now fails and says that Unity is running the project in batch mode,
with its PID, because Unity lets one process use a project. A headless editor the CLI started is still closed first.
`open --headless` and `exec` fail the same way, at once, beside a build or a test run. `close` no longer ends one, also when
only the project's lockfile names it, and says that it left it running; it no longer signals another program or another
project's editor that a stale lockfile names.
On macOS and Linux an editor of a project in a folder with spaces, or started with `-projectpath` in another case, is found.
An editor of a project in a folder with a non-Latin name is found too (Windows PowerShell's code page and a C-locale `ps`
lost the name). `status` says when the running Unity is in batch mode (`editor.batchMode` in `--format json`).

## [2.1.0] - 2026-12-15

### Changed — `test` fails when no test ran

A run that executed no test (none matched `--filter` / `--category` / `--assembly`, the project has none for the mode,
or every one was skipped) now exits `6` with the error code `NO_TESTS_RAN` and verdict `no-tests`, and the message and
`data.selection` echo the mode and filters; it used to exit `0` with a warning. The library's `runTests` returns that
verdict with a `message`; its completed result no longer has `warnings` (they only ever carried the zero-test warning).

### Added — `tools` shows whether a tool reads or changes the project

`tools` keeps each tool's MCP behaviour hints from `tools/list` (`readOnlyHint`, `destructiveHint`, `idempotentHint`,
`openWorldHint`): the list marks a tool `[read-only]`, `[modifies]` or `[destructive]`, `tools <name>` prints the hints,
and `--format json` and the saved `tools.json` carry them (`annotations`), so a harness can gate mutating tools without
a hand-made list (DEV-361). A tool that is not read-only and does not say `destructiveHint: false` counts as
destructive, as in the MCP spec. Through the cloud the list comes from the plugin's `unity-tool-list`, which now carries
`readOnlyHint` and `destructiveHint` when asked with `includeHints` (DEV-369), so the cloud shows the same marks; a plugin
before that change shows none there. Hidden tools are listed by name only, without hints. `run-tool` of an unknown tool
adds that the tools of versions before 1.0.0 were replaced by RQL, with a link to the old-id table.

## [1.15.0] - 2026-11-28

### Changed — `exec` and `compile` call `csharp-exec`

The plugin renamed `script-execute` to `csharp-exec` (DEV-314). `exec`, `compile` and the library's `execCode` /
`compileProject` call `csharp-exec`; a plugin from before the rename answers that it has no such tool, and the call is
sent again as `script-execute`. The library exports `buildCSharpExecInput`; `buildScriptExecuteInput` stays as a
deprecated alias.

## [1.12.0] - 2026-11-18

### Added — library: `installUnityEditor` installs a Unity Editor version

`installUnityEditor({ version, hubPath?, onProgress?, signal? })` is the library form of `install-unity`: an editor
already installed (on disk first, then via the Hub CLI) returns `alreadyInstalled: true`; otherwise Unity Hub installs
it (`-- --headless install`, with the changeset read from unity.com for a version off the Hub's releases list) and the
result carries the installed editor's executable. Progress phases: `start`, `hub-located`, `already-installed`,
`resolving-changeset`, `downloading` (with `percent`), `validating`, `installing`, `installed`. `signal` kills the Hub
process and the processes it started; a Hub still running when the host process exits is killed with it, and the Hub
runs without `ELECTRON_RUN_AS_NODE` / `NODE_OPTIONS` (an Electron host's settings would break it). It never installs
Unity Hub: without it the result is `reason: 'hub-not-found'`. Failures carry a `reason` (`invalid-version`,
`hub-not-found`, `changeset-not-found`, `install-failed`, `not-found-after-install`, `aborted`). The `install-unity`
command now runs on the same Hub install core; its terminal output is unchanged.

### Fixed — a Unity Hub AppImage installed by `install-unity` is found again on Linux

`install-unity` saves the Hub as `~/Applications/UnityHub.AppImage`, but only `~/Applications/Unity Hub.AppImage` was
looked for, so every later command installed the Hub again. Both names are found now.

## [1.11.2] - 2026-11-14

### Fixed — finding the installed Unity editor no longer blocks on Unity Hub

The editor of a project's version is looked up on disk first: the Hub's editor folders (default and
`secondaryInstallPath.json`, also a suffixed folder such as `2022.3.4f1-x86_64`) and now the editors Unity Hub lists
in `editors-v2.json` (ones added with "Locate"; on Linux also under `$XDG_CONFIG_HOME/UnityHub`). Only when none of them
has it does the CLI ask Unity Hub (`-- --headless editors --installed`), now asynchronously and for at most 30 s (was
a blocking call of up to 120 s, which hung while the Hub app was open); a list the Hub printed before it hung is kept.
`install-unity` and the "not installed" help list the editors on disk first too. Library: `listEditorsImpl` of
`createProject` may return a promise.

### Fixed — a copied project's lease no longer counts as a live session

`.ai-game-dev/session.json` copied along with a project names the original project's editor. With
`@baizor/gamedev-cli-core` 0.12 (which records the lease's project folder and checks the editor's command line), the
copy's `close`, `open` and `run-tests` never close that editor: the lease is stale in the copy, which starts its own.

### Changed — Node.js 22.14 or later is required

`engines.node` is now `>=22.14.0` (was `^20.19.0 || >=22.12.0`): Node.js 20 is no longer supported. chalk 6, commander 15,
vitest 5 and `@baizor/gamedev-cli-core` 0.11.1 already require Node.js 22 or later (cli-core: 22.14). CI tests the CLI on
Node.js 22, 24 and 26.

## [1.11.1] - 2026-11-12

### Changed — dependencies: chalk 6, commander 15, TypeScript 7, vitest 5

Help text, colours, exit codes and the JSON envelope are unchanged, except that a "too many arguments" usage error now
names the extra arguments (`Expected 1 argument but got 3: a, b, c.`, on stderr and in the envelope `message`; still
exit 2 `USAGE`), and a negative number such as `-1` given as a command argument (or as `rql --schema -1`) is now read
as that value instead of being rejected as `unknown option '-1'`. chalk 6 and commander 15 declare Node.js >= 22; Node.js 20
still works but is no longer supported upstream.

## [1.11.0] - 2026-11-12

### Fixed — a connection dropped mid-call exits 7 `UNREACHABLE`

A socket the server took and then closed — before the answer's headers, in the middle of its body, a reset (`ECONNRESET`,
`EPIPE`, undici's `UND_ERR_SOCKET` "other side closed" / "terminated") — now fails `run-tool`, `run-system-tool`, `exec`,
`rql` and `tools` with exit **7** `UNREACHABLE` (`connection-reset`), the same in all three engine CLIs (one helper,
`networkFailureReason` of `@baizor/gamedev-cli-core` ^0.11.1). It was exit 1 `ERROR` (only an `ECONNRESET` on the first
cause was recognised), and a body cut off after a 200 was read as an empty answer. `tools` exited 7 for most of these
already (an error answer cut off mid-body gave its HTTP status's code, e.g. 6 `TOOL_FAILED` for a 500); it now classifies them the same way. A connect timeout or an unreachable
host (`ETIMEDOUT`, `EHOSTUNREACH`, `ENETUNREACH`) is exit 7 too (was 1).

### Changed — one failure table shared with `unreal-mcp-cli` and `godot-cli`

A failed `run-tool`, `run-system-tool`, `exec`, `rql` or `tools` call is classified by `classifyToolFailure` of
`@baizor/gamedev-cli-core` ^0.11.0, so all three engine CLIs give the same exit code and error code (table in the README,
`errorCodes` in `commands --format json`). The envelope error carries the server's HTTP status:
`errors[{code, message, httpStatus}]`. Behaviour changes:

- `tools <name>` with no matching tool, and `tools --cached` with no saved list: exit **2** `NOT_FOUND` (was 6).
- A failed `tools` read is classified by the same table as `run-tool` (401 → 6 `NOT_AUTHENTICATED`, 503 → 17 `BUSY`,
  a timeout → 14, the cloud's "no game engine connected" → 7, ...) instead of always 7 `UNREACHABLE`.
- HTTP 503 whose error says no engine plugin is connected: exit **7** `UNREACHABLE` (was 17 `BUSY`).
- HTTP 408: exit 14 `TIMEOUT`; HTTP 429: exit 17 `BUSY`; any other 4xx: exit 2 `USAGE` (were 6 `TOOL_FAILED`).
- A call that failed for an unclassified reason: exit **1** `ERROR` (was 6 `TOOL_FAILED`).
- A `--path` / path argument that does not exist or is not a Unity project (no `Assets` folder): exit **2** `NOT_FOUND`
  (was 1), as in the other two CLIs.

### Added

- **`rql '<query>'`: one RQL query without JSON quoting.** A query ending in `set` / `call` goes to `rql-mutate`
  (`--dry-run`, `--max-targets`), any other to `rql-query`; `--schema [type]` runs `rql-schema`; `-f <file>` / `-f -`
  reads the query (a shell may strip the inner quotes). After a change it lists the scene / asset / settings files
  written (Unity saves at once), and an operator spelled as in another language (`startsWith`, `like`) gets a hint.
- **A shorter root `--help` (4.4 KB -> 1.8 KB)**: the everyday commands, the other command names and six RQL recipes;
  a subcommand's help starts with a plain line instead of a box.
- **`test`: Unity tests in a batch-mode editor, no plugin needed.** Runs Unity's own `-runTests` (`--mode`,
  `--filter`, `--category`, `--assembly`, extra editor args after `--`) and takes the verdict from the NUnit report:
  exit 0 passed, 8 failed, 6 no verdict (compile errors listed as `file(line,col): error CS…`, a crash, the project
  already open in an editor), 14 timeout (the editor tree is killed; Ctrl+C stops it too). `--junit-output` writes
  JUnit; `--format github` writes `::error` annotations at the failing test's source line.
- **`compile [--strict]`**: refreshes assets in the project's editor (started headless when none runs), waits for the
  compile and its domain reload, and reports compiler errors/warnings with file, line and column (exit 0 / 6 / 7 / 14).
- **`dialog [--press <button>]`** (Windows, macOS, Linux): lists the modal dialogs blocking the editor and presses a
  button. `status`, `run-tool`, `exec`, `compile` and `wait-for-ready` report a blocking dialog as exit 18
  (`AWAITING_INPUT`). macOS uses System Events (`osascript`, dialog windows and sheets) and needs the Accessibility
  permission of the terminal or agent app; without it `dialog` says where to grant it (System Settings → Privacy &
  Security → Accessibility). Linux reads the AT-SPI accessibility bus through a `python3` helper (PyGObject), on X11
  and Wayland, for GTK dialogs such as Unity's `EditorUtility.DisplayDialog`; it needs `python3-gi` and
  `gir1.2-atspi-2.0` (Debian/Ubuntu names) and a running accessibility bus, and names the missing package or setting
  when one is absent.
- **`tools [name]`**: the AI tools the project's editor offers (one line each with their inputs, or one tool in detail
  with an example call and its schema), read over MCP `tools/list` plus the hidden tools; starts a headless editor when
  needed and saves the list in the project (git-ignored) for `--cached` / `--no-start`. The root `--help` now ends with
  the everyday workflow (`tools`, `run-tool`, `exec`, `compile`, `test`, `status`, `close`). A call to an unknown tool
  points at `tools`, invalid arguments at `tools <name>`.
- **Works without an ai-game.dev sign-in:** in Cloud mode with no sign-in, `exec`, `run-tool`, `compile` and `tools`
  use the project's local server (a started editor serves it, in memory) instead of failing with "not logged in".
- **A headless editor survives script compile errors** (`-ignorecompilererrors`) and logs to
  `Logs/unity-mcp-cli-editor.log`; an editor that exits before it is ready names that log and the compile errors.
- **`commands --format json`**: a manifest of every command, argument, option and exit code, read from the CLI.
- **`--format json|ndjson`** on `run-tool`, `run-system-tool`, `exec`, `status`, `wait-for-ready` and the new
  commands: one result envelope `{success, command, data, errors[{code, message}], warnings}` on stdout, progress and
  logs on stderr; a command-line error still prints an envelope.
- **`run-tool` / `run-system-tool` start a headless editor** like `exec` when none answers (only for a project with
  `ProjectSettings/ProjectVersion.txt`; `--no-start` turns it off), and **`--once`** (also on `exec` and `compile`)
  closes an editor the call started, after the call or when it never became ready.
- Library: `ensureEditor` (the shared start-or-reuse policy), `runTests`, `compileProject`, `ExitCode`; `execCode` takes `once`.

### Changed

- **`setup-skills` works without an editor.** It always writes the `unity-mcp-cli` skill offline (cold-start
  workflow, every `rql` recipe, `compile` / `test`, `--format json`, exit codes and `dialog`; `references/` for depth;
  rendered from `src/lib/cli-guide.ts`, the source of the root `--help`) and `ai-game-dev-app`, then asks a running
  editor for the plugin's per-tool skills as before. A closed editor, a rejected token or an old plugin is now a
  note, not exit 1; `--offline` skips the editor. It never starts a Cloud login any more (that opened a browser
  and signed the machine in from a setup step): a Cloud project without a sign-in gets the CLI skill and the
  steps for the plugin's skills. `references/rql.md` holds the stages, operators, sources and members; the skill's
  description says to read it before the first editor command and that editing scripts alone needs only `compile`.
- **The exit codes, `--format`, the result envelope, the `commands` manifest and the local-server fallback rule
  now come from `@baizor/gamedev-cli-core` 0.9.0** (one contract for the three engine CLIs). `commands --format json` names the exit codes by their `ExitCode` key (`CommandFailed`, was `COMMAND_FAILED`) and adds option `choices`; a failure envelope no command handled names the program when no command is on the command line. An unreadable
  sign-in no longer prints PowerShell's DPAPI exception, and a forced close of an editor unity-mcp-cli started also kills its
  child processes.
- `run-tool` prints the tool's own answer (not a banner plus an escaped JSON envelope; that stays `--raw` /
  `--format json`), a failed call prints the server's error text, and `test` writes its reports to
  `<project>/Logs/` by default. Spinner and progress lines go to stderr.
- **Exit codes follow one table shared with `unreal-mcp-cli` and `godot-cli`:** 2 bad arguments (commander parse
  errors and bad flag values, previously 1), 6 the command ran and failed, 7 editor unreachable, 8 tests failed,
  14 timeout, 17 busy, 18 awaiting input. Notably `run-tool` / `exec` now exit 6 (not 0) when the tool answers with an
  error, `wait-for-ready` exits 14 on timeout and `status` 7 when the server does not answer.

### Fixed

- **A fresh project no longer hangs `tools` / `exec` / `run-tool` / `compile`.** A project the plugin has not configured
  yet (no `UserSettings/AI-Game-Developer-Config.json`, or one without `connectionMode`) is in the plugin's default Cloud
  mode, but it was resolved as a local server with no fallback: on a machine never signed in, the started editor dialed
  ai-game.dev and the CLI waited on a local port nobody served until `--ready-timeout`. It now takes the same local-server
  fallback as a project saved in Cloud mode.
- **`dialog --press` checks that the dialog closed.** A click sent to an inactive dialog could be lost while the command
  reported success; it now falls back to the dialog's own button notification and fails when the dialog stays open.
- The launch-error auto-dismiss runs PowerShell with the user's temp folder, like `dialog` (`Add-Type` fails under
  `C:\Windows\Temp`).

## [1.9.0] - 2026-11-08

### Added

- **`update` updates everything.** `update [path]` brings the project's MCP plugin and installed extensions to their
  latest versions, then updates the CLI itself. From a subfolder it finds the project; outside a project it updates only
  the CLI. `--check` reports (exit 2 when something is outdated); `--no-self`, `--no-project` and `--no-extensions` skip a
  step. `file:`/git installs are left alone and nothing is downgraded. Library: `updateProject`.

## [1.6.0] - 2026-10-31

### Added

- **`openProject` `spawnImpl`** (type `EditorSpawnImpl`): an embedder starts the editor its own way. It gets the
  editor path, arguments and full environment, and returns the started process or a promise of the editor's pid,
  which `openProject` waits for before `editor-launched` and `editorPid`; a rejection fails the open. Not used by
  `headless`. The `editor-launched` line (and `open`'s output) names the pid once known and never says
  `PID: unknown`.

### Changed

- `install-plugin --with-server` fetches GameDev-MCP-Server 9.3.0 by default (`DEFAULT_SERVER_VERSION`, was
  9.2.17), in lockstep with the plugin's `ServerVersion`: built on McpPlugin 8.14.0 / ReflectorNet 5.5.1.

## [1.4.0] - 2026-10-22

### Changed

- `install-plugin --with-server` fetches GameDev-MCP-Server 9.2.15 by default (`DEFAULT_SERVER_VERSION`, was
  9.2.13), in lockstep with the plugin's `ServerVersion`: a rebuild on ReflectorNet 5.5.0.

## [1.3.0] - 2026-10-20

### Added

- **Editor sessions (lease + start lock) for `exec` and `open --headless`**, on `@baizor/gamedev-cli-core`'s
  `EditorSession` (dependency bumped to `^0.7.1`). An editor the CLI starts is recorded in
  `<project>/.ai-game-dev/session.json` (PID, process start time, nonce) under the file lock
  `.ai-game-dev/session.lock`, so parallel cold `exec` calls start exactly one editor and share it. A running editor
  of the project (the user's GUI included) is still reused and never closed. The started editor gets the shared
  session env `AIGD_SESSION_IDLE_SECONDS` / `AIGD_SESSION_OWNER=cli` / `AIGD_SESSION_NONCE`.
- **`close --owned-only`**, and `close` asks an editor the CLI started to save and quit through its plugin (the new
  `editor-session-quit` system tool, checked against the lease nonce). This reaches a headless editor, which the
  Windows polite quit (`WM_CLOSE`) never does; an editor opened by the user is never closed by `--owned-only`.
- **`open` with a window closes the CLI's own headless editor first** (it saves), so the window can open.
- **The lease records the server URL** the editor was started against (and its connection mode), so `close` asks
  the plugin there without resolving the connection again (then at whichever resolved URL answers; the call's token
  is never sent to a remote server it was not resolved for). A lease whose editor has exited no longer hides the
  user's editor from `open --headless`. The session files are kept out of git by
  `.ai-game-dev/.gitignore`.
- **`exec` fails fast on an editor it did not start that never answers** (default 60 s instead of the full
  `--ready-timeout`): e.g. the user's editor whose plugin is disconnected or connected to the ai-game.dev cloud. The
  message says what to do (connect the plugin, switch it to Custom, or pass `--url`); `ExecCodeFailure.editorSource`
  is `foreign` then, and `ExecCodeOptions.foreignReadyTimeoutMs` sets the wait. If that editor exits while `exec`
  waits, `exec` starts its own.
- **`open --headless` waits until the editor's MCP server answers** (`--ready-timeout`, default 300000 ms) and
  reports the URL; its `--idle-timeout` is sent as `AIGD_SESSION_IDLE_SECONDS`. A windowed `open --idle-timeout`
  still sets `UNITY_MCP_IDLE_TIMEOUT`.
- **`exec` command.** `unity-mcp-cli exec '<C#>'` runs a snippet through the `script-execute` tool and prints the
  result. It reuses an editor that is already open for the project (window or headless) and never closes it;
  otherwise it starts a headless editor (`--window` for a windowed one) that stays warm and quits by itself after
  `--idle` seconds (default 300) without tool calls. Code comes from the argument, `-f <file>` or stdin;
  `--using` and `--include` are repeatable.
- **`open --headless` and `open --idle-timeout <seconds>`.** `--headless` launches with `-batchmode` (graphics stay
  on, so cameras render) and implies `--keep-connected`; `--idle-timeout` sets `UNITY_MCP_IDLE_TIMEOUT`, which the
  plugin uses to quit after that many idle seconds (it saves changed scenes and assets first).
- **`execCode` and `waitForReady` library functions** (exported from the package root), the code behind `exec` and
  `wait-for-ready`. `runTool` accepts `tokenFromCloudStore` so a caller-resolved machine-store Bearer is refreshed once
  on 401, as when the library resolves the connection itself.

### Changed

- `exec` waits 310000 ms by default (was 180000; `--timeout` and `ExecCodeOptions.timeoutMs`; exported as
  `DEFAULT_EXEC_TIMEOUT_MS`): longer than the MCP server's default `tool-timeout` (300000, McpPlugin 8.11.0+), so
  the CLI never gives up on a call the server is still waiting for.
- `wait-for-ready` / `waitForReady` use cli-core's readiness probe: a 401/403 now counts as a server that is up (the
  next call reports the auth problem). `WaitForReadyOptions.probeImpl` is replaced by `fetchImpl`.
- `execCode`'s test seam `deps` is now `{ session, invoke }`; failures carry `sessionReason`.

## [0.72.0] - 2026-05-10

### Added

- **`runTool` / `runSystemTool` library functions.** The HTTP-tool
  invocation paths previously available only as the `run-tool` /
  `run-system-tool` CLI commands are now first-class library exports:

  ```ts
  import { runTool, runSystemTool } from 'unity-mcp-cli';

  const result = await runTool({
    toolName: 'tool-list',
    unityProjectPath: '/path/to/Unity/project',
    input: { regexSearch: 'gameobject', includeDescription: true },
  });
  if (result.kind === 'success') {
    // result.data === parsed JSON body from the Unity plugin
  }
  ```

  Same URL/token resolution priority as the CLI commands (explicit
  override → project config → deterministic localhost port). Returns
  a discriminated `{ kind: 'success' | 'failure', ... }` union; never
  throws past the public boundary; emits no console output.

### Changed

- **`run-tool` / `run-system-tool` commands** now delegate to the new
  library functions internally. CLI behaviour is unchanged.

## [0.67.0] - 2026-04-21

### Added

- **Library API.** The package now exposes its core commands as a typed,
  side-effect-free library alongside the existing CLI binary.
  Consumers can do:

  ```ts
  import { installPlugin, removePlugin, configure, setupMcp } from 'unity-mcp-cli';
  ```

  Available functions:
  - `installPlugin(opts)` — install the Unity-MCP plugin into a Unity project
  - `removePlugin(opts)` — remove the Unity-MCP plugin from a Unity project
  - `configure(opts)` — enable/disable MCP tools, prompts, resources
  - `setupMcp(opts)` — write an agent MCP config file
  - `listAgentIds()` — list every supported agent id

  All functions return a typed `{ success, ... }` result (never throw past the
  public boundary) and accept an optional `onProgress(event)` callback that
  fires for `start`, `dependencies-resolved`, `manifest-patched`, and
  `done` phases.

- **`package.json` `exports` field.** The package now ships with a
  conditional-exports map:
  - `"."` — the library entry (`dist/lib.js`)
  - `"./cli"` — the CLI entry (`dist/cli.js`), identical behaviour to
    the `unity-mcp-cli` binary

### Changed

- Command handlers (`install-plugin`, `remove-plugin`, `configure`,
  `setup-mcp`) are now thin Commander wrappers that delegate to the
  library functions. Terminal output and exit codes are unchanged from
  the user's perspective.

- `utils/manifest.ts` functions now accept an optional `logger` argument
  so the library can run silently while the CLI preserves its chalk-
  styled output. `addPluginToManifest` and `removePluginFromManifest`
  also return structured result objects; return values are purely
  additive and the existing call sites are unaffected.

### Notes

- No breaking changes to the CLI binary. `unity-mcp-cli install-plugin
  ./MyProject` and friends still work exactly as before.
- The library entry point has no top-level side effects: importing
  `unity-mcp-cli` never writes to stdout/stderr and never parses argv.
  An `import 'unity-mcp-cli'` or dynamic `import('unity-mcp-cli')`
  call is safe to do anywhere.

[0.67.0]: https://github.com/IvanMurzak/Unity-MCP/releases/tag/cli-0.67.0
