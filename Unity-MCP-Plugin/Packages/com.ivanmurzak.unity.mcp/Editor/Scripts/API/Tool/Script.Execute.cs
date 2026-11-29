/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using com.IvanMurzak.CodeExec;
using com.IvanMurzak.CodeExec.Roslyn;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Utils;
using com.IvanMurzak.Unity.MCP.Utils;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging;

namespace com.IvanMurzak.Unity.MCP.Editor.API
{
    public static partial class Tool_Script
    {
        public const string CSharpExecToolId = "csharp-exec";

        /// <summary>
        /// DEPRECATED (DEV-314): the name <see cref="CSharpExecToolId"/> had until plugin 1.14.3, kept as a hidden alias (see
        /// <see cref="ExecuteDeprecatedName"/>). Remove it, with its entry in <see cref="UnityMcpPlugin.RenamedTools"/>, two
        /// plugin releases after the one that ships <c>csharp-exec</c>.
        /// </summary>
        [Obsolete("DEV-314: renamed to " + CSharpExecToolId + ". Remove two plugin releases after the rename.")]
        public const string ScriptExecuteToolId = "script-execute";

        /// <summary>
        /// Compiles and runs agent C# through the vendored Code-Exec runtime (Editor/Scripts/CodeExec). One runner per
        /// domain. Unity 7 (CoreCLR) loads every run afresh and unloads it (SnippetAssemblyHost). Mono cannot unload
        /// assemblies, so identical requests reuse the already-loaded one (its cache), except code with static state of its
        /// own (a <c>static readonly</c> field of an immutable type does not count), which
        /// Code-Exec loads fresh per run (each copy stays until the domain reloads).
        /// Built without Unity APIs, so it can compile off the main thread (the editor's working directory is the project).
        /// </summary>
        static readonly Lazy<CodeRunner> Runner = new Lazy<CodeRunner>(() => new CodeRunner(new RoslynCSharpCompiler(), new CodeRunnerOptions
        {
            DefaultUsings = SnippetUsings.Value,
            IncludeRoot = Path.GetFullPath(Path.Combine(".ai-game-dev", "snippets")),
            ValueConverter = value => value, // RQL presents the live value, which keeps its assembly loaded on CoreCLR too
            LogCaptures = new List<ILogCapture>(), // Debug.Log stays in the Unity console
#if UNITY_7000_0_OR_NEWER
            Host = SnippetAssemblyHost.TryCreate(),
#endif
            DefaultTimeoutMs = DefaultSnippetTimeoutMs, // never "no bound": every request also sets its own budget
            MaxTimeoutMs = MaxSnippetTimeoutMs,
        }));

        /// <summary>How long a snippet runs (its loops, calls and awaits) when the call sets no <c>timeout</c>.</summary>
        internal const int DefaultSnippetTimeoutMs = 30_000;

        /// <summary>The longest a snippet runs before Code-Exec stops it with Timeout, whatever <c>timeout</c> asks for.</summary>
        internal const int MaxSnippetTimeoutMs = 290_000;

        /// <summary>How much earlier than the server's tool timeout the snippet's budget ends, so its Timeout reaches the agent.</summary>
        internal const int ToolTimeoutMarginMs = 10_000;

        /// <summary>
        /// The snippet's time budget: <paramref name="timeoutSeconds"/> (<see cref="DefaultSnippetTimeoutMs"/> when it is not set
        /// or not positive), capped at <see cref="MaxSnippetTimeoutMs"/> and at <see cref="ToolTimeoutMarginMs"/> below the
        /// server's tool timeout, so the guard's Timeout answers before the server gives up on the call. At least 1 s: never 0,
        /// which Code-Exec reads as the default.
        /// </summary>
        internal static int SnippetTimeoutMs(int toolTimeoutMs, double? timeoutSeconds = null)
        {
            double requested = timeoutSeconds is double seconds && seconds > 0 ? seconds * 1000 : DefaultSnippetTimeoutMs;
            var cap = Math.Min(MaxSnippetTimeoutMs, toolTimeoutMs - ToolTimeoutMarginMs);
            return Math.Max(1_000, (int)Math.Min(requested, cap));
        }

