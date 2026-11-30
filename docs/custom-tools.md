<b>English</b> | [中文](custom-tools.zh-CN.md) | [日本語](custom-tools.ja.md) | [Español](custom-tools.es.md) | [فارسی](custom-tools.fa.md) | [हिन्दी](custom-tools.hi.md) | [العربية](custom-tools.ar.md)

# Custom tools and runtime

Add your own **MCP tools** and **prompts** in project code, and use MCP inside a built game. Back to the [README](https://github.com/IvanMurzak/Unity-MCP#readme).

The plugin finds these by attribute and sends them to the MCP server, so every connected agent sees them. Agents that read Skills get them in the next skill generation.

## Concepts

| | What it is | Use it for |
| --- | --- | --- |
| **Tool** | A C# method the agent can call, with typed, described parameters and a result | Repetitive or multi-step Editor work, project-specific workflows, validation, exposing game systems |
| **Prompt** | A template injected into the conversation as a User or Assistant message | Project conventions, architecture notes, step-by-step procedures |
| **Resource** | Read-only data the agent can inspect | Project state the agent should know without calling a tool |

## Add a tool

1. A class with the `[AiToolType]` attribute.
2. A method with the `[AiTool]` attribute (id, optional `Title`).
3. Optional: `[Description]` on the method and on each parameter, so the model knows when and how to call it.
4. Optional: nullable parameters with default values (`string? name = null`) are optional for the model.

Unity APIs must run on the main thread: wrap that part in `MainThread.Instance.Run(...)`. Work that does not touch Unity APIs can stay on the background thread.

Put tools that only the Editor needs in an `Editor` folder. Code elsewhere also compiles into player builds, which leave Unity-MCP out by default (see [Runtime](#runtime-in-game)): wrap it in `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`.

```csharp
[AiToolType]
public class Tool_GameObject
{
    [AiTool("my-custom-task", Title = "Create a new GameObject")]
    [Description("Explain to the model what this does and when to call it.")]
    public string CustomTask
    (
        [Description("Explain to the model what this parameter is.")]
        string inputData
    )
    {
        // background thread work

        return MainThread.Instance.Run(() =>
        {
            // main thread work (Unity API)
            return "[Success] Operation completed.";
        });
    }
}
```

`Visible = false` on `[AiTool]` hides a tool from the agent's tool list by default (it still runs when called by name). Show or hide any tool in the AI Game Developer window, with the `tool-set-visibility` tool, or with `unity-mcp-cli configure <path> --enable-tools <ids>`.

## Your own class in a tool

Tool parameters and results are [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/) values, in the Editor and in a built game. The agent reads your types in the tool's description and writes a value as text: `{name: rope, count: 2}`, `[a, b]`, `ref("GameObject#12")` from an earlier result, `unity.find("Name")`. JSON objects and lists work too.

```csharp
#if UNITY_EDITOR || UNITY_MCP_RUNTIME
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common;
using com.IvanMurzak.ReflectorNet.Utils;
using Rql;
using Rql.Execution;
using UnityEngine;
using UnityEngine.Scripting;

namespace MyGame
{
    // No code needed: public fields and properties are the keys of the argument and the members of the result.
    [Serializable]
    public class Item
    {
        public string name = "";
        public int count = 1;
        [RqlDescription("0 is new, 1 is broken")] public float wear;
        [RqlReadOnly] public string id = "i-1";              // shown, not taken
        [RqlIgnore] public float cachedWeight;               // neither shown nor taken ([JsonIgnore] does the same)
        public string Note { set => note = value; }          // write-only: taken, never shown
        private string note = "";
        public string ReadNote() => note;
    }

    // A System.Text.Json converter you already have is used as it is.
    [JsonConverter(typeof(MoneyConverter))]
    public readonly struct Money
    {
        public readonly int Cents;
        public Money(int cents) { Cents = cents; }
    }

    public class MoneyConverter : JsonConverter<Money>
    {
        public override Money Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            new Money((int)Math.Round(reader.GetDecimal() * 100));

        public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options) =>
            writer.WriteNumberValue(value.Cents / 100m);
    }

    // State that is not in public members, or a shorter form: an RQL adapter.
    public readonly struct Cell
    {
        private readonly int index;
        public Cell(int column, int row) { index = row * 8 + column; }
        public override string ToString() => $"{(char)('A' + index % 8)}{index / 8 + 1}";
    }

    public class CellAdapter : RqlTypeAdapter<Cell>
    {
        public override string Description => "a board cell such as \"C4\"";   // what the agent reads

        protected override JsonNode? Encode(Cell value, EncodeContext context) => JsonValue.Create(value.ToString());

        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            var ok = value is string s && s.Length == 2 && s[0] >= 'A' && s[0] <= 'H' && s[1] >= '1' && s[1] <= '8';
            result = ok ? new Cell(((string)value!)[0] - 'A', ((string)value!)[1] - '1') : (object?)null;
            reason = ok ? null : "expected a cell such as \"C4\"";
            return ok ? AdapterOutcome.Ok : AdapterOutcome.Failed;
        }
    }

    // The plugin finds every IRqlModule, in the Editor and in a built game. Only reflection reaches it: see "Built games" below.
    [Preserve]
    public class MyGameRqlModule : IRqlModule
    {
        [Preserve] public MyGameRqlModule() { }
        public int Order => 0;
        public void Configure(RqlModuleContext ctx) => ctx.AddAdapter(new CellAdapter());
    }

    [Preserve]
    [AiToolType(Target = ToolTarget.Runtime)]
    public static class ShopTools
    {
        [AiTool("shop-buy", Title = "Buy items"), Preserve]
        [Description("Buys items and puts them at a cell.")]
        public static string Buy(List<Item> items, Money price, Cell at, Transform? buyer = null)
        {
            var by = MainThread.Instance.Run(() => buyer == null ? "" : " by " + buyer.name); // Unity API
            return $"{items.Count} x {items[0].name} ({items[0].ReadNote()}) for {price.Cents} at {at}{by}";
        }

        [AiTool("shop-offer", Title = "Offer of a cell"), Preserve]
        public static Dictionary<Cell, Item> Offer(Cell at) =>
            new Dictionary<Cell, Item> { [at] = new Item { name = "rope", count = 2 } };
    }
}
#endif
```

What the agent reads of these types in the description of `shop-buy`:

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

Two calls and their results:

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

| You write | What it does |
| --- | --- |
| nothing | Public fields and writable properties are keys; a class without a parameterless constructor is built through its constructor's parameters. Keys the agent leaves out keep their default |
| `[RqlDescription("…")]` | Text for the agent, on a member or a type |
| `[RqlReadOnly]` | The member is shown, not taken |
| `[RqlIgnore]`, `[JsonIgnore]` | The member is neither shown nor taken |
| a property with only `set` | Write-only: taken, never shown |
| `[JsonPropertyName("…")]` | The agent may use this key too |
| `[JsonConverter(typeof(…))]` on a type, an enum or a member | Your System.Text.Json converter reads the argument and writes the result; an agent gives a number as text (`"1.25"`). Newtonsoft.Json converters are not run (a warning names the type): write an adapter |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | A class that implements `IEnumerable` is an object with members / a list of its elements |
| `RqlTypeAdapter<T>` in an `IRqlModule` | Full control: the text the agent reads, what is accepted, what is shown. Also for types you cannot change |

- **In your own asmdef**: reference `com.IvanMurzak.Unity.MCP.Runtime`, and with **Override References** on also `McpPlugin.dll`, `McpPlugin.Common.dll`, `System.Text.Json.dll`, `Rql.Contracts.dll` and `Rql.Execution.dll` (and `McpPlugin.Rql.dll` for `RqlRuntime.Binding`). Define constraint: `UNITY_EDITOR || UNITY_MCP_RUNTIME`.
- **Built games**: modules, tools and the members of your classes are reached by reflection only. With **Medium** or **High** managed stripping keep the assembly they are in: an `Assets/link.xml` with `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (or the name of your asmdef). Or mark everything `[Preserve]`: the module and its constructor, the tool class and its methods as above, and each member of your value classes. Player builds also strip engine members that only reflection reaches: the plugin keeps those of the common value types; add the rest your tools show (`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`).
- **Getters run when a value is shown.** Keep them free of side effects, fast and safe: a getter that loads, creates or changes something does so for every result. Mark such a member `[RqlIgnore]`, or make it a method.
- **Threads**: numbers, bools, texts, vectors, colors and lists of them are converted on the calling thread, so a tool of only these answers while the main thread is busy. Everything else (your classes, converters, adapters, Unity objects) waits for the main thread.

Code written for ReflectorNet (converters, `SerializedMember`, `ReflectorNet.dll` in an asmdef): [From ReflectorNet](migration-reflectornet.md).

## Add a prompt

```csharp
[AiPromptType]
public static class Prompt_ScriptingCode
{
    [AiPrompt(Name = "add-event-system", Role = Role.User)]
    [Description("Implement UnityEvent-based communication system between GameObjects.")]
    public static string AddEventSystem()
    {
        return "Create event system using UnityEvents, UnityActions, or custom event delegates for decoupled communication between game systems and components.";
    }
}
```

## Runtime (in-game)

**Off by default:** player builds contain no Unity-MCP code or DLLs. To ship it, turn on **Include in game builds** in `Window/AI Game Dev` (it adds `UNITY_MCP_RUNTIME` to the Scripting Define Symbols of every build target), or define `UNITY_MCP_RUNTIME` yourself: in Player Settings, in a Build Profile, or for one build in `BuildPlayerOptions.extraScriptingDefines`. Every build logs whether it includes Unity-MCP. Game code that uses Unity-MCP types must also compile without it: wrap it in `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`, as below. The Editor (Edit and Play mode) always has the plugin.

The plugin also runs inside a built game. There are no default tools at runtime; you register your own. In the Editor (Edit and Play mode) the editor plugin is configured from `UserSettings/AI-Game-Developer-Config.json`; in a build, configure it from code:

```csharp
#if UNITY_EDITOR || UNITY_MCP_RUNTIME
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
static void SetupMcp()
{
    var mcpPlugin = UnityMcpPluginRuntime.Initialize(builder =>
        {
            builder.WithConfig(c =>
            {
                c.Host = "http://localhost:8080";
                c.CredentialProvider = () => System.Threading.Tasks.Task.FromResult<string?>("my-token");
            });
            // register every tool in this assembly
            builder.WithToolsFromAssembly(Assembly.GetExecutingAssembly());
        })
        .Build();

    mcpPlugin.Connect();     // connect to the MCP server (async, retries)
    // mcpPlugin.Disconnect();
}
#endif
```

Put the method in any class. Namespaces used on this page: `com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`. Register prompts and resources the same way: `builder.WithPromptsFromAssembly(...)`, `builder.WithResourcesFromAssembly(...)`.

**Managed stripping:** the default level keeps your tools. **Medium** and **High** remove tool classes, because only reflection reaches them: the game connects and has no tools. Keep them with an `Assets/link.xml` that holds `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (or the name of the asmdef your tools are in).

### Example: a chess bot

Let the model play the bot side of a chess game. Mark game-only tools with `[AiToolType(Target = ToolTarget.Runtime)]` (`using com.IvanMurzak.McpPlugin.Common;`): only the game registers them, and the MCP server sends their calls to the running game even while the Editor is connected.

```csharp
#if UNITY_EDITOR || UNITY_MCP_RUNTIME
[AiToolType(Target = ToolTarget.Runtime)]
public static class ChessGameAI
{
    [AiTool("chess-do-turn", Title = "Do the turn")]
    [Description("Do the turn in the chess game. Returns true if the turn was accepted, false otherwise.")]
    public static Task<bool> DoTurn(int figureId, Vector2Int position)
    {
        return MainThread.Instance.RunAsync(() => ChessGameController.Instance.DoTurn(figureId, position));
    }

    [AiTool("chess-get-board", Title = "Get the board")]
    [Description("Get the current state of the chess board.")]
    public static Task<BoardData> GetBoard()
    {
        return MainThread.Instance.RunAsync(() => ChessGameController.Instance.GetBoardData());
    }
}
#endif
```

`UNITY_MCP_DISABLE` turns initialization off; `Initialize` then throws. See [Disable in CI](ci-disable.md).

## More

- Built-in tools: [Default MCP tools](default-mcp-tools.md)
- Extensions as examples of tool packs: [`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- [Wiki](https://github.com/IvanMurzak/Unity-MCP/wiki)
