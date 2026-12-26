[English](custom-tools.md) | <b>中文</b> | [日本語](custom-tools.ja.md) | [Español](custom-tools.es.md) | [فارسی](custom-tools.fa.md) | [हिन्दी](custom-tools.hi.md) | [العربية](custom-tools.ar.md)

# 自定义工具与运行时

在项目代码中添加你自己的 **MCP 工具**和**提示词**，并在构建出的游戏中使用 MCP。返回 [README](README.zh-CN.md)。

插件通过特性（attribute）找到它们并发送给 MCP 服务器，因此每个已连接的智能体都能看到它们。读取 Skills 的智能体会在下一次生成 Skills 时获得它们。

## 概念

| | 是什么 | 用途 |
| --- | --- | --- |
| **Tool（工具）** | 智能体可以调用的 C# 方法，带有类型化且有描述的参数和返回结果 | 重复性或多步骤的编辑器工作、项目特定的工作流、校验、对外暴露游戏系统 |
| **Prompt（提示词）** | 以 User 或 Assistant 消息形式注入到对话中的模板 | 项目约定、架构说明、分步操作流程 |
| **Resource（资源）** | 智能体可以查看的只读数据 | 智能体无需调用工具就应知道的项目状态 |

## 添加工具

1. 一个带有 `[AiToolType]` 特性的类。
2. 一个带有 `[AiTool]` 特性的方法（id，可选的 `Title`）。
3. 可选：在方法和每个参数上添加 `[Description]`，让模型知道何时以及如何调用它。
4. 可选：带默认值的可空参数（`string? name = null`）对模型来说是可选参数。

Unity API 必须在主线程上运行：请将这部分代码包裹在 `MainThread.Instance.Run(...)` 中。不涉及 Unity API 的工作可以留在后台线程上执行。

只供编辑器使用的工具请放在 `Editor` 文件夹中。其他位置的代码也会编译进玩家构建，而玩家构建默认不包含 Unity-MCP（见下方 Runtime 一节）：请用 `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` 包裹。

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

在 `[AiTool]` 上设置 `Visible = false` 会默认将工具从智能体的工具列表中隐藏（按名称调用时仍会运行）。可以在 AI Game Developer 窗口中、使用 `tool-set-visibility` 工具，或使用 `unity-mcp-cli configure <path> --enable-tools <ids>` 显示或隐藏任意工具。

## 在工具中使用自己的类

工具的参数和结果都是 [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/) 值，在编辑器和构建后的游戏中都一样。智能体从工具描述中读取你的类型，并以文本形式写值：`{name: rope, count: 2}`、`[a, b]`、来自先前结果的 `ref("GameObject#12")`、`unity.find("Name")`。也可以使用 JSON 对象和列表。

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

智能体在 `shop-buy` 的描述中读到的这些类型：

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

两次调用及其结果：

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

| 你写的代码 | 作用 |
| --- | --- |
| 什么都不写 | 公共字段和可写属性就是键；没有无参构造函数的类通过其构造函数的参数创建。智能体省略的键保持默认值 |
| `[RqlDescription("…")]` | 给智能体看的说明，可用于成员或类型 |
| `[RqlReadOnly]` | 成员会显示，但不接受赋值 |
| `[RqlIgnore]`、`[JsonIgnore]` | 成员既不显示也不接受赋值 |
| 只有 `set` 的属性 | 只写：接受赋值，从不显示 |
| `[JsonPropertyName("…")]` | 智能体也可以使用这个键 |
| 类型、枚举或成员上的 `[JsonConverter(typeof(…))]` | 由你的 System.Text.Json 转换器读取参数并写出结果；智能体以文本形式给出数字（`"1.25"`）。Newtonsoft.Json 转换器不会运行（警告会指出类型）：请编写适配器 |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | 实现 `IEnumerable` 的类被当作带成员的对象 / 元素列表 |
| `IRqlModule` 中的 `RqlTypeAdapter<T>` | 完全控制：智能体读到的文本、接受的内容、显示的内容。也适用于你无法修改的类型 |