        [AiTool
        (
            CSharpExecToolId,
            Title = "C# / Execute",
            ReadOnlyHint = false,
            DestructiveHint = true,
            IdempotentHint = false,
            OpenWorldHint = true
        )]
        [AiSkillDescription("Compiles and runs C# in the Unity Editor (Roslyn): plain statements with the last expression as the result, " +
            "or a full class with a static method. See the skill body for the modes, usings/include and Unity object parameters.")]
        [AiSkillBody(
            "## Modes\n\n" +
            "- **Snippet** (default): plain statements. The last expression is the result (`GameObject.Find(\"Player\").name`). " +
            "Own `using` lines, local classes and functions are allowed; `await` works. Usings for System, LINQ, UnityEngine, " +
            "UnityEditor and AIGD are already there (`Object` and `Random` mean UnityEngine's); an unknown type name is imported " +
            "automatically when exactly one namespace has it.\n" +
            "- **Full code**: when `csharpCode` declares class `className` with a static method `methodName`, that method runs. " +
            "Write its `using` lines (`using UnityEngine;`, `using System.Linq;` …): the default usings apply to snippets only.\n" +
            "- `isMethodBody=true` forces snippet mode.\n\n" +
            "Compile errors point at your own lines (`snippet.cs(2,5)`).\n\n" +
            "## Result and output\n\n" +
            "- The result comes back as an RQL value (as in rql-query): a number or text as it is, a Unity object or a class " +
            "with its members, a collection as rows. It is bounded: a string to 20000 characters, a collection to 1000 items " +
            "and to the first items that fit about 64 KB of text (`N results (of M)`); a result over 131072 characters as text " +
            "comes back as its first 20000 characters; errors to 20000 characters and 20 compile errors (a note says what was " +
            "cut). Return a selection or a summary instead of everything.\n" +
            "- `Debug.Log` / `Console.WriteLine` output is not part of the result: `Debug.Log` goes to the Unity Console " +
            "(read it with rql-query `console | sort sequence desc | first 10 | select logType message`).\n" +
            "- Code runs on the main thread with a time budget of 30 s; `timeout` (in seconds) sets another one, at most 290 s and " +
            "10 s less than the tool timeout. An endless loop or a long `await` stops with `Execution failed (Timeout)` and the " +
            "Editor carries on; runaway recursion fails with `Recursion too deep`. Code blocked inside one Unity call stops only " +
            "once that call returns.\n" +
            "- Threads and tasks the code starts (`new Thread`, `Task.Run`, `ThreadPool.QueueUserWorkItem`, `Task.Factory.StartNew`, " +
            "`new Task`) belong to the run: once it ends (finished or timed out) they stop at their next loop iteration or call, and " +
            "a warning in the Unity Console counts the ones still running. Join or await work you start. Not stopped: timers, " +
            "`async void` code after its first `await`, work blocked in a wait or a Unity call (it stops once the call returns), " +
            "and threads that Unity or other libraries start.\n" +
            "- A `.cs` file written in a snippet compiles once imported (`AssetDatabase.ImportAsset` / `Refresh`); the scripts " +
            "reload after the call: the reload waits while a snippet runs, so its reply arrives, but the snippet cannot use the new " +
            "types and must not wait for the compile (`EditorApplication.isCompiling` stays true until the reload; a snippet still " +
            "running 10 s after a compile is requested is stopped). A call made while the scripts compile is not run (it would hold " +
            "the reload back): the server sends it again after the reload, or it says so: retry it after a few seconds, or wait with " +
            "rql-query `editor | select isCompiling`. Use the new types in a later call (retry one that fails during the reload).\n" +
            "- Every run starts fresh: static fields of your own types do not keep values from an earlier call, except a " +
            "`static readonly` field of an immutable type (string, number, enum, read-only collection): identical code sets it " +
            "once per domain, so read live Editor state in a method or property, not in such an initializer.\n\n" +
            "## Deleting\n\n" + com.IvanMurzak.Unity.MCP.Editor.Rql.RqlGuide.DeleteRule + "\n\n" +
            "## Packages\n\n" + com.IvanMurzak.Unity.MCP.Editor.Rql.RqlGuide.PackagesRule + "\n\n" +
            "## usings / include\n\n" +
            "- `usings`: extra namespaces, e.g. `[\"MyGame.Gameplay\"]`.\n" +
            "- `include`: helper `.cs` files or folders (recursive) inside `<Project>/.ai-game-dev/snippets` (paths relative to it), " +
            "compiled with the snippet.\n\n" +
            "## Parameters\n\n" +
            "`parameters` is an RQL map of values by name, as in rql-mutate: " +
            "`{go: unity.find(\"Player\"), item: ref(\"GameObject#12\"), n: 6, speed: 2.5, label: \"x\"}` " +
            "(`ref()` takes a `$ref` from a query result, not a name).\n\n" +
            "- **Snippet**: each becomes a variable of the type written before its name (quote the key): " +
            "`{\"Vector3 at\": [1, 2, 3], \"Color tint\": \"#ff8800\", \"float speed\": 2, \"int[] ids\": [1, 2]}`. Without a type, " +
            "it takes its value's: a Unity object's own type (`go` is a GameObject), `string`, `bool`, `int` for a whole number, " +
            "`float` otherwise, an array for a list of one type (a list of 2 to 4 numbers needs its type: a vector or an array?).\n" +
            "- **Full code**: values go to the method's parameters by name, converted to the declared types " +
            "(`{pos: [1, 2, 3]}` for `Vector3 pos`, `{color: \"red\"}` for `Color color`); parameters with a default may be left out.")]
        [Description("Compiles and runs C# in the Unity Editor: plain statements with the last expression as the result " +
            "(own usings, local classes, await allowed), or a declared class 'className' with static method 'methodName' (that code writes its own using lines). " +
            "After writing and importing a .cs file, use its types in a later call (scripts reload after this one). " +
            com.IvanMurzak.Unity.MCP.Editor.Rql.RqlGuide.DeleteRule + " " + com.IvanMurzak.Unity.MCP.Editor.Rql.RqlGuide.PackagesRule)]
        public static async Task<object?> Execute
        (
            [Description(ArgCsharpCode)]
            string csharpCode,
            [Description(ArgClassName)]
            string className = "Script",
            [Description(ArgMethodName)]
            string methodName = "Main",
            [Description(ArgParameters)]
            SnippetParameters? parameters = null,
            [Description(ArgIsMethodBody)]
            bool isMethodBody = false,
            [Description(ArgUsings)]
            string[]? usings = null,
            [Description(ArgInclude)]
            string[]? include = null,
            [Description(ArgTimeout)]
            double? timeout = null
        )
        {
            if (string.IsNullOrEmpty(csharpCode))
                throw new Exception($"'{nameof(csharpCode)}' is null or empty. Please provide valid C# code to execute.");

            // Compile on the calling thread (MCP calls arrive off the main thread): only the parameter TYPES are needed
            // here. On the main thread (e.g. tests) everything simply runs inline, as before.
            var extraUsings = usings ?? Array.Empty<string>();
            var request = new ExecuteRequest
            {
                Code = csharpCode,
                Usings = WithHostAliases(csharpCode, extraUsings),
                Include = include ?? Array.Empty<string>(),
                TimeoutMs = SnippetTimeoutMs(UnityMcpPluginEditor.EffectiveToolTimeoutMs, timeout),
            };
            TypeDeclarationSyntax? entryDeclaration = null;
            var entryType = isMethodBody ? null : FullSourceEntryType(csharpCode, className, methodName, out entryDeclaration);
            if (entryType != null)
            {
                request.EntryType = entryType;
                request.EntryMethod = methodName;
            }
            // Full mode: the declared parameter types; snippet mode (or overloads none of which takes that many): the values' own.
            var declared = entryDeclaration == null ? null
                : SnippetParameters.DeclaredBy(entryDeclaration, methodName, parameters?.Values.Select(kv => kv.Key).ToList() ?? new List<string>());
            var bound = declared != null
                ? SnippetParameters.ForMethod(parameters, declared, $"{className}.{methodName}")
                : parameters?.ForSnippet(SnippetUsings.Value.Concat(extraUsings).ToList())
                    ?? Array.Empty<SnippetParameters.Bound>();
            request.Parameters = bound.Select(p => new SnippetParameter(p.Name, p.Type, null)).ToList();
            var prepared = Runner.Value.Prepare(request);
            if (!prepared.Succeeded) // Run only returns the failure: no main-thread hop
            {
                var failure = Describe(Runner.Value.Run(prepared));
                var hint = SnippetParameters.ConversionHint(bound, failure);
                throw new Exception(hint == null ? failure : failure + "\n" + hint);
            }

            // Values are coerced (Unity objects, adapters) and the snippet runs on the main thread; awaits inside resume there.
            return await MainThread.Instance.RunAsync(() => RunOnMainThread(prepared, parameters, bound)).Unwrap();
        }

