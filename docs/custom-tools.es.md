[English](custom-tools.md) | [中文](custom-tools.zh-CN.md) | [日本語](custom-tools.ja.md) | <b>Español</b> | [فارسی](custom-tools.fa.md) | [हिन्दी](custom-tools.hi.md) | [العربية](custom-tools.ar.md)

# Herramientas personalizadas y runtime

Añade tus propias **herramientas MCP** y **prompts** en el código del proyecto, y usa MCP dentro de un juego compilado. Volver al [README](README.es.md).

El plugin los encuentra por su atributo y los envía al servidor MCP, de modo que todos los agentes conectados los ven. Los agentes que leen Skills los reciben en la siguiente generación de skills.

## Conceptos

| | Qué es | Para qué sirve |
| --- | --- | --- |
| **Tool** | Un método C# que el agente puede llamar, con parámetros tipados y descritos, y un resultado | Trabajo repetitivo o de varios pasos en el Editor, flujos de trabajo propios del proyecto, validación, exponer sistemas del juego |
| **Prompt** | Una plantilla inyectada en la conversación como mensaje de User o Assistant | Convenciones del proyecto, notas de arquitectura, procedimientos paso a paso |
| **Resource** | Datos de solo lectura que el agente puede inspeccionar | Estado del proyecto que el agente debe conocer sin llamar a una herramienta |

## Añadir una herramienta

1. Una clase con el atributo `[AiToolType]`.
2. Un método con el atributo `[AiTool]` (id, `Title` opcional).
3. Opcional: `[Description]` en el método y en cada parámetro, para que el modelo sepa cuándo y cómo llamarlo.
4. Opcional: los parámetros anulables con valores predeterminados (`string? name = null`) son opcionales para el modelo.

Las API de Unity deben ejecutarse en el hilo principal: envuelve esa parte en `MainThread.Instance.Run(...)`. El trabajo que no toca las API de Unity puede quedarse en el hilo en segundo plano.

Pon las herramientas que solo necesita el Editor en una carpeta `Editor`. El código que esté en otro sitio también se compila en las builds del juego, que por defecto no incluyen Unity-MCP (consulta Runtime más abajo): envuélvelo en `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`.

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

`Visible = false` en `[AiTool]` oculta por defecto una herramienta de la lista de herramientas del agente (sigue ejecutándose cuando se llama por su nombre). Muestra u oculta cualquier herramienta en la ventana de AI Game Developer, con la herramienta `tool-set-visibility` o con `unity-mcp-cli configure <path> --enable-tools <ids>`.

## Tu propia clase en una herramienta

