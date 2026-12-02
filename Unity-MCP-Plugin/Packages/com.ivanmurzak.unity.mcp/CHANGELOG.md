# Changelog

## [Unreleased]

### Added

- `unity-tool-list`: `includeHints: true` lists each tool as `ToolInfoWithHintsData`, a `ToolInfoData` with the tool's
  MCP behaviour hints `ReadOnlyHint` and `DestructiveHint` (null when the tool does not declare one), so
  `unity-mcp-cli tools` shows them also through the cloud (DEV-369). Without it the answer is unchanged, so an older
  `unity-mcp-cli` still reads it.

### Changed

- `tests-run`: a run that verifies nothing is an error that says so and echoes the selection. Its message starts with
  "No tests ran, so nothing was verified" and names the mode and filters (filters that match no test, before the run;
  a run whose every test was skipped or ignored, after it, with the skip reasons). A run of only skipped tests used to
  answer with status `Unknown` and 0 failed.

### Fixed

- **The RQL `console` source shows what the Unity Console window shows.** It read only the entries the plugin captured
  after it started, so errors logged before (assembly-load errors, for example) were missing and a "no console errors"
  check passed falsely. It now merges the Console window's rows (`UnityEditor.LogEntries`) with the captured log; the
  plugin's echoes of its own tool calls stay out. `editor | call ClearConsole()` clears the Console window too. A row
  the plugin did not capture has `sequence` 0: filter those by `timestamp`.
- A failed tool call is logged as one Console entry with its exception appended (was: the exception, then the error
  line), so the `console` source tells it apart from real errors also after a domain reload.

### Changed

- **A failed tool or prompt call is logged as a Warning, not an Error,** in the Unity Console: the failure line (with
  its exception) and the "Error Response to AI" echo, also for an unknown tool. A failed call is the agent's mistake,
  and a "no console errors" check no longer fails on it. A fault of the plugin itself stays an error: other plugin
  errors, and a failed call whose exception is one McpPlugin counts as its own fault (`NullReferenceException`,
  `TypeLoadException` …). Not yet told apart: a result that fails to serialize after the tool succeeded (a Warning).

## [2.0.0] - 2026-12-01

### Changed (BREAKING)

- **The ReflectorNet package is gone.** Its JSON, JSON Schema and main-thread code is part of McpPlugin under the same
  namespaces (`com.IvanMurzak.ReflectorNet.Utils.MainThread` …); its object layer (`SerializedMember`, reflection
  converters, `IReflectorModule` with `Reflector.Converters`) has no successor but RQL. What to change in a project:
  `docs/migration-reflectornet.md`.
  - The resolver deletes the `ReflectorNet.dll` it installed (with its `.meta` and manifest entry) and installs
    `McpPlugin.Rql.dll` (gate `UNITY_MCP_DEPS_60`). It never touches a copy it did not install: it warns about that one,
    and about a compiled DLL that still needs ReflectorNet.
  - An asmdef that lists `ReflectorNet.dll` still compiles when it lists `McpPlugin.dll` and `McpPlugin.Common.dll` too.
    A compiled DLL built against ReflectorNet is not loaded, and
    player builds with it fail: rebuild it, or add ReflectorNet 6.0.0, which forwards to McpPlugin.
- The tools' RQL layer is the package McpPlugin.Rql, shared with the other engine plugins; Unity's part is
  `UnityRqlHost`. `RqlToolBindingCore` is an obsolete name of `com.IvanMurzak.McpPlugin.Rql.RqlToolBinding`; its static
  `NameInRef` / `RefByNameHint`, and `CompactText` and `TypeNames`, are gone. An asmdef that uses the binding lists
  `McpPlugin.Rql.dll`.
- Built games: a `Material` shows the safe members and its shader's properties, as in the Editor (`mainTextureScale`,
  `shaderKeywords` … are no members). Members whose reading makes, changes or logs something (`SkinnedMeshRenderer.bounds`,
  `NavMeshAgent.isStopped` …) are read only when a path names them; obsolete members of engine types are not shown.
- RQL: expressions nest at most 30 levels and are at most 100 levels deep. `set` of a part of what a
  denied member holds (`[RqlReadOnly] List<int> L`: `set L[0] = 1`) is refused like the member itself; a get-only collection
  is still edited in place. A `set` of a part of what the same statement assigned is refused. Destroyed objects used as
  dictionary keys show as `null`, records used as keys show their `$ref` or members.

## Before 2.0.0 (not split by release)

### Changed (BREAKING)

