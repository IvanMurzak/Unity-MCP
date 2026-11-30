[English](custom-tools.md) | [中文](custom-tools.zh-CN.md) | <b>日本語</b> | [Español](custom-tools.es.md) | [فارسی](custom-tools.fa.md) | [हिन्दी](custom-tools.hi.md) | [العربية](custom-tools.ar.md)

# カスタムツールとランタイム

プロジェクトのコードに独自の **MCP ツール**と**プロンプト**を追加し、ビルドしたゲーム内で MCP を使う方法を説明します。[README](README.ja.md) に戻る。

プラグインは属性によってこれらを見つけて MCP サーバーに送信するため、接続しているすべてのエージェントから見えるようになります。Skills を読み込むエージェントは、次回のスキル生成時にそれらを取得します。

## コンセプト

| | 概要 | 用途 |
| --- | --- | --- |
| **Tool** | エージェントが呼び出せる C# メソッド。型と説明付きのパラメーターと結果を持つ | 繰り返し作業や複数ステップの Editor 作業、プロジェクト固有のワークフロー、検証、ゲームシステムの公開 |
| **Prompt** | User または Assistant メッセージとして会話に挿入されるテンプレート | プロジェクトの規約、アーキテクチャに関するメモ、手順書 |
| **Resource** | エージェントが参照できる読み取り専用データ | ツールを呼び出さなくてもエージェントが把握しておくべきプロジェクトの状態 |

## ツールを追加する

1. `[AiToolType]` 属性を持つクラス。
2. `[AiTool]` 属性 (id、省略可能な `Title`) を持つメソッド。
3. 任意: メソッドと各パラメーターに `[Description]` を付けると、モデルがいつどのように呼び出すべきかを理解できます。
4. 任意: デフォルト値を持つ null 許容パラメーター (`string? name = null`) は、モデルにとって省略可能になります。

Unity API はメインスレッドで実行する必要があります。その部分を `MainThread.Instance.Run(...)` で囲んでください。Unity API に触れない処理はバックグラウンドスレッドのままで構いません。

Editor でしか使わないツールは `Editor` フォルダーに置いてください。それ以外の場所のコードはプレイヤービルドにもコンパイルされますが、プレイヤービルドにはデフォルトで Unity-MCP が含まれません (下の Runtime を参照)。`#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` で囲んでください。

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

`[AiTool]` に `Visible = false` を指定すると、そのツールはデフォルトでエージェントのツール一覧から非表示になります (名前を指定して呼び出せば実行されます)。任意のツールの表示/非表示は、AI Game Developer ウィンドウ、`tool-set-visibility` ツール、または `unity-mcp-cli configure <path> --enable-tools <ids>` で切り替えられます。

## ツールで自作クラスを使う

ツールの引数と結果は、エディターでもビルドしたゲームでも [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/) の値です。エージェントはツールの説明であなたの型を読み、値をテキストで書きます：`{name: rope, count: 2}`、`[a, b]`、以前の結果にある `ref("GameObject#12")`、`unity.find("Name")`。JSON のオブジェクトやリストも使えます。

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

エージェントが `shop-buy` の説明で読むこれらの型：

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

2 つの呼び出しとその結果：

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

| 書くもの | 効果 |
| --- | --- |
| 何も書かない | public フィールドと書き込み可能なプロパティがキーになります。引数なしコンストラクターのないクラスは、コンストラクターの引数で作成されます。エージェントが省略したキーは既定値のままです |
| `[RqlDescription("…")]` | メンバーまたは型に付ける、エージェント向けの説明 |
| `[RqlReadOnly]` | メンバーは表示されますが、受け取りません |
| `[RqlIgnore]`、`[JsonIgnore]` | メンバーは表示も受け取りもしません |
| `set` だけのプロパティ | 書き込み専用：受け取りますが、表示しません |
| `[JsonPropertyName("…")]` | エージェントはこのキーも使えます |
| 型・enum・メンバーの `[JsonConverter(typeof(…))]` | あなたの System.Text.Json コンバーターが引数を読み、結果を書きます。エージェントは数値をテキスト（`"1.25"`）で渡します。Newtonsoft.Json のコンバーターは実行されません（警告に型名が出ます）。アダプターを書いてください |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | `IEnumerable` を実装するクラスを、メンバーを持つオブジェクト / 要素のリストとして扱います |
| `IRqlModule` の `RqlTypeAdapter<T>` | 完全な制御：エージェントが読むテキスト、受け取るもの、表示するもの。変更できない型にも使えます |

