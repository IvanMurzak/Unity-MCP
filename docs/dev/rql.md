# RQL in Unity-MCP

RQL (Reflection Query Language, NuGet package `com.IvanMurzak.Rql`) is the data layer of every Unity-MCP tool, in the
Editor and in game builds: one query language (`rql-query` / `rql-mutate`) instead of one tool per operation, and the
value format of every other tool's schema, arguments and result. The binding is McpPlugin.Rql's (NuGet package
`com.IvanMurzak.McpPlugin.Rql`); `Runtime/Rql/UnityRqlHost` tells it what it needs to know of Unity. McpPlugin still invokes the
tool methods (MethodWrapper: parameter plumbing, standard .NET JSON for its own protocol data). There is no `toolFormat`
switch (a `"toolFormat"` key in an older config is ignored).

## Tools

| Before | Now |
|---|---|
| `gameobject-*`, `gameobject-component-*`, `object-*` | `rql-query` / `rql-mutate` on `objects`, `roots`, `selection` (`set`, `call AddComponent / Destroy / Duplicate`) |
| `assets-find`, `-get-data`, `-modify`, `-shader-*` | `unity.assets("t:Material")`, `unity.asset(path)`, `shaders` |
| `assets-copy / move / delete / create-folder / refresh / material-create` | `editor \| call CopyAsset / MoveAsset / DeleteAsset / CreateFolder / RefreshAssets / CreateMaterial` |
| `assets-prefab-*` | `editor \| call InstantiatePrefab / OpenPrefab / SavePrefab / ClosePrefab`, `prefab` source, `call SaveAsPrefab(path)` |
| `scene-*` | `scenes` source (`call Save / SaveAs / SetActive / Close`), `editor \| call OpenScene / NewScene / SaveScenes` |
| `editor-application-*`, `editor-selection-*` | `editor` members `isPlaying`, `isPaused`, `selection` (writable) |
| `console-get-logs / clear-logs` | `console` source (`where logType == "Error"`, `sequence > N`), `editor \| call ClearConsole()` |
| `reflection-method-*`, `type-get-json-schema` | RQL `call`, `rql-schema` |
| `profiler-*` (12 tools) | `profiler` source: `enabled`, `supported`, `memory`, `rendering`, `script`, `frame`, `modules`; `profiler \| call Start / Stop / ClearFrames / EnableModule / Save / Load` |
| `tests-run` filters | `tests` source (`fullName name fixture namespace assembly mode categories parameterized explicit ignored`); `tests-run query` runs an RQL selection as one run, `result` filters `testResults` |

Kept as tools: `script-*`, `tests-run`, `screenshot-*`, `package-*`, `unity-tool-list`,
`tool-set-visibility` (deprecated alias `tool-set-enabled-state`), `ping`, skills tools.

## Code

- RQL itself is the NuGet package `com.IvanMurzak.Rql` (pinned in `Editor/DependencyResolver/NuGetConfig.cs`,
  `includeInBuild`), installed by the NuGet Dependency Manager like McpPlugin and McpPlugin.Rql. A package
  a new plugin version no longer uses goes into `NuGetConfig.RetiredPackages`: the resolver then deletes what it installed of
  it in existing projects (`NuGetRetiredPackages`).
- `Runtime/Rql/` — the value layer shared by the Editor and players: `UnityRuntimeModule` (`objects`, `roots`, `scenes`,
  `unity.find`, the type blacklist, the shared adapters), `RqlRuntime` (the players' engine: reflection accessors for
  IL2CPP, `Type#id` refs resolved by a scene search), one adapter per file in `Adapters/` (vectors, Color, Quaternion,
  Scene with its member whitelist, the identity / member part of Object, GameObject, Component, Transform …) and
  `UnityRqlHost` (texts, threads, which values need no main thread) for McpPlugin.Rql's `RqlToolBinding` (schemas, argument
  coercion, results as RQL text) and `RqlJsonConverter` (in `CreateDefaultReflector`: the same for what System.Text.Json
  converts without a binding: prompt arguments, tools run without a binding). `RqlModules/Mathematics/` is compiled when
  com.unity.mathematics is installed, for players too.
  `UnityMcpPluginRuntime` installs `RqlRuntime.Binding`, so a game's own tools take and return RQL values.
  `Runtime/link.xml` preserves the Rql assemblies and the engine types the adapters configure; a game whose tools read
  other engine components fully adds its own link.xml (e.g. `UnityEngine.CoreModule`).
- Reading must not change anything: `EngineMembers_Adapter` (every type) makes getters that create, change or log
  something explicit-only and hides obsolete engine members; `UnityRuntimeModule` leaves out types that are invalid outside
  their owner (`ExcludedNames`); structs that are null native handles, and the types in `NativeHandles`, read as null instead of
  crashing. A type that crashes is found with `tests/rql-sweep` and gets a rule there plus a case in
  `Tests/Runtime/RqlMemberSafetyTests.cs`.