- **Unity-MCP is no longer in player builds by default.** A player build contains none of its code (the plugin's and
  the extensions' Runtime assemblies) and none of its NuGet DLLs unless `UNITY_MCP_RUNTIME` is defined for that build.
  **A game that uses Unity-MCP at runtime** (`UnityMcpPluginRuntime`, runtime tools) must turn on **Include in game
  builds** in `Window/AI Game Dev` (it adds `UNITY_MCP_RUNTIME` to the Scripting Define Symbols of every build target)
  or define `UNITY_MCP_RUNTIME` itself (Player Settings, a Build Profile, or `BuildPlayerOptions.extraScriptingDefines`
  for one build). Game code that uses Unity-MCP types must compile without it: `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`.
  The Editor (Edit and Play mode) always has the plugin.
  - Every player build logs whether it includes Unity-MCP. A build without it that fails on a Unity-MCP type (CS0234 /
    CS0246), or on System.Text.Json that only Unity-MCP's NuGet folder supplied, logs what to do.
  - NuGet DLLs (`Assets/Plugins/NuGet`): the runtime ones carry the define constraint `UNITY_EDITOR || UNITY_MCP_RUNTIME`.
    The editor-only Roslyn stack of `csharp-exec` (Microsoft.CodeAnalysis, System.Reflection.Metadata,
    System.Text.Encoding.CodePages) no longer goes into any player: every transitive dependency did before; now only
    what the runtime packages reach through their .nuspec files and assembly references does. A NuGet DLL that a DLL
    outside the install folder needs in players (your own System.Text.Json needs System.Text.Encodings.Web) stays in
    every build, so such a build keeps working without the define. An existing project is reconfigured on its first
    Editor load; a CI project needs the updated `Assets/Plugins/NuGet/*.meta` files committed (`docs/ci-disable.md`),
    and until then its build log warns.
  - Game code that used a DLL only Unity-MCP's NuGet folder supplied (System.Text.Json, R3, Microsoft.Extensions.*:
    they are auto-referenced) needs the define or its own copy in a player build without Unity-MCP. The Roslyn stack
    (System.Collections.Immutable, System.Reflection.Metadata, System.Text.Encoding.CodePages) is in no player any more.
  - Going back to an earlier plugin version keeps the define constraint on the `Assets/Plugins/NuGet` DLLs (the earlier
    resolver does not clear it): define `UNITY_MCP_RUNTIME`, or delete `Assets/Plugins/NuGet` so that version restores
    it.
  - IL2CPP: Unity-MCP's `link.xml` is merged into `Assets/packages-merged-link` only for a build that includes it, so a
    build without it no longer keeps the engine types and Unity's own BCL assemblies (Unity 6.6 and newer) that
    `link.xml` lists.
  - The NuGet gate generation moves to `UNITY_MCP_DEPS_55` (no pin change). An extension built for an earlier plugin has
    a Runtime assembly without the constraint, which would compile into a player that no longer has the plugin's Runtime
    assembly: Unity skips it instead (first-party extensions are re-released for this plugin; the startup check moves
    them). A third-party extension needs the new generation and `UNITY_EDITOR || UNITY_MCP_RUNTIME` on its Runtime
    assemblies, as the extension template now has.
- **The `extensions.unity.playerprefsex` dependency is removed.** Only the Editor UI used it. The selected AI agent, the
  foldout states and the first-run flag of the windows are now per-project EditorPrefs (a game's
  `PlayerPrefs.DeleteAll()` no longer resets them), scoped like before by company and product name; a value saved by an
  earlier version is copied over on its first read and left in place for that version. A project whose own code uses
  PlayerPrefsEx (it came in with the plugin) adds `extensions.unity.playerprefsex` to its `Packages/manifest.json`.

### Added

- `docs/custom-tools.md`, "Your own class in a tool": attributes, `[JsonConverter]`, an RQL adapter in an `IRqlModule`
  of your own assembly, stripping, getters, threads, with an example that the tests compile and run.
- Unity.Mathematics vectors and quaternions as compact values in built games too (they were Editor-only).
- `PropertyName` is taken as its name or number, and shown as its name in the Editor and its number in built games (it
  was `{}`).

- **Several RQL statements in one call** (RQL 0.4.0). `rql-query` and `rql-mutate` take statements separated by `;` (at
  most 10), run in order, each answered in its own `[i/n]` block. In `rql-mutate` every statement must end with `set` /
  `call` and is its own all-or-nothing change and Undo step, with its own `max_targets` limit; nothing runs unless every
  statement parses, and the first that fails stops the rest: the earlier changes stay and are saved once for the
  request. `dry_run` checks every statement, each without the changes of the earlier ones. Import settings changed by a
  statement are applied once, when the request saves. The tool descriptions and the shared language rules say so;
  `tests-run` refuses several statements in `query` and `result`. `unity-mcp-cli rql` splits the text at `;` like RQL and
  sends it to `rql-mutate` when any statement ends in `set` / `call` (it looked at the last stage of the whole text).
- Extensions section of the main window: **Install All** (installs every extension not installed yet) and **Update All**
  (shown only when an installed extension has a newer version) beside the title. A bulk action resolves packages once, and a failure restores `manifest.json`; Update All skips `file:`/git installs.
