<div dir="rtl">

[English](custom-tools.md) | [中文](custom-tools.zh-CN.md) | [日本語](custom-tools.ja.md) | [Español](custom-tools.es.md) | <b>فارسی</b> | [हिन्दी](custom-tools.hi.md) | [العربية](custom-tools.ar.md)

# ابزارهای سفارشی و runtime

**ابزارهای MCP** و **پرامپت‌های** خودتان را در کد پروژه اضافه کنید و از MCP درون یک بازیِ ساخته‌شده استفاده کنید. بازگشت به [README](README.fa.md).

پلاگین این‌ها را از روی اتریبیوت پیدا می‌کند و به سرور MCP می‌فرستد، بنابراین هر عامل متصلی آن‌ها را می‌بیند. عامل‌هایی که Skills را می‌خوانند، آن‌ها را در تولید بعدی Skills دریافت می‌کنند.

## مفاهیم

| | چیست | کاربرد |
| --- | --- | --- |
| **Tool** | یک متد C# که عامل می‌تواند آن را با پارامترهای نوع‌دار و توصیف‌شده فراخوانی کند و نتیجه‌ای برمی‌گرداند | کارهای تکراری یا چندمرحله‌ای در ویرایشگر، گردش‌کارهای مخصوص پروژه، اعتبارسنجی، در دسترس قرار دادن سیستم‌های بازی |
| **Prompt** | قالبی که به‌صورت پیام User یا Assistant در گفتگو تزریق می‌شود | قراردادهای پروژه، یادداشت‌های معماری، روال‌های گام‌به‌گام |
| **Resource** | داده فقط‌خواندنی که عامل می‌تواند بررسی کند | وضعیت پروژه که عامل باید بدون فراخوانی ابزار بداند |

## افزودن یک ابزار

1. یک کلاس با اتریبیوت `[AiToolType]`.
2. یک متد با اتریبیوت `[AiTool]` (شناسه و `Title` اختیاری).
3. اختیاری: `[Description]` روی متد و روی هر پارامتر، تا مدل بداند چه زمانی و چگونه آن را فراخوانی کند.
4. اختیاری: پارامترهای nullable با مقدار پیش‌فرض (`string? name = null`) برای مدل اختیاری هستند.

APIهای Unity باید روی main thread اجرا شوند: آن بخش را در `MainThread.Instance.Run(...)` قرار دهید. کاری که به APIهای Unity دست نمی‌زند می‌تواند روی thread پس‌زمینه بماند.

ابزارهایی را که فقط ویرایشگر به آن‌ها نیاز دارد در یک پوشه `Editor` قرار دهید. کدِ بیرون از آن در buildهای بازی هم کامپایل می‌شود و این buildها به‌طور پیش‌فرض Unity-MCP را ندارند (بخش Runtime را در ادامه ببینید): آن را در `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` قرار دهید.

</div>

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

<div dir="rtl">

‏`Visible = false` روی `[AiTool]` به‌طور پیش‌فرض یک ابزار را از فهرست ابزارهای عامل پنهان می‌کند (اگر با نامش فراخوانی شود همچنان اجرا می‌شود). هر ابزاری را در پنجره AI Game Developer، با ابزار `tool-set-visibility`، یا با `unity-mcp-cli configure <path> --enable-tools <ids>` نمایش دهید یا پنهان کنید.

## کلاس خودتان در یک ابزار

پارامترها و نتیجه‌های ابزارها، هم در ادیتور و هم در بازی ساخته‌شده، مقدارهای [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/) هستند. عامل نوع‌های شما را در توضیح ابزار می‌خواند و مقدار را به‌صورت متن می‌نویسد: `{name: rope, count: 2}`، `[a, b]`، `ref("GameObject#12")` از نتیجه‌ای قبلی، `unity.find("Name")`. شیءها و فهرست‌های JSON هم کار می‌کنند.

</div>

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

<div dir="rtl">

آنچه عامل در توضیح `shop-buy` از این نوع‌ها می‌خواند:

