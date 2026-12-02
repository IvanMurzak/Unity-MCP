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
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using com.IvanMurzak.Unity.MCP.Runtime.Tests.Exotic;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>The tools of one parameter / return type; used through delegates, so IL2CPP compiles every instantiation.</summary>
    public static class EngineTypeSlot<S>
    {
        public static S Value = default!;

        public static string Take(S value)
        {
            EngineTypeTools.Received = value;
            return "ok";
        }

        public static string TakeOptional(S value = default!) => Take(value);

        public static string TakeParams(params S[] value)
        {
            EngineTypeTools.Received = value;
            return "ok";
        }

        public static S Give() => Value;

        // Completed: a real wait costs Editor frames per cell (GiveVector3Async and GiveListAsync do wait).
        public static Task<S> GiveAsync() => Task.FromResult(Value);

        public static ValueTask<S> GiveValueTask() => new ValueTask<S>(Value);
    }

    /// <summary>The same with a nullable reference annotation (T?, List&lt;T&gt;?, T[]?).</summary>
    public static class EngineTypeNullableSlot<S> where S : class
    {
        public static string Take(S? value)
        {
            EngineTypeTools.Received = value;
            return "ok";
        }

        public static S? Give() => EngineTypeSlot<S>.Value;
    }

    /// <summary>One type in one shape: its tools, the argument in every form, the value, and what its text must hold.</summary>
    public sealed class EngineTypeShape
    {
        public MethodInfo Take = null!;
        public MethodInfo[] Gives = Array.Empty<MethodInfo>();
        /// <summary>The "value" argument as raw JSON, one per form; a null = the argument is left out.</summary>
        public string?[] Forms = Array.Empty<string?>();
        public object? Value;
        public bool Required;
        /// <summary>Every one is in the agent's text of the returned value.</summary>
        public string[] Texts = Array.Empty<string>();
        /// <summary>Set the value the Give tools return.</summary>
        public Action Store = () => { };
        /// <summary>The returned text is given back as the argument.</summary>
        public bool RoundTrip;
        /// <summary>The argument must be refused with a text holding this.</summary>
        public string? Refuse;
        /// <summary>Why the argument is not run.</summary>
        public string? Unsupported;
    }

    /// <summary>What a row says about its type besides the value.</summary>
    public sealed class EngineTypeTraits<T>
    {
        public string Name = typeof(T).Name;
        /// <summary>The RQL literal of the value; null = a Unity object, given as <c>ref("…")</c>.</summary>
        public string? Literal;
        public Func<T> Value = null!;
        /// <summary>What the tools return when it is not <see cref="Value"/> (a cycle, an object only the engine makes).</summary>
        public Func<T>? Give;
        /// <summary>What the agent's text of the value holds; none = its $ref.</summary>
        public string[] Texts = Array.Empty<string>();
        /// <summary>Text, number, bool: the bare argument is JSON itself.</summary>
        public bool Plain;
        /// <summary>No argument of the type is accepted: the literal is refused with a text holding this.</summary>
        public string? Refuse;
        /// <summary>The host excludes the type (RQL ExcludeTypes): a list of it is excluded as well, even an empty one.</summary>
        public bool Excluded;
        /// <summary>The value as a map key; null = it cannot be one.</summary>
        public string? Key;
        /// <summary>More forms of the bare argument (unity.find by name and path).</summary>
        public string[] Forms = Array.Empty<string>();
        /// <summary>What is compared of a value (a type without value equality).</summary>
        public Func<T, object?>? View;
    }

    public abstract class EngineTypeRow
    {
        public string Type = "";
        /// <summary>Every shape always; other rows have the wide shapes only in the full product.</summary>
        public bool Wide;
        public bool IsObject;
        public abstract Type ValueType { get; }
        protected readonly List<(string name, bool wide)> Names = new List<(string name, bool wide)>();

        public IEnumerable<string> ShapeNames(bool full) => Names.Where(n => full || Wide || !n.wide).Select(n => n.name);

        /// <summary>The shape with that name; <paramref name="refOf"/> is the engine's $ref of an object.</summary>
        public abstract EngineTypeShape Shape(string name, Func<object, string> refOf);
    }

    /// <summary>The shapes every type has.</summary>
    public abstract class EngineTypeRow<T> : EngineTypeRow
    {
        readonly EngineTypeTraits<T> _traits;

        public override Type ValueType => typeof(T);
        readonly Dictionary<string, Func<Context, EngineTypeShape>> _shapes = new Dictionary<string, Func<Context, EngineTypeShape>>();

        /// <summary>The value, its literal and its texts while a shape is built.</summary>
        protected sealed class Context
        {
            public EngineTypeTraits<T> Traits = null!;
            public T V = default!;
            public T G = default!;
            public string L = "";
            public string[] Texts = Array.Empty<string>();
        }

        protected EngineTypeRow(EngineTypeTraits<T> traits)
        {
            _traits = traits;
            Type = traits.Name;
            Core("T", c => Of(c, c.L, v => v, roundTrip: true, bare: true));
            Core("T omitted default", c =>
            {
                var shape = Of<T>(c, null, v => default!, required: false, uses: false);
                shape.Take = ((Func<T, string>)EngineTypeSlot<T>.TakeOptional).Method;
                return shape;
            });
            Core("T[]", c => Of(c, $"[{c.L}, {c.L}]", v => new[] { v, v }));
            Core("T[]? omitted", c => OfNullable<T[]>(c, null, v => null));
            Core("List<T>", c => Of(c, $"[{c.L}]", v => new List<T> { v }));
            Core("Dictionary<string, T>", c => Of(c, $"{{\"a\": {c.L}, \"b c\": {c.L}}}", v => new Dictionary<string, T> { ["a"] = v, ["b c"] = v }, roundTrip: true));
            Core("in a class", c => Of(c, $"{{value: {c.L}}}", v => new EngineTypeBox<T> { value = v }, roundTrip: true));
            Core("in a struct", c => Of(c, $"{{first: {c.L}, second: {c.L}}}", v => new EngineTypePair<T> { first = v, second = v }, roundTrip: true));

            Core("T[] empty", c => Empty(c, Of(c, "[]", v => new T[0], uses: false)));
            Core("List<T> empty", c => Empty(c, Of(c, "[]", v => new List<T>(), uses: false)));
            Core("T[]?", c => OfNullable(c, $"[{c.L}]", v => new[] { v }));
            Core("T[]? null", c => OfNullable<T[]>(c, "null", v => null));
            Core("List<T>?", c => OfNullable(c, $"[{c.L}]", v => new List<T> { v }));
            Core("List<T>? null", c => OfNullable<List<T>>(c, "null", v => null));
            Core("T[][]", c => Of(c, $"[[{c.L}], []]", v => new[] { new[] { v }, new T[0] }));
            Wider("T[,]", c => Of(c, $"[[{c.L}, {c.L}]]", v => new T[1, 2] { { v, v } }));
            Core("List<List<T>>", c => Of(c, $"[[{c.L}], []]", v => new List<List<T>> { new List<T> { v }, new List<T>() }));
            Wider("HashSet<T>", c => Of(c, $"[{c.L}]", v => new HashSet<T> { v }));
            Wider("IReadOnlyList<T>", c => Of<IReadOnlyList<T>>(c, $"[{c.L}, {c.L}]", v => new List<T> { v, v }));
            Wider("IEnumerable<T>", c => Of<IEnumerable<T>>(c, $"[{c.L}]", v => new List<T> { v }));
            Wider("params T[]", c =>
            {
                var shape = Of(c, $"[{c.L}, {c.L}]", v => new[] { v, v });
                shape.Take = ((Func<T[], string>)EngineTypeSlot<T>.TakeParams).Method;
                return shape;
            });
            Wider("Dictionary<T, string>", c =>
            {
                var shape = Of(c, $"{{{JsonSerializer.Serialize(c.Traits.Key ?? "x")}: \"kept\"}}", v => new Dictionary<T, string> { [v] = "kept" });
                shape.Texts = new[] { "kept" };
                if (c.Traits.Key == null) shape.Refuse = c.Traits.Refuse != null ? "" : "invalid key 'x'"; // what cannot be a key is refused, and says which
                return shape;
            });
            Wider("Dictionary<string, List<T>>", c => Of(c, $"{{\"a\": [{c.L}]}}", v => new Dictionary<string, List<T>> { ["a"] = new List<T> { v } }, roundTrip: true));
            Wider("property", c => Of(c, $"{{Value: {c.L}}}", v => new PropertyBox<T> { Value = v }, roundTrip: true));
            Wider("init property", c => Of(c, $"{{Value: {c.L}}}", v => new InitBox<T> { Value = v }, roundTrip: true));
            Wider("constructor parameter", c => Of(c, $"{{Value: {c.L}}}", v => new CtorBox<T>(v), roundTrip: true));
            Wider("struct in a struct", c => Of(c, $"{{inner: {{value: {c.L}}}}}", v => new Outer<T> { inner = new Inner<T> { value = v } }, roundTrip: true));
            Wider("class in a class in a class", c => Of(c, $"{{a: {{b: {{c: {c.L}}}}}}}", v => new Deep1<T> { a = new Deep2<T> { b = new Deep3<T> { c = v } } }, roundTrip: true));
            Wider("Wrapper<List<Wrapper<T>>>", c => Of(c, $"{{value: [{{value: {c.L}}}]}}",
                v => new EngineTypeBox<List<EngineTypeBox<T>>> { value = new List<EngineTypeBox<T>> { new EngineTypeBox<T> { value = v } } }, roundTrip: true));
            Wider("KeyValuePair<string, T>", c => Of(c, $"{{Key: \"k\", Value: {c.L}}}", v => new KeyValuePair<string, T>("k", v), roundTrip: true));
            Wider("(int, T)", c => Of(c, $"{{Item1: 4, Item2: {c.L}}}", v => (4, v), roundTrip: true));
            Wider("Tuple<int, T>", c => Of(c, $"{{Item1: 4, Item2: {c.L}}}", v => Tuple.Create(4, v), roundTrip: true));
            Wider("object member", c =>
            {
                var shape = Of(c, $"{{value: {c.L}}}", v => new ObjectBox { value = v });
                if (c.Traits.Literal != null && typeof(T) != typeof(string) && typeof(T) != typeof(bool)) shape.Unsupported = "a literal in an object member has no type to become: it stays a list, a map, text or a number";
                return shape;
            });
            Wider("interface member", c =>
            {
                // "$type" names no type argument, so it finds no generic class (a class that is not generic: the IAnimal rows).
                var shape = Of(c, $"{{item: {{\"$type\": \"Has\", Value: {c.L}}}}}", v => new InterfaceBox<T> { item = new Has<T> { Value = v } });
                shape.Refuse = c.Traits.Refuse == null ? "no concrete type named 'Has'" : "";
                return shape;
            });
            Wider("ValueTask<T>", c => Result(Of(c, null, v => v), ((Func<ValueTask<T>>)EngineTypeSlot<T>.GiveValueTask).Method));
            Wider("Task<List<T>>", c => Result(Of(c, null, v => new List<T> { v, v }), ((Func<Task<List<T>>>)EngineTypeSlot<List<T>>.GiveAsync).Method));
        }

        protected void Core(string name, Func<Context, EngineTypeShape> build) => Add(name, build, false);

        protected void Wider(string name, Func<Context, EngineTypeShape> build) => Add(name, build, true);

        void Add(string name, Func<Context, EngineTypeShape> build, bool wide)
        {
            Names.Add((name, wide));
            _shapes.Add(name, build);
        }

        public override EngineTypeShape Shape(string name, Func<object, string> refOf)
        {
            var value = _traits.Value();
            var give = _traits.Give == null ? value : _traits.Give();
            var reference = give is UnityEngine.Object o ? refOf(o) : null;
            return _shapes[name](new Context
            {
                Traits = _traits,
                V = value,
                G = give,
                L = _traits.Literal ?? $"ref(\"{reference}\")",
                Texts = _traits.Texts.Length > 0 || reference == null ? _traits.Texts : new[] { reference },
            });
        }

        static string Text(string text) => JsonSerializer.Serialize(text);

        static bool IsJson(string form)
        {
            try { JsonDocument.Parse(form).Dispose(); return true; }
            catch (JsonException) { return false; }
        }

        // The argument as RQL text and, where it is JSON, as raw JSON.
        static string?[] FormsOf(Context c, string? literal, bool bare)
        {
            if (literal == null) return new string?[] { null };
            if (literal == "null" || (bare && c.Traits.Plain)) return new[] { literal };
            var texts = bare ? c.Traits.Forms.Prepend(literal).ToArray() : new[] { literal };
            return texts.Select(Text).Concat(texts.Where(IsJson)).ToArray();
        }

        // An empty list holds no T, so it is accepted, unless the host excludes T: a list of it is then excluded as well.
        static EngineTypeShape Empty(Context c, EngineTypeShape shape)
        {
            if (c.Traits.Excluded) shape.Refuse = c.Traits.Refuse;
            return shape;
        }

        static EngineTypeShape Result(EngineTypeShape shape, MethodInfo give)
        {
            shape.Forms = Array.Empty<string?>();
            shape.Gives = new[] { give };
            return shape;
        }

        /// <param name="uses">The argument holds a T (so a type that is refused is refused here).</param>
        /// <param name="bare">The argument is a T itself.</param>
        protected static EngineTypeShape Of<S>(Context c, string? literal, Func<T, S> wrap, bool required = true, bool uses = true, bool roundTrip = false, bool bare = false) =>
            new EngineTypeShape
            {
                Take = ((Func<S, string>)EngineTypeSlot<S>.Take).Method,
                Gives = new[] { ((Func<S>)EngineTypeSlot<S>.Give).Method, ((Func<Task<S>>)EngineTypeSlot<S>.GiveAsync).Method },
                Forms = FormsOf(c, literal, bare),
                Value = uses && c.Traits.Refuse != null ? null : wrap(c.V),
                Required = required,
                Texts = uses ? c.Texts : Array.Empty<string>(),
                Store = () => EngineTypeSlot<S>.Value = wrap(c.G),
                RoundTrip = roundTrip && c.Traits.Refuse == null && c.Traits.Give == null,
                Refuse = uses ? c.Traits.Refuse : null,
            };

        protected static EngineTypeShape OfNullable<S>(Context c, string? literal, Func<T, S?> wrap, bool bare = false) where S : class
        {
            var shape = Of<S>(c, literal, v => wrap(v)!, required: false, uses: literal != null && literal != "null", bare: bare);
            shape.Take = ((Func<S?, string>)EngineTypeNullableSlot<S>.Take).Method;
            shape.Gives = new[] { ((Func<S?>)EngineTypeNullableSlot<S>.Give).Method };
            return shape;
        }
    }

    public sealed class EngineTypeStructRow<T> : EngineTypeRow<T> where T : struct
    {
        public EngineTypeStructRow(EngineTypeTraits<T> traits) : base(traits)
        {
            Core("T?", c => Of<T?>(c, c.L, v => v, required: false, bare: true));
            Core("T? null", c => Of<T?>(c, "null", v => null, required: false, uses: false));
            Core("T? omitted", c => Of<T?>(c, null, v => null, required: false, uses: false));
            Core("T?[]", c => Of(c, $"[{c.L}, null]", v => new T?[] { v, null }));
            Core("List<T?>", c => Of(c, $"[null, {c.L}]", v => new List<T?> { null, v }));
        }
    }

    public sealed class EngineTypeClassRow<T> : EngineTypeRow<T> where T : class
    {
        public EngineTypeClassRow(EngineTypeTraits<T> traits) : base(traits)
        {
            Core("T?", c => OfNullable(c, c.L, v => v, bare: true));
            Core("T? null", c => OfNullable<T>(c, "null", v => null));
            Core("T? omitted", c => OfNullable<T>(c, null, v => null));
            Core("T?[]", c => Of(c, $"[{c.L}, null]", v => new T?[] { v, null }));
            Core("List<T?>", c => Of(c, $"[null, {c.L}]", v => new List<T?> { null, v }));
        }
    }
}