- **An extension works with exactly one plugin release, and follows the plugin.** Each extension assembly now names its
  plugin release (a `versionDefines` entry on the plugin package), so with any other plugin Unity skips it without an
  error instead of compiling it. Before, updating only the plugin (Package Manager, a manifest edit, a teammate's commit,
  `install-plugin`) while a working extension stayed installed broke the compile: the extension compiled while the plugin
  itself was still skipped (`error CS0103`, Safe Mode; a batch-mode editor exited with code 1 on every start). Every
  plugin release ships its own extension versions.
  - Updating the plugin from its notification moves the installed extensions, in the same package request, to their
    versions for that plugin. Extensions installed from `file:` or git are left alone; a failed extension update does not
    block the plugin update. The notification of a new plugin release waits (at most 24 hours from its publication)
    until every installed extension has its version for that release: they are published after the plugin.
    **Check for Updates** in the menu does not wait.
  - On startup the plugin finds the installed extensions Unity skips (offline, from their asmdefs) and moves each
    first-party registry install to the version published for the plugin that runs. That covers one extension moved to
    a version built for a newer plugin, too: Unity then runs that newer plugin (it resolves a package to the highest
    version anything in the project names) and skips the others. An extension published before the pairing moves to its
    paired version. What it does not move is named in a Console warning with what to do (`docs/dev/extensions.md`).
  - The Extensions section offers the version for the installed plugin (never `latest`). An installed extension that
    Unity skips shows **Update**, or **Inactive** with the reason when no version for this plugin is published.
  - `unity-mcp-cli update` moves the plugin to its latest version and the installed extensions to their versions for it.
    It looks everything up before it writes, and holds a plugin release back while an installed extension has no version
    for it yet (`held`), so the project is never left half-way (`--no-extensions` leaves them behind and says so).
    `--no-plugin` moves only the extensions.
    `install-extension` installs the version for the plugin release the project runs and fails with the reason when
    none is published. Both take that release as Unity does: the highest of the manifest's plugin entry and the plugin
    versions the installed extensions name. The library's `updateProject` has `noPlugin` and the `unavailable` / `held`
    statuses.
  - `install-plugin` (and so `update` and the desktop App) removes `UNITY_MCP_READY` from the project's scripting defines
    when it changes the plugin version, as the plugin's own update does: an extension published before the pairing no
    longer compiles without the plugin after such an update.