        // The snippet's default usings, where a $type name in the parameters is looked up too.
        static readonly Lazy<string[]> SnippetUsings = new Lazy<string[]>(DefaultUsings);

        // The parameter descriptions, shared by csharp-exec and its deprecated alias so both take the same input schema.
        const string ArgCsharpCode = "C# code. Snippet: 'var go = GameObject.Find(\"Player\");\\ngo.transform.position'. " +
            "Full: 'public class Script { public static int Main() { return 42; } }'.";
        const string ArgClassName = "Full mode: the class whose static method runs (namespace-qualified or not).";
        const string ArgMethodName = "Full mode: the static method to run.";
        const string ArgParameters = "Values for the snippet's variables / the method's parameters by name, e.g. {go: unity.find(\"Player\"), n: 6}; " +
            "in a snippet, a struct's type goes before the name: {\"Vector3 at\": [1, 2, 3]}. Leave empty if there are none.";
        const string ArgIsMethodBody = "Force snippet mode even when the code declares 'className'.";
        const string ArgUsings = "Extra namespaces for snippet mode, e.g. [\"MyGame.Gameplay\"].";
        const string ArgInclude = "Helper .cs files or folders (recursive) compiled with the code, relative to <Project>/.ai-game-dev/snippets.";
        const string ArgTimeout = "Time budget in seconds (default 30, at most 290 and 10 less than the tool timeout): the code stops with " +
            "Timeout once it is spent. Raise it for long work, lower it to fail fast.";

