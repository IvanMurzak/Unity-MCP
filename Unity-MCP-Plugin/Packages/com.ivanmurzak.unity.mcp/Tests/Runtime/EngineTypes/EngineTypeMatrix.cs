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
using System.Text.RegularExpressions;
using com.IvanMurzak.Unity.MCP.Runtime.Tests.Exotic;
using com.IvanMurzak.Unity.MCP.TestFiles;
using EngineTypesGame;
using UnityEngine;
using UnityEngine.Events;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    public class EngineTypeMatrixScriptable : ScriptableObject { public Vector3 at; }

    /// <summary>
    /// The one table: every type × shape × direction, what does not hold today and why, and the scene objects and assets it names.
    /// </summary>
    public static class EngineTypeMatrix
    {
        static readonly List<EngineTypeRow> Rows = new List<EngineTypeRow>();
        static readonly Dictionary<string, EngineTypeRow> ByType = new Dictionary<string, EngineTypeRow>();
        static readonly List<UnityEngine.Object> Created = new List<UnityEngine.Object>();
        static readonly Dictionary<string, UnityEngine.Object> Objects = new Dictionary<string, UnityEngine.Object>();

        /// <summary>How values of a type without value equality are compared.</summary>
        public static readonly Dictionary<Type, Func<object, object?>> Views = new Dictionary<Type, Func<object, object?>>();

        public static IEnumerable<string> Types => Rows.Select(r => r.Type);

        /// <summary>Set UNITY_MCP_ENGINE_TYPES_FULL=1 for every shape of every type (else the wide shapes are the representatives').</summary>
        public static readonly bool Full = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("UNITY_MCP_ENGINE_TYPES_FULL"));

        public static IEnumerable<string> Shapes(string type) => Row(type).ShapeNames(Full);

        public static EngineTypeShape Shape(string type, string shape, Func<object, string> refOf) => Row(type).Shape(shape, refOf);

        /// <summary>
        /// Whether a cell's tools have ReflectorNet's schemas, as programmers' tools do. Making them is most of the time, so the default
        /// run makes them for the bare type; never for Unity.Mathematics (4–5 s for one tool, the schema of every swizzle).
        /// </summary>
        public static bool BuildsSchemas(string type, string shape) => (Full || shape == "T") && !Row(type).Mathematics;

        static EngineTypeRow Row(string type) => ByType[type];

        // ------------------------------------------------------------ what does not hold

        public enum Why
        {
            /// <summary>By decision or by nature; the cell is not run.</summary>
            Unsupported,
            /// <summary>A bug: the cell is run and may fail. A rule that names types fails the full product when all its cells of a type hold.</summary>
            KnownIssue,
        }

        [Flags]
        public enum Where { Editor = 1, Runtime = 2, Both = 3, Il2cpp = 4 }

        public sealed class Rule
        {
            public readonly string Pattern;
            public readonly Why Why;
            public readonly string Reason;
            readonly Regex _regex;
            readonly Where _where;
            readonly bool _onlyObjects;
            readonly string[] _shows;

#if ENABLE_IL2CPP && !UNITY_EDITOR
            const Where Runtime = Where.Runtime | Where.Il2cpp;
#else
            const Where Runtime = Where.Runtime;
#endif

            public Rule(Why why, string pattern, string reason, Where where = Where.Both, bool onlyObjects = false, string shows = "")
            {
                Pattern = pattern;
                Why = why;
                Reason = reason;
                _where = where;
                _onlyObjects = onlyObjects;
                _shows = shows.Split('|');
                _regex = new Regex("^(" + string.Join("|", pattern.Split(';').Select(p => Regex.Escape(p.Trim()).Replace("\\*", ".*"))) + ")$");
            }

            /// <summary>Whether a failure is the one the rule is about (its text has a part of it); another one is a failure.</summary>
            public bool Explains(string failure) => !failure.StartsWith("console:", StringComparison.Ordinal) && !failure.StartsWith("threw", StringComparison.Ordinal) && _shows.Any(failure.Contains);

            /// <summary>The rule is about named types (not "*"): each must still have a failing cell.</summary>
            public bool NamesTypes => !Pattern.StartsWith("*", StringComparison.Ordinal) && (Runtime & Where.Il2cpp) == 0; // stripping hides members

            public bool Covers(string cell, bool inEditor) => (_where & (inEditor ? Where.Editor : Runtime)) != 0 && _regex.IsMatch(cell) && (!_onlyObjects || Row(cell.Substring(0, cell.IndexOf(": ", StringComparison.Ordinal))).IsObject);
        }

        /// <summary>The rule of a cell direction ("Type: shape: direction"); the first that covers it.</summary>
        public static Rule? RuleOf(string cell, bool inEditor) => Rules.FirstOrDefault(r => r.Covers(cell, inEditor));

        const string ReadOnlyText = "the text of the result has members an argument may not set, so it is not accepted back";
        const string Scenes = "a component or an asset inside a value reads as its members without its $ref, which is not accepted back";

        // "Type: shape: direction", ";" between patterns, * = anything; the directions are schema, arg, result and back.
        public static readonly Rule[] Rules =
        {
            new Rule(Why.Unsupported, "WriteOnly: *: back", "a write-only member is not in the text"),
            new Rule(Why.Unsupported, "ThrowingGetter: *: back", "the text has the error in place of the member"),
            new Rule(Why.Unsupported, string.Join(";", new[] { "Dictionary*", "in a *", "*property", "constructor parameter", "struct in*", "class in*", "Wrapper*", "KeyValue*", "(int, T)", "Tuple*" }
                .SelectMany(shape => new[] { $"EngineTypeMatrixScriptable: {shape}: back", $"ExoticAssetA: {shape}: back" })), "in the Editor the members of a data asset are the literal of a new one", Where.Editor),
            new Rule(Why.Unsupported, string.Join(";", new[] { "NativeArray<int>", "IntPtr", "Action", "Func<int, string>" }.SelectMany(t => new[] { "in a *", "*property", "constructor parameter", "struct in*", "class in*", "Wrapper*", "KeyValue*", "(int, T)", "Tuple*", "interface member" }
                .Select(shape => $"{t}: {shape}: result"))), "members of native memory, pointer and delegate types do not exist for RQL"),
            new Rule(Why.Unsupported, "Scene (of an object): *: back", "a Scene's text is not a literal of it"),
            new Rule(Why.Unsupported, "GUIStyle: objects", "reading a GUIStyle makes Unity load its default skin"),
            new Rule(Why.KnownIssue, "*: class in a class in a class: result;*: class in a class in a class: back;*: Wrapper<List<Wrapper<T>>>: result;*: Wrapper<List<Wrapper<T>>>: back",
                "RQL writes a result a few levels deep: the rest is …, or an object's handle or members without its $ref", shows: "…|@|no |round trip"),
            new Rule(Why.KnownIssue, "*: ValueTask<T>: result", "ReflectorNet awaits Task, Task<T> and ValueTask, not ValueTask<T>: the agent reads the state of the task", shows: "IsCompleted"),
            new Rule(Why.KnownIssue, string.Join(";", new[] { "MinMaxCurve", "MinMaxGradient", "Burst", "ContactPoint", "RaycastHit" }.SelectMany(t => new[] { t + ": *: arg", t + ": *: result", t + ": *: back" })),
                "IL2CPP strips engine members only reflection reaches (the package's link.xml keeps CoreModule values; a game keeps more in its own)", Where.Il2cpp),
            new Rule(Why.KnownIssue, "Rect: *: back;RectInt: *: back;Plane: *: back;RangeInt: *: back;Pose: *: back;Resolution: *: back;RaycastHit: *: back;ContactPoint: *: back;Burst: *: back;RectOffset: *: back;WWWForm: *: back;ReadOnlyMember: *: back;RqlMarked: *: back", ReadOnlyText + " (a default of Burst fails its own setter)", shows: "read-only|…|error|must be greater"),
            new Rule(Why.KnownIssue, "AnimationCurve: *: result;AnimationCurve: *: back;Gradient: *: result;Gradient: *: back", "RQL writes a nested curve or gradient a few levels deep, its length is read-only, and an object member skips the adapter of its type (Encoder.Inline)", shows: "…|read-only"),
            new Rule(Why.KnownIssue, "PropertyName: *: arg;PropertyName: *: result;PropertyName: *: back", "a PropertyName has no members: it reads as {} and takes no text", shows: "expected PropertyName|no health|round trip|invalid key"),
            new Rule(Why.KnownIssue, "Guid: *: back;Hash128: *: back;[JsonConverter]: *: back;GameObjectRef: *: back", "text inside a value is written without quotes (a Guid, a hash, a path, a converter's text), which reads as an expression; a whole GameObjectRef then passes as a path", shows: "invalid number|value is missing|unexpected|the method received GameObjectRef"),
            new Rule(Why.KnownIssue, "abstract Animal: *: back;interface IAnimal: *: back;Zoo: *: back", "the text of an abstract type's value has no $type", shows: "is abstract|@"),
            new Rule(Why.KnownIssue, "GUIStyle: *: back;Wrapper<Wrapper<Wrapper<int>>>: *: result;Wrapper<Wrapper<Wrapper<int>>>: *: back;Zoo: *: result", "RQL writes a result a few levels deep: the rest is a session handle or …", shows: "@|…|read-only|expected Texture2D[]"),
            new Rule(Why.KnownIssue, string.Join(";", new[] { "Dictionary<string, List<T>>", "struct in a struct", "interface member" }.SelectMany(shape => new[] { $"mathematics.quaternion: {shape}: result", $"mathematics.quaternion: {shape}: back" })),
                "RQL writes a result a few levels deep, and the adapters of Unity.Mathematics are the Editor's only", Where.Runtime, shows: "…"),
            new Rule(Why.KnownIssue, "*: Dictionary*: back;*: in a *: back;*: property: back;*: init property: back;*: constructor parameter: back;*: struct in a struct: back;*: KeyValuePair<string, T>: back;*: (int, T): back;*: Tuple<int, T>: back;*: Dictionary<string, List<T>>: result;*: struct in a struct: result;*: object member: result;*: interface member: result", Scenes, onlyObjects: true, shows: "round trip|Give"),
        };

        // ------------------------------------------------------------ the rows

        static void Add<T>(EngineTypeRow<T> row, EngineTypeTraits<T> traits, bool wide)
        {
            row.Wide = wide;
            row.IsObject = typeof(UnityEngine.Object).IsAssignableFrom(typeof(T));
            row.Mathematics = typeof(T).Namespace == "Unity.Mathematics";
            Rows.Add(row);
            ByType.Add(row.Type, row);
            if (traits.View != null) Views[typeof(T)] = o => traits.View((T)o);
        }

        static string[] Split(string? texts) => texts == null ? Array.Empty<string>() : texts.Split(new[] { " && " }, StringSplitOptions.None);

        static EngineTypeTraits<T> Traits<T>(string? literal, Func<T> value, string? texts, string? name, string? refuse, Func<T>? give, Func<T, object?>? view, string? key, bool plain, string[]? forms = null) =>
            new EngineTypeTraits<T>
            {
                Name = name ?? typeof(T).Name, Literal = literal, Value = value, Texts = Split(texts), Refuse = refuse, Give = give, View = view, Key = key, Plain = plain,
                Forms = forms ?? Array.Empty<string>(),
            };

        static void Val<T>(string literal, T value, string? texts = null, string? name = null, string? refuse = null, Func<T>? give = null,
            Func<T, object?>? view = null, string? key = null, bool plain = false, bool wide = false, Func<T>? made = null) where T : struct
        {
            var traits = Traits(literal, made ?? (() => value), texts, name, refuse, give, view, key, plain);
            Add(new EngineTypeStructRow<T>(traits), traits, wide);
        }

        static void Ref<T>(string literal, Func<T> value, string? texts = null, string? name = null, string? refuse = null, Func<T>? give = null,
            Func<T, object?>? view = null, string? key = null, bool plain = false, bool wide = false) where T : class
        {
            var traits = Traits(literal, value, texts, name, refuse, give, view, key, plain);
            Add(new EngineTypeClassRow<T>(traits), traits, wide);
        }

        // A value no argument makes: the literal is refused, the engine's own is only returned.
        static void Only<T>(string literal, string refuse, Func<T> give, string? texts = null, string? name = null) where T : class =>
            Ref(literal, () => null!, texts, name, refuse, give, v => null);

        // A scene object reads as its $ref; an asset as its members (AnAssetResultHasItsRef), so its name is looked for.
        static void Obj<T>(string? texts = null, string? name = null, string? find = null, bool wide = false, string? refuse = null) where T : UnityEngine.Object
        {
            var key = name ?? typeof(T).Name;
            var forms = find == null ? null : new[] { $"unity.find(\"{find}\")", $"unity.find(\"{ParentName}/{find}\")" };
            var traits = Traits(null, () => (T)Objects[key], texts, name, refuse, null, null, null, false, forms);
            Add(new EngineTypeClassRow<T>(traits), traits, wide);
        }

        const string ParentName = "EngineTypeMatrixParent";
        const string TargetName = "EngineTypeMatrixTarget";
        const string InactiveName = "EngineTypeMatrixInactive";
        const string KeptName = "EngineTypeMatrixKept";
        const string UiName = "EngineTypeMatrixUi";

        static EngineTypeMatrix()
        {
            Structs();
            EngineClasses();
            SceneObjects();
            Assets();
            UserTypes();
            Controls();
        }

        static void Structs()
        {
            Val("[1, 2.5]", new Vector2(1, 2.5f), "(1, 2.5)");
            Val("[1, 2.5, -3]", new Vector3(1, 2.5f, -3), "(1, 2.5, -3)", wide: true);
            Val("[1, 2.5, -3, 4]", new Vector4(1, 2.5f, -3, 4), "(1, 2.5, -3, 4)");
            Val("[1, -2]", new Vector2Int(1, -2), "(1, -2)");
            Val("[1, -2, 3]", new Vector3Int(1, -2, 3), "(1, -2, 3)");
            Val("[0, 0.5, 0, 0.25]", new Quaternion(0, 0.5f, 0, 0.25f), "(0, 0.5, 0, 0.25)");
            Val("[1, 0.5, 0, 0.25]", new Color(1, 0.5f, 0, 0.25f), "(1, 0.5, 0, 0.25)");
            Val("{r: 255, g: 128, b: 1, a: 64}", new Color32(255, 128, 1, 64), "255 && 128 && 64");
            Val("{x: 1, y: 2, width: 33, height: 44}", new Rect(1, 2, 33, 44), "33 && 44", wide: true);
            Val("{x: 1, y: 2, width: 33, height: 44}", new RectInt(1, 2, 33, 44), "33 && 44");
            Val("{center: [1, 2, 3], size: [4, 6, 8]}", new Bounds(new Vector3(1, 2, 3), new Vector3(4, 6, 8)), "(1, 2, 3) && (4, 6, 8)");
            Val("{min: [1, 2, 3], size: [4, 5, 6]}", new BoundsInt(1, 2, 3, 4, 5, 6), "(1, 2, 3) && (4, 5, 6)");
            Val("32", new LayerMask { value = 32 }, "32");
            Val("{m00: 2, m11: 3, m22: 4, m33: 1, m03: 55}", new Matrix4x4 { m00 = 2, m11 = 3, m22 = 4, m33 = 1, m03 = 55 }, "55");
            Val("{origin: [1, 2, 3], direction: [0, 1, 0]}", new Ray(new Vector3(1, 2, 3), Vector3.up), "(1, 2, 3) && (0, 1, 0)");
            Val("{normal: [0, 1, 0], distance: 33}", new Plane(Vector3.up, 33), "(0, 1, 0) && 33");
            Val("{start: 2, length: 55}", new RangeInt(2, 55), "2 && 55");
            Val("{time: 0.5, value: 33, inTangent: 1, outTangent: 2}", new Keyframe(0.5f, 33, 1, 2), "0.5 && 33");
            Val("{color: [1, 0, 0, 1], time: 0.25}", new GradientColorKey(Color.red, 0.25f), "(1, 0, 0, 1) && 0.25");
            Val("{position: [1, 2, 3], rotation: [0, 0, 0, 1]}", new Pose(new Vector3(1, 2, 3), Quaternion.identity), "(1, 2, 3) && (0, 0, 0, 1)");
            Val("\"0123456789abcdef0123456789abcdef\"", Hash128.Parse("0123456789abcdef0123456789abcdef"), "0123456789abcdef");
            Val("{width: 33, height: 44}", new Resolution { width = 33, height = 44 }, "33 && 44");
            Val("\"health\"", new PropertyName("health"), "health");
            Val("{point: [1, 2, 3], distance: 44}", new RaycastHit { point = new Vector3(1, 2, 3), distance = 44 }, "(1, 2, 3) && 44");
            Val("{}", default(ContactPoint), "separation", name: "ContactPoint");
            Val("{name: \"x\"}", default(UnityEngine.SceneManagement.Scene), texts: "isLoaded:true && " + ParentName, refuse: "engine object", give: UnityEngine.SceneManagement.SceneManager.GetActiveScene);
            Val($"unity.find(\"{ParentName}\").scene", default(UnityEngine.SceneManagement.Scene), "isLoaded:true", name: "Scene (of an object)", made: () => Objects[nameof(GameObject)] is GameObject go ? go.scene : default);
            Val("{mode: \"Constant\", constant: 33}", new ParticleSystem.MinMaxCurve(33), "33", view: c => (c.mode, c.constant));
            Val("{mode: \"Color\", color: [1, 0, 0, 1]}", new ParticleSystem.MinMaxGradient(Color.red), "(1, 0, 0, 1)", view: g => (g.mode, g.color));
            Val("{time: 33, count: {constant: 44}}", new ParticleSystem.Burst(33, 44), "33 && 44", view: b => (b.time, b.count.constant));
            // Handles: only the engine's own reach a particle system.
            Val("{duration: 5}", default(ParticleSystem.MainModule), name: "ParticleSystem.MainModule", texts: "duration:5", refuse: "MainModule", give: () => Particles.main, view: v => null);
            Val("{enabled: true}", default(ParticleSystem.EmissionModule), name: "ParticleSystem.EmissionModule", texts: "rateOverTime", refuse: "EmissionModule", give: () => Particles.emission, view: v => null);
            Val("{radius: 5}", default(ParticleSystem.ShapeModule), name: "ParticleSystem.ShapeModule", texts: "shapeType:Cone", refuse: "ShapeModule", give: () => Particles.shape, view: v => null);
            Val("[1, 2]", default(global::Unity.Collections.NativeArray<int>), name: "NativeArray<int>", texts: "33", refuse: "", give: () => _native, view: v => null);
#if UNITY_6000_5_OR_NEWER
            Val("12345", com.IvanMurzak.Unity.MCP.Runtime.Utils.EntityIdUtils.FromNumber(12345), EntityId.ToULong(com.IvanMurzak.Unity.MCP.Runtime.Utils.EntityIdUtils.FromNumber(12345)).ToString());
#endif
#if UNITY_MCP_TESTS_MATHEMATICS
            Val("{x: 1, y: 2.5, z: -3}", new global::Unity.Mathematics.float3(1, 2.5f, -3), "2.5 && -3");
            Val("{x: 1, y: 2, z: 33}", new global::Unity.Mathematics.int3(1, 2, 33), "33");
            Val("{value: {x: 0, y: 0.5, z: 0, w: 0.25}}", new global::Unity.Mathematics.quaternion(0, 0.5f, 0, 0.25f), "0.5 && 0.25", name: "mathematics.quaternion");
#endif
        }

        static ParticleSystem Particles => (ParticleSystem)Objects[nameof(ParticleSystem)];

        static global::Unity.Collections.NativeArray<int> _native;

        static void EngineClasses()
        {
            Ref("{keys: [{time: 0, value: 1}, {time: 1, value: 33}]}", () => new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 33)), "33");
            Ref("[[[1, 0, 0], 0], [[0, 0, 1], 1]]", TwoKeys, "(1, 0, 0, 1) && (0, 0, 1, 1)");
            Ref("{text: \"a label\", tooltip: \"a tip\"}", () => new GUIContent("a label", "a tip"), "a label && a tip", view: c => (c.text, c.tooltip));
            Ref("{fontSize: 33}", () => new GUIStyle { fontSize = 33 }, "33", view: s => s.fontSize);
            Ref("{left: 1, right: 2, top: 33, bottom: 44}", () => new RectOffset(1, 2, 33, 44), "33 && 44", view: r => (r.left, r.right, r.top, r.bottom));
            Ref("{}", () => new UnityEvent(), view: e => e.GetPersistentEventCount());
            Ref("{}", () => new WWWForm(), "headers", view: f => f.data.Length);
            Only<WaitForSeconds>("{seconds: 2}", "only C# code creates one", () => new WaitForSeconds(2));
            Only<Coroutine>("{}", "only C# code creates one", () => Behaviour.StartCoroutine(Wait()));
            Only<AsyncOperation>("{}", "only C# code creates one", () => Resources.LoadAsync("no such asset"), "isDone");
            Ref($"unity.find(\"{TargetName}\")", () => new AIGD.GameObjectRef((GameObject)Objects[nameof(GameObject)]), TargetName, view: r => r.ToString());
