[English](custom-tools.md) | [中文](custom-tools.zh-CN.md) | [日本語](custom-tools.ja.md) | [Español](custom-tools.es.md) | [فارسی](custom-tools.fa.md) | <b>हिन्दी</b> | [العربية](custom-tools.ar.md)

# कस्टम टूल्स और रनटाइम

प्रोजेक्ट कोड में अपने स्वयं के **MCP टूल्स** और **प्रॉम्प्ट्स** जोड़ें, और बिल्ड किए गए गेम के अंदर MCP का उपयोग करें। [README](README.hi.md) पर वापस जाएँ।

प्लगइन इन्हें एट्रिब्यूट के ज़रिए ढूँढता है और MCP सर्वर को भेजता है, इसलिए हर कनेक्टेड एजेंट इन्हें देखता है। जो एजेंट Skills पढ़ते हैं, उन्हें ये अगली स्किल जनरेशन में मिलते हैं।

## अवधारणाएँ

| | यह क्या है | इसका उपयोग किसके लिए करें |
| --- | --- | --- |
| **Tool** | एक C# मेथड जिसे एजेंट कॉल कर सकता है, जिसमें टाइप किए गए और वर्णित पैरामीटर तथा एक परिणाम होता है | दोहराव वाला या कई चरणों वाला Editor कार्य, प्रोजेक्ट-विशिष्ट वर्कफ़्लो, वैलिडेशन, गेम सिस्टम्स को उजागर करना |
| **Prompt** | एक टेम्पलेट जो बातचीत में User या Assistant संदेश के रूप में डाला जाता है | प्रोजेक्ट की परिपाटियाँ, आर्किटेक्चर नोट्स, चरण-दर-चरण प्रक्रियाएँ |
| **Resource** | केवल-पढ़ने योग्य डेटा जिसे एजेंट जाँच सकता है | प्रोजेक्ट की वह स्थिति जो एजेंट को कोई टूल कॉल किए बिना पता होनी चाहिए |

## एक टूल जोड़ें

1. `[AiToolType]` एट्रिब्यूट वाली एक क्लास।
2. `[AiTool]` एट्रिब्यूट (id, वैकल्पिक `Title`) वाला एक मेथड।
3. वैकल्पिक: मेथड और हर पैरामीटर पर `[Description]`, ताकि मॉडल जाने कि इसे कब और कैसे कॉल करना है।
4. वैकल्पिक: डिफ़ॉल्ट मान वाले nullable पैरामीटर (`string? name = null`) मॉडल के लिए वैकल्पिक होते हैं।

Unity API को मुख्य थ्रेड पर चलना चाहिए: उस हिस्से को `MainThread.Instance.Run(...)` में लपेटें। जो कार्य Unity API को नहीं छूता, वह बैकग्राउंड थ्रेड पर रह सकता है।

जो टूल केवल Editor को चाहिए, उन्हें `Editor` फ़ोल्डर में रखें। बाकी जगह का कोड प्लेयर बिल्ड में भी कंपाइल होता है, जिनमें डिफ़ॉल्ट रूप से Unity-MCP नहीं होता (नीचे Runtime देखें): उसे `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` में लपेटें।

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

`[AiTool]` पर `Visible = false` डिफ़ॉल्ट रूप से किसी टूल को एजेंट की टूल सूची से छिपा देता है (नाम से कॉल किए जाने पर यह फिर भी चलता है)। किसी भी टूल को AI Game Developer विंडो में, `tool-set-visibility` टूल से, या `unity-mcp-cli configure <path> --enable-tools <ids>` से दिखाएँ या छिपाएँ।

## टूल में आपकी अपनी क्लास

टूल के पैरामीटर और परिणाम [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/) मान होते हैं, Editor में भी और बिल्ड किए गए गेम में भी। एजेंट टूल के विवरण में आपके टाइप पढ़ता है और मान को टेक्स्ट के रूप में लिखता है: `{name: rope, count: 2}`, `[a, b]`, पिछले परिणाम से `ref("GameObject#12")`, `unity.find("Name")`। JSON ऑब्जेक्ट और सूचियाँ भी चलती हैं।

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

