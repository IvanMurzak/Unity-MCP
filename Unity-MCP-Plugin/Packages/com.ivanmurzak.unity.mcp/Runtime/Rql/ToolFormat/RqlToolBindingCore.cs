/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using MethodUtils = com.IvanMurzak.ReflectorNet.Utils.MethodUtils;
using Rql;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.ToolFormat
{
    /// <summary>
    /// RQL is the data layer of every tool (McpPlugin <see cref="IToolBinding"/>): one type model, one set of adapters and
    /// one literal syntax for rql-query / rql-mutate and for every other tool, in the Editor (RqlToolBinding over RqlUnity's
    /// engine) and in a player (<see cref="RqlRuntime.Binding"/>):
    /// <list type="bullet">
    /// <item>schema: simple parameters (text, number, bool, enum, lists of those) are plain JSON schema; every other parameter
    /// is an RQL value given as text, its type described once per tool from RQL's type model and adapters;</item>
    /// <item>arguments: evaluated by RQL (literals, <c>ref("GameObject#12")</c>, <c>unity.find("Name")</c>) and coerced with
    /// the same rules as <c>set</c>;</item>
    /// <item>results: returned values are shown as RQL query results; JSON results as compact text.</item>
    /// </list>
    /// </summary>
    public class RqlToolBindingCore : IToolBinding
    {
        private readonly Func<RqlEngine> _engine;
        private readonly bool _assetPaths;

        /// <param name="engine">The engine whose adapters describe, convert and present the values (read when used).</param>
        /// <param name="assetPaths">Whether the engine takes an asset path ("Assets/…") for a Unity object (the Editor's does).</param>
        public RqlToolBindingCore(Func<RqlEngine> engine, bool assetPaths = false) { _engine = engine; _assetPaths = assetPaths; }

        private RqlEngine Engine => _engine();

        /// <summary>Install this binding on <paramref name="tools"/> with <paramref name="escaping"/> for quoted result text.</summary>
        public void Install(IToolManager? tools, ToolTextEscaping escaping)
        {
            Escaping = escaping;
            if (tools == null) return;
            Prebuild(tools);
            tools.ToolBinding = this;
        }

        /// <summary>
        /// Build every tool's signature now, on the calling (main) thread, before the binding is installed. McpPlugin asks
        /// for a signature inside a locked Lazy, and building one waits for the main thread: a tools/list on a background
        /// thread would otherwise hold that lock while the main thread (a tools window reading the schema) waits on it.
        /// Prebuilt signatures come from the cache without touching the main thread.
        /// </summary>
        private void Prebuild(IToolManager tools)
        {
            foreach (var tool in tools.GetAllTools())
                if (tool is RunTool run && run.Method != null)
                {
                    // The class member is ReflectorNet's description, the one McpPlugin passes. A failure here is left to
                    // McpPlugin's guarded Describe (it logs and keeps ReflectorNet's signature for that tool).
                    try { Describe(run.Name, run.Method, run.Description); }
                    catch (Exception) { }
                }
        }

        private CompactText _compact = new CompactText(ToolTextEscaping.Minimal);

        /// <summary>How quoted text in results is escaped (Minimal keeps non-ASCII and most characters as they are).</summary>
        public ToolTextEscaping Escaping
        {
            get => _compact.Escaping;
            set { if (value != _compact.Escaping) _compact = new CompactText(value); }
        }

        private const string TypesHeader =
            "Argument types — give these arguments as RQL values (as in rql-mutate): {key: value, …}, [a, b], \"text\", 1.5, true, " +
            "ref(\"GameObject#12\") from a query result, unity.find(\"Name\"); leave out keys you do not need:";

        private readonly ConcurrentDictionary<MethodInfo, ToolSignature> _signatures = new ConcurrentDictionary<MethodInfo, ToolSignature>();


        // ------------------------------------------------------------ schema

        public ToolSignature? Describe(string toolName, MethodInfo method, string? description) =>
            // Waits through a modal window: a failed describe is cached for good (the tool would keep the ReflectorNet signature).
            _signatures.GetOrAdd(method, m => OnMainThread(() => Build(m, description)));

#if UNITY_EDITOR
        private static T OnMainThread<T>(Func<T> f) => com.IvanMurzak.Unity.MCP.Runtime.Utils.UnityMainThread.RunThroughModalWindows(f);
#else
        private static T OnMainThread<T>(Func<T> f) => com.IvanMurzak.ReflectorNet.Utils.MainThread.Instance.Run(f);
#endif

        /// <summary>Forget cached signatures (after modules / adapters change).</summary>
        public void Reset()
        {
            _signatures.Clear();
        }

        private ToolSignature Build(MethodInfo method, string? description)
        {
            var writer = new TypeWriter(Engine, _assetPaths);
            var properties = new JsonObject();
            var required = new JsonArray();
            foreach (var p in AgentParameters(method))
            {
                var text = p.GetCustomAttribute<DescriptionAttribute>()?.Description?.Trim();
                var schema = Simple(p.ParameterType);
                if (schema == null)
                {
                    schema = new JsonObject { ["type"] = "string" };
                    text = (text == null ? "" : text + " ") + "RQL: " + writer.Ref(p.ParameterType);
                }
                if (!string.IsNullOrEmpty(text)) schema["description"] = text;
                properties[p.Name!] = schema;
                // Required = no default, not [Optional] and not nullable (int? or an NRT-annotated string? / GameObjectRef?),
                // with ReflectorNet's MethodUtils.IsParameterNullable; an omitted nullable argument reaches the method as null.
                if (!p.HasDefaultValue && !p.IsOptional && !MethodUtils.IsParameterNullable(p)) required.Add(p.Name);
            }
            var block = writer.Block();
            foreach (var kv in properties)
                if (kv.Value is JsonObject schema && schema["description"] is JsonValue d && d.TryGetValue<string>(out var text))
                    schema["description"] = writer.Resolve(text);
            var input = new JsonObject { ["type"] = "object", ["properties"] = properties };
            if (required.Count > 0) input["required"] = required;
            var full = block.Length == 0 ? description : string.IsNullOrWhiteSpace(description) ? block : description!.TrimEnd() + "\n\n" + block;
            return new ToolSignature(full, input, outputSchema: null);
        }

        private static IEnumerable<ParameterInfo> AgentParameters(MethodInfo method) =>
            method.GetParameters().Where(p => p.GetCustomAttribute<RequestIDAttribute>() == null && p.ParameterType != typeof(CancellationToken));

        private enum Scalar { None, Text, Bool, Enum, Int, Float }

        /// <summary>The scalar kind of <paramref name="t"/> (already unwrapped from Nullable), shared by the schema and the type text.</summary>
        private static Scalar ScalarOf(Type t)
        {
            if (t == typeof(string) || t == typeof(char)) return Scalar.Text;
            if (t == typeof(bool)) return Scalar.Bool;
            if (t.IsEnum) return Scalar.Enum;
            switch (Type.GetTypeCode(t))
            {
                case TypeCode.Byte: case TypeCode.SByte: case TypeCode.Int16: case TypeCode.UInt16:
                case TypeCode.Int32: case TypeCode.UInt32: case TypeCode.Int64: case TypeCode.UInt64:
                    return Scalar.Int;
                case TypeCode.Single: case TypeCode.Double: case TypeCode.Decimal:
                    return Scalar.Float;
                default:
                    return Scalar.None;
            }
        }

        /// <summary>Plain JSON schema for text, numbers, bools, enums and lists of those; null for anything else.</summary>
        private static JsonObject? Simple(Type t)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            switch (ScalarOf(t))
            {
                case Scalar.Text: return new JsonObject { ["type"] = "string" };
                case Scalar.Bool: return new JsonObject { ["type"] = "boolean" };
                case Scalar.Enum: return new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(Enum.GetNames(t).Select(n => (JsonNode)JsonValue.Create(n)!).ToArray()) };
                case Scalar.Int: return new JsonObject { ["type"] = "integer" };
                case Scalar.Float: return new JsonObject { ["type"] = "number" };
            }
            var element = t.IsArray ? t.GetElementType() : t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) ? t.GetGenericArguments()[0] : null;
            return element != null && Simple(element) is JsonObject item ? new JsonObject { ["type"] = "array", ["items"] = item } : null;
        }

        /// <summary>Types of one tool as RQL text: inline refs plus a block that describes each named type once.</summary>
        private sealed class TypeWriter
        {
            private readonly RqlEngine _engine;
            private readonly bool _assetPaths;
            private readonly List<Type> _named = new List<Type>();
            private readonly Dictionary<Type, string> _names = new Dictionary<Type, string>();

            public TypeWriter(RqlEngine engine, bool assetPaths) { _engine = engine; _assetPaths = assetPaths; }

            public string Ref(Type t, int depth = 0)
            {
                t = Nullable.GetUnderlyingType(t) ?? t;
                if (depth > 8) return "any";
                switch (ScalarOf(t))
                {
                    case Scalar.Text: return "string";
                    case Scalar.Bool: return "bool";
                    case Scalar.Enum: return string.Join("|", Enum.GetNames(t));
                    case Scalar.Int: return "int";
                    case Scalar.Float: return "float";
                }
                if (t == typeof(object) || t == typeof(JsonElement) || t == typeof(JsonNode)) return "any";
                var info = _engine.Types.Info(t);
                if (info.Description == null)
                {
                    if (info.Kind == TypeKind.List && info.ElementType != null) return "[" + Ref(info.ElementType, depth + 1) + "]";
                    if (info.Kind == TypeKind.Map && info.ElementType != null) return "{" + Ref(info.KeyType ?? typeof(string), depth + 1) + ": " + Ref(info.ElementType, depth + 1) + "}";
                }
                if (!_named.Contains(t)) _named.Add(t);
                if (info.Description == null && !typeof(UnityEngine.Object).IsAssignableFrom(t))
                    foreach (var type in Shapes(t, info).SelectMany(keys => keys).Select(k => k.type).Distinct()) Ref(type, depth + 1); // name the key types too
                return Placeholder(t);
            }

            // Names are final only when every type is known (clashes rename all types involved): refs use a placeholder.
            private static string Placeholder(Type t) => "\u0001" + t.AssemblyQualifiedName + "\u0002";

            /// <summary>
            /// The sets of keys an object literal of the type may name together: the writable members, or one per constructor RQL
            /// binds (<see cref="RqlEngine.LiteralShapes"/>). A type RQL builds no literal of has its writable members.
            /// </summary>
            private IEnumerable<IEnumerable<(string name, Type type, string? description)>> Shapes(Type t, global::Rql.Execution.TypeInfo info)
            {
                var shapes = _engine.LiteralShapes(t);
                if (shapes.Count == 0) return new[] { info.Members.Where(m => m.CanWrite && !m.ExplicitOnly).Select(m => (m.Name, m.Type, Description(m, null))) };
                return shapes.Select(keys => keys.Where(k => k.Parameter != null || k.Member?.ExplicitOnly != true).Select(k => (k.Name, k.Type, Description(k.Member, k.Parameter))));
            }

            private static string? Description(MemberAccessor? member, ParameterInfo? parameter) => member?.Description
                ?? member?.Member?.GetCustomAttribute<DescriptionAttribute>()?.Description
                ?? parameter?.GetCustomAttribute<DescriptionAttribute>()?.Description;

            public string Block()
            {
                var assigned = TypeNames.Assign(_named.Select(TypeNames.FullName));
                foreach (var t in _named) _names[t] = assigned[TypeNames.FullName(t)];
                if (_named.Count == 0) return "";
                var sb = new StringBuilder(TypesHeader).Append('\n');
                foreach (var t in _named.ToList())
                {
                    var info = _engine.Types.Info(t);
                    sb.Append(_names[t]);
                    var text = string.Join("; ", new[] { info.Description, HowToGive(t, info) }.Where(x => !string.IsNullOrEmpty(x)));
                    if (text.Length > 0) sb.Append(" — ").Append(text);
                    else
                    {
                        sb.Append(' ').Append(string.Join(" or ", Shapes(t, info).Select(keys => "{" + string.Join(", ", keys.Select(k =>
                            k.name + " " + Ref(k.type, 1) + (string.IsNullOrWhiteSpace(k.description) ? "" : " (" + k.description!.Trim() + ")"))) + "}").Distinct()));
                        var typeDescription = t.GetCustomAttribute<DescriptionAttribute>()?.Description;
                        if (!string.IsNullOrWhiteSpace(typeDescription)) sb.Append(" — ").Append(typeDescription!.Trim());
                    }
                    sb.Append('\n');
                }
                return Resolve(sb.ToString().TrimEnd());
            }

            /// <summary>
            /// How to give a Unity object: one in the scene by <c>unity.find</c> (a name or a hierarchy path; a GameObject stands for
            /// its component) or by a $ref already seen, an asset by ref or path. Null for other types, and for an asset type
            /// with a description of its own (Mesh, Material … say how themselves).
            /// </summary>
            private string? HowToGive(Type t, global::Rql.Execution.TypeInfo info)
            {
                if (!typeof(UnityEngine.Object).IsAssignableFrom(t)) return null;
                var asset = _assetPaths ? " or an asset path \"Assets/…\"" : "";
                var component = typeof(UnityEngine.Component).IsAssignableFrom(t);
                if (component || t.IsAssignableFrom(typeof(UnityEngine.GameObject)))
                    return "give one as unity.find(\"Name\") or unity.find(\"Root/Child\")" + (component ? " (the GameObject with it)" : "")
                        + $", not a bare name; ref(\"{info.ShortName}#12\") only with a $ref from a query result" + (_assetPaths ? "," : "") + asset;
                return !string.IsNullOrEmpty(info.Description) ? null : $"ref(\"{info.ShortName}#12\") from a query{asset}";
            }

            /// <summary>Text with final type names in place of the placeholders (names are final after <see cref="Block"/>).</summary>
            public string Resolve(string text)
            {
                foreach (var kv in _names) text = text.Replace(Placeholder(kv.Key), kv.Value);
                // A type first met while writing the block (beyond the discovery depth): its plain short name.
                return System.Text.RegularExpressions.Regex.Replace(text, "\u0001([^\u0002]*)\u0002",
                    m => Type.GetType(m.Groups[1].Value) is Type t ? TypeModel.FriendlyName(t) : "any");
            }
        }

        // ------------------------------------------------------------ arguments

        public bool TryConvert(MethodInfo method, ParameterInfo parameter, JsonElement value, out object? converted)
        {
            converted = null;
            var type = parameter.ParameterType;
            var target = Nullable.GetUnderlyingType(type) ?? type;
            if (value.ValueKind == JsonValueKind.Null || value.ValueKind == JsonValueKind.Undefined)
            {
                if (target == typeof(JsonElement)) return false; // null is a value of it
                // Refused here: ReflectorNet's conversion would refuse it too, with a message about its own types.
                if (type.IsValueType && Nullable.GetUnderlyingType(type) == null) throw Refused(parameter, "null is not allowed", target);
                return true;
            }
            if (target == typeof(string))
            {
                converted = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
                return true;
            }
            // A JSON string carries RQL text ("3", "Front", "{a: 1}", "ref(\"GameObject#12\")"); other JSON is RQL already.
            var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.GetRawText();
            object? result = null;
            string? error = null;
            var ok = com.IvanMurzak.ReflectorNet.Utils.MainThread.Instance.Run(() =>
                Engine.TryEvaluateValue(text, type, out result, out error) // the declared type: "null" is a value of a Vector3?
                // Not an expression (e.g. "Root/Lamp" reads as a division): the text itself is the value.
                || (value.ValueKind == JsonValueKind.String && Engine.TryEvaluateValue(JsonSerializer.Serialize(text), type, out result, out _)));
            if (!ok)
                throw Refused(parameter, error + RefByNameHint(NameInRef(text)), target);
            converted = result;
            return true;
        }

        private ArgumentException Refused(ParameterInfo parameter, string? error, Type target) =>
            new ArgumentException($"'{parameter.Name}': {error}. Expected {com.IvanMurzak.ReflectorNet.Utils.MainThread.Instance.Run(() => TypeText(target))}");

        // ref("Spawner") / ref('Spawner'): a name where ref() takes a $ref (Type#id / Type@handle). Group 2 is the name.
        private static readonly System.Text.RegularExpressions.Regex RefByName =
            new System.Text.RegularExpressions.Regex(@"\bref\(\s*([""'])([^""'#@]+)\1\s*\)");

        /// <summary>The name in the first <c>ref("Name")</c> of <paramref name="text"/> that holds no <c>#</c> / <c>@</c>; null when there is none.</summary>
        public static string? NameInRef(string? text) =>
            text != null && RefByName.Match(text) is var m && m.Success ? m.Groups[2].Value : null;

        /// <summary>
        /// For a failed argument whose <c>ref()</c> holds a name: what ref takes and the call that finds the object by name
        /// (<c>unity.find</c>, in the Editor and in players), or for an asset path the path as text; empty when
        /// <paramref name="name"/> is null.
        /// </summary>
        public static string RefByNameHint(string? name)
        {
            if (name == null) return "";
            const string Takes = "; ref() takes a $ref from a query result (\"GameObject#12\"), not ";
            return name.StartsWith("Assets/", StringComparison.Ordinal) || name.StartsWith("Packages/", StringComparison.Ordinal)
                ? Takes + $"a path: write an asset as its path, \"{name}\" (in the Editor)"
                : Takes + $"a name: find a GameObject by name or path with unity.find(\"{name}\")";
        }

        /// <summary>One type as the agent sees it in a tool's schema (for error messages).</summary>
        private string TypeText(Type type)
        {
            var writer = new TypeWriter(Engine, _assetPaths);
            var inline = writer.Ref(type);
            var block = writer.Block();
            var name = writer.Resolve(inline);
            var line = block.Split('\n').Skip(1).FirstOrDefault(l => l.StartsWith(name + " ", StringComparison.Ordinal));
            return line ?? name;
        }

        // ------------------------------------------------------------ results

        public ResponseCallTool? Result(MethodInfo method, object? value)
        {
            switch (value)
            {
                case null:
                    return null;
                case ResponseCallTool response:
                    if (response.StructuredContent == null) return null;
                    var node = response.StructuredContent is JsonObject o && o.Count == 1 && o.ContainsKey("result") ? o["result"] : response.StructuredContent;
                    var json = response.StructuredContent.ToJsonString();
                    response.StructuredContent = null;
                    // The rendered data replaces only the JSON copy of that data; every other block the tool returned (an
                    // image, audio, a resource, a caption) still reaches the agent, as it does without the binding.
                    var content = new List<ContentBlock> { Text(_compact.Render(node)) };
                    if (response.Content != null)
                        content.AddRange(response.Content.Where(c => !IsDataJson(c, json)));
                    response.Content = content;
                    return response;
                case string s:
                    return ResponseCallTool.Success(s);
                default:
                    var (ok, text) = Present(value);
                    // A value RQL could not present is reported as an error, not as success with error text.
                    return ok ? ResponseCallTool.Success(text) : ResponseCallTool.Error(text);
            }
        }

        /// <summary>
        /// A returned value as the agent text of its result (a string as it is), e.g. to bound it before returning it; false
        /// when RQL cannot present the value (the text is then the error).
        /// </summary>
        public bool TryPresent(object? value, out string text)
        {
            if (value == null) { text = "null"; return true; }
            if (value is string s) { text = s; return true; }
            bool ok;
            (ok, text) = Present(value);
            return ok;
        }

        // The value as RQL presents it; false = RQL could not present it (the text is the error).
        private (bool ok, string text) Present(object value) =>
            com.IvanMurzak.ReflectorNet.Utils.MainThread.Instance.Run(() =>
            {
                var presented = Engine.Present(value);
                if (!presented.Ok) return (false, Show(presented));
                // One object (not a list) reads as the object itself, without a "1 result" header.
                return (true, Engine.Types.Info(value.GetType()).Kind != TypeKind.List && presented.Items is { Count: 1 } one
                    ? AgentFormat.Cell(one[0])
                    : Show(presented));
            });

        /// <summary>
        /// A presented value as text: a list of flat objects as rows ("2 results / name|count / a|1 …", like rql-query
        /// output, keys once instead of on every line); anything else in RQL's agent format.
        /// </summary>
        public string Show(QueryResult r)
        {
            if (r.Ok && r.Items is { } items && CompactText.FlatColumns(items, v => v != null) is List<string> columns)
            {
                // One column would read like a list of plain values: keep the "{k:v}" item lines then.
                if (columns.Count < 2) return AgentFormat.Render(r, OutputFormat.Table);
                var sb = new StringBuilder();
                sb.Append(items.Count).Append(" results");
                if (r.Total is long total && total > items.Count) sb.Append(" (of ").Append(total).Append(')');
                sb.Append('\n').Append(string.Join("|", columns));
                foreach (var row in items.Cast<JsonObject>())
                    sb.Append('\n').Append(string.Join("|", columns.Select(c => row.TryGetPropertyValue(c, out var v) ? _compact.RowCell(v) : "")));
                return sb.ToString();
            }
            return AgentFormat.Render(r, OutputFormat.Table);
        }

        /// <summary>The text block McpPlugin adds next to structured content (its JSON, for clients without structured content).</summary>
        private static bool IsDataJson(ContentBlock block, string json) =>
            block.Type == com.IvanMurzak.McpPlugin.Common.Consts.ContentType.Text
            && (block.MimeType == com.IvanMurzak.McpPlugin.Common.Consts.MimeType.TextJson || block.Text == json);

        private static ContentBlock Text(string text) => new ContentBlock { Type = com.IvanMurzak.McpPlugin.Common.Consts.ContentType.Text, Text = text };
    }
}