#if UNITY_EDITOR
            Only<UnityEditor.SerializedObject>("{}", "SerializedObject", () => new UnityEditor.SerializedObject(Behaviour), "targetObject");
#endif
        }

        static ExoticBehaviour Behaviour => (ExoticBehaviour)Objects[nameof(ExoticBehaviour)];

        static System.Collections.IEnumerator Wait() { yield return null; }

        static void SceneObjects()
        {
            Obj<GameObject>(find: TargetName, wide: true);
            Obj<Transform>(find: TargetName, wide: true);
            Obj<RectTransform>();
            Obj<Rigidbody>(find: TargetName);
            Obj<Collider>(find: TargetName);
            Obj<BoxCollider>(find: TargetName);
            Obj<Light>(find: TargetName);
            Obj<Camera>(find: TargetName);
            Obj<Renderer>(find: TargetName);
            Obj<MeshRenderer>(find: TargetName);
            Obj<MeshFilter>(find: TargetName);
            Obj<AudioSource>(find: TargetName);
            Obj<Animator>(find: TargetName);
            Obj<Animation>();
            Obj<ParticleSystem>();
            Obj<Canvas>();
            Obj<CanvasGroup>();
            Obj<Component>(find: TargetName);
            Obj<Behaviour>(find: TargetName);
            Obj<RqlTestBehaviour>(find: TargetName);
            Obj<ExoticBehaviour>(find: TargetName);
            Obj<UnityEngine.Object>(find: TargetName);
            Obj<GameObject>(name: "GameObject (inactive)", find: InactiveName);
            Obj<GameObject>(name: "GameObject (DontDestroyOnLoad)");
            Obj<GameObject>("null", name: "GameObject (destroyed)", refuse: "does not resolve to a live object");
            Obj<Transform>("null", name: "Transform (destroyed)", refuse: "does not resolve to a live object");
#if UNITY_MCP_TESTS_UGUI
            Obj<UnityEngine.UI.Image>();
            Obj<UnityEngine.UI.Button>();
#endif
        }

        static void Assets()
        {
            Obj<Material>("EngineTypeMaterial");
            Obj<Shader>("Hidden/InternalErrorShader");
            Obj<Texture2D>("EngineTypeTexture");
            Obj<Texture>("EngineTypeTexture");
            Obj<RenderTexture>("EngineTypeRender");
            Obj<Mesh>("EngineTypeMesh");
            Obj<Sprite>("EngineTypeSprite");
            Obj<AudioClip>("EngineTypeClip");
            Obj<AnimationClip>("EngineTypeAnimation");
            Obj<TextAsset>("the text of the asset");
            Obj<EngineTypeMatrixScriptable>("EngineTypeScriptable");
            Obj<ExoticAsset>("EngineTypeAssetA");
            Obj<ExoticAssetA>("EngineTypeAssetA", wide: true);
        }

        static void UserTypes()
        {
            Ref("{V: 5}", () => new WriteOnly { V = 5 }, view: v => v.Seen());
            Ref("{Name: 33}", () => new ReadOnlyMember { Name = 33 }, "33 && 7", view: v => (v.Name, v.Fixed));
            Ref("{Good: 33}", () => new ThrowingGetter { Good = 33 }, "33 && getter-threw", view: v => v.Good);
            Only("{Bad: 1}", "the setter threw", () => new ThrowingSetter(), "Bad:0");
            Only("{}", "the constructor threw", () => new ThrowingCtor(33), "33");
            Only("{V: 1}", "PrivateCtor", () => PrivateCtor.Make(33), "33");
            Ref("{Number: 33}", () => new NativeHandle { Number = 33 }, "33", view: v => (v.Number, v.Handle));
            Val("5", default(IntPtr), texts: "33", refuse: "IntPtr", give: () => new IntPtr(33), view: v => null);
            Ref("{Label: \"a\", Next: {Label: \"b\"}}", () => new Node { Label = "a", Next = new Node { Label = "b" } }, "a && b", view: v => (v.Label, v.Next?.Label));
            Ref("{Label: \"a\"}", () => new Node { Label = "a" }, "first && second", name: "Node (cycle)", give: Node.Cycle, view: v => (v.Label, v.Next?.Label));
            Ref("{Size: 33}", () => new Pile { Size = 33 }, "33", view: v => v.Size);
            Ref("{Start: 33}", () => new EndlessPile { Start = 33 }, "33", view: v => v.Start);
            Only("[1, 2]", "cannot construct Endless", () => Endless.From(33), "33");
            Only<Action>("{}", "Action", () => Delegates.Run, "Run");
            Only<Func<int, string>>("{}", "Func", () => Delegates.Text, "Text", name: "Func<int, string>");
            Ref("{V: 33}", () => new WithEvent { V = 33 }, "33", view: v => v.V);
            Ref("{\"$type\": \"ExoticDog\", Age: 33, Bark: \"woof\"}", () => new ExoticDog { Age = 33, Bark = "woof" }, "33 && woof", name: "abstract Animal", view: (Animal v) => (v.GetType(), v.Age, (v as ExoticDog)?.Bark), wide: true);
            Ref<IAnimal>("{\"$type\": \"ExoticDog\", Age: 33, Bark: \"woof\"}", () => new ExoticDog { Age = 33, Bark = "woof" }, "33 && woof", name: "interface IAnimal", view: v => (v.GetType(), v.Age, (v as ExoticDog)?.Bark));
            Ref("{Value: \"text\", Kept: 33}", () => new Shadowing { Value = "text", Kept = 33 }, "text && 33", view: v => (v.Value, ((ShadowBase)v).Value, v.Kept));
            Ref("{Count: 33, At: [1, 2, 3]}", () => new PlainRecord(33, new Vector3(1, 2, 3)), "33 && (1, 2, 3)", wide: true);
            Val("{X: 33, Y: 44}", new ReadonlyPoint(33, 44), "33 && 44", view: p => (p.X, p.Y));
            Val("{Item1: 33, Item2: \"b\"}", (33, "b"), "33 && b", name: "(int, string)");
            Ref("{Item1: 33, Item2: \"b\"}", () => Tuple.Create(33, "b"), "33 && b", name: "Tuple<int, string>");
            Val("{Key: 33, Value: \"b\"}", new KeyValuePair<int, string>(33, "b"), "33 && b", name: "KeyValuePair<int, string>");
            Val("\"Fire, Wind\"", Elements.Fire | Elements.Wind, "Fire && Wind", plain: true, key: "Fire, Wind");
            Ref("{Shown: 33, OutOfInspector: 3}", () => new SerializedData { Shown = 33, OutOfInspector = 3 }, "33", view: d => (d.Shown, d.Transient, d.OutOfInspector, d.Hidden()));
            Ref("{Shown: 33, Transient: 2}", () => null!, refuse: "Transient", give: () => new SerializedData { Shown = 33, Transient = 2 }, name: "SerializedData ([NonSerialized])", texts: "33");
            Ref("{V: 33}", () => new ObsoleteMember { V = 33 }, "33", view: o => o.V);
            Ref("{Animals: [{\"$type\": \"ExoticDog\", Age: 33}, {\"$type\": \"ExoticCat\", Purrs: true}]}",
                () => new Zoo { Animals = { new ExoticDog { Age = 33 }, new ExoticCat { Purrs = true } } }, "33 && true", view: z => string.Join(",", z.Animals.Select(a => a.GetType().Name + a.Age + (a as ExoticCat)?.Purrs)));
            Ref("{V: 33}", () => new RqlMarked { V = 33 }, "33 && 22", view: m => (m.V, m.Ignored, m.Locked));
            Ref("{V: 1, Ignored: 2}", () => null!, refuse: "Ignored", give: () => new RqlMarked { V = 33 }, name: "RqlMarked (ignored member)", view: m => (m.V, m.Ignored, m.Locked), texts: "33");
            Ref("{V: 1, Locked: 2}", () => null!, refuse: "read-only", give: () => new RqlMarked { V = 33 }, name: "RqlMarked (read-only member)", view: m => (m.V, m.Ignored, m.Locked), texts: "33");
            Ref("{V: 1, Secret: 2}", () => null!, refuse: "Secret", give: () => new JsonMarked { V = 33 }, name: "[JsonIgnore]", view: m => (m.V, m.Secret), texts: "33");
            Ref("\"red-1\"", () => new Code("red-1"), "red-1", name: "[JsonConverter]", key: "red-1");
            Ref("{Value: {Value: {Value: 33}}}", () => Boxes(33), "33", name: "Wrapper<Wrapper<Wrapper<int>>>");
            Val("\"C4\"", new BoardCell(2, 3), "C4", wide: true);
        }

        static PropertyBox<PropertyBox<PropertyBox<int>>> Boxes(int value) =>
            new PropertyBox<PropertyBox<PropertyBox<int>>> { Value = new PropertyBox<PropertyBox<int>> { Value = new PropertyBox<int> { Value = value } } };

        static void Controls()
        {
            Val("\"Run\"", EngineTypeMode.Run, "Run", plain: true, key: "Run");
            Val("42", 42, "42", plain: true, key: "42", wide: true);
            Val("1.5", 1.5f, "1.5", plain: true, key: "1.5");
            Val("true", true, "true", plain: true);
            Val("\"c\"", 'c', "c", plain: true);
            Val("9007199254740993", 9007199254740993, "9007199254740993", plain: true, key: "9007199254740993");
            Val("\"2026-11-29T10:20:30Z\"", new DateTime(2026, 11, 29, 10, 20, 30, DateTimeKind.Utc), "2026-11-29T10:20:30", key: "2026-11-29T10:20:30Z");
            Val("\"01234567-89ab-cdef-0123-456789abcdef\"", new Guid("01234567-89ab-cdef-0123-456789abcdef"), "01234567-89ab-cdef", key: "01234567-89ab-cdef-0123-456789abcdef");
            Ref("\"some text\"", () => "some text", "some text", plain: true, key: "some text", wide: true);
        }

        static Gradient TwoKeys()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.red, 0), new GradientColorKey(Color.blue, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return g;
        }

        // ------------------------------------------------------------ the objects

        /// <summary>Make the scene objects and assets the object rows name.</summary>
        public static void CreateObjects()
        {
            T Keep<T>(T o, string? name = null) where T : UnityEngine.Object
            {
                if (name != null) o.name = name;
                Created.Add(o);
                return o;
            }
            void Is<T>(T o, string? key = null) where T : UnityEngine.Object => Objects[key ?? typeof(T).Name] = o;
            var parent = Keep(new GameObject(ParentName));
            GameObject Child(string name, params Type[] components)
            {
                var child = new GameObject(name, components);
                child.transform.SetParent(parent.transform, false);
                return child;
            }

            var go = Child(TargetName);
            Is(go);
            Is(go.transform);
            Is(go.AddComponent<Rigidbody>());
            var box = go.AddComponent<BoxCollider>();
            Is(box);
            Is<Collider>(box);
            Is(go.AddComponent<Light>());
            Is(go.AddComponent<Camera>());
            var renderer = go.AddComponent<MeshRenderer>();
            Is(renderer);
            Is<Renderer>(renderer);
            Is(go.AddComponent<MeshFilter>());
            Is(go.AddComponent<AudioSource>());
            Is(go.AddComponent<Animator>());
            Is(go.AddComponent<RqlTestBehaviour>());
            Is(go.AddComponent<ExoticBehaviour>());
            Is<UnityEngine.Object>(go);
            Is<Component>(go.transform);
            Is<Behaviour>(go.GetComponent<Light>());
            Is(Child("EngineTypeMatrixAnimation").AddComponent<Animation>());
            Is(Child("EngineTypeMatrixParticles").AddComponent<ParticleSystem>());
            var ui = Child(UiName, typeof(RectTransform));
            Is(ui.GetComponent<RectTransform>());
            Is(ui.AddComponent<Canvas>());
            Is(ui.AddComponent<CanvasGroup>());
#if UNITY_MCP_TESTS_UGUI
            Is(ui.AddComponent<UnityEngine.UI.Image>());
            Is(ui.AddComponent<UnityEngine.UI.Button>());
#endif
            var inactive = Child(InactiveName);
            inactive.SetActive(false);
            Is(inactive, "GameObject (inactive)");
            var kept = Keep(new GameObject(KeptName));
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(kept);
            Is(kept, "GameObject (DontDestroyOnLoad)");
            var dead = new GameObject("EngineTypeMatrixDead");
            Is(dead, "GameObject (destroyed)");
            Is(dead.transform, "Transform (destroyed)");
            UnityEngine.Object.DestroyImmediate(dead);

            Is(Keep(new Material(Shader.Find("Hidden/InternalErrorShader")), "EngineTypeMaterial"));
            Is(Shader.Find("Hidden/InternalErrorShader"));
            var texture = Keep(new Texture2D(4, 4), "EngineTypeTexture");
            Is(texture);
            Is<Texture>(texture);
            Is(Keep(new RenderTexture(4, 4, 0), "EngineTypeRender"));
            Is(Keep(new Mesh(), "EngineTypeMesh"));
            Is(Keep(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero), "EngineTypeSprite"));
            Is(Keep(AudioClip.Create("EngineTypeClip", 16, 1, 8000, false)));
            Is(Keep(new AnimationClip(), "EngineTypeAnimation"));
            Is(Keep(new TextAsset("the text of the asset"), "EngineTypeText"));
            Is(Keep(ScriptableObject.CreateInstance<EngineTypeMatrixScriptable>(), "EngineTypeScriptable"));
            var asset = Keep(ScriptableObject.CreateInstance<ExoticAssetA>(), "EngineTypeAssetA");
            Is(asset);
            Is<ExoticAsset>(asset);
            _native = new global::Unity.Collections.NativeArray<int>(new[] { 33, 44 }, global::Unity.Collections.Allocator.Persistent);
        }

        public static void DestroyObjects(Action<UnityEngine.Object> destroy)
        {
            foreach (var o in Created)
                if (o != null) destroy(o);
            Created.Clear();
            Objects.Clear();
            if (_native.IsCreated) _native.Dispose();
        }
    }
}