`shop-buy` के विवरण में एजेंट इन टाइपों के बारे में यह पढ़ता है:

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

दो कॉल और उनके परिणाम:

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

| आप लिखते हैं | इसका असर |
| --- | --- |
| कुछ नहीं | public फ़ील्ड और लिखी जा सकने वाली प्रॉपर्टी कुंजियाँ हैं; बिना पैरामीटर वाले कंस्ट्रक्टर के बिना क्लास अपने कंस्ट्रक्टर के पैरामीटर से बनती है। एजेंट जो कुंजियाँ छोड़ता है उनका डिफ़ॉल्ट मान रहता है |
| `[RqlDescription("…")]` | सदस्य या टाइप पर एजेंट के लिए टेक्स्ट |
| `[RqlReadOnly]` | सदस्य दिखाया जाता है, लिया नहीं जाता |
| `[RqlIgnore]`, `[JsonIgnore]` | सदस्य न दिखाया जाता है, न लिया जाता है |
| केवल `set` वाली प्रॉपर्टी | केवल लिखने के लिए: ली जाती है, कभी दिखाई नहीं जाती |
| `[JsonPropertyName("…")]` | एजेंट यह कुंजी भी इस्तेमाल कर सकता है |
| टाइप, enum या सदस्य पर `[JsonConverter(typeof(…))]` | आपका System.Text.Json कन्वर्टर आर्ग्युमेंट पढ़ता है और परिणाम लिखता है; एजेंट संख्या को टेक्स्ट के रूप में देता है (`"1.25"`)। Newtonsoft.Json कन्वर्टर नहीं चलाए जाते (चेतावनी टाइप का नाम बताती है): एडॉप्टर लिखें |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | `IEnumerable` लागू करने वाली क्लास सदस्यों वाला ऑब्जेक्ट / अपने तत्वों की सूची है |
| `IRqlModule` में `RqlTypeAdapter<T>` | पूरा नियंत्रण: एजेंट क्या पढ़ता है, क्या स्वीकार होता है, क्या दिखता है। उन टाइपों के लिए भी जिन्हें आप बदल नहीं सकते |