- **自分の asmdef の場合**：`com.IvanMurzak.Unity.MCP.Runtime` を参照します。**Override References** がオンなら `McpPlugin.dll`、`McpPlugin.Common.dll`、`System.Text.Json.dll`、`Rql.Contracts.dll`、`Rql.Execution.dll` も参照します（`RqlRuntime.Binding` を使うなら `McpPlugin.Rql.dll` も）。Define Constraints：`UNITY_EDITOR || UNITY_MCP_RUNTIME`。
- **ビルドしたゲーム**：モジュール、ツール、自作クラスのメンバーはリフレクションだけで使われます。マネージドストリッピングが **Medium** または **High** の場合は、それらのアセンブリを残してください：`Assets/link.xml` に `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>`（または自分の asmdef の名前）。あるいはすべてに `[Preserve]` を付けます：モジュールとそのコンストラクター、上のようにツールのクラスとメソッド、そして値クラスの各メンバー。プレイヤービルドは、リフレクションだけが使うエンジンのメンバーも取り除きます。プラグインは一般的な値型のメンバーを残します。ツールが表示するその他のものは追加してください（`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`）。
- **値を表示するときに getter が実行されます。** 副作用がなく、速く、安全にしてください。何かを読み込む・作る・変更する getter は、結果のたびにそれを行います。そのようなメンバーには `[RqlIgnore]` を付けるか、メソッドにしてください。
- **スレッド**：数値、bool、テキスト、ベクトル、色とそれらのリストは呼び出し元のスレッドで変換されるため、これらだけを使うツールはメインスレッドがビジーでも応答します。それ以外（自作クラス、コンバーター、アダプター、Unity オブジェクト）はメインスレッドを待ちます。

ReflectorNet 向けに書いたコード（コンバーター、`SerializedMember`、asmdef の `ReflectorNet.dll`）：[ReflectorNet からの移行](migration-reflectornet.md)。

## プロンプトを追加する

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

## ランタイム (ゲーム内)

**既定ではオフ:** プレイヤービルドには Unity-MCP のコードも DLL も含まれません。ゲームに含めるには、`Window/AI Game Dev` の **Include in game builds** をオンにする (すべてのビルドターゲットの Scripting Define Symbols に `UNITY_MCP_RUNTIME` を追加します) か、`UNITY_MCP_RUNTIME` を自分で定義します: Player Settings、Build Profile、または 1 回のビルドだけなら `BuildPlayerOptions.extraScriptingDefines` です。各ビルドは Unity-MCP を含むかどうかをログに出力します。Unity-MCP の型を使うゲームコードは、それがなくてもコンパイルできる必要があります: 下の例のように `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` で囲んでください。エディター (Edit モードと Play モード) では常にプラグインが有効です。

プラグインはビルドしたゲームの中でも動作します。ランタイムにはデフォルトのツールはなく、独自のツールを登録します。Editor (Edit モードと Play モード) では、エディタープラグインは `UserSettings/AI-Game-Developer-Config.json` から設定されます。ビルドではコードから設定します:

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

このメソッドは任意のクラスに置きます。このページで使う名前空間: `com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`。プロンプトとリソースも同じ方法で登録します: `builder.WithPromptsFromAssembly(...)`、`builder.WithResourcesFromAssembly(...)`。

**マネージドコードストリッピング:** デフォルトのレベルではツールは残ります。**Medium** と **High** ではツールのクラスが削除されます (リフレクションからしか参照されないため)。その場合、ゲームは接続しますがツールがありません。`<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` を書いた `Assets/link.xml` で残してください (ツールが asmdef にある場合はその名前を指定します)。

### 例: チェスボット

チェスゲームのボット側をモデルにプレイさせます。ゲーム専用のツールには `[AiToolType(Target = ToolTarget.Runtime)]` (`using com.IvanMurzak.McpPlugin.Common;`) を付けます。これらはゲームだけが登録し、Editor が接続している間でも MCP サーバーはその呼び出しを実行中のゲームに送ります。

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

`UNITY_MCP_DISABLE` は初期化をオフにします。その場合 `Initialize` は例外をスローします。[CI での無効化](ci-disable.ja.md)を参照してください。

## その他

- 組み込みツール: [デフォルト MCP ツール](default-mcp-tools.ja.md)
- ツールパックの例としての拡張機能: [`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- [Wiki](https://github.com/IvanMurzak/Unity-MCP/wiki)
