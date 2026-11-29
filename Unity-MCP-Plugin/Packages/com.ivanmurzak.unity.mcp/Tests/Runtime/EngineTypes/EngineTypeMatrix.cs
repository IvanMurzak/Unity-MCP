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
using com.IvanMurzak.Unity.MCP.TestFiles;
using UnityEngine;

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

        public static S Give() => Value;

        // Completed: a real wait costs Editor frames per cell (GiveVector3Async and GiveListAsync do wait).
        public static Task<S> GiveAsync() => Task.FromResult(Value);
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

    public class EngineTypeMatrixScriptable : ScriptableObject { public Vector3 at; }

    /// <summary>One type in one shape: its tools, the argument, the value, and what its text must hold.</summary>
    public sealed class EngineTypeShape
    {
        public string Name = "";
        public MethodInfo Take = null!;
        public MethodInfo Give = null!;
        public MethodInfo? GiveAsync;
        /// <summary>The "value" argument as raw JSON; null = the argument is left out.</summary>
        public string? Json;
        public object? Value;
        public bool Required;
        /// <summary>Every one is in the agent's text of the returned value.</summary>
        public string[] Texts = Array.Empty<string>();
        /// <summary>Set the value Give returns.</summary>
        public Action Store = () => { };
        /// <summary>The returned text is accepted back as the argument.</summary>
        public bool RoundTrip;
    }

    /// <summary>One type of the matrix.</summary>
    public abstract class EngineTypeRow
    {
        public readonly string Type;
        protected EngineTypeRow(string type) { Type = type; }
        public abstract IEnumerable<string> ShapeNames { get; }

        /// <summary>The shape with that name; <paramref name="refOf"/> is the engine's $ref of an object.</summary>
        public abstract EngineTypeShape Shape(string name, Func<object, string> refOf);
    }

    /// <summary>The shapes every type has.</summary>
    public abstract class EngineTypeRow<T> : EngineTypeRow
    {
        readonly Func<T> _value;
        readonly string? _literal;
        readonly string[] _texts;
        readonly bool _plain; // text, number, bool: the bare argument is JSON itself
        protected readonly Dictionary<string, Func<Context, EngineTypeShape>> Shapes = new Dictionary<string, Func<Context, EngineTypeShape>>();

        /// <param name="literal">The RQL literal of the value; null = a Unity object, given as <c>ref("…")</c>.</param>
        /// <param name="texts">What the agent's text of the value holds; none = its $ref.</param>
        protected EngineTypeRow(string type, string? literal, Func<T> value, string[] texts, bool plain) : base(type)
        {
            _value = value;
            _literal = literal;
            _texts = texts;
            _plain = plain;
            Shapes["T"] = c => Of(c.Plain ? c.L : Text(c.L), c.V, true, c.Texts, roundTrip: true);
            Shapes["T[]"] = c => Of(Text($"[{c.L}, {c.L}]"), new[] { c.V, c.V }, true, c.Texts);
            Shapes["T[] empty"] = c => Of(Text("[]"), new T[0], true);
            Shapes["List<T>"] = c => Of(Text($"[{c.L}]"), new List<T> { c.V }, true, c.Texts);
            Shapes["List<T> empty"] = c => Of(Text("[]"), new List<T>(), true);
            Shapes["T[]?"] = c => OfNullable(Text($"[{c.L}]"), new[] { c.V }, c.Texts);
            Shapes["T[]? null"] = c => OfNullable<T[]>("null", null);
            Shapes["T[]? omitted"] = c => OfNullable<T[]>(null, null);
            Shapes["List<T>?"] = c => OfNullable(Text($"[{c.L}]"), new List<T> { c.V }, c.Texts);
            Shapes["List<T>? null"] = c => OfNullable<List<T>>("null", null);
            Shapes["T[][]"] = c => Of(Text($"[[{c.L}], []]"), new[] { new[] { c.V }, new T[0] }, true, c.Texts);
            Shapes["List<List<T>>"] = c => Of(Text($"[[{c.L}], []]"), new List<List<T>> { new List<T> { c.V }, new List<T>() }, true, c.Texts);
            Shapes["Dictionary<string, T>"] = c => Of(Text($"{{\"a\": {c.L}, \"b c\": {c.L}}}"), new Dictionary<string, T> { ["a"] = c.V, ["b c"] = c.V }, true, c.Texts);
            Shapes["in a class"] = c => Of(Text($"{{value: {c.L}}}"), new EngineTypeBox<T> { value = c.V }, true, c.Texts);
            Shapes["in a struct"] = c => Of(Text($"{{first: {c.L}, second: {c.L}}}"), new EngineTypePair<T> { first = c.V, second = c.V }, true, c.Texts);
            Shapes["T omitted default"] = c =>
            {
                var shape = Of<T>(null, default!, false);
                shape.Take = ((Func<T, string>)EngineTypeSlot<T>.TakeOptional).Method;
                return shape;
            };
        }

        /// <summary>The value, its literal and its texts while a shape is built.</summary>
        protected sealed class Context
        {
            public T V = default!;
            public string L = "";
            public string[] Texts = Array.Empty<string>();
            public bool Plain;
        }

        public override IEnumerable<string> ShapeNames => Shapes.Keys;

        public override EngineTypeShape Shape(string name, Func<object, string> refOf)
        {
            var value = _value();
            var reference = value is UnityEngine.Object o ? refOf(o) : null;
            var shape = Shapes[name](new Context
            {
                V = value,
                L = _literal ?? $"ref(\"{reference}\")",
                Texts = _texts.Length > 0 ? _texts : reference != null ? new[] { reference } : Array.Empty<string>(),
                Plain = _plain,
            });
            shape.Name = name;
            return shape;
        }

        protected static string Text(string text) => JsonSerializer.Serialize(text);

        protected static EngineTypeShape Of<S>(string? json, S value, bool required, string[]? texts = null, bool roundTrip = false) => new EngineTypeShape
        {
            Take = ((Func<S, string>)EngineTypeSlot<S>.Take).Method,
            Give = ((Func<S>)EngineTypeSlot<S>.Give).Method,
            GiveAsync = ((Func<Task<S>>)EngineTypeSlot<S>.GiveAsync).Method,
            Json = json,
            Value = value,
            Required = required,
            Texts = texts ?? Array.Empty<string>(),
            Store = () => EngineTypeSlot<S>.Value = value,
            RoundTrip = roundTrip,
        };

        protected static EngineTypeShape OfNullable<S>(string? json, S? value, string[]? texts = null) where S : class => new EngineTypeShape
        {
            Take = ((Func<S?, string>)EngineTypeNullableSlot<S>.Take).Method,
            Give = ((Func<S?>)EngineTypeNullableSlot<S>.Give).Method,
            Json = json,
            Value = value,
            Texts = texts ?? Array.Empty<string>(),
            Store = () => EngineTypeSlot<S>.Value = value!,
        };
    }

    public sealed class EngineTypeStructRow<T> : EngineTypeRow<T> where T : struct
    {
        public EngineTypeStructRow(string literal, Func<T> value, string[] texts, bool plain = false) : base(typeof(T).Name, literal, value, texts, plain)
        {
            Shapes["T?"] = c => Of<T?>(c.Plain ? c.L : Text(c.L), c.V, false, c.Texts);
            Shapes["T? null"] = c => Of<T?>("null", null, false);
            Shapes["T? omitted"] = c => Of<T?>(null, null, false);
            Shapes["T?[]"] = c => Of(Text($"[{c.L}, null]"), new T?[] { c.V, null }, true, c.Texts);
            Shapes["List<T?>"] = c => Of(Text($"[null, {c.L}]"), new List<T?> { null, c.V }, true, c.Texts);
        }
    }

    public sealed class EngineTypeClassRow<T> : EngineTypeRow<T> where T : class
    {
        public EngineTypeClassRow(string? literal, Func<T> value, string[] texts, bool plain = false) : base(typeof(T).Name, literal, value, texts, plain)
        {
            Shapes["T?"] = c => OfNullable(c.Plain ? c.L : Text(c.L), c.V, c.Texts);
            Shapes["T? null"] = c => OfNullable<T>("null", null);
            Shapes["T? omitted"] = c => OfNullable<T>(null, null);
            Shapes["T?[]"] = c => Of(Text($"[{c.L}, null]"), new T?[] { c.V, null }, true, c.Texts);
            Shapes["List<T?>"] = c => Of(Text($"[null, {c.L}]"), new List<T?> { null, c.V }, true, c.Texts);
        }
    }

    /// <summary>Every type × shape of the matrix, and the scene objects and assets it names.</summary>
    public static class EngineTypeMatrix
    {
        static readonly List<EngineTypeRow> Rows = new List<EngineTypeRow>();
        static readonly List<UnityEngine.Object> Created = new List<UnityEngine.Object>();
        static readonly Dictionary<Type, UnityEngine.Object> Objects = new Dictionary<Type, UnityEngine.Object>();

        /// <summary>"Type: shape" of every cell of a type.</summary>
        public static IEnumerable<string> Cells(string type) => Rows.Single(r => r.Type == type).ShapeNames.Select(s => type + ": " + s);

        public static IEnumerable<string> Types => Rows.Select(r => r.Type);

        public static IEnumerable<string> KnownIssueNames => KnownIssues.Select(k => k.name);

        const string ReadOnlyInText = "the text of the result has members an argument may not set, so it is not accepted back";
        const string DeepText = "RQL writes a result a few levels deep: the keys of a nested curve are cut";
        const string InlineSkipsAdapter = "RQL writes an object member of a class without its type's adapter (Encoder.Inline)";

        // Cells that do not hold today, with the reason (EngineTypeBindingSuite.MatrixKnownIssue lists them as ignored).
        static readonly (string name, string reason)[] KnownIssues =
        {
            ("Rect: T", ReadOnlyInText),
            ("RectInt: T", ReadOnlyInText),
            ("Matrix4x4: T", ReadOnlyInText),
            ("AnimationCurve: T", ReadOnlyInText),
            ("AnimationCurve: T[][]", DeepText),
            ("AnimationCurve: List<List<T>>", DeepText),
            ("AnimationCurve: Dictionary<string, T>", DeepText),
            ("AnimationCurve: in a class", DeepText),
            ("AnimationCurve: in a struct", DeepText),
            ("Gradient: in a class", InlineSkipsAdapter),
        };

        public static string? KnownIssue(string name, bool inEditor) =>
            !inEditor && name.StartsWith("GameObjectRef:", StringComparison.Ordinal)
                ? "a GameObjectRef in a player is resolved by the GameObject lookup of the runtime, not by this layer"
                : KnownIssues.Where(k => k.name == name).Select(k => k.reason).FirstOrDefault();

        static void Struct<T>(string literal, T value, params string[] texts) where T : struct =>
            Rows.Add(new EngineTypeStructRow<T>(literal, () => value, texts));

        static void Control<T>(string literal, T value, params string[] texts) where T : struct =>
            Rows.Add(new EngineTypeStructRow<T>(literal, () => value, texts, plain: true));

        static void Class<T>(string literal, Func<T> value, params string[] texts) where T : class =>
            Rows.Add(new EngineTypeClassRow<T>(literal, value, texts));

        // A scene object reads as its $ref; an asset as its members (AnAssetResultHasItsRef), so its name is looked for.
        static void Obj<T>(params string[] texts) where T : UnityEngine.Object => Rows.Add(new EngineTypeClassRow<T>(null, () => (T)Objects[typeof(T)], texts));

        static EngineTypeMatrix()
        {
            Struct("[1, 2.5]", new Vector2(1, 2.5f), "(1, 2.5)");
            Struct("[1, 2.5, -3]", new Vector3(1, 2.5f, -3), "(1, 2.5, -3)");
            Struct("[1, 2.5, -3, 4]", new Vector4(1, 2.5f, -3, 4), "(1, 2.5, -3, 4)");
            Struct("[1, -2]", new Vector2Int(1, -2), "(1, -2)");
            Struct("[1, -2, 3]", new Vector3Int(1, -2, 3), "(1, -2, 3)");
            Struct("[0, 0.5, 0, 0.25]", new Quaternion(0, 0.5f, 0, 0.25f), "(0, 0.5, 0, 0.25)");
            Struct("[1, 0.5, 0, 0.25]", new Color(1, 0.5f, 0, 0.25f), "(1, 0.5, 0, 0.25)");
            Struct("{r: 255, g: 128, b: 1, a: 64}", new Color32(255, 128, 1, 64), "255", "128", "64");
            Struct("{x: 1, y: 2, width: 33, height: 44}", new Rect(1, 2, 33, 44), "33", "44");
            Struct("{x: 1, y: 2, width: 33, height: 44}", new RectInt(1, 2, 33, 44), "33", "44");
            Struct("{center: [1, 2, 3], size: [4, 6, 8]}", new Bounds(new Vector3(1, 2, 3), new Vector3(4, 6, 8)), "(1, 2, 3)", "(4, 6, 8)");
            Struct("{min: [1, 2, 3], size: [4, 5, 6]}", new BoundsInt(1, 2, 3, 4, 5, 6), "(1, 2, 3)", "(4, 5, 6)");
            Rows.Add(new EngineTypeStructRow<LayerMask>("32", () => new LayerMask { value = 32 }, new[] { "32" }));
            Struct("{m00: 2, m11: 3, m22: 4, m33: 1, m03: 55}", Scaled(), "55");
            Struct("{origin: [1, 2, 3], direction: [0, 1, 0]}", new Ray(new Vector3(1, 2, 3), Vector3.up), "(1, 2, 3)", "(0, 1, 0)");
            Class("{keys: [{time: 0, value: 1}, {time: 1, value: 33}]}", () => new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 33)), "33");
            Class("[[[1, 0, 0], 0], [[0, 0, 1], 1]]", TwoKeys, "(1, 0, 0, 1)", "(0, 0, 1, 1)");

            Obj<GameObject>();
            Obj<Transform>();
            Obj<RectTransform>();
            Obj<Rigidbody>();
            Obj<Collider>();
            Obj<BoxCollider>();
            Obj<Light>();
            Obj<Camera>();
            Obj<MeshRenderer>();
            Obj<RqlTestBehaviour>();
            Obj<UnityEngine.Object>();
            Obj<Material>("EngineTypeMaterial");
            Obj<Texture2D>("EngineTypeTexture");
            Obj<Mesh>("EngineTypeMesh");
            Obj<Sprite>("EngineTypeSprite");
            Obj<AudioClip>("EngineTypeClip");
            Obj<EngineTypeMatrixScriptable>("EngineTypeScriptable");
            // A GameObjectRef in a player resolves through another layer: the Editor's only.
            Class<AIGD.GameObjectRef>($"unity.find(\"{TargetName}\")", () => new AIGD.GameObjectRef((GameObject)Objects[typeof(GameObject)]), TargetName);

            Control("\"Run\"", EngineTypeMode.Run, "Run");
            Control("42", 42, "42");
            Control("1.5", 1.5f, "1.5");
            Control("true", true, "true");
            Rows.Add(new EngineTypeClassRow<string>("\"some text\"", () => "some text", new[] { "some text" }, plain: true));
        }

        public const string TargetName = "EngineTypeMatrixTarget";

        static Matrix4x4 Scaled()
        {
            var m = new Matrix4x4 { m00 = 2, m11 = 3, m22 = 4, m33 = 1, m03 = 55 };
            return m;
        }

        static Gradient TwoKeys()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.red, 0), new GradientColorKey(Color.blue, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return g;
        }

        public static EngineTypeShape Shape(string name, Func<object, string> refOf)
        {
            var at = name.IndexOf(": ", StringComparison.Ordinal);
            return Rows.Single(r => r.Type == name.Substring(0, at)).Shape(name.Substring(at + 2), refOf);
        }

        /// <summary>Make the scene objects and assets the object rows name.</summary>
        public static void CreateObjects()
        {
            T Keep<T>(T o) where T : UnityEngine.Object
            {
                Created.Add(o);
                Objects[typeof(T)] = o;
                return o;
            }
            var go = Keep(new GameObject(TargetName));
            Objects[typeof(Transform)] = go.transform;
            Objects[typeof(Rigidbody)] = go.AddComponent<Rigidbody>();
            Objects[typeof(BoxCollider)] = go.AddComponent<BoxCollider>();
            Objects[typeof(Collider)] = go.GetComponent<BoxCollider>();
            Objects[typeof(Light)] = go.AddComponent<Light>();
            Objects[typeof(Camera)] = go.AddComponent<Camera>();
            Objects[typeof(MeshRenderer)] = go.AddComponent<MeshRenderer>();
            Objects[typeof(RqlTestBehaviour)] = go.AddComponent<RqlTestBehaviour>();
            Objects[typeof(UnityEngine.Object)] = go;
            var ui = new GameObject("EngineTypeMatrixUi", typeof(RectTransform));
            Created.Add(ui);
            Objects[typeof(RectTransform)] = ui.GetComponent<RectTransform>();
            Keep(new Material(Shader.Find("Hidden/InternalErrorShader")) { name = "EngineTypeMaterial" });
            var texture = Keep(new Texture2D(4, 4) { name = "EngineTypeTexture" });
            Keep(new Mesh { name = "EngineTypeMesh" });
            Keep(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero)).name = "EngineTypeSprite";
            Keep(AudioClip.Create("EngineTypeClip", 16, 1, 8000, false));
            Keep(ScriptableObject.CreateInstance<EngineTypeMatrixScriptable>()).name = "EngineTypeScriptable";
        }

        public static void DestroyObjects(Action<UnityEngine.Object> destroy)
        {
            foreach (var o in Created)
                if (o != null) destroy(o);
            Created.Clear();
            Objects.Clear();
        }
    }
}
