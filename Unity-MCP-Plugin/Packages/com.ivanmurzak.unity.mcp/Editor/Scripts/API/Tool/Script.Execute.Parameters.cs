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
using System.Collections.Generic;
using System.Linq;
using com.IvanMurzak.ReflectorNet.Utils;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.API
{
    /// <summary>
    /// csharp-exec's parameters: RQL values by name (<c>{go: ref("GameObject#12"), n: 6}</c>), each coerced by the RQL
    /// engine to its parameter's type with the rules of <c>set</c>. Full mode takes the types the entry method declares;
    /// snippet mode the type written before the name (<c>{"Vector3 at": [1, 2, 3]}</c>, as Godot-MCP takes it), else the
    /// value's own type (a typed literal <c>{$type: "Vector3", x: 1}</c> names it).
    /// Built by the RQL tool binding (<see cref="Rql.Adapters.SnippetParameters_Adapter"/>).
    /// </summary>
    public sealed class SnippetParameters
    {
        readonly RqlKernel _kernel;
        readonly Dictionary<string, string> _typeNames;

        SnippetParameters(List<KeyValuePair<string, object?>> values, Dictionary<string, string> typeNames, RqlKernel kernel)
        {
            Values = values;
            _typeNames = typeNames;
            _kernel = kernel;
        }

        /// <summary>
        /// The parameters of an RQL map: each key a name or "Type name" (<c>"Vector3 at"</c>, <c>"List&lt;int&gt; ids"</c>); false
        /// with the reason for a key that is no C# name or a name given twice.
        /// </summary>
        internal static bool TryCreate(IEnumerable<KeyValuePair<string, object?>> named, RqlKernel kernel, out SnippetParameters? parameters, out string? reason)
        {
            parameters = null;
            reason = null;
            var values = new List<KeyValuePair<string, object?>>();
            var typeNames = new Dictionary<string, string>();
            foreach (var kv in named)
            {
                var key = kv.Key.Trim();
                var space = key.LastIndexOf(' ');
                var name = space > 0 ? key.Substring(space + 1) : key;
                if (!IsIdentifier(name))
                {
                    reason = $"'{kv.Key}' is not a parameter name: write \"name\" or \"Type name\", e.g. \"Vector3 at\" (a C# keyword as @name)";
                    return false;
                }
                if (values.Any(v => v.Key == name))
                {
                    reason = $"parameter '{name}' is given twice";
                    return false;
                }
                if (space > 0) typeNames[name] = key.Substring(0, space).Trim();
                values.Add(new KeyValuePair<string, object?>(name, kv.Value));
            }
            parameters = new SnippetParameters(values, typeNames, kernel);
            return true;
        }

        // A C# variable name: an identifier, a keyword only as @fixed.
        static bool IsIdentifier(string name) =>
            name.StartsWith("@", StringComparison.Ordinal)
                ? Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(name.Substring(1))
                : Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(name)
                  && Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(name) == Microsoft.CodeAnalysis.CSharp.SyntaxKind.None;

        /// <summary>The evaluated values by parameter name (without a written type), in the order given.</summary>
        public IReadOnlyList<KeyValuePair<string, object?>> Values { get; }

        /// <summary>
        /// The snippet's variables (snippet mode): the type written before the name, else the value's own type — a Unity
        /// object's runtime type, string, bool, int for a whole number, float otherwise, <c>$type</c> of a typed literal, an
        /// array of the items' common type. A list of 2 to 4 numbers needs a written type: a Vector3 or an array?
        /// </summary>
        /// <param name="namespaces">The snippet's usings: namespaces, and aliases such as "Random = System.Random".</param>
        internal IReadOnlyList<Bound> ForSnippet(IReadOnlyList<string> namespaces) =>
            Values.Select(kv => _typeNames.TryGetValue(kv.Key, out var typeName)
                ? new Bound(kv.Key, WrittenType(typeName, namespaces)
                    ?? throw new ArgumentException($"'parameters': '{kv.Key}': no type named '{typeName}' (a full name such as \"UnityEngine.Vector3\" always works)"), kv.Value)
                : new Bound(kv.Key, InferType(kv.Key, kv.Value, namespaces), kv.Value, inferred: true)).ToList();

        // A snippet's Object / Random are UnityEngine's (csharp-exec's host aliases), unless its usings alias that name.
        static Type? WrittenType(string typeName, IReadOnlyList<string> namespaces)
        {
            var name = typeName.Trim();
            var aliased = namespaces.Any(u => u.Replace("using ", "").Split('=')[0].Trim() == name && u.IndexOf('=') > 0);
            if (!aliased && name == "Object") return typeof(UnityEngine.Object);
            if (!aliased && name == "Random") return typeof(UnityEngine.Random);
            return ResolveType(name, namespaces);
        }

        /// <summary>
        /// A note for a compile error that converts an inferred variable's type (CS0029 / CS0266 / CS1503 naming that type):
        /// which variables took their value's type, and how to give another; null when the errors convert no such type.
        /// </summary>
        internal static string? ConversionHint(IReadOnlyList<Bound> bound, string errors)
        {
            if (!(errors.Contains("CS0029") || errors.Contains("CS0266") || errors.Contains("CS1503")))
                return null;
            var inferred = bound.Where(b => b.Inferred
                && (errors.Contains("'" + CSharpName(b.Type) + "'") || errors.Contains("'" + b.Type.FullName + "'"))).ToList();
            if (inferred.Count == 0)
                return null;
            var example = inferred[0].Name;
            return "Parameters without a written type take their value's type: " +
                   string.Join(", ", inferred.Select(b => $"{b.Name} is {CSharpName(b.Type)}")) +
                   $". Write the type before the name for another one: {{\"Vector3 {example}\": [1, 2, 3]}}, {{\"float {example}\": 2}} " +
                   "(or a typed literal {$type: \"Vector3\", x: 1, y: 2, z: 3}).";
        }

        /// <summary>
        /// The entry method's parameters in declaration order (full mode), each with its declared type; a parameter left
        /// out keeps its default (<see cref="Type.Missing"/>). Fails on a name the method does not take or a required one
        /// left out.
        /// </summary>
        internal static IReadOnlyList<Bound> ForMethod(SnippetParameters? given, IReadOnlyList<DeclaredParameter> declared, string method)
        {
            var values = new Dictionary<string, object?>();
            foreach (var kv in given?.Values ?? Array.Empty<KeyValuePair<string, object?>>()) values[kv.Key] = kv.Value;
            var names = string.Join(", ", declared.Select(p => p.Name));
            var known = new HashSet<string>(declared.Select(p => p.Name));
            foreach (var name in values.Keys)
                if (!known.Contains(name))
                    throw new ArgumentException($"'parameters': {method} has no parameter '{name}' (it takes: {(names.Length == 0 ? "none" : names)}).");
            return declared.Select(p =>
            {
                if (values.TryGetValue(p.Name, out var value)) return new Bound(p.Name, p.Type ?? Unresolved(p), value);
                if (!p.HasDefault)
                    throw new ArgumentException($"'parameters': give a value for '{p.Name}' ({method} takes: {names}).");
                return new Bound(p.Name, p.Type ?? typeof(object), Type.Missing);
            }).ToList();
        }

        static Type Unresolved(DeclaredParameter p) =>
            throw new ArgumentException($"'parameters': the type '{p.TypeName}' of '{p.Name}' is not in a loaded assembly; " +
                "a value of a type the code itself declares cannot be passed in (build it in the code).");

        /// <summary>The value coerced to its parameter's type on the main thread (Unity objects, adapters).</summary>
        internal object? Coerce(Bound parameter)
        {
            if (parameter.Value is RqlError error)
                throw new ArgumentException($"'parameters': '{parameter.Name}': {ErrorText(error)}");
            if (_kernel.TryCoerce(parameter.Value, parameter.Type, out var result, out var reason)) return result;
            throw new ArgumentException($"'parameters': '{parameter.Name}' is not a {TypeModel.FriendlyName(parameter.Type)}: {reason}");
        }

        // A type as C# writes it (the compiler's errors name it so): int, float[], GameObject.
        static string CSharpName(Type t) =>
            t.IsArray ? CSharpName(t.GetElementType()!) + "[]" : Keywords.FirstOrDefault(k => k.Value == t).Key ?? t.Name;

        /// <summary>A parameter with the type the snippet declares for it and its evaluated (not yet coerced) value.</summary>
        internal sealed class Bound
        {
            public Bound(string name, Type type, object? value, bool inferred = false) { Name = name; Type = type; Value = value; Inferred = inferred; }
            public string Name { get; }
            public Type Type { get; }
            public object? Value { get; }
            /// <summary>The type is the value's own (snippet mode, no type written before the name).</summary>
            public bool Inferred { get; }
        }

        /// <summary>A parameter of the entry method as written in the code (its type resolved where possible).</summary>
        internal sealed class DeclaredParameter
        {
            public DeclaredParameter(string name, string typeName, Type? type, bool hasDefault)
            { Name = name; TypeName = typeName; Type = type; HasDefault = hasDefault; }
            public string Name { get; }
            public string TypeName { get; }
            public Type? Type { get; }
            public bool HasDefault { get; }
        }

        // ------------------------------------------------------------ snippet mode: the value's type

        static Type InferType(string name, object? value, IReadOnlyList<string> namespaces) =>
            (value is List<object?> l && IsVectorLike(l) ? null : ValueType(value, namespaces))
            ?? throw new ArgumentException($"'parameters': '{name}': " + Unsupported(name, value));

        // A list item may be such a list ([[1, 2, 3], [4, 5, 6]] is an int[][]): only a whole value of 2 to 4 numbers is ambiguous.
        static Type? ValueType(object? value, IReadOnlyList<string> namespaces)
        {
            switch (value)
            {
                case null: return typeof(object);
                case string _: return typeof(string);
                case bool _: return typeof(bool);
                // RQL numbers are doubles: a whole number is an int (a long beyond its range), any other a float.
                case double d when Math.Floor(d) == d && Math.Abs(d) <= int.MaxValue: return typeof(int);
                case double d when Math.Floor(d) == d && Math.Abs(d) < 9e15: return typeof(long);
                case double _: return typeof(float);
                case ObjectValue o:
                    return o.TryGetValue("$type", out var t) && t is string typeName ? ResolveType(typeName, namespaces) : null;
                case List<object?> items:
                    var types = items.Select(i => ValueType(i, namespaces)).Distinct().ToList();
                    if (types.Count == 2 && types.Contains(typeof(int)) && types.Contains(typeof(float))) return typeof(float[]); // [1, 2.5]
                    return types.Count == 1 && types[0] is Type element ? element.MakeArrayType() : null;
                case Missing _:
                case Unknown _:
                case RqlError _:
                    return null;
                default:
                    return value.GetType(); // a Unity object or another host value (a Scene)
            }
        }

        static bool IsVectorLike(List<object?> items) => items.Count >= 2 && items.Count <= 4 && items.All(i => i is double);

        static string Unsupported(string name, object? value) => value switch
        {
            RqlError e => ErrorText(e),
            ObjectValue o when o.ContainsKey("$type") => $"no type named '{o["$type"]}' (a full name such as \"UnityEngine.Vector3\" always works)",
            ObjectValue _ => $"an object literal needs its type in snippet mode: write it before the name, {{\"Vector3 {name}\": {{x: 1, y: 2, z: 3}}}}, " +
                             "or in the literal, {$type: \"Vector3\", x: 1, y: 2, z: 3} (full mode takes the method's parameter types)",
            List<object?> l when IsVectorLike(l) => $"write the type of a list of {l.Count} numbers before the name: {{\"Vector{l.Count} {name}\": [...]}} " +
                             $"for a vector{(l.Count == 4 ? " (\"Color " + name + "\" for a color)" : "")}, {{\"float[] {name}\": [...]}} for an array",
            List<object?> l when l.Count == 0 => $"an empty list has no element type: write it before the name, {{\"int[] {name}\": []}}",
            List<object?> _ => $"the items of a list need one common type (or write the type before the name, {{\"object[] {name}\": [...]}})",
            // A name RQL cannot resolve here, e.g. a source (objects, scenes) used as a value.
            _ => "the expression names nothing (sources such as objects are not values; use unity.find(\"Name\"), ref(\"GameObject#12\") or a literal)",
        };

        // An expression that failed, e.g. ref("Crate"): a name where ref() takes a $ref; the agent's next step is unity.find.
        static string ErrorText(RqlError e) =>
            (e.Detail ?? e.Code) + Runtime.Rql.ToolFormat.RqlToolBindingCore.RefByNameHint(MalformedRef(e.Detail));

        // The 'Spawner' of "malformed reference 'Spawner' (expected Type#id …)": a ref that held a name or path, not a $ref.
        static string? MalformedRef(string? detail) =>
            detail != null && System.Text.RegularExpressions.Regex.Match(detail, "malformed reference '([^'#@]+)'") is var m && m.Success
                ? m.Groups[1].Value : null;

        // ------------------------------------------------------------ full mode: the declared types

        /// <summary>
        /// The parameters of static method <paramref name="methodName"/> of the entry class <paramref name="type"/>: the only
        /// overload, else the one that takes every given name and leaves out only parameters with defaults. Types resolve
        /// through the code's usings and enclosing namespaces; null when no overload fits (Code-Exec then reports it).
        /// </summary>
        internal static IReadOnlyList<DeclaredParameter>? DeclaredBy(TypeDeclarationSyntax type, string methodName, IReadOnlyCollection<string> given)
        {
            var methods = Tool_Script.EntryMethods(type, methodName).ToList();
            if (methods.Count == 0) return null;
            var method = methods.Count == 1 ? methods[0] : methods.FirstOrDefault(m =>
                given.All(g => m.ParameterList.Parameters.Any(p => p.Identifier.Text == g))
                && m.ParameterList.Parameters.All(p => p.Default != null || given.Contains(p.Identifier.Text)));
            if (method == null) return null;
            var namespaces = Namespaces(type);
            return method.ParameterList.Parameters.Select(p =>
            {
                var typeName = p.Type?.ToString() ?? "object";
                return new DeclaredParameter(p.Identifier.Text, typeName, ResolveType(typeName, namespaces), p.Default != null);
            }).ToList();
        }

        // The namespaces a type name in the declaration can come from: the file's usings and the enclosing namespaces.
        static List<string> Namespaces(TypeDeclarationSyntax type)
        {
            var namespaces = new List<string>();
            for (SyntaxNode? n = type; n != null; n = n.Parent)
            {
                if (n is BaseNamespaceDeclarationSyntax ns)
                {
                    namespaces.AddRange(ns.Usings.Where(u => u.Alias == null && u.Name != null).Select(u => u.Name!.ToString()));
                    var name = ns.Name.ToString();
                    for (var dot = name.Length; dot > 0; dot = name.LastIndexOf('.', dot - 1))
                        namespaces.Add(name.Substring(0, dot));
                }
                else if (n is CompilationUnitSyntax unit)
                    namespaces.AddRange(unit.Usings.Where(u => u.Alias == null && u.Name != null).Select(u => u.Name!.ToString()));
            }
            return namespaces;
        }

        // ------------------------------------------------------------ type names

        static readonly Dictionary<string, Type> Keywords = new Dictionary<string, Type>
        {
            ["object"] = typeof(object), ["string"] = typeof(string), ["bool"] = typeof(bool), ["char"] = typeof(char),
            ["byte"] = typeof(byte), ["sbyte"] = typeof(sbyte), ["short"] = typeof(short), ["ushort"] = typeof(ushort),
            ["int"] = typeof(int), ["uint"] = typeof(uint), ["long"] = typeof(long), ["ulong"] = typeof(ulong),
            ["float"] = typeof(float), ["double"] = typeof(double), ["decimal"] = typeof(decimal),
        };

        /// <summary>
        /// A C# type name ("int", "Vector3", "UnityEngine.Color", "List&lt;GameObject&gt;", "int[]", "float?") as a loaded type,
        /// looked up as written, then in <paramref name="namespaces"/>, then by RQL's short type names; null when unknown.
        /// </summary>
        internal static Type? ResolveType(string name, IReadOnlyList<string> namespaces)
        {
            name = name.Replace(" ", "");
            if (name.StartsWith("global::", StringComparison.Ordinal)) name = name.Substring("global::".Length);
            if (Keywords.TryGetValue(name, out var keyword)) return keyword;
            if (name.EndsWith("[]", StringComparison.Ordinal))
                return ResolveType(name.Substring(0, name.Length - 2), namespaces)?.MakeArrayType();
            if (name.EndsWith("?", StringComparison.Ordinal)) // int? is Nullable<int>; string? / GameObject? is the type itself
                return ResolveType(name.Substring(0, name.Length - 1), namespaces) is Type inner && inner.IsValueType
                    ? typeof(Nullable<>).MakeGenericType(inner) : ResolveType(name.Substring(0, name.Length - 1), namespaces);
            var open = name.IndexOf('<');
            if (open > 0 && name.EndsWith(">", StringComparison.Ordinal))
            {
                var arguments = SplitArguments(name.Substring(open + 1, name.Length - open - 2)).Select(a => ResolveType(a, namespaces)).ToList();
                if (arguments.Any(a => a == null)) return null;
                var definition = Named(name.Substring(0, open) + "`" + arguments.Count, namespaces);
                return definition?.MakeGenericType(arguments.ToArray()!);
            }
            return Named(name, namespaces) ?? (name.IndexOf('.') >= 0 ? null
                // Only a type of exactly that name: the index is case-insensitive and holds every enum of the project.
                : Rql.UnityTypes.Candidates(name).Concat(Rql.UnityTypes.SerializableCandidates(name)).FirstOrDefault(t => t.Name == name));
        }

        static Type? Named(string name, IReadOnlyList<string> namespaces)
        {
            // A nested type is written Outer.Inner in C# and named Outer+Inner by the runtime: try each split from the right.
            for (var candidate = name; ; )
            {
                var found = TypeUtils.GetType(candidate) ?? namespaces.Select(ns => TypeUtils.GetType(ns + "." + candidate)).FirstOrDefault(t => t != null);
                if (found != null) return found;
                var dot = candidate.LastIndexOf('.');
                if (dot <= 0) return null;
                candidate = candidate.Substring(0, dot) + "+" + candidate.Substring(dot + 1);
            }
        }

        // "int, List<string>, Dictionary<int,string>" -> top-level arguments.
        static IEnumerable<string> SplitArguments(string text)
        {
            int depth = 0, start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '<') depth++;
                else if (text[i] == '>') depth--;
                else if (text[i] == ',' && depth == 0) { yield return text.Substring(start, i - start); start = i + 1; }
            }
            yield return text.Substring(start);
        }
    }
}