        /// <summary>
        /// DEPRECATED (DEV-314): <c>script-execute</c>, the old name of <see cref="CSharpExecToolId"/>, runs exactly the same code so
        /// saved permissions, allowlists and prompts keep working. Hidden: never in <c>tools/list</c>, <c>unity-tool-list</c> or the
        /// MCP Tools window, no SKILL.md, and a saved config or <c>UNITY_MCP_TOOLS</c> cannot show it
        /// (<see cref="UnityMcpPlugin.RenamedTools"/>). Remove it two plugin releases after the one that ships <c>csharp-exec</c>.
        /// </summary>
        [Obsolete("DEV-314: renamed to " + CSharpExecToolId + ". Remove two plugin releases after the rename.")]
        [AiTool
        (
            ScriptExecuteToolId,
            Title = "C# / Execute (deprecated name: use csharp-exec)",
            ReadOnlyHint = false,
            DestructiveHint = true,
            IdempotentHint = false,
            OpenWorldHint = true,
            Visible = false
        )]
        [Description("DEPRECATED, use csharp-exec (the same tool under its new name). Compiles and runs C# in the Unity Editor.")]
        public static Task<object?> ExecuteDeprecatedName
        (
            [Description(ArgCsharpCode)]
            string csharpCode,
            [Description(ArgClassName)]
            string className = "Script",
            [Description(ArgMethodName)]
            string methodName = "Main",
            [Description(ArgParameters)]
            SnippetParameters? parameters = null,
            [Description(ArgIsMethodBody)]
            bool isMethodBody = false,
            [Description(ArgUsings)]
            string[]? usings = null,
            [Description(ArgInclude)]
            string[]? include = null,
            [Description(ArgTimeout)]
            double? timeout = null
        ) => Execute(csharpCode, className, methodName, parameters, isMethodBody, usings, include, timeout);