- **在你自己的 asmdef 中**：引用 `com.IvanMurzak.Unity.MCP.Runtime`；如果开启了 **Override References**，还要引用 `McpPlugin.dll`、`McpPlugin.Common.dll`、`System.Text.Json.dll`、`Rql.Contracts.dll` 和 `Rql.Execution.dll`（使用 `RqlRuntime.Binding` 时还要引用 `McpPlugin.Rql.dll`）。定义约束：`UNITY_EDITOR || UNITY_MCP_RUNTIME`。
- **构建后的游戏**：模块、工具以及你的类的成员都只能通过反射访问。使用 **Medium** 或 **High** 托管代码剥离时，请保留它们所在的程序集：在 `Assets/link.xml` 中写 `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>`（或你的 asmdef 的名称）。或者全部加上 `[Preserve]`：模块及其构造函数、如上所示的工具类及其方法，以及值类的每个成员。播放器构建还会剥离只有反射才能访问的引擎成员：插件会保留常用值类型的成员；你的工具要显示的其他成员请自行添加（`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`）。
- **显示值时会运行 getter。** 请让它们没有副作用、快速且安全：会加载、创建或修改东西的 getter 在每个结果中都会执行。给这样的成员加上 `[RqlIgnore]`，或改成方法。
- **线程**：数字、布尔值、文本、向量、颜色以及它们的列表在调用线程上转换，因此只使用这些类型的工具在主线程繁忙时也能响应。其他一切（你的类、转换器、适配器、Unity 对象）都会等待主线程。

为 ReflectorNet 编写的代码（转换器、`SerializedMember`、asmdef 中的 `ReflectorNet.dll`）：[从 ReflectorNet 迁移](migration-reflectornet.md)。

## 添加提示词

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

## 运行时（游戏内）

**默认关闭：**玩家构建（player build）中不包含任何 Unity-MCP 代码或 DLL。要随游戏发布它，请在 `Window/AI Game Dev` 中打开 **Include in game builds**（它会把 `UNITY_MCP_RUNTIME` 添加到每个构建目标的 Scripting Define Symbols），或自行定义 `UNITY_MCP_RUNTIME`：在 Player Settings 中、在 Build Profile 中，或仅对一次构建使用 `BuildPlayerOptions.extraScriptingDefines`。每次构建都会在日志中说明是否包含 Unity-MCP。使用 Unity-MCP 类型的游戏代码在没有它时也必须能编译：像下面这样用 `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` 包裹。编辑器（Edit 和 Play 模式）始终包含该插件。

插件也可以在构建出的游戏中运行。运行时没有默认工具；你需要注册自己的工具。在编辑器中（Edit 和 Play 模式），编辑器插件通过 `UserSettings/AI-Game-Developer-Config.json` 进行配置；在构建版本中，请通过代码进行配置：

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

将该方法放在任意类中。本页使用的命名空间：`com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`。提示和资源以同样的方式注册：`builder.WithPromptsFromAssembly(...)`、`builder.WithResourcesFromAssembly(...)`。

**托管代码剥离：** 默认级别会保留你的工具。**Medium** 和 **High** 会移除工具类，因为只有反射会访问它们：游戏能连接，但没有任何工具。用 `Assets/link.xml` 保留它们，内容为 `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>`（如果工具在某个 asmdef 中，则使用该 asmdef 的名称）。

### 示例：国际象棋机器人

让模型在国际象棋游戏中扮演机器人一方。用 `[AiToolType(Target = ToolTarget.Runtime)]`（`using com.IvanMurzak.McpPlugin.Common;`）标记仅限游戏使用的工具：只有游戏会注册它们，即使编辑器已连接，MCP 服务器也会将对它们的调用发送到正在运行的游戏。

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

`UNITY_MCP_DISABLE` 会关闭初始化；此时 `Initialize` 会抛出异常。参见[在 CI 中禁用](ci-disable.zh-CN.md)。

## 更多

- 内置工具：[默认 MCP 工具](default-mcp-tools.zh-CN.md)
- 作为工具包示例的扩展：[`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- [Wiki](https://github.com/IvanMurzak/Unity-MCP/wiki)
