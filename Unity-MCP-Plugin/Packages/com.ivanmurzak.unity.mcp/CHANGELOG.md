# Changelog

## [Unreleased]

### Added

- Open VS Code, Cursor, Claude Code or Codex from the AI Agent panel in the current project's folder. Terminal agents open
  in a new terminal; agents without a supported launch command do not show the button (#542).

### Fixed

- RQL sets one item of an array of Unity objects that a property returns as a copy: `set bones[2] = ref(…)` on a
  `SkinnedMeshRenderer`, `capsuleColliders[0]` and `sphereColliders[0].first` on a `Cloth`. Before, it was refused with the
  advice to set the whole array (DEV-1194).
- `rql-schema` says what setting a `Mesh` or `PolygonCollider2D` array whole drops: `triangles` merges the submeshes, `points`
  removes the other paths, `uv` drops a third and fourth coordinate (DEV-1194).

## [2.4.1] - 2026-12-30

### Changed

- McpPlugin 9.4.0 (NuGet gate `UNITY_MCP_DEPS_67`) and MCP server 9.7.4. A server whose authorization webhook refuses an AI
  agent for a reason the user can lift, such as new Terms to accept, answers HTTP 451 with that reason and a link instead of a
  plain 401 (DEV-1210).

## [2.4.0] - 2026-12-29

### Changed

- RQL 0.7.0 (NuGet gate `UNITY_MCP_DEPS_66`). A `set` whose change would be lost, because Unity returns a new copy on each
  read and nothing keeps it (`Sprite.vertices[0]`, `sharedMesh.triangles[0]`), is refused with `readonly-member`, on dry runs
  too. The error advises to set the whole value when the member is writable. Before, it answered success and changed nothing
  (DEV-1177).

### Fixed

- `package-add` and `package-remove` always answer: also when no domain reload follows (the package is already installed or has
  no scripts) and when the reload comes before Package Manager has finished. The answer says what is really installed (DEV-1078).
  Only removing this plugin itself stays unanswered.
- `script-update-or-create` answers when the script's content did not change, so nothing compiles.
- An `AnimationCurve` is written as a list of keyframes, `[[0, 0], [1, 1]]`, without the Animation extension: in RQL (the
  Particle System extension's `sizeOverLifetime.size.curve` too) and as a tool argument. `set curve.keys[1].value = 2` on a
  component's own curve field changes the key; before, it answered success and changed nothing (DEV-1169).
- RQL changes a part of a curve, a gradient or an array of plain values that a Unity property returns as a copy:
  `set widthCurve.keys[1].value = 5` on a `LineRenderer` or `TrailRenderer`, `colorGradient.colorKeys[0].color`,
  `layerCullDistances[3]` on a `Camera`. Before, it answered success and changed nothing (DEV-1172).

## [2.3.0] - 2026-12-27

### Fixed

- `script-delete` no longer deletes files while Unity is refreshing assets, which could log errors such as "Expected non
  empty YAML buffer" or "A meta data file (.meta) exists but its asset can't be found" (DEV-971).

## [2.2.1] - 2026-12-26

### Changed

- McpPlugin 9.2.0 (NuGet gate `UNITY_MCP_DEPS_64`).

### Fixed

- An editor opened before this computer signed in, or signed in to another account since, connects with the new sign-in by
  itself within seconds, without a restart or a script reload (DEV-850). The **AI Game Dev** window follows, and agent
  configs that still carry the previous account's project key show that they need to be configured again.
- Such an editor also refreshes a token that the server rejects later; before, only one opened signed in did.
- Cloud mode: a sign-in made for another server is no longer sent to the server this editor uses; the window asks to sign
  in instead.

## [2.2.0] - 2026-12-23

### Added

- **Extension AI Asset Library** (`com.ivanmurzak.unity.mcp.assetlibrary`, Unity 6000.0 or newer) in the Extensions section:
  find, preview and import single assets (3D models, sprites, textures, sounds) from Unity's Asset Library with
  `assetlibrary-search`, `-details`, `-preview` and `-import`. In an older editor the section shows the Unity version it
  needs instead of Install.

## [2.1.1] - 2026-12-20

### Changed

- CI tests Unity 7 on its public beta 7000.0.0b1 instead of the alpha 7000.0.0a11 (DEV-518).

## [2.1.0] - 2026-12-15

### Added

- A call of a tool removed in 1.0.0 (`gameobject-find`, `scene-open` …) answers what to use instead, for MCP and HTTP
  callers alike: "Tool 'gameobject-find' was removed; use `rql-query`: … instead." (still not found). The table is the
  one in `docs/default-mcp-tools.md` (DEV-372).
- `unity-tool-list`: `includeHints: true` lists each tool as `ToolInfoWithHintsData`, a `ToolInfoData` with the tool's
  MCP behaviour hints `ReadOnlyHint` and `DestructiveHint` (null when the tool does not declare one), so
  `unity-mcp-cli tools` shows them also through the cloud (DEV-369). Without it the answer is unchanged, so an older
  `unity-mcp-cli` still reads it.

### Changed

- CI tests Unity 6000.7 LTS (6000.7.0f1) too: EditMode, PlayMode and standalone builds, as for 6000.6 (DEV-475).
- McpPlugin 9.1.1 (NuGet gate `UNITY_MCP_DEPS_63`; RQL stays 0.6.1); the plugin downloads GameDev-MCP-Server 9.7.2.
- `tests-run`: a run that verifies nothing is an error that says so and echoes the selection. Its message starts with
  "No tests ran, so nothing was verified" and names the mode and filters (filters that match no test, before the run;
  a run whose every test was skipped or ignored, after it, with the skip reasons). A run of only skipped tests used to
  answer with status `Unknown` and 0 failed.
- **A failed tool or prompt call is logged as a Warning, not an Error,** in the Unity Console: the failure line (with
  its exception) and the "Error Response to AI" echo, also for an unknown tool. A failed call is the agent's mistake,
  and a "no console errors" check no longer fails on it. A fault of the plugin itself stays an error: other plugin
  errors, and a failed call McpPlugin answers as `Internal` (an exception it counts as its own fault, such as
  `NullReferenceException` or `TypeLoadException`, a prompt that throws, a result that fails to serialize after the
  tool succeeded). The level is McpPlugin's, by the call's `ResponseErrorKind` (DEV-373).

### Fixed

- **The RQL `console` source shows what the Unity Console window shows.** It read only the entries the plugin captured
  after it started, so errors logged before (assembly-load errors, for example) were missing and a "no console errors"
  check passed falsely. It now merges the Console window's rows (`UnityEditor.LogEntries`) with the captured log; the
  plugin's echoes of its own tool calls stay out. `editor | call ClearConsole()` clears the Console window too. A row
  the plugin did not capture has `sequence` 0: filter those by `timestamp`.
- A failed tool call is logged as one Console entry with its exception appended (was: the exception, then the error
  line), so the `console` source tells it apart from real errors also after a domain reload.

## [2.0.1] - 2026-12-01

### Changed

- RQL 0.6.1 and McpPlugin 9.0.1 (NuGet gate `UNITY_MCP_DEPS_61`); the plugin downloads GameDev-MCP-Server 9.7.1.

### Fixed

- When the game's or the Editor's own code fails while the value of a tool argument is evaluated (a constructor or a
  getter that throws), the agent gets that error instead of a refusal to convert the value.
- An excluded type (`IntPtr`, `Unity.Collections.Native*`, `CancellationToken`), or a list or map of one, is refused
  as a tool argument even when it is empty.
- A tool argument nested too deeply is refused with a clear error.
- A tool is still registered when one of its types carries an attribute from an assembly that is not loaded.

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

### Added

- `docs/custom-tools.md`, "Your own class in a tool": attributes, `[JsonConverter]`, an RQL adapter in an `IRqlModule`
  of your own assembly, stripping, getters, threads, with an example that the tests compile and run.
- Unity.Mathematics vectors and quaternions as compact values in built games too (they were Editor-only).
- `PropertyName` is taken as its name or number, and shown as its name in the Editor and its number in built games (it
  was `{}`).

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

## [1.17.0] - 2026-11-29

### Changed (BREAKING)

- **Unity-MCP is no longer in player builds by default.** A player build contains none of its code (the plugin's and
  the extensions' Runtime assemblies) and none of its NuGet DLLs unless `UNITY_MCP_RUNTIME` is defined for that build.
  **A game that uses Unity-MCP at runtime** (`UnityMcpPluginRuntime`, runtime tools) must turn on **Include in game
  builds** in `Window/AI Game Dev` (it adds `UNITY_MCP_RUNTIME` to the Scripting Define Symbols of every build target)
  or define `UNITY_MCP_RUNTIME` itself (Player Settings, a Build Profile, or `BuildPlayerOptions.extraScriptingDefines`
  for one build). Game code that uses Unity-MCP types must compile without it: `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`.
  The Editor (Edit and Play mode) always has the plugin. (#1217)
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
  PlayerPrefsEx (it came in with the plugin) adds `extensions.unity.playerprefsex` to its `Packages/manifest.json`. (#1217)

### Fixed

- **Tool argument types say how to give a GameObject or a component.** The type line of a GameObject, a component or a
  `UnityEngine.Object` in a tool's description lists `unity.find` (a name or a hierarchy path) first and `ref()` only with a
  `$ref` from a query result; it named no form for a GameObject, so an agent's first call could be `ref("Name")`, an error. (#1220)
- Unity 7 (7000.0.0a11) compiles the plugin again: the Lighting RQL module and its tests used
  `LightingSettings.Lightmapper.ProgressiveCPU`, which Unity 7 removed (error CS0619). On Unity 7 a bake in an Editor
  without a graphics device is refused with a message that says so. (#1217)
- `csharp-exec` on Unity 7: every run starts with fresh statics again. Unity 7 returns the assembly already loaded when
  the same snippet is loaded twice, so a repeated snippet saw the statics of the run before it. Each run now has its own
  load context, released after the run (one whose result is of a type the snippet declares, until the next code reload). (#1221)

## [1.16.0] - 2026-11-28

### Changed (BREAKING)

- RQL is now the only data layer for tool arguments and results: the Json layer is gone and a `toolFormat` setting in an
  older config is ignored (the config still loads). (#1216)
- `csharp-exec` (and its hidden alias `script-execute`) takes `parameters` as an RQL map, such as
  `{go: unity.find("Player"), n: 6}`, instead of a list of `{name, typeName, value}`, and returns the presented value
  (`42`, a Vector3 as `(1, 2, 3)`, an object with its members) instead of serialized members. In snippet mode a key may
  carry the C# type before the name (`{"Vector3 target": [1, 2, 3]}`). (#1216)
- Runtime tools (`UnityMcpPluginRuntime`, in game builds and in Play Mode) take and return RQL values, as Editor tools
  do; the RQL assemblies now ship in builds that include the plugin's Runtime assembly. (#1216)

### Changed

- A nullable tool parameter (`T?`) without a default is no longer required; `screenshot-isolated` now always requires
  its `gameObjectRef`. (#1214)
- `ref("Name")` with a name in a tool argument now answers with a pointer to `unity.find("Name")`. (#1216)

### Fixed

- An image, audio or resource block that a tool returns together with structured data is no longer dropped. (#1213)

### Removed

- The Serialization Check window (Tools > AI Game Developer > Debug > Serialization Check, and the "Check" button in
  the main window) and the runtime `TestSerialization` component. (#1216)

## [1.15.0] - 2026-11-27

### Changed

- **`script-execute` is now `csharp-exec`** (DEV-314): the name says which language the tool runs, also in a folder with
  several engine projects and in the AI Game Dev connector's one list. The old name `script-execute` keeps working for
  the next releases as a hidden alias that runs the same code: saved permissions, allowlists, prompts and
  `UNITY_MCP_TOOLS` lists that name it still work, and a visibility saved for it applies to `csharp-exec`. The alias is
  never listed (`tools/list`, `unity-tool-list`, the MCP Tools window) and has no SKILL.md; the `script-execute` skill
  folder an earlier version generated is deleted on the next skill generation. `Tool_Script.ScriptExecuteToolId` is
  obsolete: use `Tool_Script.CSharpExecToolId`. (#1209)

### Fixed

- The AI Game Dev App no longer hides the standalone knowledge skills (`unity-rql`, `unity-initial-setup`, `unity-cli`,
  `ai-game-dev-app`): generated skills mark only the per-tool pages as excluded. (#1210)

## [1.14.3] - 2026-11-24

### Changed

- McpPlugin 8.25.5; the plugin downloads GameDev-MCP-Server 9.6.4.

## [1.14.2] - 2026-11-24

### Fixed

- When two packages declare `link.xml` rules for the same assembly, all distinct rules are now kept in the merged
  linker file (before, only the first package's rules survived). (#1195)

## [1.14.1] - 2026-11-22

- Maintenance release (no user-visible changes).

## [1.14.0] - 2026-11-21

### Added

- **An extension works with exactly one plugin release, and follows the plugin.** Each extension assembly now names its
  plugin release (a `versionDefines` entry on the plugin package), so with any other plugin Unity skips it without an
  error instead of compiling it. Before, updating only the plugin (Package Manager, a manifest edit, a teammate's commit,
  `install-plugin`) while a working extension stayed installed broke the compile: the extension compiled while the plugin
  itself was still skipped (`error CS0103`, Safe Mode; a batch-mode editor exited with code 1 on every start). Every
  plugin release ships its own extension versions. (#1189, #1190, #1191, #1192)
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

### Fixed

- The first-party extensions (AI Navigation, AI Particle System, AI Animation, AI InputSystem and the others) are
  re-released for the current plugin: with recent plugin versions Unity skipped them, so they gave no tools and no error. (#1188)

## [1.13.0] - 2026-11-19

### Changed

- **A cancelled MCP tool call skips its main-thread work** (McpPlugin 8.25.0, RQL 0.5.0). Work of a call that was
  cancelled (the App's Stop, a closed request) is not queued, and queued work is skipped once its call is cancelled; work
  that has started runs to its end. The call is answered as cancelled (HTTP 499), not as a failure. The asset refresh
  after a script or skill write or a script delete is posted, so it still runs when its call is cancelled. (#1187)
- An Editor launched by the AI Game Dev App or the CLI (connection set by `UNITY_MCP_*` environment variables or flags, a
  CLI session, an existing config, or batch mode) no longer opens the AI Game Dev window on first run; a manual install
  still does, and **Window > AI Game Dev** always opens it. (#1185)
- The local `gamedev-mcp-server` binary is downloaded only when the Editor runs it (Custom mode with Keep Server Running,
  or the `stdio` transport); Cloud mode and App-launched Custom editors download nothing. (#1185)

### Fixed

- `UNITY_MCP_AUTH_OPTION=required` is now taken as `token`, as documented. (#1185)

## [1.12.0] - 2026-11-17

### Added

- `unity-mcp-cli` library: `installUnityEditor` installs a Unity Editor version through Unity Hub, with progress
  reporting and cancellation (used by the AI Game Dev desktop App). (#1179)

## [1.11.3] - 2026-11-13

- Maintenance release (no user-visible changes).

## [1.11.2] - 2026-11-13

### Added

- **Several RQL statements in one call** (RQL 0.4.0). `rql-query` and `rql-mutate` take statements separated by `;` (at
  most 10), run in order, each answered in its own `[i/n]` block. In `rql-mutate` every statement must end with `set` /
  `call` and is its own all-or-nothing change and Undo step, with its own `max_targets` limit; nothing runs unless every
  statement parses, and the first that fails stops the rest: the earlier changes stay and are saved once for the
  request. `dry_run` checks every statement, each without the changes of the earlier ones. Import settings changed by a
  statement are applied once, when the request saves. The tool descriptions and the shared language rules say so;
  `tests-run` refuses several statements in `query` and `result`. `unity-mcp-cli rql` splits the text at `;` like RQL and
  sends it to `rql-mutate` when any statement ends in `set` / `call` (it looked at the last stage of the whole text). (#1175)

### Changed

- `unity-mcp-cli` requires Node.js 22.14 or later (Node.js 20 is no longer supported). (#1170)

### Fixed

- `unity-mcp-cli` finds installed Unity Editors on disk first and asks Unity Hub only after that, without blocking, so
  it no longer hangs while the Hub app is running. (#1173)
- `unity-mcp-cli` no longer treats a session lease copied along with a project from another folder as a live session. (#1173)

## [1.11.1] - 2026-11-11

### Fixed

- A modal window in the Editor (a dialog, "Scene(s) Have Been Modified", "Enter Safe Mode?", a package-signature prompt)
  no longer hangs every MCP tool call until the client times out: on Windows a waiting call fails after about 2 seconds
  with an error that names the window and its buttons and asks the agent to have the user answer it. (#1171)
- When the local MCP server this Editor started exits on its own, the plugin logs a warning and restarts it with
  backoff (Custom mode, Keep Server Running). (#1171)
- `unity-mcp-cli close` names the modal dialog the Editor is waiting on and exits 18 (`AWAITING_INPUT`) instead of
  waiting 30 seconds and printing "did not exit"; `--force` still kills the Editor. (#1171)

## [1.11.0] - 2026-11-11

### Added

- `assetstore-library` and `assetstore-add` tools: find the Unity Asset Store packages the user owns (My Assets and the
  local download cache) and import them. A new RQL source `assetStore` covers the rarer steps (`Contents()`,
  `ImportFile()`, `SignIn()`, `OpenStoreSearch()`, `OpenInPackageManager()`). On Unity 6.6 the import of an unsigned
  package answers `awaiting-user` so that the user presses Import Anyway. (#1165)
- `unity-mcp-cli` commands `test` (Unity tests in a batch-mode editor), `compile`, `tools`, `dialog` and
  `commands --format json`, shared exit codes and a `--format json|ndjson` envelope, as in `unreal-mcp-cli` and
  `godot-cli`. (#1152)
- `unity-mcp-cli rql '<query>'` runs RQL without JSON quoting (`set` / `call` go to `rql-mutate`), and the root help is
  shorter, with RQL recipes. (#1156)
- `unity-mcp-cli setup-skills` writes a `unity-mcp-cli` agent skill offline, without a running Editor; a closed Editor is
  a note, not an error. The skill lists every RQL recipe. (#1157, #1158)
- `unity-mcp-cli unity-account [--sign-in]` shows and starts the Editor's Unity sign-in; windowed Editors start through
  Unity Hub when it is installed, so they have the Hub's sign-in. (#1165)
- `unity-mcp-cli dialog` works on Linux (through AT-SPI). (#1154)

### Changed

- McpPlugin 8.22.1 and ReflectorNet 5.5.2 (gate `UNITY_MCP_DEPS_43`); the plugin downloads GameDev-MCP-Server 9.5.0.
- `package-list`, `package-search`, `package-add` and `package-remove` are shown by default, also in existing projects
  (other saved visibility choices are kept). (#1165)
- `unity-mcp-cli` classifies a failed tool call with the table shared by the three engine CLIs, so exit codes and error
  codes match (for example `tools <name>` with no such tool exits 2 `NOT_FOUND`); a connection dropped mid-call exits 7
  `UNREACHABLE` instead of 1. (#1163, #1164)
- `unity-mcp-cli open --unity <version>` no longer falls back to another installed Editor (which led to the upgrade
  dialog hang); it suggests an installed version instead. (#1165)

### Fixed

- `screenshot-game-view` and `screenshot-scene-view` no longer return an all-black image: when nothing drew into the
  view (a Game View no camera renders to, e.g. in an editor started headless with no scene open) they answer with an
  error that names the cause and points at `screenshot-camera`. `screenshot-scene-view` places the Scene View's camera at
  the view before rendering, so a Scene View that never drew (headless) no longer renders from wherever its camera was
  created; with no Scene View open the error says how to get one. (#1159)
- `screenshot-game-view` with the Game View behind another tab (the default layout) brings it to the front and asks for
  one more call, instead of "ensure the Game View is visible". (#1159)
- `unity-mcp-cli` on a fresh project (no plugin config) uses the local server instead of hanging on a Cloud connection,
  and `dialog --press` checks that the dialog really closed. (#1159)
- `unity-mcp-cli dialog` reports the title and text of Unity's macOS dialogs correctly. (#1153)

## [1.10.0] - 2026-11-09

### Added

- `screenshot-camera`, `screenshot-game-view`, `screenshot-scene-view` and `screenshot-isolated` take an optional
  `savePath` that also writes the PNG into the project (a path under `Assets/` is imported as an asset). Paths outside
  the project, links, existing files, non-PNG names and Unity's own folders (`Library`, `Temp`, `ProjectSettings` and
  others) are refused. (#1146)

### Changed

- The screenshot tools are no longer marked read-only and idempotent, so an MCP client that auto-approves read-only
  tools may now ask before a screenshot. (#1146)

## [1.9.0] - 2026-11-08

### Added

- Extensions section of the main window: **Install All** (installs every extension not installed yet) and **Update All**
  (shown only when an installed extension has a newer version) beside the title. A bulk action resolves packages once, and a failure restores `manifest.json`; Update All skips `file:`/git installs. (#1141)

### Changed

- Updating the plugin from its update popup (**Install Update**) also updates the installed extensions to their latest versions, in the same package request. Extensions installed from `file:` or git are left alone; a failed extension update does not block the plugin update. (#1141)
- `unity-mcp-cli update` now updates the project's plugin and installed extensions to their latest OpenUPM versions, then the CLI itself; `--check` only reports, and `--no-self`, `--no-project` and `--no-extensions` skip a step. (#1143)

## [1.8.0] - 2026-11-07

### Added

- `UNITY_MCP_CREDENTIALS_DIR`: an absolute folder the Editor reads (and refreshes) the machine credential store from
  instead of `~/.ai-game-dev`, together with its lock and the project-key cache — the twin of Unreal's
  `UNREAL_MCP_CREDENTIALS_DIR` and Godot's `GODOT_MCP_CREDENTIALS_DIR`. For development/test Editors whose launcher
  signs in under another profile (the AI Game Dev App's local dev stand), since .NET ignores a moved
  `HOME`/`USERPROFILE` on Windows. Environment only; a relative value is logged and ignored. The Editor logs an
  overridden store once, as a warning. (#1137)

### Fixed

- In Cloud mode the Editor now explains why a saved localhost Server URL is ignored and no local server starts: a startup notice names the endpoint in use and how to switch to Custom, and connection errors start with a one-line Cloud-mode hint. (#1139)

## [1.7.1] - 2026-11-06

### Fixed

- **`script-execute`: a `Monitor.Pulse` in a snippet is no longer lost** (vendored Code-Exec 0.4.1). A `Pulse` /
  `PulseAll` sent while the guarded `Monitor.Wait` was between two of its slices did not wake it, so the waiter slept
  until the budget and the snippet ended with Timeout. The guard's per-thread state also moved from a `[ThreadStatic]`
  field to a `ThreadLocal`. (#1135)

## [1.7.0] - 2026-11-04

### Added

- `UNITY_MCP_DISABLE=1` skips the plugin's startup, NuGet resolution, server download/start and editor hooks without changing compilation, and the scripting symbol `UNITY_MCP_EXCLUDE_FROM_COMPILATION` excludes the plugin and its first-party extensions from compilation, for CI builds that do not need MCP. (#1127)

### Changed

- McpPlugin 8.19.0 (gate `UNITY_MCP_DEPS_37`); the plugin downloads GameDev-MCP-Server 9.4.0.
- The Editor uses the AI Game Dev logo; the main window is titled "AI Game Dev" and opens from `Window/AI Game Dev` (Ctrl+Alt+A kept), and the Scene view toolbar button is icon-only. (#1130)

### Fixed

- RQL `color` / `mainTexture` on a Material now reach the property the shader actually renders when a URP-style shader has a hidden `_Color` beside a visible `_BaseColor`, and a shader without a main color gets a refusal that lists its color and texture properties (e.g. `properties["_Tint"]`). (#1126)
- Bundled NuGet dependencies with published DoS advisories were updated: SignalR 8.0.15 -> 8.0.33, Microsoft.Bcl.Memory 10.0.3 -> 10.0.14, System.Text.Json 8.0.5 -> 8.0.6. (#1128)

## [1.6.1] - 2026-11-03

### Changed

- **McpPlugin 8.18.0** (gate `UNITY_MCP_DEPS_34`): agent configurators say how an agent is set up for a transport
  (config file, manual steps such as a Claude connector, or not at all) and when it must be restarted, and repair a
  portless local Server URL (see Fixed). (#1124)
- **McpPlugin 8.16.0** (gate `UNITY_MCP_DEPS_32`): an Editor that cannot serve a call right now answers **HTTP 503**,
  not 422, on the server's direct endpoint `POST /api/tools/{name}` (the tools throw McpPlugin's new
  `ToolUnavailableException`; the MCP channel still shows the tool's message as an error result): (#1113)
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
  and similar) stay 500. The MCP channel is unchanged. (#1112)
- Every tool declares a title and explicit MCP annotation hints (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`), and the `rql-query` / `rql-mutate` / `rql-schema` descriptions link the RQL reference. (#1121)

### Fixed

- **Claude Desktop: stdio config file or a Claude connector, never an HTTP entry.** Claude Desktop starts only stdio
  servers from `claude_desktop_config.json` and skipped the HTTP entry the AI agent panel wrote ("not valid MCP server
  configurations"). The panel no longer writes one: (#1124)
  - Custom connection + stdio: Configure writes the stdio entry, as before.
  - Cloud mode: the panel shows how to add the project as a Claude custom connector (Customize > Connectors in
    Claude, link included), with the project's Cloud URL to copy, and a "Manual setup" status without Configure.
    Remove appears only to delete an old HTTP entry an earlier version wrote. The connector works in Claude Desktop
    and in Claude in the browser.
  - Custom connection + HTTP: "Transport Not Supported" names the setups that work and offers no Configure; Remove
    still deletes an old HTTP entry (never the working stdio one), and "Regenerate key" no longer rewrites one.
- **Restart notice.** After Configure, Reconfigure or Remove for an agent that reads its MCP config only at startup
  (stdio agents; Claude Desktop must be fully quit, also from the tray or menu bar), a dialog says to restart it (in
  batch mode the notice is logged), and the stdio panel keeps the hint. (#1124)
- **Portless local Server URL.** An empty or portless loopback Custom Server URL (e.g. a saved `http://localhost/mcp`)
  made Unity dial port 80 while the agent configs used the project port. It is repaired to
  `http://localhost:<project port>` on load, on save and when the field is edited; a URL with an explicit port, a
  remote URL, and a URL set by `UNITY_MCP_HOST` / `UNITY_MCP_CLOUD_URL` / `--url` are kept. (#1124)
- Writing a Material's legacy `_Color` / `_MainTex` in URP / HDRP now also writes the rendered `_BaseColor` / `_BaseMap` (the change was reported but not visible), and the first screenshot on a cold shader cache is no longer blank. (#1125)
- With the stdio transport selected (`UNITY_MCP_TRANSPORT=stdio`), the Editor no longer starts its own HTTP server, which made the agent's stdio server fail with "address already in use". `unity-mcp-cli` now uses the same local port as the plugin on Windows, finds editors without the Unity Hub CLI, and its Safe Mode auto-dismiss clicks only the editor it launched. (#1120)

## [1.6.0] - 2026-10-30

### Added

- **`rql-schema` lists the installed extensions and their guides.** Without a type it now names every installed
  Unity-MCP extension package (always active: there is nothing to turn on) with the sources and functions it adds,
  and the guide topics; `rql-schema "guide:<topic>"` prints that guide (the text the unity-rql skill carries). (#1092)
- **`unity-tool-list` shows `Visible`.** Hidden tools are listed with `Visible: false`, and the tool says plainly that
  they are not offered to MCP clients: ask the user to show one in the MCP Tools window (or with
  `unity-mcp-cli configure --enable-tools <name>`). (#1092)
- **`screenshot-isolated` frames a Terrain.** A Terrain has no Renderer component, so the tool reported "No Renderers
  found"; its TerrainData bounds now count (when the Terrain module is present). (#1092)
- RQL `settings` source: Project Settings pages `physics`, `time`, `quality`, `player` and `build.scenes` (the enabled scenes in the build) as undoable, writable views that `rql-mutate` saves. (#1085, #1087)
- RQL `LookAt(target[, worldUp])` on Transform and GameObject, toward a GameObject, a component or a world position; undoable. (#1085)
- Bulk create on the RQL `editor` source: `CreateGameObject(name, parent?, primitive?, position?, rotation?, scale?)` and `InstantiatePrefab(path, …)`, also over a `range(…)`, checked before the first call and undone as one step; Vector and Color values support arithmetic. (#1088)
- New RQL members and calls: `GameObject.layerName`, `GameObject.path`, `Object.assetPath`, `editor.layers` / `editor.tags`, `editor | call AddLayer(name)` / `AddTag(name)`; `rql-mutate` takes `max_targets` (default 200, at most 1000); an enum value can be written by its Inspector name. (#1077, #1083)
- RQL Material Variants (`Material.parent`, `isVariant`), meshes and materials given by a built-in name (`set sharedMesh = "Cylinder"`, `set sharedMaterial = "Default-Material"`), Material `color` / `mainTexture`, asset `importer` settings, and prefab instance `prefabSource` / `prefabOverrides` with `ApplyPrefabOverrides()` / `RevertPrefabOverrides()`; `GameObject.missingReferences` lists serialized references to missing assets. (#1081, #1084, #1085)

### Changed

- **McpPlugin 8.14.0, ReflectorNet 5.5.1, GameDev-MCP-Server 9.3.0** (published releases; gate
  `UNITY_MCP_DEPS_30`). The bundled DLLs and resolver pins replace the 8.14.0-dev / 5.5.1-dev pre-release builds
  that several entries below were integrated on, and the plugin downloads server 9.3.0. (#1110)
- **RQL trigonometry, `$count`, `$type` suggestions, list coercion** (RQL 0.3.0). `sin cos tan asin acos atan atan2 deg rad pi` (radians, rounded so every RQL host prints the
  same digits) and `$count`, the number of items entering a `set` / `call` stage: `selection | set transform.position =
  [5 * cos(2 * pi() * $index / $count), 0, 5 * sin(2 * pi() * $index / $count)]` lays them out on a circle. The bulk-create
  rule example carries its own range (`range(0, 150)`, within the default target limit). A misspelt `$type` names the
  closest type (`{$type: "Materal"}`: did you mean 'Material'?), and a list or array member takes any list value element
  by element, e.g. `set materialList = materialArray` (before, only RQL list literals). (#1107, #1109)
- **`RefreshAssets()` reloads an open scene whose file changed on disk.** Before, a scene file edited outside the Editor
  stayed stale in the open scene even after `editor | call RefreshAssets()` (only `OpenScene` loaded it). Now the call
  compares each open scene's file with what the Editor last loaded or saved (so a refresh by another tool in between
  does not hide the change) and reloads it in place (an additive scene keeps its place and the active scene), keeps a scene with unsaved Editor
  changes, a scene whose file was deleted, and one in Play Mode or behind an open prefab, and says so (with the call
  that loads the file instead), and returns what it did. It no longer
  saves the open scenes afterwards, which wrote a dirty scene over the changed file. The agent rules say to call it
  after files change outside the Editor. (#1107)
- **Deletes take two turns.** The rule "list the exact candidates, show them, end your turn, delete only after the user
  confirms" (unless the user named the exact items) is now in the descriptions of `script-execute`, `script-delete` and
  RQL's `DeleteAsset`, not only rql-mutate's. (#1107)
- **`script-execute`: a blocking wait stops at the budget** (vendored Code-Exec 0.4.0). `Thread.Sleep`,
  `Task.Wait` / `.Result` / `GetAwaiter().GetResult()`, `SemaphoreSlim` / `ManualResetEventSlim` / `CountdownEvent`
  `.Wait`, `Monitor.Wait`, `WaitHandle.WaitOne` and `Thread.Join` in the snippet wait in slices and stop with Timeout at
  the budget (before, `SemaphoreSlim(0).Wait()` hung the Editor for good); a snippet that returns only after its budget
  (blocked in a call the guards cannot interrupt) is reported as Timeout. A no-timeout wait on a task queued to the main
  thread (`Task.Factory.StartNew(..., TaskScheduler.FromCurrentSynchronizationContext()).Result`) still runs it inline;
  an `async` method awaited on the main thread and read with `.Result` stops with Timeout at the budget. (#1107, #1108, #1109)
- **Tools, prompts and resources are "Visible", not "Enabled".** The switch only decides whether MCP clients see
  an item listed (`tools/list`, which keeps their context small); it is not an access control: a hidden tool still
  runs when called by name. The Tools / Prompts / Resources windows filter All / Visible / Hidden. The config file
  writes `"visible"`; a file saved with `"enabled"` still loads. The `tool-set-visibility` tool (input
  `{ Name, Visible }`) replaces `tool-set-enabled-state`, which keeps working as a deprecated alias until the next
  major release. `unity-mcp-cli configure` reads both keys and writes `visible`; `--list` prints `[visible]` /
  `[hidden]`. Use a `unity-mcp-cli` of this release with this plugin: an older CLI does not know `"visible"` and
  drops those entries when it edits the file, and an older plugin ignores entries a new CLI wrote. (#1089)
- **A player connects as a runtime.** `UnityMcpPluginRuntime` declares McpPlugin's `ClientRole.Runtime` (sent at
  connect), so GameDev-MCP-Server keeps a running player beside the Editor. The `" (runtime)"` handshake suffix is
  gone. McpPlugin 8.14.0. (#1089)
- **RQL arguments by name, side-effect-free overloads, compact receipts** (RQL 0.3.0).
  A lone object literal binds parameters by name:
  `editor | call CreateGameObject({name: "Crate", primitive: "Cube", position: [1, 0, 2]})`, also in a bulk create
  (`range(0, 300) | call editor.CreateGameObject({name: "C" + $, ...})`), validated before the first call and undone
  as one step. Trying an overload no longer creates anything, dry runs included, and a typo inside a placement
  literal is reported against the placement overload. Unity objects are never built from object literals; RQL now
  refuses that itself (`… is an engine object …`), so the plugin's own refusal is gone. Receipts of 2 or more rows
  print a shared method once, drop a `$ref` column equal to the result, and list 50 rows plus a count. (#1090)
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
  shown), say when a misspelt name was mapped, Unity units. (#1097)
- **`script-execute` takes a `timeout` (seconds) and stops the threads a snippet starts.** The default budget is 30 s
  (was 120 s), `timeout` sets another, at most 290 s and 10 s below the tool timeout. Threads and tasks the code starts
  (`new Thread`, `Task.Run`, `ThreadPool`, `TaskFactory.StartNew`) stop at their next loop iteration or call once the
  run ends, with a Console warning that counts them; a `using var x = …;` first statement compiles. Vendored Code-Exec
  0.4.0 (above). (#1097)
- **McpPlugin 8.14.0 and ReflectorNet 5.5.1**. Tools marked
  `[AiToolType(Target = ToolTarget.Runtime)]` are registered only by a runtime (player) connection, and the server
  routes their calls to the game while the Editor is connected; mark game-only tools this way. A call the plugin did
  not run (`NotExecuted`) is re-sent and runs; `string?` / `int?` parameters without a default are optional. (#1097)
- **License metadata.** Every UPM package.json (this package, the extensions and the extension template) has a
  `license` field matching its LICENSE file. The vendored Code-Exec sources (`Editor/Scripts/CodeExec`) carry a
  header naming their license (PolyForm Shield 1.0.0, not this package's Apache-2.0), and the folder has a
  `THIRD-PARTY-NOTICES.md` with the source repository, commit, required notice and the license terms. (#1098)
- RQL calls are checked for every target before the first one runs, dry runs included (RQL 0.2.0): `Destroy` refuses a Transform or a component another one requires, `AddComponent` refuses unknown types, duplicates of `[DisallowMultipleComponent]` components and 3D/2D physics conflicts, and `SaveAsPrefab`, `NewScene`, `CopyAsset`, `MoveAsset`, `DeleteAsset` and `CreateMaterial` check their paths. (#1076, #1077, #1079)
- `script-execute` output is bounded (long strings, collections and diagnostics are cut and marked as truncated), every run starts with fresh statics, `include` files must lie inside `.ai-game-dev/snippets`, and an endless loop or deep recursion stops with an error instead of hanging the Editor. (#1072, #1073, #1088)

### Fixed

- **No obsolete-API (CS0618) compiler warnings in Unity 6.3–6.6.** `Light.cookieSize2D` and
  `EditorUtility.EntityIdToObject` are used from Unity 6.3 (where they appeared), `FindObjectsByType` without a sort
  mode from 6.5. `Physics.autoSyncTransforms` and the CPU lightmapper (the only one that bakes without a graphics
  device) keep working; their deprecation warning is silenced, as for `AssetDatabase.ExportPackage` in the installers. (#1105)
- **`script-execute` takes a `null` parameter** (`parameters = "{label: null}"`): it failed with a
  NullReferenceException. The package's own C# warnings (CS0414, CS0114, CS8600, CS8602) are fixed too. (#1101)
- **No connection and log-storage warnings on every Editor start and recompile** (#1039). The plugin no longer tells
  the server about tool / prompt changes while it is not connected and not reconnecting (e.g. with
  `UNITY_MCP_KEEP_CONNECTED=false`), so `EnsureConnection … auto-reconnect disabled` is gone. The log cache flushes before it closes, so
  `BufferedFileLogStorage Flush called but already disposed` is gone too. A PlayMode test run (`tests-run`) no longer
  logs `InternalConnect Connection was canceled`. With the AI Game Developer window open, toggling Play Mode no longer
  logs `EnsureConnection Failed to establish connection`: the window's server and agent status queries do not
  connect. McpPlugin 8.14.0 and ReflectorNet 5.5.1. (#1099, #1104)
- **No connection errors when the Editor starts or quits its own local server.** With *Keep server running* the
  Editor now connects once the server it launched has passed its startup check, not before, so
  `Failed to start connection` and `Connection refused` are gone from every start. On quit it disconnects before it
  stops the server, so `The server connection was terminated with an error` is gone too. (#1099)
- **Polling with `script-execute` no longer holds a script reload forever.** Each call holds the domain reload until
  1 s after its reply, so a client calling every half second after writing a script (waiting for its new type) kept
  `isCompiling` true for minutes. While a compile that our lock held waits, `script-execute` now answers at once that the
  snippet did not run (for at most 60 s; never in Play Mode), and `unity-mcp-cli exec` re-sends it after the reload. (#1094)
- **The Input System extension compiles on Unity 6.6.** Its native floor `com.unity.inputsystem` 1.8.2 fails there
  (`CS0619`: `TreeViewState` / `TreeViewItem` are obsolete as errors, about 260 errors; a batchmode editor exits).
  On Unity 6000.6 and later, the editor's extension panel, `unity-mcp-cli` and the self-contained installer
  now raise an older Input System pin to 1.19.0, as they already did for Navigation,
  ProBuilder and Tilemap. Newer or custom pins are kept. (#1091)
- **`tests-run` filters: the check before the run now counts exactly what Unity runs** (#969). It matched any one
  filter while Unity requires all of them, so a filter selecting nothing (an assembly with a class that is not in it)
  answered with the summary of an empty run instead of "no tests found"; a parameterized `testMethod`, a
  wrong-case `testMethod` and a class name equal to a namespace segment were also miscounted. The check now
  matches the very filter Unity runs, the way Unity's Test Runner matches it, and a run that executes no test is
  answered with an error. (#1069)
- `tests-run` `testClass` now selects a test fixture in the global namespace (no namespace), which was refused with "No tests found". (#1102)
- RQL no longer reports success for writes Unity silently rejects (an unknown tag, a layer outside 0..31, a reparent under the object itself or a descendant, a failed `AddComponent` or `Destroy`); `CreateMaterial`, `CopyAsset`, `SaveAsPrefab`, `NewScene` and `SaveAs` refuse to overwrite an existing asset; `NewScene` with a bad path no longer replaces the open scene; `DeleteAsset` refuses an asset still in use unless forced; `unity.asset(<missing>)` is a not-found error instead of null. (#1072, #1077)
- An RQL call that fails after creating folders removes the folders it created, in the core calls, the Lighting module and the extensions, and a path whose folder exists on disk but is not imported is refused instead of Unity making a "X 1" folder. (#1078, #1080)
- The RQL `console` source leaves out the plugin's echoes of its own tool responses and the agent's own failed tool calls, so a check for errors finds real ones; the Unity Console still shows them. (#1078, #1103)
- A NuGet package that cannot be fetched (offline, behind a proxy) no longer loops the Editor through domain reloads; the resolver changes nothing on disk and logs one message. (#1106)
- Extension assemblies are skipped instead of failing to compile (Safe Mode) when the plugin's dependency generation does not match, and extensions no longer log an empty-assembly warning on every compile. (#1074, #1093)

## [1.5.0] - 2026-10-23

### Changed

- Generated skills reference standalone `unity-cli` and `ai-game-dev-app` guides and carry global skill metadata; McpPlugin 8.13.1 and server 9.2.17. (#1063)

### Fixed

- **`tests-run` answered before Unity's run was over, and never when the run failed** (#1049). The answer and
  the run lock now wait until Unity has left Play Mode and restored the scenes, so the next `tests-run` cannot
  start on top of the previous run; `tests-run` also refuses to start while the Editor is in Play Mode. A run
  Unity aborts with an error (a throwing `IPrebuildSetup`, a failing test-runner task) is answered with the
  error and the errors logged during the run, and frees the lock, instead of holding it for the whole lease. (#1058)
- Generated skills give commands that run on the host platform: PowerShell with `.cmd` launchers on Windows, bash on macOS and Linux. (#1064)

## [1.4.0] - 2026-10-22

### Added

- **`staticFlags` on GameObject (RQL).** The per-flag Static Editor Flags behind `isStatic`
  (ContributeGI, OccluderStatic, OccludeeStatic, BatchingStatic, ReflectionProbeStatic): filter with
  `where staticFlags contains "ContributeGI"`, assign a list (`set staticFlags = ["ContributeGI"]`);
  validated all-or-nothing and undoable; obsolete flags a GameObject still carries are kept. (#1053)
- **Lighting RQL module.** The `lighting` source reads and edits the active scene's environment (ambient,
  fog, skybox, sun, default reflections; undoable) and its Lighting Settings asset (`CreateSettings`,
  `UseSettings`; undoable) and drives the bake (`Bake` in the background or blocking, `isBaking` /
  `bakeProgress`, `CancelBake`, `ClearBakedData`, `BakeReflectionProbes`; refused without a graphics device
  unless the CPU lightmapper is set, instead of crashing the Editor). `LightProbeGroup` gains
  `PlaceGrid(size, spacing)`, `ReflectionProbe` gains `Bake()` (Custom probes; Baked ones bake with the lighting). The `unity-rql` skill lists the source in one
  line; members and calls are read on demand with `rql-schema "lighting"`. (#1051, #1053)

### Changed

- **McpPlugin 8.11.0 -> 8.12.0** (`com.IvanMurzak.McpPlugin` / `.Common`), **ReflectorNet 5.4.2 -> 5.5.0**, local
  MCP server pin (`McpServerManager.ServerVersion`) **9.2.15**. ReflectorNet 5.5.0's default `MainThread`
  recognizes the main thread by its `SynchronizationContext` instead of managed thread id 1 (Unity 7 CoreCLR on
  Windows runs the main thread with id 2); the plugin keeps its own `UnityMainThread`, so editor behavior does not
  change. The NuGet gate generation moves to `UNITY_MCP_DEPS_15`. (#1054)

### Fixed

- **Asset import workers disconnected the Editor from MCP** (#1050). Every `AssetImportWorker` process
  (model and texture imports, Entities SubScene baking) ran the plugin's startup and connected to the same
  server; with no-auth, which keeps one plugin connection, a worker could replace the Editor's connection.
  Workers now skip the plugin startup and the server manager; headless CLI/CI editors are unaffected. (#1057)
- The plugin starts on CoreCLR editors (Unity 7000.0.0a7): the Editor no longer hangs on package import on Windows, and McpPlugin no longer fails to load `Microsoft.Bcl.AsyncInterfaces`. (#1052)

## [1.3.0] - 2026-10-20

### Added

- **Editor-session contract shared by the engine CLIs.** An editor started by a CLI session
  (`AIGD_SESSION_OWNER=cli`) quits after `AIGD_SESSION_IDLE_SECONDS` without tool calls
  (`UNITY_MCP_IDLE_TIMEOUT` still works and is the fallback), saving changed scenes and assets first. The
  editor leaves the CLI's session lease `<project>/.ai-game-dev/session.json` to the CLI, which removes it once
  the editor's process is gone: removed earlier, the still-exiting editor looked like one the CLI did not start. (#1040, #1043, #1045)
- **`editor-session-quit` system tool.** Saves and quits an editor a CLI session started, when the caller
  passes the lease nonce; any other editor refuses. `unity-mcp-cli close` uses it, because the Windows
  polite quit (`WM_CLOSE`) never reaches a headless (`-batchmode`) editor. (#1043)
- **Tool timeout for the MCP server (McpPlugin 8.11.0).** McpPlugin 8.11.0 servers send a tool call to the
  plugin once (older servers re-sent it up to 10 times, one per `plugin-timeout`, which could run a long tool
  such as `script-execute` or `tests-run` several times) and wait `tool-timeout` for it. The new **Tool timeout
  (ms)** setting in the AI Game Developer window (`ToolTimeoutMs` in the config, default 300000) is passed as
  `tool-timeout=<ms>` when the editor starts the local server, in the Docker command
  (`MCP_PLUGIN_TOOL_TIMEOUT`) and in `McpServerManager.RawJsonConfigurationStdio`; it is never below **Timeout**,
  so a Timeout raised for long tools before this setting existed still applies. **Timeout (ms)** stays
  `plugin-timeout`, the connection timeout, and is passed unchanged, so an older server (which ignores
  `tool-timeout`) behaves as before. The `tests-run` stale-run lease now follows the tool timeout. (#1047)
- `unity-mcp-cli exec '<C#>'` runs C# through `script-execute`, reusing an open editor or starting a headless one that quits after `--idle` seconds; `unity-mcp-cli open --headless` launches with `-batchmode`. (#1040)

### Changed

- `script-execute` runs on Code-Exec: plain statements are a snippet whose last expression is the result, with its own `using`s, local functions and `await`, auto-import of unambiguous type names and compile errors at the snippet's lines; new `usings` and `include` parameters. The full class / static method form still works. (#1038)
- McpPlugin 8.9.0 -> 8.11.0 (ReflectorNet stays 5.4.2); the NuGet gate generation moves to `UNITY_MCP_DEPS_13`. (#1047)

### Fixed

- **Changing Timeout in the AI Game Developer window threw a `NullReferenceException`** before saving: it
  refreshed a stdio-config text field the window no longer has. (#1047)
- `screenshot-camera`, `screenshot-game-view`, `screenshot-scene-view` and `screenshot-isolated` return an error that names `-nographics` when the Editor has no graphics device, instead of a blank gray image. (#1041)

## [1.2.0] - 2026-10-17

### Changed

- In Custom mode with `authOption=oauth`, the stored ai-game.dev account token is sent only to loopback hosts (`localhost`, `127.0.0.0/8`, `::1`); a remote host gets the configured token (`UNITY_MCP_TOKEN`), or the connection is refused with a message saying so. McpPlugin 8.9.0. (#1033, #1035)

## [1.1.0] - 2026-10-16

### Changed

- The optional Unity extensions now live in the Unity-MCP repository as separate UPM packages with their own releases. The Input System extension's floor rises from 1.7.0 to 1.8.2, and on Unity 6.6 the CLI, the editor's extension panel and the installers pick compatible Navigation, ProBuilder and Tilemap versions; newer or custom pins are kept. (#1031)

### Fixed

- With **Other - Custom** selected and skill auto-generation on, the saved custom skills path is kept across editor starts and domain reloads; skills were regenerated into `.claude/skills` and the path was overwritten. (#1029)
- `tests-run` reports the filtered run's `TotalTests` (it reported the whole test tree), counts inconclusive tests as skipped, and marks a run failed when the root result fails without a failing test. (#1030)
- Clearing the logs while another reader has the log file open no longer fails. (#1031)

## [1.0.1] - 2026-10-15

### Fixed

- The first `tests-run` after the Editor starts no longer answers "No tests found": the test tree gets 60 s instead of 5 s, and a timeout is reported as such. (#1024)
- `unity-mcp-cli close` quits the Editor instead of one of its AssetImportWorker processes. (#1024)
- RQL 0.1.1: queries over a type whose `new` property hides one of another type (e.g. Input System `PlayerInput.camera` on Unity 2022.3/2023.2) no longer fail with an internal error. (#1025)
- Tool calls dispatched to the main thread from background threads could be lost and hang until the timeout; they are now queued and run reliably. (#1027)

## [1.0.0] - 2026-10-15

### Changed (BREAKING)

- RQL replaces the per-object data and Editor-operation tools: `rql-query`, `rql-mutate` and `rql-schema` take over from the `gameobject-*`, `gameobject-component-*`, `assets-*` (including prefab, material and shader tools), `scene-*`, `object-*`, `editor-application-*`, `editor-selection-*`, `console-*`, `reflection-method-*` and `type-get-json-schema` tools, which are removed. Objects are addressed with `unity.find("Name")`, `ref("GameObject#12")` or an asset path, and `rql-mutate` saves what it changed. (#1017)
- The 12 `profiler-*` tools are replaced by the RQL `profiler` source (`profiler | select …`, `profiler | call Start()` / `Stop()` / `EnableModule(…)` / `Save(path)` / `Load(path)`). (#1018)

### Added

- RQL `tests` source (every test method) and `testResults` source (the last run's results); `tests-run` takes `query` to run an RQL selection of tests as one run and `result` to filter the results with RQL. (#1019)

### Changed

- RQL is the data layer of every remaining tool: complex parameters are RQL values described once per tool, and results come back as compact RQL text. McpPlugin 8.8.0. (#1017)

## [0.93.4] - 2026-10-12

- Maintenance release (no user-visible changes).

## [0.93.3] - 2026-10-09

### Added

- `console-get-logs` has a new `sinceSequence` input, and every log entry now carries a monotonic `sequence` number, so an agent can page through new log entries without gaps or repeats. The counter survives console clears and Editor restarts. (#1005)

### Changed

- Temporary authorization or version-handshake failures between the Editor and the MCP server now recover automatically. Credentials are kept, and an explicit disconnect is respected (McpPlugin 8.7.0, MCP server 9.2.10). (#1010)

### Fixed

- `console-get-logs` now honours `includeStackTrace` (default `false`). Before, every entry always carried its stack trace. (#1005)

## [0.93.2] - 2026-09-27

- Maintenance release (no user-visible changes).

## [0.93.1] - 2026-09-26

### Fixed

- `unity-mcp-cli`: the update notice now prints `npm i -g unity-mcp-cli` alone on its own line. Copying the old line also installed the unrelated npm packages `to` and `update`, which caused a flood of deprecation warnings. (#994)

## [0.93.0] - 2026-09-23

### Changed

- `unity-mcp-cli setup-mcp` now prints every config file it writes (Antigravity writes two), the configs moved to a regenerated key, and warnings for failed writes. A failed write now counts as a failure. (#993)

### Fixed

- The "Regenerate key" button in the AI agent configurator now lines up with the right edge of the Configure button. (#992)

## [0.92.0] - 2026-09-23

### Added

- Project keys: in Cloud mode, Configure gets this project's key and writes the project URL and the key into each AI agent's config. When you are signed out or no key can be obtained, it writes a URL-only config instead of failing. A status line shows whether a project key is in use. (#991)
- A "Regenerate key" button in the AI agent configurator mints a fresh project key, revokes the old one, and rewrites every agent config that used it, reporting any config it could not rewrite. (#991)
- `unity-mcp-cli setup-mcp` gains `--oauth` (URL-only config) and `--regenerate-key`, and prints the credential in use. (#991)

### Removed

- The "Advanced: use access token" section of the AI agent configurator, which overwrote the project key with an access token. (#991)

### Fixed

- `unity-mcp-cli open` again turns on Claude Code skill generation and keep-connected for Cloud projects. (#991)

## [0.91.0] - 2026-09-17

### Added

- **`UNITY_MCP_SERVER_PATH` — dev/CI override for the launched MCP server binary.** When the variable resolves to a file that exists, the Editor launches that binary instead of the pinned `GameDev-MCP-Server` release and skips both the download and the version match; the override also becomes the `command` written into generated AI-agent configs. When the variable is set but the file is missing, the Editor falls through to the pinned release. The value is read from the process environment first, then from `<projectRoot>/.env`, so it also works for an Editor launched from a GUI or IDE. `Tools/AI Game Developer/Server/Download Binaries` still downloads into `Library/mcp-server/<rid>/` regardless of the override. See `docs/mcp-server.md`. (#975)

## [0.90.0] - 2026-08-24

### Added

- When the saved sign-in is no longer valid in Cloud mode, the Editor opens the browser on the sign-in page and waits for approval, instead of silently staying disconnected. It does this at most once per Editor session; the manual Authorize button and a "Sign in required" status remain. (#964)

### Changed

- Sign-in errors caused by the server configuration now show a distinct "server configuration error" status, since signing in again may not fix them (McpPlugin 8.3.0). (#965)

### Fixed

- A dead saved sign-in no longer causes repeated failed token refreshes; the connection stops and resumes on its own once you sign in again (McpPlugin 8.3.0). (#965)

## [0.89.0] - 2026-08-19

### Added

- `unity-mcp-cli install-extension` installs any of the ten official Unity-MCP extensions, using the latest version from OpenUPM. (#956)

### Fixed

- Upgrading from an older version to 0.88.0 failed to compile (CS0246 errors) and could leave the project stuck in Safe Mode. The plugin now waits until the matching NuGet DLLs are restored before compiling its main assemblies; projects already stuck on 0.88.0 recover on their own. (#958)

## [0.88.0] - 2026-08-16

### Added

- `unity-mcp-cli login --tools-only` signs in for the plugin tools only, without an agent credential. (#954)

### Changed

- Sign-in from the Editor now uses the machine-wide credential shared by all AI Game Dev tools, and the token refreshes on its own instead of asking you to sign in again after an hour. (#953)
- The Revoke button now asks for confirmation and signs out all AI Game Dev tools on this machine. (#953)
- `unity-mcp-cli` refreshes its Cloud token automatically, retries once after a 401, and asks for confirmation before replacing a login from a different account (`--yes` confirms non-interactively). (#954)

## [0.87.0] - 2026-08-03

- Maintenance release (no user-visible changes).

## [0.86.3] - 2026-07-28

- Maintenance release (no user-visible changes).

## [0.86.2] - 2026-07-25

- Maintenance release (no user-visible changes).

## [0.86.1] - 2026-07-21

### Fixed

- `unity-mcp-cli run-tool` in Cloud mode now authenticates with the saved machine sign-in. Before, the calls went out unauthenticated; without a sign-in it now exits with a "not logged in — run `unity-mcp-cli login`" message. (#925)
- Running tests through the MCP tools no longer loses track of the run when project or test code calls `PlayerPrefs.DeleteAll()`. (#870)

## [0.86.0] - 2026-07-20

- Maintenance release (no user-visible changes).

## [0.85.1] - 2026-07-19

- Maintenance release (no user-visible changes).

## [0.85.0] - 2026-07-19

### Changed (BREAKING)

- The Cloud access token is no longer mirrored into `UserSettings/AI-Game-Developer-Config.json` (`cloudToken`); the shared machine credential store (`~/.ai-game-dev/credentials.json`) is the only Cloud credential source, and the `UNITY_MCP_TOKEN` / `--token` override now applies to the local server token only. (#909)

### Added

- `unity-mcp-cli` is now built on the shared `@baizor/gamedev-cli-core`: `login` uses the OAuth 2.1 device grant and stores the credential in the shared machine store, `setup-mcp` writes a project-pinned URL by default (with a `--no-pin` escape hatch) and stays credential-free unless `--token` is given, and `install-plugin` works without a path when run from a Unity project folder. (#907)
- The editor's connection handshake now sends both the new and the legacy project-path hash, so sessions pinned by older configs still match. (#905)

### Changed

- The local server port is now derived from the normalized project path, keeping it in step with the project routing pin. (#905)
- The plugin now downloads and runs GameDev-MCP-Server 9.1.1. (#913)

### Fixed

- When the server binary is updated, a running server is stopped before the old binary is removed and restarted afterwards, fixing "MCP server is already Running" / "Failed to start MCP server after updating binary" errors. (#903)
- Several editors open at once (even on different Unity versions) no longer adopt each other's MCP server process. (#903)

### Removed

- The legacy `unity-mcp-cli` device-login flow and personal access token minting. (#907)

## [0.84.3] - 2026-07-16

### Fixed

- In Custom connection with `token` auth, the local server token no longer drifts away from the token written into AI client configs, which caused clients such as Claude Code to fail with 401. (#898)

## [0.84.2] - 2026-07-16

### Added

- The local server auth setting now offers three modes, `none`, `oauth` and `token`; the token field and Generate-Token button appear only in `token` mode, and the Configure button writes the matching client config for each mode. (#895)

### Changed

- The plugin now downloads and runs GameDev-MCP-Server 9.1.0, and a saved `required` auth option is migrated to `token` automatically. (#895)

### Fixed

- The local `gamedev-mcp-server` no longer crashes on launch because of the retired `authorization=required` auth mode. (#895)

## [0.84.1] - 2026-07-15

### Fixed

- `unity-mcp-cli setup-mcp` writes a credential-free, URL-only config for OAuth-capable clients (Claude Code, Cursor, Codex, Copilot) so they can sign in with their own OAuth flow instead of failing with 401; a static Bearer header is written only with `--token` or for clients without OAuth support. (#891)

## [0.84.0] - 2026-07-15

### Added

- Sign-in through the ai-game.dev device flow, with the credential kept in a shared machine store (`~/.ai-game-dev/credentials.json`) that the editor picks up automatically on startup. (#877)
- The editor identifies its project and session to the server when it connects, and reads and writes a committable, secret-free project marker `.ai-game-dev/project.json`. (#879)
- AI agent configurator cards show a "Signed in" / "Not signed in" chip; the default configure view no longer shows a token field, and an "Advanced: use access token" option is offered only for clients without OAuth support. (#881)
- `unity-mcp-cli login` stores the credential in the shared machine credential store and accepts `--project <path>` for a project-local store. (#883)
- `unity-mcp-cli install-plugin --with-server` downloads and checksum-verifies the MCP server, `install-plugin --enroll <code>` / `--enroll-stdin` enrolls the project, and `configure --agent <id>` configures an agent through the installed server. (#886)

### Changed

- The plugin now downloads and runs GameDev-MCP-Server 9.0.0. (#884)

### Fixed

- A second `tests-run` call made while a test run is in progress now returns an error at once instead of leaving the first caller waiting until timeout, and a stale run lock left by a crash expires on its own. (#873)

## [0.83.1] - 2026-07-10

### Changed

- The plugin now downloads and runs GameDev-MCP-Server 8.0.3. (#868)

## [0.83.0] - 2026-07-10

### Added

- `unity-mcp-cli setup-mcp` supports a `custom` agent that writes a standard `mcpServers` entry to `<project>/mcp.json` for any generic MCP client. (#861)

## [0.82.4] - 2026-07-04

### Fixed

- The automatic server download on first install no longer fails with "IOException: Sharing violation" when two downloads start at the same time. (#857)

## [0.82.3] - 2026-06-29

### Added

- The README now has an Uninstall section explaining how to fully remove the plugin. (#851)

### Fixed

- The server binary is downloaded atomically, so an interrupted download no longer leaves an empty server folder and the window no longer hangs on "Starting…". Start now downloads a missing binary first, download errors are shown in the window with a "Download / Retry server" button, and the binary is re-checked after a plugin update. (#852)

## [0.82.2] - 2026-06-24

- Maintenance release (no user-visible changes).

## [0.82.1] - 2026-06-20

### Changed

- The plugin now downloads and runs GameDev-MCP-Server 8.0.1, which publishes the checksums required by the download verification. (#844)

## [0.82.0] - 2026-06-20

### Added

- The downloaded MCP server archive is verified against the release's `SHA256SUMS` before it is extracted or run; on a mismatch or missing checksum it is discarded and not launched. (#842)

## [0.81.1] - 2026-06-19

### Added

- Persian (Farsi) translation of the README. (#812)

### Changed

- AI agent configurators in the editor window now use the shared AgentConfig module, adding link items and a "reconfigure needed" alert. (#834)

## [0.81.0] - 2026-06-11

### Changed (BREAKING)

- The plugin now uses the shared GameDev-MCP-Server 8.0.0: it downloads `gamedev-mcp-server` from the GameDev-MCP-Server releases into `Library/mcp-server/<platform>/` and re-downloads it automatically on first use. An old `unity-mcp-server` process from a previous session may need to be stopped manually once. (#821)
- The Docker image `ivanmurzakdev/unity-mcp-server` is replaced by `aigamedeveloper/mcp-server`. (#821)

### Removed

- The `unity-mcp-server-<rid>.zip` release assets and the `com.IvanMurzak.Unity.MCP.Server` .NET tool are no longer published. (#821)

## [0.80.1] - 2026-06-11

### Changed

- The local Unity-MCP-Server now keeps idle streamable-HTTP sessions for 6 hours by default instead of 10 minutes, so an idle editor session is no longer dropped mid-work. Setting `MCP_PLUGIN_IDLE_TIMEOUT_SECONDS` or `--idle-timeout-seconds` still overrides it. (#819)
- Released Unity-MCP-Server executables are now code-signed: macOS builds are signed and notarized, Windows builds are signed. (#818)

### Fixed

- The Antigravity agent configurator (Editor window and `unity-mcp-cli`) now uses the current config path `~/.gemini/config/mcp_config.json` instead of `~/.gemini/antigravity/mcp_config.json`. (#814)

## [0.80.0] - 2026-06-09

### Added

- `unity-mcp-cli` exports `createProject(options)` as a library API, returning a structured result like `openProject`; the `create-project` command now uses it. (#816)

### Changed

- The plugin window and `unity-mcp-cli` no longer add the unused `org.nuget` OpenUPM scopes to the project's `Packages/manifest.json`; only the `com.ivanmurzak` and `extensions.unity` scopes are required. (#811)

## [0.79.1] - 2026-06-07

- Maintenance release (no user-visible changes).

## [0.79.0] - 2026-06-04

### Added

- The Editor window's extension list now includes the AI Splines, AI Input System, AI Terrain, AI Tilemap, AI Navigation and AI Timeline extensions.
- Installed extensions can now register their own serialization converters automatically, so extension packages added later work with the plugin's object reading and modifying tools without changes to the plugin. (#805)

## [0.78.0] - 2026-06-03

### Added

- The Editor window's extension list now includes the AI Cinemachine extension (`com.ivanmurzak.unity.mcp.cinemachine`). (#797)

## [0.77.3] - 2026-06-03

### Changed

- The plugin's bundled McpPlugin libraries were updated to 6.5.5 to match the server released in 0.77.2. (#796)

## [0.77.2] - 2026-06-03

### Fixed

- The MCP server (including the `ivanmurzakdev/unity-mcp-server` Docker image) now uses McpPlugin 6.5.5, whose 6-hour streamable-HTTP idle timeout stops clients from getting `-32001 "Session not found"` after a session sits idle. (#795)

## [0.77.1] - 2026-06-02

### Added

- `gameobject-component-modify`, `gameobject-modify`, `object-modify` and `assets-modify` accept `jsonPatch` as a JSON object as well as a string, and resolve Unity object references (assets, components, GameObjects) given as `{instanceID}` in the patch. (#792)

### Fixed

- A deep `assets-get-data` read of a Material (a `viewQuery` with depth) now returns the material's name at the root instead of null. (#794)

## [0.77.0] - 2026-06-01

### Added

- Zoo Code AI agent configurator in the Editor window, writing the project-level `.roo/mcp.json` for both STDIO and streamable HTTP transports. (#790)

## [0.76.3] - 2026-05-30

### Fixed

- `script-execute` no longer causes an MCP error when the executed method returns void, and a returned value no longer comes back with a null name. (#783)

## [0.76.2] - 2026-05-29

### Fixed

- Screenshot tools cap the capture size at 3840 px on the long edge, so large captures (for example a 4K Game View) are no longer silently dropped in transit and reach the AI. Normal captures up to 1080p are unchanged. (#787)

## [0.76.1] - 2026-05-28

### Fixed

- `unity-mcp-cli` finds Unity Editors installed in Unity Hub's secondary install location quickly (about 1 ms instead of about 15 s), and no longer caches a wrong editor path when a requested version is not installed. (#785)

## [0.76.0] - 2026-05-26

### Changed

- Tool input schemas use the new type names of ReflectorNet 5.2.0 in `$defs` (for example `System.String-1` instead of `System.String[]`, `List(T)` instead of `List<T>`), and generated skills pick up the new names.

## [0.75.3] - 2026-05-24

- Maintenance release (no user-visible changes).

## [0.75.2] - 2026-05-24

### Changed

- Each GitHub Release now includes a `com.ivanmurzak.unity.mcp` package tarball signed with Unity's UPM signing. (#776, #778)

## [0.75.1] - 2026-05-22

- Maintenance release (no user-visible changes).

## [0.75.0] - 2026-05-22

### Changed

- The plugin now uses the shorter `[Ai*]` attribute names from McpPlugin 6.5.0 (for example `AiToolAttribute` instead of `McpPluginToolAttribute`), and the `unity-skill-create` guidance and error messages teach the new names. The legacy `[McpPlugin*]` attributes still work but are marked obsolete, so custom tools that use them get deprecation warnings. (#775)

## [0.74.0] - 2026-05-22

### Added

- Unity Profiler MCP tools built on Unity's own APIs: `profiler-start`, `profiler-stop`, `profiler-get-status`, `profiler-get-memory-stats`, `profiler-get-rendering-stats`, `profiler-get-script-stats`, `profiler-capture-frame`, `profiler-clear-data`, `profiler-enable-module`, `profiler-list-modules`, `profiler-save-data` and `profiler-load-data`, with matching skills. (#773)
- `unity-mcp-cli open --editor-path <path>` (and `openProject({ editorPath })` in the library) launches a Unity Editor installed in a custom location without Unity Hub discovery. (#772)

### Fixed

- On Windows, `unity-mcp-cli open` no longer launches a second Unity Editor when listing running Unity processes is slow; project and editor paths that contain spaces are handled. (#772)

## [0.73.0] - 2026-05-20

### Added

- Team-wide opt-out for the update popup: a project flag stored in `ProjectSettings/AI-Game-Developer-UpdateSettings.asset` (meant to be committed), set from `Edit > Project Settings > AI Game Developer` or the `Disable Update Notifications (Team)` menu item. It overrides the per-user setting. (#769)

### Changed

- The per-user update-popup state ("do not show again", skipped version, next check time) moved from `PlayerPrefs` to `EditorPrefs`, so clearing a game's `PlayerPrefs` no longer resets it. (#769)
- The update menu items are grouped under a new `Tools/AI Game Developer/Updates/` submenu. (#770)
- The `tool-list` description now says it lists the Unity-MCP tools of the connected Unity Editor, so AI agents with several MCP servers route to it correctly. (#763)

### Fixed

- `EntityId` values (Unity 6.5+ only) are now sent as a JSON string of decimal digits instead of a JSON number (closes #759, resolves #754). JavaScript-based MCP clients such as the Claude Agent SDK read JSON numbers as doubles, so an `EntityId` above `2^53 - 1` was rounded and the rounded value sent back could not find the original object; a string keeps full 64-bit precision. Inbound values may still be numbers (strings are preferred), outbound values are always strings, and the schema is now `{ "type": "string", "pattern": "^[0-9]+$" }`. This affects every Unity 6.5+ converter that writes `EntityId` or `instanceID` (object, GameObject, asset, component and scene references, and the `assets-modify` `instanceID` field); the legacy `int InstanceID` before Unity 6.5 is unchanged. (#760)
- The skills path is saved as a project-relative path (for example `.claude/skills`), so a committed `UserSettings/AI-Game-Developer-Config.json` works on every team member's machine; existing absolute values inside the project are converted on load. (#762)
- No more `InvalidOperationException: Cannot resolve relative SkillsPath` in the Console after opening the Editor or a domain reload. (#767)
- The AI Game Developer window text and background follow the Editor theme, so the window is readable with Unity's light skin. (#765)

## [0.72.2] - 2026-05-19

### Changed

- Generated `SKILL.md` files now carry a short YAML `description:` and a full Markdown body for every tool, keeping all descriptions under the 1024-character limit that Codex and Agent Skills enforce (`unity-skill-create` was about 3,000 characters and failed to load). MCP tool descriptions sent to clients are unchanged. (#751, #758)

### Fixed

- No more `IOException` sharing violation on the log file during a domain reload while the MCP server is running.

## [0.72.1] - 2026-05-12

### Changed

- `unity-mcp-cli open` caches the resolved Unity Editor path (in `~/.unity-mcp-cli-editor-cache.json`), so later runs skip the slow Unity Hub probe, and Unity Hub stderr noise is suppressed. (#748)

## [0.72.0] - 2026-05-10

### Added

- `runTool` and `runSystemTool` library functions in `unity-mcp-cli`, matching the `run-tool` and `run-system-tool` commands. (#744)

### Fixed

- The NuGet dependency resolver no longer gets stuck with duplicate-assembly (CS1704) errors when old-version DLLs or legacy package folders are locked: it removes stale versions it finds on disk and disables locked ones so the next reload deletes them. (#741)
- No more CS0618 deprecation warnings from `Light.cookieSize` and `FindObjectsByType` on Unity 6.5+. (#746)

## [0.71.0] - 2026-05-09

### Added

- `unity-mcp-cli open` dismisses Unity's launch-time compile-errors dialog ("Enter Safe Mode?") by clicking Ignore, on Windows, macOS and Linux (X11), so the dependency resolver can repair the project. It is on by default; turn it off with `--no-auto-dismiss-launch-errors`, tune it with `--launch-dismiss-timeout-ms` and `--launch-dismiss-poll-interval-ms`. (#738, #739)
- `unity-mcp-cli --verbose` logs timings for Unity Editor discovery. (#735)

### Fixed

- The NuGet dependency resolver installs DLLs flat under `Assets/Plugins/NuGet/` with versioned file names (for example `McpPlugin.6.2.0.dll`), so installs no longer fail on Windows' 260-character path limit; existing installs are migrated automatically. (#736)

## [0.70.0] - 2026-05-08

### Added

- `openProject(options)` library function in `unity-mcp-cli`, the same flow as the `open` command. (#731)

## [0.69.1] - 2026-05-06

- Maintenance release (no user-visible changes).

## [0.69.0] - 2026-05-03

### Fixed

- The update popup's Install Update button works again after a domain reload. (#720)

## [0.68.0] - 2026-05-02

### Changed (BREAKING)

- The AI-facing data model namespace was renamed from `com.IvanMurzak.Unity.MCP.Runtime.Data` to `AIGD` for all data types (`GameObjectRef`, `ComponentRef`, `AssetObjectRef`, `SceneRef`, `ObjectRef`, `*Data`, `*DataShallow`, `*Metadata`, `PathPatch` and others). Replace `using com.IvanMurzak.Unity.MCP.Runtime.Data;` with `using AIGD;`. This closes #676 and supersedes the reverted #701, which used an intermediate `Unity.MCP.Data` name. (#704)
- Data classes that were nested inside MCP tool classes (for example `Tool_GameObject.DestroyGameObjectResult`, `Tool_Assets.CopyAssetsResponse`) are now top-level types in the `AIGD` namespace. `Tool_Tool.InputData` was renamed to `AIGD.ToolToggleInput` and `Tool_Tool.ResultData` to `AIGD.ToolToggleResult`; all others kept their names. New AI-facing data models must be declared as top-level types in `AIGD`. Tool JSON schema `$defs` keys get much shorter (for example `AIGD.GameObjectRef`). (#704)

### Added

- `screenshot-isolated` MCP tool, enabled by default: renders one GameObject with a chosen camera view (six sides or a composite), background (solid color, skybox, transparent) and lighting, and returns a PNG, without changing the scene, assets or undo history. (#714, #716)

### Changed

- `unity-skill-create` tells AI agents to declare data models as top-level types in `AIGD`, not nested inside the tool class. (#704)

## [0.67.3] - 2026-04-30

### Fixed

- After a package update, the NuGet dependency resolver removes the old version of a dependency (such as ReflectorNet) instead of leaving both, which caused compilation errors; it also runs when Unity Package Manager installs the new package, even if the recompile fails. (#705)
- The update popup no longer goes blank or stops working after a script recompile. (#706)

## [0.67.2] - 2026-04-29

### Fixed

- The update popup checks OpenUPM instead of GitHub releases, so it no longer offers a version before Unity Package Manager can install it; "View Releases" opens the OpenUPM page. (#696)
- The local MCP server no longer starts on its own when the connection mode is Cloud. (#697)
- `script-execute` no longer fails with CS0234 when the `com.unity.ugui` package is not installed.

## [0.67.1] - 2026-04-29

### Added

- `script-execute` takes `isMethodBody: true` to run just a method body (the tool adds the usings, class and method), and accepts Unity objects as parameters via `GameObjectRef`, `ComponentRef`, `ObjectRef` or `UnityEngine.GameObject`. (#524)

## [0.67.0] - 2026-04-29

### Added

- Read tools (`gameobject-component-get`, `gameobject-find`, `object-get-data`, `assets-get-data`, `assets-shader-get-data`, `scene-get-data`) accept new `paths` and `viewQuery` parameters, so an AI agent can fetch only the fields it needs instead of the whole object graph. (#692)
- Modify tools (`gameobject-component-modify`, `gameobject-modify`, `object-modify`, `assets-modify`) accept new `pathPatches` and `jsonPatch` parameters for targeted edits; the existing diff input still works. (#692)
- `unity-mcp-cli close <path>` gracefully closes the Unity Editor running for a project, with `--force` and `--timeout` options. (#690)

### Fixed

- Plugin startup config now follows the priority command-line flags > `UNITY_MCP_*` environment variables > on-disk config > defaults, so `--url`/`--token` overrides are no longer ignored in favour of a stale saved config. (#689)

## [0.66.1] - 2026-04-28

### Added

- `unity-mcp-cli bootstrap-local <path> --url <url> --token <token>` pins a project's plugin config to a local MCP server before the Editor is opened, with `--dry-run` support. (#685)
- `unity-mcp-cli` can be imported as a Node.js library exposing `installPlugin`, `removePlugin`, `configure`, `setupMcp` and `listAgentIds`; CLI behaviour is unchanged. (#679)

### Fixed

- Fixed an endless NuGet restore on every domain reload after a fresh install, caused by a mismatched `Microsoft.Extensions.Logging.Abstractions` version pin. (#683)
- NuGet development-dependency packages (such as Roslyn analyzers) no longer produce misleading "No compatible framework found" / "No DLLs extracted" warnings or leave empty package folders behind. (#675)
- A token supplied through an environment variable or CLI override is now applied to the active connection mode, so Cloud mode no longer connects with an empty Authorization header.

## [0.66.0] - 2026-04-17

### Added

- `unity-mcp-cli open` uses the current directory when no path is given, and checks that the target folder is a Unity project before launching the Editor. (#665)

### Changed

- `tests-run` now refuses to run while any open scene has unsaved changes and lists the dirty scenes so they can be saved first. (#664)
- GitHub Copilot CLI is now configured through the project-local `.mcp.json` (shared with Claude Code) instead of the global `~/.copilot/mcp-config.json`; Copilot CLI must be launched from the project root and be v1.0.12 or newer. (#660)

### Fixed

- `screenshot-game-view` no longer returns an upside-down image on DirectX and Metal. (#662)
- Fixed a `NullReferenceException` when MCP tools are called in a standalone Player build. (#659)

## [0.65.0] - 2026-04-17

### Fixed

- Fixed DLL conflicts on Unity 6.5 and newer: a new dependency resolver detects Unity's built-in .NET assemblies and disables conflicting bundled NuGet DLLs automatically, and the plugin only compiles once that check has run. (#649)

## [0.64.0] - 2026-04-16

### Changed (BREAKING)

- `assets-prefab-create`: the `replaceGameObjectWithPrefab` parameter is renamed to `connectGameObjectToPrefab`. (#647)

### Added

- `assets-prefab-create` can create a Prefab Variant from an existing prefab asset via the new `sourcePrefabAssetPath` parameter, and creates missing parent folders automatically. (#647)

### Fixed

- `assets-prefab-create` had the connect option inverted; asking to connect the GameObject to the new prefab now actually connects it. (#647)

## [0.63.4] - 2026-04-12

- Maintenance release (no user-visible changes).

## [0.63.3] - 2026-03-31

### Changed

- Updated the YouTube tutorial link in the Claude Code configurator. (#636)

### Fixed

- `console-clear-logs` now runs on the Unity main thread, fixing errors when it was called from MCP. (#637)

## [0.63.2] - 2026-03-30

- Maintenance release (no user-visible changes).

## [0.63.1] - 2026-03-29

### Fixed

- Added missing `.meta` files for the SceneView toolbar overlay, removing Unity warnings about ignored assets in the package folder. (#628)

## [0.63.0] - 2026-03-29

### Added

- A SceneView toolbar overlay with a button that opens the AI Game Developer window. (#616)
- The cloud server URL can be overridden with the `UNITY_MCP_CLOUD_URL` environment variable or a command-line argument. (#626)

## [0.62.0] - 2026-03-27

### Added

- New `tool-list` MCP tool lets AI agents discover available tools, with optional regex filtering over names, descriptions and arguments and options to include descriptions and inputs. (#617)

## [0.61.0] - 2026-03-25

### Added

- New `assets-shader-get-data` MCP tool reports shader compilation errors, properties, subshaders, passes and render state. (#603)
- Unity `Gradient` values can now be read and modified through the MCP tools. (#602)
- `unity-mcp-cli` shows a notification when a newer version is available, and the new `unity-mcp-cli update` command updates it (`--check` only reports). (#611)

### Changed

- `assets-modify`, `gameobject-modify`, `gameobject-component-modify` and `object-modify` now return a clear error naming the missing parameter instead of failing with a cryptic error. (#602)

### Fixed

- `unity-mcp-cli setup-skills` sends a relative skills path to the plugin, as the plugin expects. (#604)

## [0.60.0] - 2026-03-24

### Added

- New `tool-set-enabled-state` MCP tool (disabled by default) lets an AI agent enable or disable other MCP tools by name, with batch support. (#592)
- The Tools, Prompts and Resources windows refresh automatically when their state changes. (#592)

### Changed

- `assets-refresh` now reports whether the refresh triggered script compilation and returns an error if compilation failed. (#597)

## [0.59.0] - 2026-03-24

### Added

- New `unity-mcp-cli wait-for-ready` and `unity-mcp-cli status` commands to wait for the MCP server and show Unity and server status. (#596)

### Changed

- `unity-mcp-cli open` skips launching Unity when the project is already open. (#596)

## [0.58.0] - 2026-03-23

### Added

- An Extensions section in the AI Game Developer window lists the available extension packages (Animation, ParticleSystem, ProBuilder) with an Install button for each. (#584)
- The Connection section shows an "Authorization Required" alert with an Authorize button when Cloud mode is active without a token. (#594)

## [0.57.3] - 2026-03-22

### Changed

- Cloud connection mode now points to the production server `https://ai-game.dev`.

## [0.57.2] - 2026-03-22

### Fixed

- Installing a package update from the AI Game Developer window now stops the running MCP server first, so the update no longer fails on locked server files. (#591)

## [0.57.1] - 2026-03-20

### Added

- The AI agent card in the AI Game Developer window shows a warning panel when neither skills nor MCP configuration is set up for the selected agent; the tutorial link is renamed to "YouTube Tutorial". (#590)

## [0.57.0] - 2026-03-20

### Added

- New MCP system tools `unity-skill-create` and `unity-skill-generate` let AI agents create and generate skills, plus an OS-aware `unity-initial-setup` skill with Node.js and `unity-mcp-cli` installation instructions. (#587)
- `unity-mcp-cli` gains `setup-mcp` and `setup-skills` commands to configure MCP and generate skill files for 14 supported AI agents without the Editor UI, and `run-tool` gains `--input-file`, `--timeout` and stdin input. (#585, #587)
- Tooltips on the connection status indicators in the AI Game Developer window.

### Fixed

- AI agent config and skills paths are resolved as absolute paths with consistent separators, fixing mixed-slash paths; the UI shows them as short project-relative paths. (#585)

## [0.56.0] - 2026-03-18

### Changed

- Redesigned AI Game Developer window: segmented controls replace toggle pairs (Custom/Cloud, stdio/http, none/required), styled dropdowns and fields, and a new MCP section per agent with a single Configure/Remove button; Tools, Prompts and Resources windows drop the "MCP" title prefix. (#582)
- The local MCP server port range moved from 50000-59999 to 20000-29999 to avoid Windows reserved ports. (#575)

### Fixed

- `unity-mcp-cli` handles macOS `.app` editor paths, cross-platform path joining and Unity Hub output with extra notes. (#576, #579)
- Fixed the Kilo Code link. (#577)

## [0.55.1] - 2026-03-16

### Fixed

- Generated skill files now call `npx unity-mcp-cli run-tool`, so they work without a global CLI install.

## [0.55.0] - 2026-03-16

### Added

- `unity-mcp-cli run-tool` executes MCP tools directly through the plugin's HTTP API, reading URL and token from the project config; generated SKILL.md files use it instead of curl examples. (#573)

## [0.54.0] - 2026-03-14

### Changed (BREAKING)

- `unity-mcp-cli`: the `connect` command is merged into `open` (use `--no-connect` for a plain open), and `install-plugin` without `--plugin-version` now fails on network errors instead of using a hardcoded version. (#572)

### Added

- New `console-clear-logs` MCP tool clears the Unity Console so an agent can isolate the logs of its next action. (#562)
- Cline AI agent configurator (uses Cline's global VS Code MCP settings). (#565)
- `unity-mcp-cli` gets a global `--verbose` flag and plain-text output in CI/non-TTY environments. (#572)

### Changed

- `unity-mcp-cli install-unity` takes the Unity version as a positional argument (`install-unity 6000.3.1f1`). (#570)

### Fixed

- After cloud authorization the AI agent configs refresh and the plugin reconnects with the new token. (#569)

## [0.53.1] - 2026-03-13

- Maintenance release (no user-visible changes).

## [0.53.0] - 2026-03-13

### Added

- `unity-mcp-cli remove-plugin` command uninstalls the plugin from a project's manifest. (#561)
- Styled terminal output (colors, spinners) for `unity-mcp-cli`. (#564)

### Changed

- The large set of built-in MCP prompts (animation, asset management, debugging, GameObject/component, scene and scripting prompts) and some tools are now disabled by default. (#566)
- New installs keep the connection and the MCP server running by default, except in CI environments.

### Fixed

- The installer resolves the newest version available on OpenUPM, preventing install failures when OpenUPM has not indexed the latest release yet. (#559)

## [0.52.0] - 2026-03-13

### Added

- Cloud connection mode with device-code authorization; authorization is always enforced in Cloud mode and the local server is not auto-started. (#548, #550)
- New cross-platform npm CLI `unity-mcp-cli` with `create-project`, `install-editor`, `open`, `install-plugin`, `configure` and `connect` commands. (#549)
- The installer package deletes itself after a successful installation. (#554)

### Fixed

- MCP server no longer crashes on macOS with a dual-stack socket error when accepting IPv4 connections. (#553)
- Zero-argument tools (`assets-shader-list-all`, `assets-prefab-save`, `editor-application-get-state`, `scene-list-opened`, `screenshot-game-view`) are now detected by GitHub Copilot. (#552)

## [0.51.6] - 2026-03-11

### Changed

- The package's tests are no longer compiled into consumer projects unless the package is listed in `testables` in `Packages/manifest.json`. (#541)

### Fixed

- `script-execute` no longer fails when an assembly's file is missing or cannot be loaded as a reference (e.g. long paths); the assembly is skipped with a warning. (#544)

## [0.51.5] - 2026-03-09

### Added

- Connection settings can be overridden at startup with environment variables or command-line arguments (`UNITY_MCP_HOST`, `UNITY_MCP_KEEP_CONNECTED`, `UNITY_MCP_AUTH_OPTION`, `UNITY_MCP_TOKEN`), useful for CI. (#525)
- `UNITY_MCP_TOOLS` environment variable / argument enables only the listed tools.

### Fixed

- Race condition in the AI Game Developer window that could apply stale MCP/agent data updates. (#537)

## [0.51.4] - 2026-03-02

### Fixed

- Codex agent configuration supports a bearer token environment variable for authorization.

## [0.51.3] - 2026-03-01

### Added

- Kilo Code AI agent configurator (project-local `.kilocode/mcp.json`).
- Claude Code and Copilot CLI configurators show a Start section with authorization parameters, and configurators remind you to restart the agent after configuration changes.

## [0.51.2] - 2026-02-28

### Changed

- Generated skill files now include notes about authorization when the server requires an access token (#511).
- Skill file generation is now opt-in: the `GenerateSkillFiles` setting defaults to off (#509).

## [0.51.1] - 2026-02-27

### Added

- New `type-get-json-schema` tool returns the JSON Schema of a C# type, with optional descriptions and nested type definitions (#506).

### Fixed

- Fixed skill file generation and its output paths; the Editor window now refreshes the AI agent panel correctly when it is reloaded (#507).

## [0.51.0] - 2026-02-26

### Added

- MCP tools now carry annotations (titles plus read-only, idempotent and destructive hints), for example `assets-delete` is marked destructive, so AI clients can judge a tool before calling it (#505).

### Changed

- `assets-move` now returns a structured result with the moved paths and a list of errors, and tool error messages are shorter and clearer (#505).

### Fixed

- Skill files and the plugin config are now written relative to the project root, not the Editor's working directory, when Unity is launched from another folder (#503).

## [0.50.1] - 2026-02-25

### Changed

- Clearer label and tooltip for the Skills section in the Editor window.

## [0.50.0] - 2026-02-25

### Added

- New Skills section in the Editor window: generate AI skill files from the available tools, optionally regenerated automatically on every domain reload (#499).

### Changed

- Tooltips and statistics in the Tools, Prompts and Resources sections of the Editor window (#499).

## [0.49.1] - 2026-02-25

### Fixed

- Tests are no longer included in the exported `.unitypackage`.

## [0.49.0] - 2026-02-25

### Changed (BREAKING)

- The plugin config `AI-Game-Developer-Config.json` moved from `Assets/Resources/` to `UserSettings/`; settings saved in the old location are not read and must be set again (#498).

### Added

- Authorization with an access token: the Editor window can generate a token and choose the authorization option, and the token is written into AI agent configs, HTTP headers and Docker commands (#488).
- An AI agent dropdown and a button to remove an agent's configuration in the Editor window (#488).

### Changed

- The plugin no longer keeps the connection open by default (`KeepConnected` defaults to off) (#498).

## [0.48.1] - 2026-02-21

### Fixed

- Fixed the HTTP transport disconnecting after some time; the HTTP stability warnings in the agent configurators were removed (#486).

## [0.48.0] - 2026-02-20

### Added

- New screenshot tools `screenshot-camera`, `screenshot-game-view` and `screenshot-scene-view` capture a camera, the Game view or the Scene view and return the image for the AI to inspect (#485).

## [0.47.1] - 2026-02-18

### Changed

- The Claude and Cursor configurators show a warning about HTTP transport stability.

## [0.47.0] - 2026-02-16

### Added

- Unity AI configurator, with setup steps for stdio and HTTP transport (#477).
- Added a Rider configurator for the Junie AI agent, which connects over stdio (#470, #478).

## [0.46.5] - 2026-02-15

### Fixed

- More reliable AI agent connection handling, fixing unexpected disconnects (#476).

## [0.46.4] - 2026-02-14

### Changed

- `tests-run` now waits for an ongoing script compilation before running tests and returns the first compilation errors if compilation fails (#468).
- Simplified the custom AI agent panel and Docker commands in the Editor window (#474).

### Fixed

- Connecting several AI agents at once no longer disconnects them (#475).

## [0.46.3] - 2026-02-13

### Added

- New menu item `Tools/AI Game Developer/Server/Launch MCP Inspector`, with clearer labels for the other menu items (#469).

### Fixed

- The MCP server now starts automatically when the Unity project is opened in the background (#473).

## [0.46.2] - 2026-02-12

### Changed

- `assets-create-folder` validates folder names and parent paths and returns a clear error for each failing folder instead of failing silently (#466).

## [0.46.1] - 2026-02-11

### Changed

- Updated the bundled Microsoft NuGet dependencies (SignalR client, logging, System.Text.Json and others) to 10.0.3. (#461)

## [0.46.0] - 2026-02-11

### Added

- The MCP tools list shows an estimated token cost for each tool, and the main window shows the total estimated tokens of all enabled tools, updated whenever a tool is enabled or disabled. (#459)

## [0.45.1] - 2026-02-09

### Added

- GitHub Copilot CLI configurator in the AI agent configuration UI, with STDIO and HTTP setup instructions for Windows, macOS and Linux. (#449)

## [0.45.0] - 2026-02-09

### Added

- A button in the Unity Editor to start and stop the MCP server locally with the HTTP transport; the server process survives domain reloads and is reconnected afterwards on Windows, macOS and Linux. (#442)
- AI agent configurators can now write HTTP-based configurations in addition to STDIO. (#442)

### Changed

- Deleting the MCP server binaries now stops a running server first and reports the result in a notification popup. (#442)
- The Claude Code configurator writes the project `.mcp.json` file and warns against using Claude Code as an IDE extension (it recommends running it in a terminal). (#442)

## [0.44.0] - 2026-01-31

### Changed

- Faster attribute scanning when the plugin builds its tools, through updated ReflectorNet and McpPlugin libraries. (#441)

## [0.43.1] - 2026-01-27

### Fixed

- Unity Editor freeze during domain reload caused by the plugin's log file access. (#435)

## [0.43.0] - 2026-01-27

### Added

- OpenCode configurator in the AI agent configuration UI. (#437)

## [0.42.0] - 2026-01-26

### Added

- AI agent configuration UI in the plugin window with step-by-step setup and troubleshooting for Claude Code, Claude Desktop, Cursor, Codex, Gemini, Antigravity, Visual Studio Copilot and VS Code Copilot, plus a custom manual configuration option. (#436)

## [0.41.1] - 2026-01-25

### Fixed

- Compilation errors caused by Unity resolving the plugin's precompiled DLL dependencies automatically; the Editor assembly now references the required DLLs explicitly. (#433)

## [0.41.0] - 2026-01-21

### Changed (BREAKING)

- The `component-list` tool is renamed to `gameobject-component-list-all` and now supports paginated results with `search`, `page` and `pageSize`. (#428)
- `assets-material-create` returns a structured asset reference instead of a text message, `scene-unload` returns a structured result, and asset tools report invalid input as errors instead of error strings. (#428)

### Added

- `object-get-data` tool to read the serialized data of any Unity Object. (#428)
- `object-modify` tool to change fields and properties of any Unity Object directly. (#428)

### Fixed

- Serialization no longer processes Addressables `AsyncOperationHandle`, avoiding errors in projects that use Addressables. (#430)

## [0.40.1] - 2026-01-18

### Fixed

- Unity Editor crash when serializing Photon Fusion components; `Span`/`ReadOnlySpan` and Fusion `NetworkBehaviourBuffer` types are now skipped by the serializer. (#427)
- The plugin no longer depends on the Unity Physics module for collider serialization. (#425)

## [0.40.0] - 2026-01-17

### Added

- `assets-find-built-in` tool to search Unity Editor built-in assets by name and type; asset tools can now read data of built-in assets. (#424)

### Changed

- When the MCP server binaries cannot be deleted (for example because the server is still running), the Editor asks to retry or skip instead of failing. (#426)

## [0.39.2] - 2026-01-16

### Fixed

- Partially modifying a struct value (for example a single field of a `Vector3`) keeps the unspecified fields instead of resetting them to defaults. (#423)

## [0.39.1] - 2026-01-16

### Changed

- Obsolete members are ignored during JSON serialization of Unity objects. (#421)

## [0.39.0] - 2026-01-14

### Changed (BREAKING)

- `gameobject-modify` changes only GameObject fields and properties; use `gameobject-component-modify` to change components. (#419)
- The `deepSerialization` parameter is removed from `gameobject-find` and `scene-get-data`; `gameobject-find` gains an `includeComponents` option. (#419)

### Changed

- Clearer tool descriptions with cross-references to related tools. (#419)

### Fixed

- The "Prefab has been modified" prompt no longer appears when closing a prefab after it was saved. (#416)
- Disabling MCP resources now works. (#417)
- `scene-save` no longer rejects a scene with an empty path. (#418)

## [0.38.1] - 2026-01-13

### Fixed

- Fixed the Unity Editor freezing at startup: the server connection is deferred during domain reload, and disconnecting on quit, unload or assembly reload no longer fails or repeats when already disconnected. (#413)

### Removed

- Removed the `System.Collections.Immutable` package dependency. (#412)

## [0.38.0] - 2026-01-10

### Added

- The Serialization Check window shows the output as a scrollable line-by-line list with the serialization time and a Copy button. (#409)

### Changed

- More redundant types (TextMeshPro and render pipeline types) are excluded from serialization, which keeps tool responses smaller. (#410)

### Fixed

- Fixed serialization errors for TextMeshPro UGUI components and for `null` or destroyed Materials and other Unity objects. (#408)
- Fixed type and assembly lookups in component, reflection and `script-execute` tools failing on unusual .NET assemblies. (#406)

## [0.37.0] - 2026-01-08

### Changed (BREAKING)

- The HTTP transport is now named `streamableHttp` (alongside `stdio`), and the environment variables changed from the `UNITY_MCP_*` prefix to `MCP_PLUGIN_*`; update existing server configurations. (#404)

### Added

- The manual configuration panel in the main window has `stdio` and `streamableHttp` toggles and shows the matching client JSON configuration and Docker run command. (#404)

### Changed

- `gameobject-find` no longer includes data, bounds, hierarchy or deep serialization by default; request them explicitly. (#404)
- The MCP server entry in generated client configurations is named `ai-game-developer`. (#404)

### Fixed

- `gameobject-find` finds inactive and nested GameObjects by name and returns an empty result instead of an error when nothing is found, and `script-execute` handles scripts that return nothing. (#403)

## [0.36.3] - 2026-01-07

### Fixed

- Fixed serialization of tuples (`Tuple`, `ValueTuple`, `ITuple`). (#401)
- Fixed the plugin's test assemblies being compiled into projects that do not include tests. (#402)

## [0.36.2] - 2026-01-06

- Maintenance release (no user-visible changes).

## [0.36.1] - 2026-01-05

### Fixed

- Fixed serialization of `NaN` and infinite values in Unity structures such as `Color`, `Quaternion`, `Rect`, `Bounds` and `Matrix4x4`. (#396)
- Fixed console log collection not resuming after exiting Play Mode. (#398)
- Update-checker preferences (skipped version, "Do Not Show Again") are now saved immediately. (#399)

## [0.36.0] - 2026-01-05

### Added

- New Serialization Check window (Tools menu and a button in the main window) that shows how a Unity object is serialized to JSON for AI tools. (#394)

### Fixed

- Fixed errors serializing UI hierarchies with TextMeshProUGUI and TextMeshPro font assets; `TextAsset` raw bytes are no longer included. (#395)
- Material serialization logs a warning for unsupported shader property types instead of failing. (#395)

## [0.35.2] - 2026-01-02

### Fixed

- Fixed `assets-refresh` throwing an `ArgumentException` when called without parameters. (#389)

## [0.35.1] - 2025-12-31

### Fixed

- Fixed the project root path in the generated Claude Code client configuration. (#382)

## [0.35.0] - 2025-12-29

### Added

- The main window shows active/total counts for tools, prompts and resources, with dedicated windows to enable or disable MCP prompts and resources. (#377, #378)
- Discord, GitHub star and GitHub issues buttons in the main window. (#379)

### Changed

- GameObject resource URIs use the `gameobject://` scheme instead of `gameObject://`. (#378)

## [0.34.0] - 2025-12-28

### Added

- New Package Manager tools: `package-add`, `package-list`, `package-remove` and `package-search`. (#373)
- Update notifications: the plugin checks for new versions and shows a popup to install the update, view release notes, skip the version or stop showing it; a manual check is available in the Tools menu. (#376)

### Changed

- New plugin logo and icons. (#375)

### Fixed

- Tools with structured content now return primitive results as JSON objects (for example `{ "result": 8 }`). (#374)

## [0.33.1] - 2025-12-26

### Fixed

- Fixed obsolete API warnings in Unity 6000.3 and newer. (#372)

## [0.33.0] - 2025-12-26

### Fixed

- Fixed a Unity crash during serialization by adding dedicated handling for Sprite, Texture and Collider objects and excluding problematic types such as `GeometryHolder`. (#371)

## [0.32.0] - 2025-12-26

### Fixed

- Serialization skips non-serializable fields and no longer fails when a single component throws while being serialized. (#368)

## [0.31.0] - 2025-12-23

### Changed

- The enabled or disabled state of each tool, prompt and resource is now saved per item in the plugin configuration. (#367)

## [0.30.2] - 2025-12-23

### Changed (BREAKING)

- More MCP tools were renamed so that every word is hyphenated: `assets-createfolder` → `assets-create-folder`, `assets-getdata` → `assets-get-data`, `assets-shader-listall` → `assets-shader-list-all`, `console-getlogs` → `console-get-logs`, `editor-application-getstate` → `editor-application-get-state`, `editor-application-setstate` → `editor-application-set-state`, `gameobject-setparent` → `gameobject-set-parent`, `scene-getdata` → `scene-get-data`, `scene-listopened` → `scene-list-opened`, `scene-setactive` → `scene-set-active` and `script-updateorcreate` → `script-update-or-create`. Update any saved tool lists or prompts that use the old names.
- The test runner tool `testrunner-run` was renamed to `tests-run`.

### Changed

- When the MCP server runs over the STDIO transport, it no longer writes log output to stdout, so logs no longer clutter the MCP protocol stream. (#366)

## [0.30.1] - 2025-12-21

### Fixed

- Fixed the compile error "'GameObject' does not contain a definition for 'transformHandle'" on Unity 6 versions before 6000.3; that API is now used only on Unity 6000.3 and newer. (#364)

## [0.30.0] - 2025-12-19

### Added

- The main window can now configure Visual Studio (Copilot) as an MCP client. (#362)

## [0.29.1] - 2025-12-17

- Maintenance release (no user-visible changes).

## [0.29.0] - 2025-12-17

### Changed (BREAKING)

- All MCP tools were renamed from `Snake_Case` to lowercase kebab-case, for example `Assets_Copy` → `assets-copy`, `GameObject_Find` → `gameobject-find`, `Reflection_MethodCall` → `reflection-method-call` and `TestRunner_Run` → `testrunner-run`. Several tools also got new names: `Component_GetAll` → `component-list`, `GameObject_AddComponent` → `gameobject-component-add`, `GameObject_DestroyComponents` → `gameobject-component-destroy`, `Editor_GetApplicationInformation` → `editor-application-getstate`, `Editor_SetApplicationState` → `editor-application-setstate`, `Scene_GetLoaded` → `scene-listopened`, `Scene_Load` → `scene-open`, `Scene_GetHierarchy` → `scene-getdata` and `Script_CreateOrUpdate` → `script-updateorcreate`. (#355, #357)
- `Assets_Read` and `Assets_Load` were removed; use the new `assets-getdata` tool to read an asset's serializable fields and properties. (#355)

### Added

- New `gameobject-component-get` and `gameobject-component-modify` tools to read and change a single component on a GameObject.
- New `scene-setactive` tool to set the active scene.

### Changed

- Asset tools (`assets-copy`, `assets-delete`, `assets-createfolder`, `assets-find`) return structured results with separate lists of successes and errors instead of plain text. (#355, #357)
- After asset operations such as copy, create folder, delete and material creation, the Project and Hierarchy windows repaint right away so the Editor shows the change. (#355)
- Tool titles and descriptions were rewritten for clarity, and `gameobject-find` and the scene tools return structured GameObject and scene data.

### Fixed

- Plugin settings (such as a disabled connection) no longer reset after a domain reload: the JSON config file is now read case-insensitively. (#352)

## [0.28.0] - 2025-12-10

### Fixed

- Fixed serialization of Unity objects that reference each other recursively. (#350)
- The console log cache file is more robust: its folder is created when missing and a new file name is used if the file name is already taken. (#349)

## [0.27.0] - 2025-12-08

### Added

- Unity Console logs are now cached and restored after a domain reload, so `Console_GetLogs` still returns logs written before a script recompile. (#264)

### Changed

- `GameObject_Find` returns a more compact, structured response to use fewer tokens. (#336)

### Fixed

- `Assets_Modify` now saves changes to ScriptableObject assets to disk instead of only changing them in memory. (#337)
- Changing the Server URL in the main window now reconnects to the new URL instead of keeping the old host. (#332)
- The enabled/disabled state of tools set in the MCP Tools window is now saved correctly. (#348)

## [0.26.0] - 2025-12-05

### Changed

- `Editor_GetApplicationInformation` and `Editor_SetApplicationState` return structured JSON data about the Editor state instead of plain text. (#330)
- `Editor_SetApplicationState` refuses to change the Editor state while there are script compilation errors and returns the error details. (#330)

## [0.25.1] - 2025-12-02

### Fixed

- `TestRunner_Run` no longer starts tests when scripts have compilation errors; it returns the compilation error details instead. (#329)

## [0.25.0] - 2025-11-30

### Added

- New MCP Tools window in the Editor that lists all tools, with a text filter, an Enabled/Disabled/All filter and a toggle to enable or disable each tool; the state is saved. (#298)

### Changed

- MCP tool input arguments are now matched case-insensitively. (#326)
- The main window icons were updated. (#328)

### Fixed

- Fixed populating material arrays and asset references when modifying objects through the tools. (#323)
- Fixed the main window title on Unity 6. (#327)

## [0.24.1] - 2025-11-26

### Fixed

- Fixed a package dependency issue by updating the plugin's NuGet dependencies (SignalR client, Microsoft.Extensions and System.Text.Json) to 10.0.0. (#322)

## [0.24.0] - 2025-11-26

### Changed

- The MCP server was updated to the C# MCP SDK 0.4.1-preview.1 and newer SignalR and hosting packages. (#320)

## [0.23.0] - 2025-11-26

### Added

- The main window can now configure Gemini CLI as an MCP client, and the README has per-platform command-line setup instructions. (#318)
- The main window can now configure Antigravity (Gemini) as an MCP client. (#319)

### Changed

- The default port is now derived from the Unity project path (range 50000-59999), so several Unity projects can run their MCP servers at the same time without port collisions. (#316)
- The MCP server is registered under the name `ai-game-developer` in client configurations. (#315)

## [0.22.1] - 2025-11-15

### Fixed

- MCP tools that declare an output schema now return structured content, fixing the client error "has an output schema but did not return structured content". (#313)

## [0.22.0] - 2025-11-15

### Changed (BREAKING)

- The MCP plugin core moved to the separate `com.IvanMurzak.McpPlugin` library; custom tools that imported `com.IvanMurzak.Unity.MCP.Common` must use the `com.IvanMurzak.McpPlugin` namespaces instead. (#299)

### Added

- Tools, prompts and resources can be enabled or disabled individually through the new `EnabledTools`, `EnabledPrompts` and `EnabledResources` config lists (all enabled by default). (#306)

### Changed

- `TestRunner_Run` returns structured JSON results and uses far fewer tokens: each test and log entry is reported once instead of being duplicated after repeated runs. (#295)
- Plugin log messages in the Unity Console are shorter and color-coded by category. (#302)

### Fixed

- `TestRunner_Run` no longer triggers MCP output schema validation errors. (#295)
- Fixed plugin reconnection to the MCP server. (#304)
- Fixed problems when Unity quits while the plugin is still trying to connect. (#305)
- `GameObject_AddComponent` no longer throws a NullReferenceException when the component already exists and another cannot be added (for example a Canvas). (#293)

## [0.21.0] - 2025-10-27

### Added

- The Editor window has a Configure button for Codex, which writes the Unity-MCP entry into the Codex TOML config. The other client panels (Claude Desktop, Claude Code, VS Code (Copilot), Cursor) now share the same configuration logic. (#290)

### Fixed

- A custom connection URL entered in the plugin is used again. Before this fix, the plugin did not connect to a URL you set yourself. (#288)
- The MCP server uses the configured timeout for calls to the plugin, not a fixed 2000 ms, so long-running tools no longer time out early. (#289)

## [0.20.0] - 2025-10-07

### Added

- Tools that return data models now send them to the MCP client as structured content, and the tool list includes output schemas where available. (#277)
- New menu items `Tools/AI Game Developer/Open Server Logs` and `Open Server Log errors` open the MCP server log files. (#277)

### Fixed

- Tool data-model responses work again. (#277)
- `Assets_Find` skips assets that fail to load and no longer errors on them. (#277)

## [0.19.0] - 2025-10-06

### Changed (BREAKING)

- The public class `McpPluginUnity` was renamed to `UnityMcpPlugin`. Update custom code that references the old name. (#274)

### Added

- The plugin can be started at runtime in a built game by calling `UnityMcpPlugin.BuildAndStart()`, so an AI can drive a running game (see the README's runtime usage and AI chess bot example). (#272)
- `link.xml` files from all packages are merged before a build so that IL2CPP code stripping keeps the types the plugin needs. (#272)

### Changed

- The automatic reconnect interval to the MCP server went from 5 to 10 seconds, and connection failures are logged in more detail. (#272)

## [0.18.1] - 2025-10-03

### Fixed

- `Console_GetLogs` filters by log type more reliably, and log collection during test runs is thread-safe. (#267)

## [0.18.0] - 2025-09-28

### Added

- The plugin exposes MCP prompts for common Unity tasks: asset management, scene management, GameObjects and components, animation and timeline, scripting, and debugging and testing (for example `setup-basic-scene`, `create-unit-tests`, `setup-player-controller`). (#243)
- New menu items `Tools/AI Game Developer/Download Server Binaries` and `Delete Server Binaries`.

### Fixed

- The Unity Editor reconnects to the MCP server after running tests, and plugin initialization is protected against concurrent startups. (#257)
- On macOS and Linux the downloaded MCP server binary is marked executable. (#251)
- The installer package no longer downgrades Unity-MCP when a newer version is already installed. (#236)
- Temporary output folders are hidden from the Editor, so they no longer create stray `.meta` files. (#256)

## [0.17.2] - 2025-09-14

### Fixed

- The plugin reconnects after you exit Play mode when "Keep Connected" is on. It now handles `EditorApplication.playModeStateChanged` and logs more of the connection lifecycle for troubleshooting. (#222)

## [0.17.1] - 2025-09-12

### Fixed

- The MCP server running in stdio mode writes its console logs to stderr, so they no longer break the JSON stream and cause errors in Claude Desktop. (#206)
- The Claude Desktop Configure panel is shown in the Editor window again.

## [0.17.0] - 2025-09-12

### Added

- The plugin and the MCP server exchange versions on connect and report clearly when they are incompatible. (#200, #201)
- The Editor window has a Configure button for Claude Code, and the window shows the installed plugin version.
- `Script_Read` can read a specific range of lines. (#199)

### Changed

- The Editor window is renamed "AI Game Developer" (menu `Window/AI Game Developer (Unity-MCP)`, shortcut Ctrl+Alt+A).
- `Script_CreateOrUpdate` and `Script_Delete` report their result only after Unity finishes compiling, including compilation errors. (#199)

### Fixed

- The MCP server parses its command-line arguments more robustly. (#200)

## [0.16.2] - 2025-09-01

### Changed

- The bundled MCP server was updated to newer dependency versions. (#195)

## [0.16.1] - 2025-09-01

### Fixed

- The default server URL in the Editor window and the plugin config is `http://localhost:8080`, matching the server's new default port.

## [0.16.0] - 2025-09-01

### Changed (BREAKING)

- The MCP server now listens on a single port (default 8080) for both the Unity plugin and MCP clients. The `--plugin-port` and `--client-port` arguments became `--port` (environment variable `UNITY_MCP_PORT`), and the HTTP endpoint is served at `/mcp`. Reconfigure your MCP client from the Editor window after updating.

### Added

- A Unity Asset Store installer package that adds the required package registries and dependencies to `Packages/manifest.json`. (#191)

### Changed

- The MCP server uses NLog for logging, and the generated stdio client config includes `"type": "stdio"`.

## [0.15.0] - 2025-08-19

### Added

- The MCP server supports the HTTP transport for MCP clients in addition to stdio and can run in Docker. HTTP is the default transport when the server is launched on its own. (#190)
- The connection between the plugin and the MCP server is logged in more detail. (#188)

### Changed

- MCP server arguments were renamed to `--plugin-port`, `--plugin-timeout`, `--client-port` and `--client-transport` (environment variables `UNITY_MCP_PLUGIN_PORT`, `UNITY_MCP_PLUGIN_TIMEOUT`, `UNITY_MCP_CLIENT_PORT`, `UNITY_MCP_CLIENT_TRANSPORT`). (#190)
- The MCP server no longer crashes on a failed request; it logs the error instead. The plugin connection's server timeout was raised to 30 seconds. (#190)

## [0.14.2] - 2025-08-16

### Changed

- All `AssetDatabase.Refresh` calls in asset tools import synchronously, so asset operations finish before the tool returns. (#186)
- GameObject tools report clearer errors when a GameObject is not found. (#186)

### Fixed

- Reflection method calls run on the main thread. (#186)
- Configuring an MCP client no longer fails when its config file is empty. (#186)
- The macOS MCP server binary is built on macOS. (#187)

## [0.14.1] - 2025-08-11

### Fixed

- The downloaded MCP server binary is unpacked into the correct folder. (#181)

## [0.14.0] - 2025-08-11

### Changed

- The MCP server ships as a precompiled binary that the plugin downloads and checks for version on startup. Installing the .NET SDK is no longer required. (#179)
- The plugin's common library is included as C# source instead of a precompiled DLL. (#179)

## [0.13.1] - 2025-08-09

### Fixed

- Configuring an MCP client from the AI Connector window no longer fails when the folder of the client's config file does not exist yet; missing folders are created first. (#177)
- Modifying materials resolves referenced Unity objects (such as textures) more reliably and no longer throws a null reference error when updating or removing material properties. (#178)

## [0.13.0] - 2025-08-08

### Changed

- `Assets_Material_Create` now creates missing folders in the target asset path. (#175)
- `ComponentRef` fields in tool inputs and outputs now use camelCase names, and tool JSON schemas reject unknown extra properties. (#173, #174)

### Fixed

- Fixed several bugs in modifying materials through tools; material modification now changes only the properties that were provided. (#175)
- Fixed reflection-based serialization and JSON schema generation for GameObject, Component and object references used by tools. (#173, #174)

## [0.12.0] - 2025-07-24

### Added

- New MCP tool `Console_GetLogs` returns Unity Console log entries, with filtering by log type, a limit on the number of entries and optional stack traces. (#167)

## [0.11.0] - 2025-07-24

### Added

- New MCP tool `Script_Execute` compiles and runs a one-shot piece of C# code with Roslyn without saving it to the project; the code must define a class with a static method, and serialized parameters can be passed to it. (#164)

### Fixed

- `GameObject_DestroyComponents` skips missing (null) components with a warning instead of failing. (#164)

## [0.10.0] - 2025-07-23

### Added

- Tools that read or modify objects now support `Bounds`, `BoundsInt`, `Rect` and `RectInt` values. (#159)

### Changed

- `GameObject_Modify` returns more detailed feedback about which fields and properties were changed, ignored or failed, and its parameter descriptions were improved. (#159)
- Improved the JSON schemas and type names that tools expose to the AI agent, giving clearer error messages. (#159)

## [0.9.1] - 2025-07-03

### Fixed

- Fixed reflection-based serialization of Unity objects returned by tools (ReflectorNet updated to 0.1.13). (#158)

## [0.9.0] - 2025-07-03

### Added

- New MCP tool `TestRunner_Run` runs Unity EditMode and PlayMode tests with filters by assembly, namespace, class or method and returns a summary of the results. For reliable PlayMode runs, set Enter Play Mode Settings to skip the domain reload. (#153, #157)
- The AI Connector window has a timeout setting for MCP client requests. (#157)

### Fixed

- The "Configure MCP client" status now correctly detects clients that are already configured. (#157)

## [0.8.3] - 2025-06-22

### Fixed

- Fixed an endless update loop between the MCP client and the MCP server. (#151)
- MCP server log files are now capped at 10 MB, with up to 5 archived files kept. (#150)

## [0.8.2] - 2025-06-13

### Changed

- Updated the MCP C# SDK to `0.2.0-preview.1` and moved the reflection code into the ReflectorNet library. (#133, #146)

### Fixed

- The MCP server again notifies connected clients when the list of tools changes. (#133)

## [0.8.1] - 2025-05-17

### Added

- The AI Connector window opens automatically the first time the plugin loads. (#132)
- The plugin installs the .NET SDK automatically when it is missing before building the MCP server, and the `Tools/AI Connector (Unity-MCP)/DotNet` menu can check the installed version or install it.

### Fixed

- Fixed the `PATH` setup for the `dotnet` CLI on Windows, macOS and Linux when building the MCP server.
- Fixed missing package `.meta` files. (#130)

## [0.8.0] - 2025-05-13

### Added

- New MCP tools `Reflection_MethodFind` and `Reflection_MethodCall` let the AI agent find any C# method in the project, including Unity APIs, and call it. (#128)

### Changed

- Improved the JSON schemas of tool parameters; serialized member data now uses the `props` field instead of `properties`. (#129)

## [0.7.5] - 2025-05-10

### Added

- The AI Connector window can configure Visual Studio Code as an MCP client. (#127)

### Fixed

- The plugin can now be installed on Windows with a Turkish system language (case-insensitive path checks). (#126)

## [0.7.4] - 2025-05-06

### Fixed

- Changing the server URL in the AI Connector window now takes effect instead of the plugin still connecting to a hardcoded `localhost`; the "configured" status also checks the server port. (#120)

## [0.7.3] - 2025-05-05

### Changed (BREAKING)

- The `GameObject_GetComponents` and `GameObject_ModifyComponent` tools were replaced by a single `GameObject_Modify` tool that modifies several GameObjects and their components at once, including name, tag, layer and active state. (#114)
- The `Assets_Load` tool was removed. (#113)

### Added

- `GameObject_Find` has a `briefData` parameter to control how much GameObject data is returned. (#114)

### Changed

- Components are referenced with structured `ComponentRef` objects instead of raw instance IDs. (#113)

### Fixed

- The MCP server disconnects stale ("ghost") Unity connections. (#118)
- `Script_Delete` also deletes the script's `.meta` file. (#118)
- Tools without parameters now expose an empty input schema instead of none, and non-nullable parameters are marked as required. (#118)

## [0.7.2] - 2025-05-04

### Fixed

- The Unity plugin no longer keeps a ghost connection to the MCP server after a domain reload. (#111)

## [0.7.1] - 2025-05-04

### Changed (BREAKING)

- GameObject tools (`GameObject_AddComponent`, `GameObject_Destroy`, `GameObject_DestroyComponents`, `GameObject_Find`, `GameObject_GetComponents`, `GameObject_ModifyComponent`, `GameObject_SetParent`, `GameObject_Duplicate`, `GameObject_Create`) now take one unified GameObject reference (instance ID, path or name) instead of separate `instanceID`/`path`/`name` arguments, so AI agents find the target GameObject more reliably. (#108)

### Added

- `GameObject_AddComponent` can add several components in one call and reports the result for each. (#108)
- Materials now expose their `shader` field: reading a material shows the shader name, and setting it changes the material's shader. (#108)

## [0.7.0] - 2025-05-03

### Added

- macOS support for building and launching the MCP server. (#106)
- Custom tools defined in your own project code (`[McpPluginToolType]` / `[McpPluginTool]`) are now exposed to the AI agent, for MCP clients that support dynamic tool list updates. (#106)

### Changed

- Improved descriptions of the built-in tools for AI agents. (#106)

### Fixed

- Improved connection stability between Unity and the MCP server. (#106)
- Fixed refreshing of the dynamic tool list. (#106)

## [0.6.2] - 2025-04-30

### Fixed

- Reading and modifying components is more reliable: improved serialization of components, with dedicated handling for `Material` and `Transform`, so `GameObject_GetComponents` no longer touches Unity properties that create new instances of themselves. (#104)

## [0.6.1] - 2025-04-26

### Fixed

- The MCP server now handles a disconnected Unity client properly.

## [0.6.0] - 2025-04-26

### Changed (BREAKING)

- `Assets_Search` is renamed to `Assets_Find`. (#98)

### Added

- `Assets_Read` tool to read the content of an asset, such as a material. (#98)
- `Assets_Material_Create` tool to create a material asset. (#98)
- `Assets_Shader_ListAll` tool to list all available shaders. (#98)

### Changed

- Improved serialization of assets and component values. (#98)
- The AI Connector window updates its connect button to reflect the current connection state. (#98)

### Fixed

- Improved connection stability with automatic reconnection retries. (#98)

## [0.5.1] - 2025-04-25

### Added

- `Assets_Modify` tool to modify assets in the `Assets/` folder (assets under `Packages/` are protected). (#96)
- "Rebuild MCP Server" button in the AI Connector window. (#96)

### Fixed

- Configuring an MCP client from the AI Connector window now creates the client config file when it does not exist. (#96)
- Better null checks and error handling in `GameObject_GetComponents` and `GameObject_ModifyComponent`. (#96)

## [0.5.0] - 2025-04-23

### Added

- `Assets_Prefab_Open`, `Assets_Prefab_Read`, `Assets_Prefab_Save` and `Assets_Prefab_Close` tools to edit prefabs. (#89)
- `GameObject_Create` can create primitive shapes (cube, sphere and so on) through a primitive type argument. (#94)

### Changed

- Tool arguments named `instanceId` are renamed to `instanceID`, matching the Unity API. (#89)

### Fixed

- `GameObject_ModifyComponent` now modifies fields and non-public properties. (#92)

## [0.4.0] - 2025-04-22

### Added

- `GameObject_Duplicate` and `GameObject_SetParent` tools. (#71)
- `Assets_Move` (also renames), `Assets_Copy`, `Assets_Delete` and `Assets_CreateFolders` tools. (#71)
- `Editor_Selection_Get` and `Editor_Selection_Set` tools to read and change the Editor selection. (#71)
- `Scene_Create`, `Scene_Load`, `Scene_Unload`, `Scene_Save` and `Scene_GetLoaded` tools. (#81)
- `Assets_Prefab_Create` tool to create a prefab from a GameObject in the scene. (#88)

### Changed

- The MCP server is rebuilt automatically when the package contains a newer server version. (#68)

## [0.3.0] - 2025-04-20

### Added

- `Script_CreateOrUpdate`, `Script_Read` and `Script_Delete` tools to manage C# scripts. (#63)
- `Editor_GetApplicationInformation` and `Editor_SetApplicationState` tools to inspect the Editor and start, stop or pause Play mode. (#67)

### Changed

- `Scene_GetHierarchy` limits long responses to 500 objects so the AI agent can consume them. (#61)

### Fixed

- `NullReferenceException` in `Assets_Prefab_Instantiate`. (#59)
- Improved retry and timeout handling for tool calls. (#61)

## [0.2.4] - 2025-04-19

### Fixed

- Fixed locating the MCP server source in the Unity package cache (a follow-up to 0.2.3).

## [0.2.3] - 2025-04-19

### Fixed

- Fixed "server source code not found" in the Unity package on Unity 6000.x. (#57)

## [0.2.2] - 2025-04-19

### Fixed

- Resolved package dependencies by removing unused Unity module dependencies.

## [0.2.1] - 2025-04-19

### Added

- `Assets_Refresh` tool to refresh the AssetDatabase (and recompile scripts). (#51)
- `Assets_Load` tool to get an asset's instance ID for linking it to other objects. (#54)
- `GameObject_ModifyComponent` can set references to `UnityEngine.Object` instances (assets), including assigning a `Texture2D` as a `Sprite`. (#54)

## [0.2.0] - 2025-04-18

### Changed (BREAKING)

- `GameObject_FindByName` and `GameObject_FindByPath` are replaced by a single `GameObject_Find` tool; `GameObject_Add_Component` is renamed to `GameObject_AddComponent`; `Scene_GetHierarchyRoot` is renamed to `Scene_GetHierarchy`. (#46, #49)

### Added

- `GameObject_ModifyComponent` tool to change component field and property values and to enable or disable components. (#49)
- `GameObject_DestroyComponents` tool. (#49)
- `GameObject_AddComponent` and `GameObject_GetComponents` accept several ways to identify the GameObject; `GameObject_Find` also returns a preview of its components. (#49)
- `GameObject_Create` and `Assets_Prefab_Instantiate` accept position, rotation and scale. (#46)

## [0.1.0] - 2025-04-15

### Added

- Initial release of the Unity package (Unity 2022.3 and newer, including Unity 6): an embedded MCP server that lets AI agents control the Unity Editor through MCP tools and resources. (#12, #15, #17, #21)
- First tool set: `GameObject_Create`, `GameObject_Destroy`, `GameObject_FindByName`, `GameObject_FindByPath`, `GameObject_GetComponents`, `GameObject_Add_Component`, `Component_GetAll`, `Scene_GetHierarchyRoot`, `Assets_Search` and `Assets_Prefab_Instantiate`. (#24, #25, #32, #33, #34, #37, #38, #40, #41, #43)
- AI Connector window (`Window/AI Connector (Unity-MCP)`) to connect to the MCP server and configure MCP clients on Windows, macOS and Linux. (#45)