        static async Task<object?> RunOnMainThread(PreparedSnippet prepared, SnippetParameters? parameters, IReadOnlyList<SnippetParameters.Bound> bound)
        {
            if (DeferForReload())
                throw ReloadPending(); // run nothing: the reload goes first
            if (bound.Count > 0)
                prepared = prepared.WithValues(bound.Select(p => p.Value == Type.Missing || parameters == null ? p.Value : parameters.Coerce(p)).ToList());

            var (result, stoppedForReload) = await RunHoldingReload(prepared);
            if (stoppedForReload)
                throw new Exception(ReloadStopMessage);
            // Code-Exec's warnings (threads or tasks the snippet started that were still running) have no place in the result.
            foreach (var log in result.Logs)
                if (log.Level == "warning")
                    UnityEngine.Debug.LogWarning($"[{CSharpExecToolId}] {log.Message}");
            if (!result.Success)
                throw new Exception(Describe(result));

            // Nothing returned reads "Success"; a typed null "null".
            if (result.Value is null)
                return result.ReturnType == "System.Void" ? "Success" : "null";

            // The agent text has no NaN / Infinity number: their name.
            if ((result.Value is double d && !double.IsFinite(d)) || (result.Value is float f && !float.IsFinite(f)))
                return Convert.ToString(result.Value, CultureInfo.InvariantCulture);

            // Code-Exec clips only text values; the live object is bounded here: at most MaxItems items, presented ONCE by RQL
            // (as any tool's result), which keeps whole items up to its output budget ("N results (of M)"). The text is what the
            // binding would show for the object; one value too large even so (a huge nested list) returns its beginning.
            var shaped = ResultValue.Shape(result.Value);
            if (!Rql.ToolFormat.RqlToolBinding.Instance.TryPresent(shaped, out var text))
                return shaped; // RQL cannot present it: the binding reports that as the error
            return text.Length <= ResultValue.MaxSerializedChars
                ? text
                : OutputLimits.Clip(text, OutputLimits.DefaultValueChars, "this is the result as text; " + OutputLimits.ValueHint);
        }

        /// <summary>
        /// With the default usings System and UnityEngine, <c>Object</c> and <c>Random</c> are ambiguous (CS0104) — the two
        /// names Unity code uses most. The aliases pick UnityEngine's, unless the code or <paramref name="usings"/> declares
        /// that name itself (a second alias would be CS1537).
        /// </summary>
        internal static string[] WithHostAliases(string code, string[] usings)
        {
            var root = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(code, ScriptParseOptions).GetRoot();
            var declared = new HashSet<string>(root.Usings.Where(u => u.Alias != null).Select(u => u.Alias!.Name.Identifier.Text));
            declared.UnionWith(root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.Text));
            foreach (var u in usings)
                if (u.IndexOf('=') is var eq && eq > 0)
                {
                    // "Random = System.Random" or, as Code-Exec also accepts, "using Random = System.Random;".
                    var name = u.Substring(0, eq).Trim();
                    declared.Add(name.StartsWith("using ", StringComparison.Ordinal) ? name.Substring("using ".Length).Trim() : name);
                }
            return usings.Concat(HostAliases.Where(a => !declared.Contains(a.Name)).Select(a => $"{a.Name} = {a.Target}")).ToArray();
        }

        static readonly (string Name, string Target)[] HostAliases = { ("Object", "UnityEngine.Object"), ("Random", "UnityEngine.Random") };