</div>

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

<div dir="rtl">

دو فراخوانی و نتیجه‌هایشان:

</div>

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

<div dir="rtl">

| می‌نویسید | کاری که می‌کند |
| --- | --- |
| هیچ | فیلدهای عمومی و ویژگی‌های قابل نوشتن، کلیدها هستند؛ کلاسی که سازندهٔ بدون پارامتر ندارد با پارامترهای سازنده‌اش ساخته می‌شود. کلیدهایی که عامل حذف می‌کند مقدار پیش‌فرض خود را نگه می‌دارند |
| `[RqlDescription("…")]` | متنی برای عامل، روی یک عضو یا نوع |
| `[RqlReadOnly]` | عضو نشان داده می‌شود ولی پذیرفته نمی‌شود |
| `[RqlIgnore]`، `[JsonIgnore]` | عضو نه نشان داده می‌شود و نه پذیرفته می‌شود |
| ویژگی‌ای که فقط `set` دارد | فقط‌نوشتنی: پذیرفته می‌شود، هرگز نشان داده نمی‌شود |
| `[JsonPropertyName("…")]` | عامل می‌تواند از این کلید هم استفاده کند |
| `[JsonConverter(typeof(…))]` روی نوع، enum یا عضو | مبدل System.Text.Json شما آرگومان را می‌خواند و نتیجه را می‌نویسد؛ عامل عدد را به‌صورت متن می‌دهد (`"1.25"`). مبدل‌های Newtonsoft.Json اجرا نمی‌شوند (هشداری نام نوع را می‌گوید): یک آداپتور بنویسید |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | کلاسی که `IEnumerable` را پیاده می‌کند شیئی با عضوها / فهرستی از عنصرهایش است |
| `RqlTypeAdapter<T>` در یک `IRqlModule` | کنترل کامل: متنی که عامل می‌خواند، آنچه پذیرفته می‌شود و آنچه نشان داده می‌شود. برای نوع‌هایی که نمی‌توانید تغییر دهید هم |

