<div dir="rtl">

[English](custom-tools.md) | [中文](custom-tools.zh-CN.md) | [日本語](custom-tools.ja.md) | [Español](custom-tools.es.md) | [فارسی](custom-tools.fa.md) | [हिन्दी](custom-tools.hi.md) | <b>العربية</b>

# الأدوات المخصصة ووقت التشغيل

أضف **أدوات MCP** و**الموجّهات (prompts)** الخاصة بك في شيفرة المشروع، واستخدم MCP داخل لعبة مبنية. العودة إلى [README](README.ar.md).

تعثر الإضافة على هذه العناصر عبر السمات (attributes) وترسلها إلى خادم MCP، فيراها كل وكيل متصل. أما الوكلاء الذين يقرؤون Skills فيحصلون عليها في عملية توليد المهارات التالية.

## المفاهيم

| | ما هو | استخدمه من أجل |
| --- | --- | --- |
| **Tool** | دالة C# يستطيع الوكيل استدعاءها، بمعاملات ذات أنواع وأوصاف وبنتيجة | أعمال المحرر المتكررة أو متعددة الخطوات، وسير العمل الخاص بالمشروع، والتحقق، وكشف أنظمة اللعبة |
| **Prompt** | قالب يُحقن في المحادثة كرسالة من User أو Assistant | أعراف المشروع، وملاحظات البنية المعمارية، والإجراءات خطوة بخطوة |
| **Resource** | بيانات للقراءة فقط يمكن للوكيل فحصها | حالة المشروع التي ينبغي أن يعرفها الوكيل دون استدعاء أداة |

## إضافة أداة

1. صنف (class) يحمل السمة `[AiToolType]`.
2. دالة تحمل السمة `[AiTool]` (المعرّف، و`Title` اختياريًا).
3. اختياري: `[Description]` على الدالة وعلى كل معامل، كي يعرف النموذج متى وكيف يستدعيها.
4. اختياري: المعاملات القابلة لقيمة null ذات القيم الافتراضية (`string? name = null`) تكون اختيارية للنموذج.

يجب أن تعمل واجهات Unity البرمجية على الخيط الرئيسي: ضع ذلك الجزء داخل `MainThread.Instance.Run(...)`. أما العمل الذي لا يلمس واجهات Unity فيمكن أن يبقى على خيط الخلفية.

ضع الأدوات التي يحتاجها المحرر فقط في مجلد `Editor`. أما الشيفرة في أي مكان آخر فتُترجَم أيضًا ضمن نسخ اللعبة المبنية، وهي لا تتضمن Unity-MCP افتراضيًا (راجع قسم Runtime أدناه): ضعها داخل `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`.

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

‏`Visible = false` على `[AiTool]` يُخفي الأداة من قائمة أدوات الوكيل افتراضيًا (مع بقائها قابلة للتشغيل عند استدعائها بالاسم). أظهر أي أداة أو أخفها من نافذة AI Game Developer، أو بالأداة `tool-set-visibility`، أو بالأمر `unity-mcp-cli configure <path> --enable-tools <ids>`.

## صنفك الخاص في أداة

معاملات الأدوات ونتائجها هي قيم [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/)، في المحرر وفي اللعبة المبنية. يقرأ الوكيل أنواعك في وصف الأداة ويكتب القيمة نصًا: `{name: rope, count: 2}`، `[a, b]`، `ref("GameObject#12")` من نتيجة سابقة، `unity.find("Name")`. كائنات JSON وقوائمه تعمل أيضًا.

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

ما يقرؤه الوكيل عن هذه الأنواع في وصف `shop-buy`:

</div>

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

<div dir="rtl">

استدعاءان ونتيجتاهما:

</div>

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

<div dir="rtl">

| ما تكتبه | ما يفعله |
| --- | --- |
| لا شيء | الحقول العامة والخصائص القابلة للكتابة هي المفاتيح؛ والصنف الذي لا يملك بانيًا بلا معاملات يُنشأ عبر معاملات بانيه. المفاتيح التي يحذفها الوكيل تحتفظ بقيمتها الافتراضية |
| `[RqlDescription("…")]` | نص للوكيل، على عضو أو نوع |
| `[RqlReadOnly]` | العضو يُعرض ولا يُقبل |
| `[RqlIgnore]`، `[JsonIgnore]` | العضو لا يُعرض ولا يُقبل |
| خاصية فيها `set` فقط | للكتابة فقط: تُقبل ولا تُعرض أبدًا |
| `[JsonPropertyName("…")]` | يمكن للوكيل استخدام هذا المفتاح أيضًا |
| `[JsonConverter(typeof(…))]` على نوع أو enum أو عضو | محوّل System.Text.Json الخاص بك يقرأ الوسيط ويكتب النتيجة؛ ويعطي الوكيل العدد نصًا (`"1.25"`). محوّلات Newtonsoft.Json لا تُشغَّل (تحذير يسمّي النوع): اكتب محوِّلًا من نوع adapter |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | الصنف الذي ينفّذ `IEnumerable` كائن له أعضاء / قائمة بعناصره |
| `RqlTypeAdapter<T>` في `IRqlModule` | تحكم كامل: النص الذي يقرؤه الوكيل، وما يُقبل، وما يُعرض. وكذلك للأنواع التي لا يمكنك تغييرها |