        static string[] DefaultUsings()
        {
            var usings = new List<string>
            {
                "System", "System.Collections", "System.Collections.Generic", "System.Linq", "System.Threading.Tasks",
                "UnityEngine", "UnityEngine.SceneManagement", "AIGD", "com.IvanMurzak.Unity.MCP.Runtime.Extensions", "UnityEditor",
            };
            // UnityEngine.UI ships in com.unity.ugui: only when its assembly is loaded, or Roslyn fails with CS0234.
            if (AssemblyUtils.AllAssemblies.Any(a => string.Equals(a.GetName().Name, "UnityEngine.UI", StringComparison.Ordinal)))
                usings.Add("UnityEngine.UI");
            return usings.ToArray();
        }

        /// <summary>
        /// Full mode when the code declares class <paramref name="className"/> (namespace-qualified or not) with a static
        /// method <paramref name="methodName"/>: returns its runtime type name. Null = run the code as a snippet.
        /// Code with top-level statements is always a snippet (its own helper types may reuse the name); code with only
        /// type declarations and none of them the entry point is an error, since as a snippet nothing would run.
        /// </summary>
        internal static string? FullSourceEntryType(string code, string className, string methodName) =>
            FullSourceEntryType(code, className, methodName, out _);

        /// <param name="declaration">The entry class's declaration (its method's parameters type the values); null for a snippet.</param>
        internal static string? FullSourceEntryType(string code, string className, string methodName, out TypeDeclarationSyntax? declaration)
        {
            declaration = null;
            // Parsed as a script, the way the snippet writer reads it: anything but a type or namespace is snippet code.
            var script = (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(code, ScriptParseOptions).GetRoot();
            if (script.Members.Any(m => !(m is BaseNamespaceDeclarationSyntax || m is BaseTypeDeclarationSyntax || m is DelegateDeclarationSyntax)))
                return null;
            var root = CSharpSyntaxTree.ParseText(code).GetRoot();
            var types = root.DescendantNodes(n => n is CompilationUnitSyntax || n is BaseNamespaceDeclarationSyntax || n is TypeDeclarationSyntax)
                .OfType<TypeDeclarationSyntax>()
                .ToList();
            if (types.Count == 0)
                return null;
            foreach (var type in types)
            {
                var fullName = RuntimeName(type);
                if (type.Identifier.Text != className && fullName != className)
                    continue;
                if (EntryMethods(type, methodName).Any())
                {
                    declaration = type;
                    return fullName;
                }
                throw new Exception($"Class '{className}' is declared, but it has no static method '{methodName}'.");
            }
            throw new Exception($"'csharpCode' declares no class '{className}' and has no statements to run. " +
                "Set 'className' / 'methodName' to the entry point, or write plain statements.");
        }

        /// <summary>The static methods named <paramref name="methodName"/> of <paramref name="type"/> (the entry point's overloads).</summary>
        internal static IEnumerable<MethodDeclarationSyntax> EntryMethods(TypeDeclarationSyntax type, string methodName) =>
            type.Members.OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.Text == methodName && m.Modifiers.Any(SyntaxKind.StaticKeyword));

        static readonly CSharpParseOptions ScriptParseOptions = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.None, SourceCodeKind.Script);

        static string RuntimeName(TypeDeclarationSyntax type)
        {
            var name = type.Identifier.Text;
            for (var parent = type.Parent; parent != null; parent = parent.Parent)
            {
                if (parent is TypeDeclarationSyntax outer)
                    name = outer.Identifier.Text + "+" + name;
                else if (parent is BaseNamespaceDeclarationSyntax ns)
                    name = ns.Name + "." + name;
            }
            return name;
        }

        static string Describe(ExecuteResult result)
        {
            // Code-Exec bounds both: at most 20 diagnostics (plus a CE0002 count of the rest) and a clipped error.
            var text = result.ErrorKind == ErrorKind.Compile
                ? "Compilation failed:\n" + string.Join("\n", result.Diagnostics.Select(d => d.ToString()))
                : $"Execution failed ({result.ErrorKind}): {result.Error}";
            if (result.AutoImported.Count > 0)
                text += "\nAuto-imported: " + string.Join(", ", result.AutoImported);
            if (result.Truncated.Count > 0)
                text += "\nTruncated: " + string.Join(", ", result.Truncated);
            return text;
        }
    }
}