- **در asmdef خودتان**: به `com.IvanMurzak.Unity.MCP.Runtime` ارجاع دهید و اگر **Override References** روشن است به `McpPlugin.dll`، `McpPlugin.Common.dll`، `System.Text.Json.dll`، `Rql.Contracts.dll` و `Rql.Execution.dll` هم (و برای `RqlRuntime.Binding` به `McpPlugin.Rql.dll`). Define constraint: `UNITY_EDITOR || UNITY_MCP_RUNTIME`.
- **بازی‌های ساخته‌شده**: فقط reflection به ماژول‌ها، ابزارها و عضوهای کلاس‌های شما می‌رسد. با managed stripping در حالت **Medium** یا **High**، اسمبلی آن‌ها را نگه دارید: یک `Assets/link.xml` با `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (یا نام asmdef خودتان). یا همه را با `[Preserve]` علامت بزنید: ماژول و سازنده‌اش، کلاس ابزار و متدهایش مانند بالا، و هر عضو کلاس‌های مقداری شما. ساخت بازی عضوهای موتور را هم که فقط reflection به آن‌ها می‌رسد حذف می‌کند: افزونه عضوهای نوع‌های مقداری رایج را نگه می‌دارد؛ بقیهٔ آنچه ابزارهایتان نشان می‌دهند را اضافه کنید (`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`).
- **getterها هنگام نشان دادن مقدار اجرا می‌شوند.** آن‌ها را بدون اثر جانبی، سریع و امن نگه دارید: getterی که چیزی را بارگذاری، ایجاد یا تغییر می‌دهد، این کار را برای هر نتیجه انجام می‌دهد. چنین عضوی را با `[RqlIgnore]` علامت بزنید یا آن را متد کنید.
- **نخ‌ها**: عددها، boolها، متن‌ها، بردارها، رنگ‌ها و فهرست‌های آن‌ها روی نخ فراخوان تبدیل می‌شوند، پس ابزاری که فقط از این‌ها استفاده می‌کند وقتی نخ اصلی مشغول است هم پاسخ می‌دهد. هر چیز دیگر (کلاس‌های شما، مبدل‌ها، آداپتورها، شیءهای Unity) منتظر نخ اصلی می‌ماند.

کدی که برای ReflectorNet نوشته شده (مبدل‌ها، `SerializedMember`، `ReflectorNet.dll` در asmdef): [مهاجرت از ReflectorNet](migration-reflectornet.md).

## افزودن یک پرامپت

</div>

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

<div dir="rtl">

## Runtime (درون بازی)

**به‌طور پیش‌فرض خاموش است:** buildهای بازی هیچ کد یا DLL از Unity-MCP ندارند. برای قرار دادن آن در بازی، گزینه **Include in game builds** را در `Window/AI Game Dev` روشن کنید (این گزینه `UNITY_MCP_RUNTIME` را به Scripting Define Symbols همه build targetها اضافه می‌کند)، یا خودتان `UNITY_MCP_RUNTIME` را تعریف کنید: در Player Settings، در یک Build Profile، یا فقط برای یک build در `BuildPlayerOptions.extraScriptingDefines`. هر build در لاگ می‌نویسد که Unity-MCP را دارد یا نه. کد بازی که از typeهای Unity-MCP استفاده می‌کند باید بدون آن هم کامپایل شود: آن را مانند نمونه زیر در `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` قرار دهید. Editor (حالت‌های Edit و Play) همیشه پلاگین را دارد.

پلاگین درون یک بازیِ ساخته‌شده هم اجرا می‌شود. در runtime هیچ ابزار پیش‌فرضی وجود ندارد؛ ابزارهای خودتان را ثبت می‌کنید. در ویرایشگر (حالت‌های Edit و Play) پلاگین ویرایشگر از `UserSettings/AI-Game-Developer-Config.json` پیکربندی می‌شود؛ در یک build، آن را از کد پیکربندی کنید:

</div>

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

<div dir="rtl">

متد را در هر کلاسی که می‌خواهید قرار دهید. فضاهای نام استفاده‌شده در این صفحه: `com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`. پرامپت‌ها و منابع نیز به همین شکل ثبت می‌شوند: `builder.WithPromptsFromAssembly(...)`، `builder.WithResourcesFromAssembly(...)`.

**حذف کد مدیریت‌شده (Managed stripping):** سطح پیش‌فرض ابزارهای شما را نگه می‌دارد. سطح‌های **Medium** و **High** کلاس‌های ابزار را حذف می‌کنند، چون فقط از طریق reflection به آن‌ها دسترسی هست: بازی متصل می‌شود ولی هیچ ابزاری ندارد. آن‌ها را با یک `Assets/link.xml` نگه دارید که شامل `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` باشد (یا نام asmdef ای که ابزارهایتان در آن است).

### مثال: یک ربات شطرنج

بگذارید مدل نقش ربات را در یک بازی شطرنج بازی کند. ابزارهای مخصوص بازی را با `[AiToolType(Target = ToolTarget.Runtime)]` (`using com.IvanMurzak.McpPlugin.Common;`) علامت بزنید: فقط بازی آن‌ها را ثبت می‌کند، و سرور MCP فراخوانی‌های آن‌ها را به بازیِ در حال اجرا می‌فرستد، حتی زمانی که ویرایشگر هم متصل است.

</div>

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

<div dir="rtl">

‏`UNITY_MCP_DISABLE` مقداردهی اولیه را خاموش می‌کند؛ در این صورت `Initialize` استثنا پرتاب می‌کند. [غیرفعال‌سازی در CI](ci-disable.fa.md) را ببینید.

## بیشتر

- ابزارهای داخلی: [ابزارهای پیش‌فرض MCP](default-mcp-tools.fa.md)
- افزونه‌ها به‌عنوان نمونه‌هایی از بسته‌های ابزار: [`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- [ویکی](https://github.com/IvanMurzak/Unity-MCP/wiki)

</div>