- **आपके अपने asmdef में**: `com.IvanMurzak.Unity.MCP.Runtime` को रेफ़रेंस करें, और **Override References** चालू हो तो `McpPlugin.dll`, `McpPlugin.Common.dll`, `System.Text.Json.dll`, `Rql.Contracts.dll` और `Rql.Execution.dll` भी (और `RqlRuntime.Binding` के लिए `McpPlugin.Rql.dll`)। Define constraint: `UNITY_EDITOR || UNITY_MCP_RUNTIME`।
- **बिल्ड किए गए गेम**: मॉड्यूल, टूल और आपकी क्लासों के सदस्यों तक केवल रिफ़्लेक्शन पहुँचता है। **Medium** या **High** managed stripping के साथ वह असेंबली रखें जिसमें वे हैं: `Assets/link.xml` में `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (या आपके asmdef का नाम)। या सब पर `[Preserve]` लगाएँ: मॉड्यूल और उसका कंस्ट्रक्टर, ऊपर की तरह टूल क्लास और उसके मेथड, और आपकी वैल्यू क्लासों का हर सदस्य। प्लेयर बिल्ड इंजन के वे सदस्य भी हटा देते हैं जिन तक केवल रिफ़्लेक्शन पहुँचता है: प्लगइन आम वैल्यू टाइपों के सदस्य रखता है; आपके टूल जो बाकी दिखाते हैं उन्हें जोड़ें (`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`)।
- **मान दिखाते समय getter चलते हैं।** उन्हें साइड इफ़ेक्ट से मुक्त, तेज़ और सुरक्षित रखें: जो getter कुछ लोड करता, बनाता या बदलता है, वह हर परिणाम पर ऐसा करेगा। ऐसे सदस्य पर `[RqlIgnore]` लगाएँ, या उसे मेथड बनाएँ।
- **थ्रेड**: संख्याएँ, bool, टेक्स्ट, वेक्टर, रंग और उनकी सूचियाँ कॉल करने वाले थ्रेड पर बदली जाती हैं, इसलिए केवल इनका उपयोग करने वाला टूल मुख्य थ्रेड व्यस्त होने पर भी जवाब देता है। बाकी सब (आपकी क्लासें, कन्वर्टर, एडॉप्टर, Unity ऑब्जेक्ट) मुख्य थ्रेड की प्रतीक्षा करता है।

ReflectorNet के लिए लिखा कोड (कन्वर्टर, `SerializedMember`, asmdef में `ReflectorNet.dll`): [ReflectorNet से](migration-reflectornet.md)।

## एक प्रॉम्प्ट जोड़ें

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

## रनटाइम (गेम के अंदर)

**डिफ़ॉल्ट रूप से बंद:** प्लेयर बिल्ड में Unity-MCP का कोई कोड या DLL नहीं होता। इसे गेम के साथ भेजने के लिए `Window/AI Game Dev` में **Include in game builds** चालू करें (यह हर बिल्ड टारगेट के Scripting Define Symbols में `UNITY_MCP_RUNTIME` जोड़ता है), या `UNITY_MCP_RUNTIME` खुद परिभाषित करें: Player Settings में, किसी Build Profile में, या केवल एक बिल्ड के लिए `BuildPlayerOptions.extraScriptingDefines` में। हर बिल्ड लॉग में बताता है कि उसमें Unity-MCP है या नहीं। Unity-MCP के टाइप इस्तेमाल करने वाला गेम कोड इसके बिना भी कंपाइल होना चाहिए: उसे नीचे की तरह `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif` में रखें। Editor (Edit और Play मोड) में प्लगइन हमेशा रहता है।

प्लगइन बिल्ड किए गए गेम के अंदर भी चलता है। रनटाइम पर कोई डिफ़ॉल्ट टूल्स नहीं होते; आप अपने स्वयं के टूल्स रजिस्टर करते हैं। Editor में (Edit और Play मोड) एडिटर प्लगइन `UserSettings/AI-Game-Developer-Config.json` से कॉन्फ़िगर होता है; बिल्ड में, इसे कोड से कॉन्फ़िगर करें:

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

मेथड को किसी भी क्लास में रखें। इस पेज पर इस्तेमाल हुए नेमस्पेस: `com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`। प्रॉम्प्ट और रिसोर्स भी इसी तरह रजिस्टर होते हैं: `builder.WithPromptsFromAssembly(...)`, `builder.WithResourcesFromAssembly(...)`।

**Managed stripping:** डिफ़ॉल्ट स्तर आपके टूल्स को रखता है। **Medium** और **High** टूल क्लासेस को हटा देते हैं, क्योंकि उन तक केवल रिफ्लेक्शन पहुँचता है: गेम कनेक्ट होता है, पर उसमें कोई टूल नहीं होता। उन्हें `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` वाली `Assets/link.xml` से बनाए रखें (या उस asmdef का नाम जिसमें आपके टूल हैं)।

### उदाहरण: एक शतरंज बॉट

मॉडल को शतरंज के खेल में बॉट की ओर से खेलने दें। केवल-गेम वाले टूल्स को `[AiToolType(Target = ToolTarget.Runtime)]` (`using com.IvanMurzak.McpPlugin.Common;`) से चिह्नित करें: केवल गेम उन्हें रजिस्टर करता है, और MCP सर्वर उनके कॉल्स को चल रहे गेम तक भेजता है, भले ही Editor कनेक्टेड हो।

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

`UNITY_MCP_DISABLE` इनिशियलाइज़ेशन बंद कर देता है; तब `Initialize` एक्सेप्शन फेंकता है। देखें [CI में अक्षम करें](ci-disable.hi.md)।

## और

- बिल्ट-इन टूल्स: [डिफ़ॉल्ट MCP टूल्स](default-mcp-tools.hi.md)
- टूल पैक के उदाहरण के रूप में एक्सटेंशन: [`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- [Wiki](https://github.com/IvanMurzak/Unity-MCP/wiki)