- **في asmdef الخاص بك**: أضف مرجعًا إلى `com.IvanMurzak.Unity.MCP.Runtime`، ومع تفعيل **Override References** أيضًا إلى `McpPlugin.dll` و`McpPlugin.Common.dll` و`System.Text.Json.dll` و`Rql.Contracts.dll` و`Rql.Execution.dll` (و`McpPlugin.Rql.dll` لاستخدام `RqlRuntime.Binding`). ‏Define constraint: ‏`UNITY_EDITOR || UNITY_MCP_RUNTIME`.
- **الألعاب المبنية**: لا يصل إلى الوحدات والأدوات وأعضاء أصنافك إلا reflection. مع managed stripping بمستوى **Medium** أو **High** أبقِ التجميعة التي هي فيها: ملف `Assets/link.xml` فيه `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (أو اسم asmdef الخاص بك). أو ضع `[Preserve]` على كل شيء: الوحدة وبانيها، وصنف الأدوات وتوابعه كما في الأعلى، وكل عضو في أصناف القيم. تحذف عمليات بناء اللاعب أيضًا أعضاء المحرك التي لا يصل إليها إلا reflection: تُبقي الإضافة أعضاء أنواع القيم الشائعة؛ أضف الباقي مما تعرضه أدواتك (`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`).
- **تُنفَّذ getters عند عرض القيمة.** اجعلها بلا آثار جانبية وسريعة وآمنة: أي getter يحمّل شيئًا أو ينشئه أو يغيّره يفعل ذلك مع كل نتيجة. ضع `[RqlIgnore]` على مثل هذا العضو أو اجعله تابعًا.
- **الخيوط**: الأعداد وقيم bool والنصوص والمتجهات والألوان وقوائمها تُحوَّل على الخيط المستدعي، لذا تستجيب الأداة التي تستخدم هذه فقط حتى عندما يكون الخيط الرئيسي مشغولًا. كل ما عدا ذلك (أصنافك والمحوّلات والـ adapters وكائنات Unity) ينتظر الخيط الرئيسي.

الكود المكتوب من أجل ReflectorNet (المحوّلات و`SerializedMember` و`ReflectorNet.dll` في asmdef): [الانتقال من ReflectorNet](migration-reflectornet.md).

## إضافة موجّه (prompt)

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

## وقت التشغيل (داخل اللعبة)

**معطّل افتراضيًا:** لا تحتوي بُنى اللعبة (player builds) على أي شيفرة أو DLL من Unity-MCP. لتضمينه، فعّل **Include in game builds** في `Window/AI Game Dev` (يضيف `UNITY_MCP_RUNTIME` إلى Scripting Define Symbols لكل أهداف البناء)، أو عرّف `UNITY_MCP_RUNTIME` بنفسك: في Player Settings، أو في Build Profile، أو لبناء واحد فقط في `BuildPlayerOptions.extraScriptingDefines`. يذكر كل بناء في السجل ما إذا كان يتضمن Unity-MCP. يجب أن تُترجم شيفرة اللعبة التي تستخدم أنواع Unity-MCP بدونه أيضًا: ضعها داخل `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` كما في المثال أدناه. يحتوي المحرر (وضعا Edit وPlay) على الإضافة دائمًا.

تعمل الإضافة أيضًا داخل لعبة مبنية. لا توجد أدوات افتراضية في وقت التشغيل؛ بل تسجّل أدواتك بنفسك. في المحرر (وضعا Edit وPlay) تُضبط إضافة المحرر من `UserSettings/AI-Game-Developer-Config.json`؛ أما في النسخة المبنية فاضبطها من الشيفرة:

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

ضع الدالة في أي صنف. مساحات الأسماء المستخدمة في هذه الصفحة: `com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`. تُسجَّل المطالبات والموارد بالطريقة نفسها: `builder.WithPromptsFromAssembly(...)` و`builder.WithResourcesFromAssembly(...)`.

**إزالة الشيفرة المُدارة (Managed stripping):** المستوى الافتراضي يُبقي أدواتك. أما **Medium** و**High** فيحذفان أصناف الأدوات لأن الوصول إليها يتم عبر الانعكاس (reflection) فقط: تتصل اللعبة ولا تكون لديها أي أدوات. أبقِها بملف `Assets/link.xml` يحتوي على `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (أو اسم asmdef الذي توجد فيه أدواتك).

### مثال: روبوت شطرنج

دع النموذج يلعب دور الروبوت في لعبة شطرنج. علّم الأدوات الخاصة باللعبة فقط بـ `[AiToolType(Target = ToolTarget.Runtime)]` (`using com.IvanMurzak.McpPlugin.Common;`): فاللعبة وحدها تسجّلها، ويرسل خادم MCP استدعاءاتها إلى اللعبة قيد التشغيل حتى أثناء اتصال المحرر.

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

‏`UNITY_MCP_DISABLE` يوقف التهيئة؛ وعندها يرمي `Initialize` استثناءً. راجع [التعطيل في CI](ci-disable.ar.md).

## المزيد

- الأدوات المدمجة: [أدوات MCP الافتراضية](default-mcp-tools.ar.md)
- الإضافات كأمثلة على حزم الأدوات: [`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- ‏[Wiki](https://github.com/IvanMurzak/Unity-MCP/wiki)

</div>