Los parámetros y resultados de las herramientas son valores [RQL](https://www.nuget.org/packages/com.IvanMurzak.Rql/), en el Editor y en un juego compilado. El agente lee tus tipos en la descripción de la herramienta y escribe un valor como texto: `{name: rope, count: 2}`, `[a, b]`, `ref("GameObject#12")` de un resultado anterior, `unity.find("Name")`. También sirven los objetos y listas JSON.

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

Lo que el agente lee de estos tipos en la descripción de `shop-buy`:

```text
Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}
Money — JSON that its converter MoneyConverter reads (text, a number, a list or an object: not known here)
Cell — a board cell such as "C4"
```

Dos llamadas y sus resultados:

```text
shop-buy {"items": "[{name: rope, count: 2, Note: \"dry\"}]", "price": "1.25", "at": "C4", "buyer": "unity.find(\"Trader\")"}
1 x rope (dry) for 125 at C4 by Trader

shop-offer {"at": "C4"}
{C4:{name:rope,count:2,wear:0,id:"i-1"}}
```

| Escribes | Qué hace |
| --- | --- |
| nada | Los campos públicos y las propiedades con `set` son las claves; una clase sin constructor sin parámetros se crea con los parámetros de su constructor. Las claves que el agente omite conservan su valor predeterminado |
| `[RqlDescription("…")]` | Texto para el agente, en un miembro o un tipo |
| `[RqlReadOnly]` | El miembro se muestra, pero no se acepta |
| `[RqlIgnore]`, `[JsonIgnore]` | El miembro ni se muestra ni se acepta |
| una propiedad solo con `set` | Solo escritura: se acepta, nunca se muestra |
| `[JsonPropertyName("…")]` | El agente también puede usar esta clave |
| `[JsonConverter(typeof(…))]` en un tipo, un enum o un miembro | Tu convertidor de System.Text.Json lee el argumento y escribe el resultado; el agente da un número como texto (`"1.25"`). Los convertidores de Newtonsoft.Json no se ejecutan (una advertencia nombra el tipo): escribe un adaptador |
| `[RqlKind(RqlKind.Object)]` / `[RqlKind(RqlKind.List)]` | Una clase que implementa `IEnumerable` es un objeto con miembros / una lista de sus elementos |
| `RqlTypeAdapter<T>` en un `IRqlModule` | Control total: el texto que lee el agente, lo que se acepta y lo que se muestra. También para tipos que no puedes cambiar |

- **En tu propio asmdef**: referencia `com.IvanMurzak.Unity.MCP.Runtime` y, con **Override References** activado, también `McpPlugin.dll`, `McpPlugin.Common.dll`, `System.Text.Json.dll`, `Rql.Contracts.dll` y `Rql.Execution.dll` (y `McpPlugin.Rql.dll` para `RqlRuntime.Binding`). Define constraint: `UNITY_EDITOR || UNITY_MCP_RUNTIME`.
- **Juegos compilados**: a los módulos, las herramientas y los miembros de tus clases solo llega la reflexión. Con managed stripping **Medium** o **High**, conserva el ensamblado en el que están: un `Assets/link.xml` con `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (o el nombre de tu asmdef). O marca todo con `[Preserve]`: el módulo y su constructor, la clase de herramientas y sus métodos como arriba, y cada miembro de tus clases de valores. Las compilaciones de jugador también eliminan los miembros del motor a los que solo llega la reflexión: el plugin conserva los de los tipos de valor comunes; añade los demás que muestren tus herramientas (`<assembly fullname="UnityEngine.ParticleSystemModule"><type fullname="UnityEngine.ParticleSystem/MainModule" preserve="all"/></assembly>`).
- **Los getters se ejecutan al mostrar un valor.** Que no tengan efectos secundarios y sean rápidos y seguros: un getter que carga, crea o cambia algo lo hace en cada resultado. Marca ese miembro con `[RqlIgnore]` o conviértelo en un método.
- **Hilos**: los números, bools, textos, vectores, colores y sus listas se convierten en el hilo que llama, así que una herramienta que solo los usa responde aunque el hilo principal esté ocupado. Todo lo demás (tus clases, convertidores, adaptadores, objetos de Unity) espera al hilo principal.

Código escrito para ReflectorNet (convertidores, `SerializedMember`, `ReflectorNet.dll` en un asmdef): [Desde ReflectorNet](migration-reflectornet.md).

## Añadir un prompt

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

## Runtime (dentro del juego)

**Desactivado por defecto:** las builds del juego no contienen código ni DLL de Unity-MCP. Para incluirlo, activa **Include in game builds** en `Window/AI Game Dev` (añade `UNITY_MCP_RUNTIME` a los Scripting Define Symbols de todos los build targets), o define `UNITY_MCP_RUNTIME` tú mismo: en Player Settings, en un Build Profile o, para una sola build, en `BuildPlayerOptions.extraScriptingDefines`. Cada build indica en el log si incluye Unity-MCP. El código del juego que usa tipos de Unity-MCP también debe compilar sin él: envuélvelo en `#if UNITY_EDITOR || UNITY_MCP_RUNTIME ... #endif`, como abajo. El Editor (modos Edit y Play) siempre tiene el plugin.

El plugin también se ejecuta dentro de un juego compilado. En runtime no hay herramientas predeterminadas; registras las tuyas. En el Editor (modos Edit y Play) el plugin del editor se configura desde `UserSettings/AI-Game-Developer-Config.json`; en una build, configúralo desde el código:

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

Pon el método en cualquier clase. Espacios de nombres usados en esta página: `com.IvanMurzak.Unity.MCP` (`UnityMcpPluginRuntime`), `com.IvanMurzak.McpPlugin`, `com.IvanMurzak.McpPlugin.Common`, `com.IvanMurzak.McpPlugin.Common.Model` (`Role`), `com.IvanMurzak.ReflectorNet.Utils` (`MainThread`), `System.ComponentModel` (`Description`), `System.Reflection`. Los prompts y los recursos se registran igual: `builder.WithPromptsFromAssembly(...)`, `builder.WithResourcesFromAssembly(...)`.

**Managed stripping:** el nivel predeterminado conserva tus herramientas. **Medium** y **High** eliminan las clases de herramientas, porque solo se llega a ellas por reflexión: el juego se conecta y no tiene herramientas. Consérvalas con un `Assets/link.xml` que contenga `<linker><assembly fullname="Assembly-CSharp" preserve="all"/></linker>` (o el nombre del asmdef donde están tus herramientas).

### Ejemplo: un bot de ajedrez

Deja que el modelo juegue en el lado del bot en una partida de ajedrez. Marca las herramientas exclusivas del juego con `[AiToolType(Target = ToolTarget.Runtime)]` (`using com.IvanMurzak.McpPlugin.Common;`): solo el juego las registra, y el servidor MCP envía sus llamadas al juego en ejecución incluso mientras el Editor está conectado.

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

`UNITY_MCP_DISABLE` desactiva la inicialización; en ese caso `Initialize` lanza una excepción. Consulta [Desactivar en CI](ci-disable.es.md).

## Más

- Herramientas integradas: [Herramientas MCP predeterminadas](default-mcp-tools.es.md)
- Extensiones como ejemplos de paquetes de herramientas: [`extensions/`](https://github.com/IvanMurzak/Unity-MCP/tree/main/extensions)
- [Wiki](https://github.com/IvanMurzak/Unity-MCP/wiki)