- `UNITY_MCP_CREDENTIALS_DIR`: an absolute folder the Editor reads (and refreshes) the machine credential store from
  instead of `~/.ai-game-dev`, together with its lock and the project-key cache — the twin of Unreal's
  `UNREAL_MCP_CREDENTIALS_DIR` and Godot's `GODOT_MCP_CREDENTIALS_DIR`. For development/test Editors whose launcher
  signs in under another profile (the AI Game Dev App's local dev stand), since .NET ignores a moved
  `HOME`/`USERPROFILE` on Windows. Environment only; a relative value is logged and ignored. The Editor logs an
  overridden store once, as a warning.

### Changed

- **`script-execute` is now `csharp-exec`** (DEV-314): the name says which language the tool runs, also in a folder with
  several engine projects and in the AI Game Dev connector's one list. The old name `script-execute` keeps working for
  the next releases as a hidden alias that runs the same code: saved permissions, allowlists, prompts and
  `UNITY_MCP_TOOLS` lists that name it still work, and a visibility saved for it applies to `csharp-exec`. The alias is
  never listed (`tools/list`, `unity-tool-list`, the MCP Tools window) and has no SKILL.md; the `script-execute` skill
  folder an earlier version generated is deleted on the next skill generation. `Tool_Script.ScriptExecuteToolId` is
  obsolete: use `Tool_Script.CSharpExecToolId`.
- **A cancelled MCP tool call skips its main-thread work** (McpPlugin 8.25.0, RQL 0.5.0). Work of a call that was
  cancelled (the App's Stop, a closed request) is not queued, and queued work is skipped once its call is cancelled; work
  that has started runs to its end. The call is answered as cancelled (HTTP 499), not as a failure. The asset refresh
  after a script or skill write or a script delete is posted, so it still runs when its call is cancelled.
- **McpPlugin 8.18.0** (gate `UNITY_MCP_DEPS_34`): agent configurators say how an agent is set up for a transport
  (config file, manual steps such as a Claude connector, or not at all) and when it must be restarted, and repair a
  portless local Server URL (see Fixed).
- **McpPlugin 8.16.0** (gate `UNITY_MCP_DEPS_32`): an Editor that cannot serve a call right now answers **HTTP 503**,
  not 422, on the server's direct endpoint `POST /api/tools/{name}` (the tools throw McpPlugin's new
  `ToolUnavailableException`; the MCP channel still shows the tool's message as an error result):
  - `script-execute` called while scripts compile for a reload its own lock held back: nothing ran, so the refusal is
    "not executed" and a server with the call guard (GameDev-MCP-Server 9.3.0+) sends the call again once the
    reloaded plugin is back; an older server returns the refusal as a 503.
  - `script-execute` "Reflector is not available.", `unity-tool-list` / `tool-set-visibility` /
    `tool-set-enabled-state` "Tool manager is not available", `unity-skill-generate` "McpPluginInstance is null":
    503, never sent again automatically.
  - `tests-run` while another test run is in progress, or in Play Mode (or while a run is still finishing): 503
    (was 400), never sent again automatically.
  - Unchanged: a snippet stopped to let the reload start (it already ran part of its code) and the snippet's compile
    and runtime errors stay 422; `tests-run` with dirty scenes stays 422.
- **McpPlugin 8.15.0** (gate `UNITY_MCP_DEPS_31`). A tool that throws a plain, `InvalidOperationException` or
  other non-fault exception now answers the server's direct endpoint `POST /api/tools/{name}` with HTTP 422 and the
  same message, not 500: every `script-execute` failure ("Compilation failed", "Execution failed", the snippet
  timeout, the reload-stop message). (The reload-pending refusal and the tools' "not available" errors became 503
  with McpPlugin 8.16.0, above.) Fault types
  (`NullReferenceException`, `IndexOutOfRangeException`, `InvalidCastException`, `TimeoutException`, load errors
  and similar) stay 500. The MCP channel is unchanged.
- **McpPlugin 8.14.0, ReflectorNet 5.5.1, GameDev-MCP-Server 9.3.0** (published releases; gate
  `UNITY_MCP_DEPS_30`). The bundled DLLs and resolver pins replace the 8.14.0-dev / 5.5.1-dev pre-release builds
  that several entries below were integrated on, and the plugin downloads server 9.3.0.
- **RQL trigonometry, `$count`, `$type` suggestions, list coercion** (RQL 0.3.0). `sin cos tan asin acos atan atan2 deg rad pi` (radians, rounded so every RQL host prints the
  same digits) and `$count`, the number of items entering a `set` / `call` stage: `selection | set transform.position =
  [5 * cos(2 * pi() * $index / $count), 0, 5 * sin(2 * pi() * $index / $count)]` lays them out on a circle. The bulk-create
  rule example carries its own range (`range(0, 150)`, within the default target limit). A misspelt `$type` names the
  closest type (`{$type: "Materal"}`: did you mean 'Material'?), and a list or array member takes any list value element
  by element, e.g. `set materialList = materialArray` (before, only RQL list literals).
- **`RefreshAssets()` reloads an open scene whose file changed on disk.** Before, a scene file edited outside the Editor
  stayed stale in the open scene even after `editor | call RefreshAssets()` (only `OpenScene` loaded it). Now the call
  compares each open scene's file with what the Editor last loaded or saved (so a refresh by another tool in between
  does not hide the change) and reloads it in place (an additive scene keeps its place and the active scene), keeps a scene with unsaved Editor
  changes, a scene whose file was deleted, and one in Play Mode or behind an open prefab, and says so (with the call
  that loads the file instead), and returns what it did. It no longer
  saves the open scenes afterwards, which wrote a dirty scene over the changed file. The agent rules say to call it
  after files change outside the Editor.
- **Deletes take two turns.** The rule "list the exact candidates, show them, end your turn, delete only after the user
  confirms" (unless the user named the exact items) is now in the descriptions of `script-execute`, `script-delete` and
  RQL's `DeleteAsset`, not only rql-mutate's: in wave 7 an agent asked to "delete only after showing me" found and deleted
  unused assets in one turn through `script-execute`.
- **`script-execute`: a blocking wait stops at the budget** (vendored Code-Exec 0.4.0). `Thread.Sleep`,
  `Task.Wait` / `.Result` / `GetAwaiter().GetResult()`, `SemaphoreSlim` / `ManualResetEventSlim` / `CountdownEvent`
  `.Wait`, `Monitor.Wait`, `WaitHandle.WaitOne` and `Thread.Join` in the snippet wait in slices and stop with Timeout at
  the budget (before, `SemaphoreSlim(0).Wait()` hung the Editor for good); a snippet that returns only after its budget
  (blocked in a call the guards cannot interrupt) is reported as Timeout. A no-timeout wait on a task queued to the main
  thread (`Task.Factory.StartNew(..., TaskScheduler.FromCurrentSynchronizationContext()).Result`) still runs it inline;
  an `async` method awaited on the main thread and read with `.Result` stops with Timeout at the budget.
- **Tools, prompts and resources are "Visible", not "Enabled".** The switch only decides whether MCP clients see
  an item listed (`tools/list`, which keeps their context small); it is not an access control: a hidden tool still
  runs when called by name. The Tools / Prompts / Resources windows filter All / Visible / Hidden. The config file
  writes `"visible"`; a file saved with `"enabled"` still loads. The `tool-set-visibility` tool (input
  `{ Name, Visible }`) replaces `tool-set-enabled-state`, which keeps working as a deprecated alias until the next
  major release. `unity-mcp-cli configure` reads both keys and writes `visible`; `--list` prints `[visible]` /
  `[hidden]`. Use a `unity-mcp-cli` of this release with this plugin: an older CLI does not know `"visible"` and
  drops those entries when it edits the file, and an older plugin ignores entries a new CLI wrote.
- **A player connects as a runtime.** `UnityMcpPluginRuntime` declares McpPlugin's `ClientRole.Runtime` (sent at
  connect), so GameDev-MCP-Server keeps a running player beside the Editor. The `" (runtime)"` handshake suffix is
  gone. McpPlugin 8.14.0.
- **RQL arguments by name, side-effect-free overloads, compact receipts** (RQL 0.3.0).
  A lone object literal binds parameters by name:
  `editor | call CreateGameObject({name: "Crate", primitive: "Cube", position: [1, 0, 2]})`, also in a bulk create
  (`range(0, 300) | call editor.CreateGameObject({name: "C" + $, ...})`), validated before the first call and undone
  as one step. Trying an overload no longer creates anything, dry runs included, and a typo inside a placement
  literal is reported against the placement overload. Unity objects are never built from object literals; RQL now
  refuses that itself (`… is an engine object …`), so the plugin's own refusal is gone. Receipts of 2 or more rows
  print a shared method once, drop a `$ref` column equal to the result, and list 50 rows plus a count.