- `Editor/Scripts/Rql/` — the Editor engine (`RqlUnity`: Undo group per mutation statement, dirty marking; a plain view
  object over scene-level settings with no owner component implements `IRqlUndoOwners` to name the objects to record, e.g.
  `LightingEnvironment`; `RqlUnity.Mutate` saves assets, scenes and the open prefab after every `rql-mutate`, modules flush
  deferred file writes on `RqlUnity.Saving`), `RqlEditorApi` (the `editor` source), `RqlProfiler` (the `profiler` source),
  `RqlTests` (`tests` / `testResults`), schema, type index, guide texts, `Modules/UnityCoreModule.cs` (Editor sources and
  functions) and the Editor adapters in `Adapters/`: `*_EditorAdapter` (priority 1, configured after the shared adapter of
  the same type) adds the Editor members — Undo-recorded parent, AddComponent / Destroy / Duplicate, prefabs, asset paths
  and import settings, Static Editor Flags, the project's tags and layers. `ToolFormat/RqlToolBinding` is the binding
  over the Editor engine (`RqlUnity.Host`).
- `Editor/Scripts/API/Tool/Rql*.cs` — the tools; `Editor/Scripts/Skills/Skill_Rql.cs` — the `unity-rql` skill.
  `csharp-exec` takes its `parameters` as an RQL map (full mode: coerced to the declared parameter types; snippet mode:
  each value's own type, `{$type: "Vector3", …}` for a struct) and returns the plain object RQL presents.
- `Editor/RqlModules/<Feature>/` — optional modules in their own asmdef, compiled only when the Unity module exists
  (`versionDefines` + `defineConstraints`): Physics. Lighting (built into every Unity version, so not gated) has its own
  module and asmdef there too: the `lighting` source, LightProbeGroup / ReflectionProbe adapters, and no guide (agents
  read it with `rql-schema "lighting"`, like `editor` and `profiler`). Feature modules live in the extensions (e.g. the Particle System
  module and its playback methods are in `Unity-AI-ParticleSystem`).

## Extensions

An extension contributes an `IRqlModule` (discovered through `TypeCache`): adapters for its types, sources / functions,
and `ctx.AddGuide(topic, markdown)`. The guide is rendered into the `unity-rql` skill, so agents learn the extension's
sources and literals as soon as it is installed.

A game's own module and adapters work in players too: `RqlRuntime` finds them in the loaded assemblies that reference
`Rql.Execution`. Mark the module and its constructor `[UnityEngine.Scripting.Preserve]`, or High managed stripping removes it
(`Tests/RuntimeGameTools/EngineTypeGameModule.cs`).

## Tests

`Tests/Editor/Rql/` (adapters one file each, Editor API, skill), `Tests/EditorRqlModules/<Feature>/`,
`Tests/Runtime/RqlRuntimeToolTests.cs` (a runtime tool with Unity values) and `GameObjectRefTests.cs` (GameObjectRef and
`ref()` by id, path and name) and `ObjectRefTests.cs` (ObjectRef / AssetObjectRef by id), all in Play Mode and in a
player, `Tests/Runtime/EngineTypes/` (tools with engine-type parameters and results: every type × shape, wrong values;
`RqlJsonConverterTests`: values without a binding; the Editor's binding and the runtime one run the same cases, known gaps
are listed as rules in `EngineTypeMatrix`: the full product fails when a known issue that names types no longer fails).
`Tests/RuntimeGameTools/DocsExample.cs` is the example of `docs/custom-tools*.md` (the same text: EngineFree `DocsExampleCodeTests`;
what the page says it does: `Tests/Runtime/DocsExampleTests.cs`). Local run
(project `Unity-Tests/6000.6.7f1`):

```bash
U=<Unity 6000.6.7f1 editor>
"$U" -batchmode -nographics -projectPath Unity-Tests/6000.6.7f1 -runTests -testPlatform EditMode -testResults results.xml -CI true
# the runtime tests in a built player (the project's scripting backend: Mono, or IL2CPP). They are behind the player
# opt-in: run `python commands/extensions.py prepare --project Unity-Tests/6000.6.7f1` first (it adds UNITY_MCP_RUNTIME)
"$U" -batchmode -projectPath Unity-Tests/6000.6.7f1 -runTests -testPlatform StandaloneWindows64 -testFilter "RqlRuntimeToolTests;GameObjectRefTests;ObjectRefTests" -testResults player.xml -CI true
```

The matrix runs every type in its core shapes; `UNITY_MCP_ENGINE_TYPES_FULL=1` runs every type × shape. Goldens
(`Tests/Goldens~`, opt-in; run with `-testFilter EngineType`): `UNITY_MCP_GOLDEN=check` compares what agents read byte for byte (add `UNITY_MCP_ENGINE_TYPES_FULL=1` for all cells),
`=record` re-records the file of that Unity version and binding (EditMode: editor, PlayMode: runtime), `=record-full` with
`UNITY_MCP_GOLDEN_DIR=<folder>` writes every text uncut, to diff two sides when a hash differs. Record and check under the same
RQL pin, project and graphics mode (the committed files: the version's `Unity-Tests` project without the extensions, and for 2022.3 without
their Unity packages (Input System, Splines …) either; `-nographics`); re-record after any intended change of a text, a rule or a row.

With `-nographics` the tests that render (`[RequiresGraphicsDevice]`, category `Graphics`) are ignored; drop it to run them.
Chain fixtures (`tests/chain-fixtures/`) record the tool list per Unity version; re-record them with
`Tests/Editor/Chain/ChainRecordTests.cs` after a change to tool schemas or results.
