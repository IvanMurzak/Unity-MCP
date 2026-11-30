# From ReflectorNet

Unity-MCP does not use the ReflectorNet package any more. Its JSON, JSON Schema and main-thread code is part of McpPlugin **under the same namespaces**; its object layer (`SerializedMember`, reflection converters) is gone: tool values are RQL values ([Your own class in a tool](custom-tools.md#your-own-class-in-a-tool)). For code outside Unity, and every removed type with its replacement: [Moving from ReflectorNet to McpPlugin](https://github.com/IvanMurzak/MCP-Plugin-dotnet/blob/main/docs/migration-reflectornet.md). Back to [Custom tools](custom-tools.md).

## What happens when you update

- The plugin deletes the `ReflectorNet.dll` it installed (`Assets/Plugins/NuGet/ReflectorNet.dll`, its `.meta` and its entry in `.nuget-installed.json`) and installs `McpPlugin.Rql.dll`. Commit the change if you commit that folder.
- A `ReflectorNet.dll` you installed some other way stays, and the plugin warns about it.
- Extensions are built for one plugin version: Unity skips an older one (no error) until it is updated. Our extensions update themselves at the next Editor start.

| Your code | What to do |
| --- | --- |
| `using com.IvanMurzak.ReflectorNet.Utils;` (`MainThread`), `…ReflectorNet.Json`, `Reflector`, `MethodWrapper` | Nothing: same namespaces |
| An asmdef with `"ReflectorNet.dll"` in **Assembly References** (`precompiledReferences`) | It still compiles when `McpPlugin.dll` and `McpPlugin.Common.dll` are listed too. Remove the line |
| A class derived from `GenericReflectionConverter<T>` or another reflection converter | Errors CS0234 / CS0246. Remove `using com.IvanMurzak.ReflectorNet.Converter;` and write an `RqlTypeAdapter<T>` in an `IRqlModule`, or a `[JsonConverter]` |
| An `IReflectorModule` | Make it an `IRqlModule`. Unity-MCP runs no reflector modules (1.17 did not either) |
| `SerializedMember` / `SerializedMemberList` as a parameter or result | Your own class, a `Dictionary<string, object>` or a `JsonElement` |
| `Reflector.Serialize`, `Deserialize`, `TryModify`, `View` … | `reflector.JsonSerializer`, or RQL: `RqlRuntime.Engine.Present(value)` and `TryEvaluateValue(text, type, …)`, on the main thread |
| `RqlToolBindingCore` | `com.IvanMurzak.McpPlugin.Rql.RqlToolBinding` with a `UnityRqlHost`. The old name still compiles, with a warning, when the asmdef lists `McpPlugin.Rql.dll` (**Override References**), but `RqlRuntime.Binding` is not one any more: declare it as `RqlToolBinding`. Its static `NameInRef` and `RefByNameHint`, and `CompactText` / `TypeNames`, are gone |
| A compiled DLL built against ReflectorNet 5 | Rebuild it against McpPlugin. If nobody can: see below |

## A compiled DLL that nobody can rebuild

Unity does not load a DLL whose references are missing, and player builds with it fail. Add `ReflectorNet.dll` **6.0.0** (NuGet package `com.IvanMurzak.ReflectorNet`, `lib/netstandard2.1`) anywhere under `Assets`, outside `Assets/Plugins/NuGet`, which is the plugin's. It has no types of its own: it forwards the ones that moved to McpPlugin.

| The DLL uses | Without 6.0.0 | With 6.0.0 |
| --- | --- | --- |
| Moved types only (`MainThread`, JSON) | Not loaded; player builds fail | Works: Editor, Mono and IL2CPP players |
| Reflection converters or `SerializedMember` too | Not loaded; player builds fail | Editor: the tools without them work, a warning names the rest. Player builds fail at the converter class (Unity's linker names it) |

An old **5.x** `ReflectorNet.dll` is no substitute: its `MainThread` is not the plugin's, so in a game such a tool fails with "MainThread has no main SynchronizationContext", IL2CPP builds can fail, and scripts see every type twice (CS0433).

## Warnings and errors

| Message | Cause |
| --- | --- |
| `error CS0234: … 'Converter' does not exist in the namespace 'com.IvanMurzak.ReflectorNet'`, `error CS0246: … 'GenericReflectionConverter<>' could not be found` | A removed type. The assembly with that script does not compile, and Unity reloads no scripts until it does: fix it or restart the Editor (outside Safe Mode the tools of other assemblies work) |
| `error CS0433: The type 'MainThread' exists in both …` | A ReflectorNet 5 that the plugin did not install |
| `[NuGet] '…' is com.IvanMurzak.ReflectorNet, which Unity-MCP does not use any more` | The same: delete that copy, or update it to 6.0.0 |
| `Assembly '…' will not be loaded due to errors: Unable to resolve reference 'ReflectorNet'` | A DLL compiled against ReflectorNet |
| `[NuGet] '…' was compiled against com.IvanMurzak.ReflectorNet` | The same, with what to do |
| `Assembly '…' cannot be loaded completely. Missing: … Skipped: …` | Types of that assembly need removed types; its other tools work |
| `An old ReflectorNet is loaded (…) and used by: …` | What those assemblies set there (main thread, JSON converters) has no effect |

## Going back to 1.17

Set `com.ivanmurzak.unity.mcp` (and its extensions) back in `Packages/manifest.json`. The old plugin downloads its own packages again, ReflectorNet included. `McpPlugin.Rql.dll` stays in `Assets/Plugins/NuGet`, unused and only in the Editor; updating again takes it over. If you added `ReflectorNet.dll` 6.0.0 (above), delete it first: 1.17 installs its own.