- **RQL literal kinds, vector functions, key warnings** (RQL 0.3.0).
  A Material or a data ScriptableObject is built from a typed literal:
  `set sharedMaterial = {$type: "Material", color: "#ff8800"}` (the render pipeline's default shader), `set item =
  {$type: "ItemData", price: 3}`; written into a scene object it is saved with the scene, into an asset or the open prefab it is refused
  (the asset would lose it). GameObjects, components and other assets stay refused, now with Unity's way to pass an
  existing one (`unity.find("Name")`, `ref(…)`, an asset path). Lists of numbers are vectors (`[x, 0, z] * k`), and
  `length` / `normalize` / `distance` / `dot` / `lerp` work on lists and vectors. A failing sort key and a sparse
  group-by key warn; a misspelt parameter name gets a suggestion. Sources declare their types, so typo warnings never
  read a source the query does not name. A cut receipt ends with a note that the rest was applied, not a pointer to a
  json format the tools do not have. The guide adds the agent rules: delete in two steps (list, then remove what was
  shown), say when a misspelt name was mapped, Unity units.
- **`script-execute` takes a `timeout` (seconds) and stops the threads a snippet starts.** The default budget is 30 s
  (was 120 s), `timeout` sets another, at most 290 s and 10 s below the tool timeout. Threads and tasks the code starts
  (`new Thread`, `Task.Run`, `ThreadPool`, `TaskFactory.StartNew`) stop at their next loop iteration or call once the
  run ends, with a Console warning that counts them; a `using var x = …;` first statement compiles. Vendored Code-Exec
  0.4.0 (above).
- **McpPlugin 8.14.0 and ReflectorNet 5.5.1**. Tools marked
  `[AiToolType(Target = ToolTarget.Runtime)]` are registered only by a runtime (player) connection, and the server
  routes their calls to the game while the Editor is connected; mark game-only tools this way. A call the plugin did
  not run (`NotExecuted`) is re-sent and runs; `string?` / `int?` parameters without a default are optional.
- **License metadata.** Every UPM package.json (this package, the extensions and the extension template) has a
  `license` field matching its LICENSE file. The vendored Code-Exec sources (`Editor/Scripts/CodeExec`) carry a
  header naming their license (PolyForm Shield 1.0.0, not this package's Apache-2.0), and the folder has a
  `THIRD-PARTY-NOTICES.md` with the source repository, commit, required notice and the license terms.

### Added

- **`rql-schema` lists the installed extensions and their guides.** Without a type it now names every installed
  Unity-MCP extension package (always active: there is nothing to turn on) with the sources and functions it adds,
  and the guide topics; `rql-schema "guide:<topic>"` prints that guide (the text the unity-rql skill carries). In
  wave-6 testing an agent asked to "turn on every extension" spent 60 turns reflecting over assemblies instead.
- **`unity-tool-list` shows `Visible`.** Hidden tools are listed with `Visible: false`, and the tool says plainly that
  they are not offered to MCP clients: ask the user to show one in the MCP Tools window (or with
  `unity-mcp-cli configure --enable-tools <name>`).
- **`screenshot-isolated` frames a Terrain.** A Terrain has no Renderer component, so the tool reported "No Renderers
  found"; its TerrainData bounds now count (when the Terrain module is present).

- **`staticFlags` on GameObject (RQL).** The per-flag Static Editor Flags behind `isStatic`
  (ContributeGI, OccluderStatic, OccludeeStatic, BatchingStatic, ReflectionProbeStatic): filter with
  `where staticFlags contains "ContributeGI"`, assign a list (`set staticFlags = ["ContributeGI"]`);
  validated all-or-nothing and undoable; obsolete flags a GameObject still carries are kept.

- **Lighting RQL module.** The `lighting` source reads and edits the active scene's environment (ambient,
  fog, skybox, sun, default reflections; undoable) and its Lighting Settings asset (`CreateSettings`,
  `UseSettings`; undoable) and drives the bake (`Bake` in the background or blocking, `isBaking` /
  `bakeProgress`, `CancelBake`, `ClearBakedData`, `BakeReflectionProbes`; refused without a graphics device
  unless the CPU lightmapper is set, instead of crashing the Editor). `LightProbeGroup` gains
  `PlaceGrid(size, spacing)`, `ReflectionProbe` gains `Bake()` (Custom probes; Baked ones bake with the lighting). The `unity-rql` skill lists the source in one
  line; members and calls are read on demand with `rql-schema "lighting"`.

- **Editor-session contract shared by the engine CLIs.** An editor started by a CLI session
  (`AIGD_SESSION_OWNER=cli`) quits after `AIGD_SESSION_IDLE_SECONDS` without tool calls
  (`UNITY_MCP_IDLE_TIMEOUT` still works and is the fallback), saving changed scenes and assets first. The
  editor leaves the CLI's session lease `<project>/.ai-game-dev/session.json` to the CLI, which removes it once
  the editor's process is gone: removed earlier, the still-exiting editor looked like one the CLI did not start.
- **`editor-session-quit` system tool.** Saves and quits an editor a CLI session started, when the caller
  passes the lease nonce; any other editor refuses. `unity-mcp-cli close` uses it, because the Windows
  polite quit (`WM_CLOSE`) never reaches a headless (`-batchmode`) editor.

- **`UNITY_MCP_SERVER_PATH` — dev/CI override for the launched MCP server binary.** When the
  variable resolves to a file that exists, the Editor launches that binary instead of the
  `GameDev-MCP-Server` release pinned by `McpServerManager.ServerVersion`, and skips both the
  download and the version match; the override also becomes the `command` written into generated
  AI-agent configs. Set-but-missing falls through to the pinned release, matching Unreal-MCP's
  `UNREAL_MCP_SERVER_PATH`. Resolved through `DevControlEnv.Resolve`, so it layers
  process env > `<projectRoot>/.env` and therefore works for a GUI/IDE-launched Editor.
  `Tools/AI Game Developer/Server/Download Binaries` still downloads into `Library/mcp-server/<rid>/`
  regardless of the override. See `docs/mcp-server.md`.

- **Tool timeout for the MCP server (McpPlugin 8.11.0).** McpPlugin 8.11.0 servers send a tool call to the
  plugin once (older servers re-sent it up to 10 times, one per `plugin-timeout`, which could run a long tool
  such as `script-execute` or `tests-run` several times) and wait `tool-timeout` for it. The new **Tool timeout
  (ms)** setting in the AI Game Developer window (`ToolTimeoutMs` in the config, default 300000) is passed as
  `tool-timeout=<ms>` when the editor starts the local server, in the Docker command
  (`MCP_PLUGIN_TOOL_TIMEOUT`) and in `McpServerManager.RawJsonConfigurationStdio`; it is never below **Timeout**,
  so a Timeout raised for long tools before this setting existed still applies. **Timeout (ms)** stays
  `plugin-timeout`, the connection timeout, and is passed unchanged, so an older server (which ignores
  `tool-timeout`) behaves as before. The `tests-run` stale-run lease now follows the tool timeout.

### Fixed

- A tool with a Unity.Mathematics parameter (`float3`) took 4-5 seconds to register and had a schema of a megabyte: every
  swizzle was described. It is described as one value now.
- A tool of plain data (numbers, texts, vectors, lists of them) answers while the main thread is busy: an adapter that
  only configures members no longer sends every value there.
- Floats and doubles in JSON are the shortest text that reads back on Mono and IL2CPP too (1.23456f was 1.23456001, -0
  was 0, and the shortest text of `float.MaxValue` was refused).
- A parameter of an engine class that no text can create (`AsyncOperation`) is described by how to give one.

- **`GameObjectRef` works in a built player** (by `unity.find(...)` / `ref(...)`, name and hierarchy path); it never found
  anything there. A path and a name search every loaded scene and the DontDestroyOnLoad objects, inactive ones included,
  only when a tool is called. A path follows every branch whose names match; the first object with a name wins, as in the
  Editor.
- **`ObjectRef` and `AssetObjectRef` resolve by id in a built player** (they were always null there), with the same direct
  lookup. `FindObject` / `FindAssetObject` have an overload with `out error` that says why nothing was found, an object of
  another type included. An asset path or GUID cannot be resolved in a player: the error says so (`GameObjectRef` too).
- **Values of Unity types where no tool binding converts them**: a tool result such as a Vector3 failed ("A possible object
  cycle was detected") without a binding; it reads `{"x":1,"y":2,"z":3}` again, and a Unity object is written as its `$ref`
  and name. Prompt arguments and arguments of a tool without a binding take every form RQL takes (`[1, 2, 3]`,
  `"(1, 2, 3)"`, `unity.find("Name")`). Through RQL (`RqlJsonConverter` in the plugin's default Reflector); a game's own
  Reflector gets it with `reflector.JsonSerializer.AddConverter(new RqlJsonConverter())`. Schemas do not change.
- **An id in a built player is a direct lookup** (`GameObjectRef` by id, `ref("Type#id")` for GameObjects, components and
  assets); `ref()` searched every loaded object, up to about 100 ms with 100,000 GameObjects. A prefab asset resolves too.
  The id of an asset that is no longer in memory may load it again (it was a stale reference before).
- **Tool argument types say how to give a GameObject or a component.** The type line of a GameObject, a component or a
  `UnityEngine.Object` in a tool's description lists `unity.find` (a name or a hierarchy path) first and `ref()` only with a
  `$ref` from a query result; it named no form for a GameObject, so an agent's first call could be `ref("Name")`, an error.
- Unity 7 (7000.0.0a11) compiles the plugin again: the Lighting RQL module and its tests used
  `LightingSettings.Lightmapper.ProgressiveCPU`, which Unity 7 removed (error CS0619). On Unity 7 a bake in an Editor
  without a graphics device is refused with a message that says so.
- `csharp-exec` on Unity 7: every run starts with fresh statics again. Unity 7 returns the assembly already loaded when
  the same snippet is loaded twice, so a repeated snippet saw the statics of the run before it. Each run now has its own
  load context, released after the run (one whose result is of a type the snippet declares, until the next code reload).
- `screenshot-game-view` and `screenshot-scene-view` no longer return an all-black image: when nothing drew into the
  view (a Game View no camera renders to, e.g. in an editor started headless with no scene open) they answer with an
  error that names the cause and points at `screenshot-camera`. `screenshot-scene-view` places the Scene View's camera at
  the view before rendering, so a Scene View that never drew (headless) no longer renders from wherever its camera was
  created; with no Scene View open the error says how to get one.
- `screenshot-game-view` with the Game View behind another tab (the default layout) brings it to the front and asks for
  one more call, instead of "ensure the Game View is visible".
- **`script-execute`: a `Monitor.Pulse` in a snippet is no longer lost** (vendored Code-Exec 0.4.1). A `Pulse` /
  `PulseAll` sent while the guarded `Monitor.Wait` was between two of its slices did not wake it, so the waiter slept
  until the budget and the snippet ended with Timeout. The guard's per-thread state also moved from a `[ThreadStatic]`
  field to a `ThreadLocal` (an intermittent .NET 10 crash in Code-Exec's CI; Unity's Mono is not known to be affected).
- **Claude Desktop: stdio config file or a Claude connector, never an HTTP entry.** Claude Desktop starts only stdio
  servers from `claude_desktop_config.json` and skipped the HTTP entry the AI agent panel wrote ("not valid MCP server
  configurations"). The panel no longer writes one:
  - Custom connection + stdio: Configure writes the stdio entry, as before.
  - Cloud mode: the panel shows how to add the project as a Claude custom connector (Customize > Connectors in
    Claude, link included), with the project's Cloud URL to copy, and a "Manual setup" status without Configure.
    Remove appears only to delete an old HTTP entry an earlier version wrote. The connector works in Claude Desktop
    and in Claude in the browser.
  - Custom connection + HTTP: "Transport Not Supported" names the setups that work and offers no Configure; Remove
    still deletes an old HTTP entry (never the working stdio one), and "Regenerate key" no longer rewrites one.
- **Restart notice.** After Configure, Reconfigure or Remove for an agent that reads its MCP config only at startup
  (stdio agents; Claude Desktop must be fully quit, also from the tray or menu bar), a dialog says to restart it (in
  batch mode the notice is logged), and the stdio panel keeps the hint.
- **Portless local Server URL.** An empty or portless loopback Custom Server URL (e.g. a saved `http://localhost/mcp`)
  made Unity dial port 80 while the agent configs used the project port. It is repaired to
  `http://localhost:<project port>` on load, on save and when the field is edited; a URL with an explicit port, a
  remote URL, and a URL set by `UNITY_MCP_HOST` / `UNITY_MCP_CLOUD_URL` / `--url` are kept.
- **No obsolete-API (CS0618) compiler warnings in Unity 6.3–6.6.** `Light.cookieSize2D` and
  `EditorUtility.EntityIdToObject` are used from Unity 6.3 (where they appeared), `FindObjectsByType` without a sort
  mode from 6.5. `Physics.autoSyncTransforms` and the CPU lightmapper (the only one that bakes without a graphics
  device) keep working; their deprecation warning is silenced, as for `AssetDatabase.ExportPackage` in the installers.
- **`script-execute` takes a `null` parameter** (`parameters = "{label: null}"`): it failed with a
  NullReferenceException. The package's own C# warnings (CS0414, CS0114, CS8600, CS8602) are fixed too.
- **No connection and log-storage warnings on every Editor start and recompile** (#1039). The plugin no longer tells
  the server about tool / prompt changes while it is not connected and not reconnecting (e.g. with
  `UNITY_MCP_KEEP_CONNECTED=false`), so `EnsureConnection … auto-reconnect disabled` is gone. The log cache flushes before it closes, so
  `BufferedFileLogStorage Flush called but already disposed` is gone too. A PlayMode test run (`tests-run`) no longer
  logs `InternalConnect Connection was canceled`. With the AI Game Developer window open, toggling Play Mode no longer
  logs `EnsureConnection Failed to establish connection`: the window's server and agent status queries do not
  connect. McpPlugin 8.14.0 and ReflectorNet 5.5.1.
- **No connection errors when the Editor starts or quits its own local server.** With *Keep server running* the
  Editor now connects once the server it launched has passed its startup check, not before, so
  `Failed to start connection` and `Connection refused` are gone from every start. On quit it disconnects before it
  stops the server, so `The server connection was terminated with an error` is gone too.
- **Polling with `script-execute` no longer holds a script reload forever.** Each call holds the domain reload until
  1 s after its reply, so a client calling every half second after writing a script (waiting for its new type) kept
  `isCompiling` true for minutes. While a compile that our lock held waits, `script-execute` now answers at once that the
  snippet did not run (for at most 60 s; never in Play Mode), and `unity-mcp-cli exec` re-sends it after the reload.
- **The Input System extension compiles on Unity 6.6.** Its native floor `com.unity.inputsystem` 1.8.2 fails there
  (`CS0619`: `TreeViewState` / `TreeViewItem` are obsolete as errors, about 260 errors; a batchmode editor exits).
  On Unity 6000.6 and later, the editor's extension panel, `unity-mcp-cli`, the self-contained installer and
  `commands/extensions.py prepare` now raise an older Input System pin to 1.19.0, as they already did for Navigation,
  ProBuilder and Tilemap. Newer or custom pins are kept.
- **`tests-run` filters: the check before the run now counts exactly what Unity runs** (#969). It matched any one
  filter while Unity requires all of them, so a filter selecting nothing (an assembly with a class that is not in it)
  answered with the summary of an empty run instead of "no tests found"; a parameterized `testMethod`, a
  wrong-case `testMethod` and a class name equal to a namespace segment were also miscounted. The check now
  matches the very filter Unity runs, the way Unity's Test Runner matches it, and a run that executes no test is
  answered with an error.
- **`tests-run` answered before Unity's run was over, and never when the run failed** (#1049). The answer and
  the run lock now wait until Unity has left Play Mode and restored the scenes, so the next `tests-run` cannot
  start on top of the previous run; `tests-run` also refuses to start while the Editor is in Play Mode. A run
  Unity aborts with an error (a throwing `IPrebuildSetup`, a failing test-runner task) is answered with the
  error and the errors logged during the run, and frees the lock, instead of holding it for the whole lease.

- **Asset import workers disconnected the Editor from MCP** (#1050). Every `AssetImportWorker` process
  (model and texture imports, Entities SubScene baking) ran the plugin's startup and connected to the same
  server; with no-auth, which keeps one plugin connection, a worker could replace the Editor's connection.
  Workers now skip the plugin startup and the server manager; headless CLI/CI editors are unaffected.

- **Changing Timeout in the AI Game Developer window threw a `NullReferenceException`** before saving: it
  refreshed a stdio-config text field the window no longer has.

- **`EntityId` wire format moved from JSON number to JSON string of decimal digits**
  (Unity 6.5+ paths only). Closes #759, resolves #754. JS-based MCP clients
  (Claude Agent SDK, etc.) parse JSON numbers as IEEE-754 doubles, so any
  `EntityId` raw ulong past `2^53 - 1` was rounded on the JS side and the
  rounded value sent back to Unity could not resolve the original object.
  Serialising the value as an opaque JSON string preserves full 64-bit
  precision across any language boundary. Inbound still accepts both forms
  (string preferred, number accepted for back-compat); outbound is always a
  string. Schema is now `{ "type": "string", "pattern": "^[0-9]+$" }`. Affects
  every Unity 6.5+ converter that writes `EntityId` or an `instanceID` field:
  `EntityIdConverter`, `ObjectRefConverter`, `GameObjectRefConverter`,
  `AssetObjectRefConverter`, `ComponentRefConverter`, `SceneRefConverter`,
  and the `Tool_Assets.Modify` `instanceID` injection. Pre-Unity-6.5 paths
  (legacy `int InstanceID`, safely inside the JS-safe range) are untouched.

### Changed

- **McpPlugin 8.9.0 -> 8.11.1** (`com.IvanMurzak.McpPlugin` / `.Common`), **ReflectorNet 5.4.2 -> 5.5.0**, local
  MCP server pin (`McpServerManager.ServerVersion`) **9.2.14**. ReflectorNet 5.5.0's default `MainThread`
  recognizes the main thread by its `SynchronizationContext` instead of managed thread id 1 (Unity 7 CoreCLR on
  Windows runs the main thread with id 2); the plugin keeps its own `UnityMainThread`, so editor behavior does not
  change. McpPlugin 8.11.1 and GameDev-MCP-Server 9.2.14 are rebuilds on it. The NuGet gate generation moves to
  `UNITY_MCP_DEPS_14`.

### Changed (BREAKING)

- **Namespace flattened to `AIGD`**: AI-facing data model namespace renamed from
  `com.IvanMurzak.Unity.MCP.Runtime.Data` to `AIGD` across all data types
  (`GameObjectRef`, `ComponentRef`, `AssetObjectRef`, `SceneRef`, `ObjectRef`,
  `*Data`, `*DataShallow`, `*Metadata`, `PathPatch`, etc.). Closes #676.
  Replace `using com.IvanMurzak.Unity.MCP.Runtime.Data;` with `using AIGD;`.
  This supersedes reverted PR #701 (which used an intermediate `Unity.MCP.Data` name).
- **Nested-data-model convention REVERSED**: Data classes that were previously
  declared as nested types inside MCP tool `partial` classes (e.g.,
  `Tool_GameObject.DestroyGameObjectResult`, `Tool_Assets.CopyAssetsResponse`,
  `Tool_Tool.InputData/ResultData`) have been EXTRACTED into top-level types under
  `Editor/Scripts/API/Tool/Data/` in the `AIGD` namespace. `Tool_Tool.InputData`
  was renamed to `AIGD.ToolToggleInput`; `Tool_Tool.ResultData` became `AIGD.ToolToggleResult`.
  All other extracted types preserved their original names. New AI-facing data models MUST
  be top-level types in `AIGD` (see constitution Principle IV).
- `unity-skill-create` tool guidance updated to instruct AI agents to declare data
  models as top-level types in `AIGD`, not nested inside the tool class.
- Constitution bumped 1.4.0 → 1.5.0 documenting the rule reversal and the new
  `AIGD` namespace exception in Principle IV.

## [0.17.1] - 2025-01-XX

### Fixed

- **Play Mode Reconnection**: Fixed Unity-MCP-Plugin not reconnecting after exiting Play mode. The plugin now automatically re-establishes connection when returning to Edit mode if "Keep Connected" is enabled.
- Added proper handling for Unity's Play mode state changes (`EditorApplication.playModeStateChanged`)
- Enhanced logging for connection lifecycle debugging

### Added

- Comprehensive test coverage for Play mode reconnection scenarios
- Debug logging for Play mode transitions to help troubleshooting connection issues

## [0.1.0] - 2025-04-01

### Added

- Initial release of the Unity package.
