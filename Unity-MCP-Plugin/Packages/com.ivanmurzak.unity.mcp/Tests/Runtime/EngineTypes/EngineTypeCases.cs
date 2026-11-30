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
using System.Text.Json;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>One call of a method of <see cref="EngineTypeTools"/>: its raw JSON arguments and what must happen.</summary>
    public sealed class EngineTypeCase
    {
        public readonly string Name;
        public readonly string Tool;
        public readonly string Json;
        /// <summary>The exact value the method receives; null = the call must be refused.</summary>
        public readonly Func<object?>? Expected;
        /// <summary>For a refused call: what the error text contains.</summary>
        public readonly string[] Error;
        /// <summary>Why the case does not hold today; the test is ignored with it.</summary>
        public readonly string? KnownIssue;

        public EngineTypeCase(string name, string tool, string json, Func<object?>? expected, string[] error, string? knownIssue)
        {
            Name = name;
            Tool = tool;
            Json = json;
            Expected = expected;
            Error = error;
            KnownIssue = knownIssue;
        }

        public override string ToString() => Name;
    }

    /// <summary>
    /// Every way an agent gives an engine value to a programmer's tool: bare parameters, collections, defaults, mixes, custom
    /// types, and wrong values. Each accepted form is given as RQL text (a JSON string) and, where it is JSON, as raw JSON.
    /// </summary>
    public static class EngineTypeCases
    {
        public const string TargetName = "EngineTypeTarget";

        // Cases that do not hold today, by the start of their name, with the reason (the test is ignored with it).
        static readonly (string name, string reason)[] KnownIssues =
        {
            ("Vector3 wrong: omitted", "ReflectorNet fills an omitted required struct parameter with its default; the binding is not asked (older than 1.16.0)"),
            ("Vector3 wrong: missing member", "RQL leaves the members an object literal does not name at their default (older than 1.16.0)"),
            ("Vector3 wrong: empty object", "RQL leaves the members an object literal does not name at their default (older than 1.16.0)"),
            ("Vector3Int wrong: missing member", "RQL leaves the members an object literal does not name at their default (older than 1.16.0)"),
            ("Rect wrong: missing member", "RQL leaves the members an object literal does not name at their default (older than 1.16.0)"),
            ("Scene wrong: object", "a Scene literal becomes an invalid Scene instead of being refused (older than 1.16.0)"),
        };

        static string? KnownIssue(string name) => KnownIssues.Where(k => name.StartsWith(k.name, StringComparison.Ordinal)).Select(k => k.reason).FirstOrDefault();

        static readonly Dictionary<string, EngineTypeCase> _all = new Dictionary<string, EngineTypeCase>(StringComparer.Ordinal);

        public static IEnumerable<string> Names => _all.Keys;

        public static EngineTypeCase Get(string name) => _all[name];

        static EngineTypeCases()
        {
            WithAdapter();
            WithoutAdapter();
            Collections();
            CustomTypes();
            Wrong();
        }

        // ------------------------------------------------------------ helpers

        static string Text(string text) => JsonSerializer.Serialize(text);

        // {"value": <json>}
        static string Value(string json) => "{\"value\": " + json + "}";

        static void Add(string name, string tool, string json, Func<object?>? expected, string[] error) =>
            _all.Add(name, new EngineTypeCase(name, "Take" + tool, json, expected, error, KnownIssue(name)));

        static void Takes(string name, string tool, string json, Func<object?> expected) =>
            Add(name, tool, json, expected, Array.Empty<string>());

        // The form as RQL text (a JSON string) and, when it is JSON, as raw JSON.
        static void Forms(string type, Func<object?> expected, params string[] forms)
        {
            foreach (var form in forms)
            {
                Takes($"{type} text {form}", type, Value(Text(form)), expected);
                if (IsJson(form)) Takes($"{type} json {form}", type, Value(form), expected);
            }
        }

        static bool IsJson(string form)
        {
            try { JsonDocument.Parse(form).Dispose(); return true; }
            catch (JsonException) { return false; }
        }

        // A refused value: the error names the parameter and has every part of error.
        static void Refuses(string tool, string what, string json, params string[] error) => RefusesArgs(tool, what, Value(json), error);

        static void RefusesArgs(string tool, string what, string args, params string[] error) =>
            Add($"{tool} wrong: {what}", tool, args, null, error.Prepend("'value'").ToArray());

        static GameObject Target => GameObject.Find(TargetName);

        static Gradient TwoKeys()
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.red, 0), new GradientColorKey(Color.blue, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return g;
        }

        // ------------------------------------------------------------ cases

        static void WithAdapter()
        {
            Forms("Vector2", () => new Vector2(1, -2.5f), "[1, -2.5]", "{\"x\": 1, \"y\": -2.5}", "{x: 1, y: -2.5}", "(1, -2.5)", "\"(1, -2.5)\"");
            Forms("Vector3", () => new Vector3(1, -2.5f, 3e-3f), "[1, -2.5, 0.003]", "{\"x\": 1, \"y\": -2.5, \"z\": 0.003}", "{x: 1, y: -2.5, z: 0.003}", "(1, -2.5, 0.003)", "\"(1, -2.5, 0.003)\"");
            Forms("Vector4", () => new Vector4(1, -2.5f, 3, 4), "[1, -2.5, 3, 4]", "{\"x\": 1, \"y\": -2.5, \"z\": 3, \"w\": 4}", "(1, -2.5, 3, 4)", "\"(1, -2.5, 3, 4)\"");
            Forms("Vector2Int", () => new Vector2Int(1, -2), "[1, -2]", "{\"x\": 1, \"y\": -2}", "(1, -2)", "\"(1, -2)\"");
            Forms("Vector3Int", () => new Vector3Int(1, -2, 3), "[1, -2, 3]", "{\"x\": 1, \"y\": -2, \"z\": 3}", "(1, -2, 3)", "\"(1, -2, 3)\"");
            Forms("Quaternion", () => new Quaternion(0, 0.5f, 0, 0.5f), "[0, 0.5, 0, 0.5]", "{\"x\": 0, \"y\": 0.5, \"z\": 0, \"w\": 0.5}", "(0, 0.5, 0, 0.5)", "\"(0, 0.5, 0, 0.5)\"");
            Forms("Color", () => new Color(1, 0.5f, 0, 0.25f), "[1, 0.5, 0, 0.25]", "{\"r\": 1, \"g\": 0.5, \"b\": 0, \"a\": 0.25}", "(1, 0.5, 0, 0.25)", "\"(1, 0.5, 0, 0.25)\"");
            Forms("Color", () => new Color(1, 0, 0, 1), "[1, 0, 0]", "#FF0000", "\"#FF0000\"", "\"#FF0000FF\"");
            Forms("Color", () => new Color(1, 0, 0, 1), "{\"r\": 1, \"g\": 0, \"b\": 0}");
            Forms("BoundsInt", () => new BoundsInt(1, 2, 3, 4, 5, 6),
                "{\"min\": [1, 2, 3], \"max\": [5, 7, 9]}", "{min: \"(1, 2, 3)\", max: \"(5, 7, 9)\"}", "{\"min\": [1, 2, 3], \"size\": [4, 5, 6]}",
                "{\"size\": [4, 5, 6], \"min\": [1, 2, 3]}", "{\"max\": [5, 7, 9], \"size\": [4, 5, 6]}", "{\"max\": [5, 7, 9], \"size\": [4, 5, 6], \"min\": [1, 2, 3]}", "{\"position\": [1, 2, 3], \"size\": [4, 5, 6]}",
                "{\"position\": {\"x\": 1, \"y\": 2, \"z\": 3}, \"size\": {\"x\": 4, \"y\": 5, \"z\": 6}}");
            Forms("LayerMask", () => 1 << 5, "32", "UI", "\"UI\"", "[\"UI\"]");
            Forms("LayerMask", () => 1 << 5, "{\"value\": 32}");
            Forms("LayerMask", () => -1, "-1", "Everything");
            Forms("LayerMask", () => (1 << 5) | 1, "[\"UI\", \"Default\"]");
            Forms("Gradient", TwoKeys, "[[\"#FF0000\", 0], [\"#0000FF\", 1]]", "[{\"color\": \"#FF0000\", \"time\": 0}, {\"color\": [0, 0, 1], \"time\": 1}]",
                "[{color: \"#ff0000\", time: 0}, {color: \"#0000ff\", time: 1}]",
                "{\"colorKeys\": [{\"color\": {\"r\": 1, \"g\": 0, \"b\": 0, \"a\": 1}, \"time\": 0}, {\"color\": {\"r\": 0, \"g\": 0, \"b\": 1, \"a\": 1}, \"time\": 1}], " +
                "\"alphaKeys\": [{\"alpha\": 1, \"time\": 0}, {\"alpha\": 1, \"time\": 1}]}");
#if UNITY_6000_5_OR_NEWER
            Forms("EntityId", () => com.IvanMurzak.Unity.MCP.Runtime.Utils.EntityIdUtils.FromNumber(12345), "12345", "\"12345\"");
#endif
        }

        static void WithoutAdapter()
        {
            Forms("Rect", () => new Rect(1, 2, 3, 4), "{\"x\": 1, \"y\": 2, \"width\": 3, \"height\": 4}", "{x: 1, y: 2, width: 3, height: 4}", "{position: [1, 2], size: [3, 4]}");
            Forms("RectInt", () => new RectInt(1, 2, 3, 4), "{\"x\": 1, \"y\": 2, \"width\": 3, \"height\": 4}", "{x: 1, y: 2, width: 3, height: 4}");
            Forms("Bounds", () => new Bounds(new Vector3(1, 2, 3), new Vector3(4, 6, 8)), "{\"center\": [1, 2, 3], \"size\": [4, 6, 8]}",
                "{\"center\": {\"x\": 1, \"y\": 2, \"z\": 3}, \"size\": {\"x\": 4, \"y\": 6, \"z\": 8}}", "{center: \"(1, 2, 3)\", size: [4, 6, 8]}", "{min: [-1, -1, -1], max: [3, 5, 7]}");
            Forms("Color32", () => new Color32(255, 128, 0, 64), "{\"r\": 255, \"g\": 128, \"b\": 0, \"a\": 64}", "{r: 255, g: 128, b: 0, a: 64}");
            Forms("Matrix4x4", () => Matrix4x4.TRS(new Vector3(1, 2, 3), Quaternion.identity, new Vector3(2, 2, 2)),
                "{\"m00\": 2, \"m11\": 2, \"m22\": 2, \"m33\": 1, \"m03\": 1, \"m13\": 2, \"m23\": 3}", "{m00: 2, m11: 2, m22: 2, m33: 1, m03: 1, m13: 2, m23: 3}");
            Forms("Ray", () => new Ray(new Vector3(1, 2, 3), Vector3.up), "{\"origin\": [1, 2, 3], \"direction\": [0, 1, 0]}", "{origin: \"(1, 2, 3)\", direction: {x: 0, y: 1, z: 0}}");
            Forms("Plane", () => new Plane(Vector3.up, 3), "{\"normal\": [0, 1, 0], \"distance\": 3}", "{normal: [0, 1, 0], distance: 3}");
            Forms("RangeInt", () => new RangeInt(2, 5), "{\"start\": 2, \"length\": 5}", "{start: 2, length: 5}");
            Forms("Keyframe", () => new object[] { 0.5f, 2f }, "{\"time\": 0.5, \"value\": 2}", "{time: 0.5, value: 2}");
            Forms("AnimationCurve", () => new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 3)),
                "{\"keys\": [{\"time\": 0, \"value\": 1}, {\"time\": 1, \"value\": 3}]}", "{keys: [{time: 0, value: 1}, {time: 1, value: 3}]}");
        }

        static void Collections()
        {
            Vector3 a = new Vector3(1, 2, 3), b = new Vector3(4, 5, 6);
            Forms("Nullable", () => a, "[1, 2, 3]", "{\"x\": 1, \"y\": 2, \"z\": 3}", "\"(1, 2, 3)\"");
            Takes("Nullable json null", "Nullable", Value("null"), () => null);
            Takes("Nullable text null", "Nullable", Value(Text("null")), () => null);
            Takes("Nullable omitted", "Nullable", "{}", () => null);
            Takes("NullableDefault omitted", "NullableDefault", "{}", () => null);
            foreach (var list in new[] { "Array", "List", "ReadOnlyList", "Enumerable", "Params" })
            {
                Forms(list, () => new[] { a, b }, "[[1, 2, 3], [4, 5, 6]]", "[{\"x\": 1, \"y\": 2, \"z\": 3}, {\"x\": 4, \"y\": 5, \"z\": 6}]", "[\"(1, 2, 3)\", \"(4, 5, 6)\"]");
                Takes(list + " json empty", list, Value("[]"), () => new Vector3[0]);
            }
            Forms("Map", () => new Dictionary<string, Vector3> { ["start"] = a, ["the end"] = b }, "{\"start\": [1, 2, 3], \"the end\": {\"x\": 4, \"y\": 5, \"z\": 6}}");
            Forms("EnumMap", () => new Dictionary<EngineTypeMode, Vector3> { [EngineTypeMode.Run] = a }, "{\"Run\": [1, 2, 3]}", "{Run: [1, 2, 3]}");
            Forms("Nested", () => new List<Vector3[]> { new[] { a }, new[] { a, b } }, "[[[1, 2, 3]], [[1, 2, 3], [4, 5, 6]]]");
            Forms("RectArray", () => new[] { new Rect(1, 2, 3, 4) }, "[{\"x\": 1, \"y\": 2, \"width\": 3, \"height\": 4}]");
            Forms("Color32List", () => new[] { new Color32(1, 2, 3, 4) }, "[{\"r\": 1, \"g\": 2, \"b\": 3, \"a\": 4}]");
            Takes("Default omitted", "Default", "{}", () => Vector3.zero);
            Takes("Default given", "Default", Value("[1, 2, 3]"), () => a);
            Takes("Mixed all", "Mixed", "{\"name\": \"Crate\", \"at\": [1, 2, 3], \"count\": 4, \"tint\": \"#FF0000\", \"loud\": true, \"scale\": 0.5, \"rotation\": [0, 1, 0, 0]}",
                () => new object?[] { "Crate", a, 4, Color.red, true, 0.5f, new Quaternion(0, 1, 0, 0) });
            Takes("Mixed defaults omitted", "Mixed", "{\"name\": \"[1, 2, 3]\", \"at\": \"[1, 2, 3]\", \"count\": \"4\", \"tint\": [1, 0, 0], \"loud\": \"true\"}",
                () => new object?[] { "[1, 2, 3]", a, 4, Color.red, true, 2f, null });
            Takes("Mixed argument names in another case", "Mixed", "{\"Name\": \"Crate\", \"AT\": [1, 2, 3], \"Count\": 4, \"Tint\": [1, 0, 0], \"Loud\": false}",
                () => new object?[] { "Crate", a, 4, Color.red, false, 2f, null });
            Takes("EnumAndVector name", "EnumAndVector", "{\"mode\": \"Run\", \"value\": [1, 2, 3]}", () => new object[] { EngineTypeMode.Run, a });
            Takes("EnumAndVector number", "EnumAndVector", "{\"mode\": 1, \"value\": {\"x\": 1, \"y\": 2, \"z\": 3}}", () => new object[] { EngineTypeMode.Run, a });
            var find = "{\"target\": " + Text($"unity.find(\"{TargetName}\")");
            Takes("GameObjectAndVector", "GameObjectAndVector", find + ", \"value\": [1, 2, 3]}", () => new object[] { Target, a });
            Takes("TransformAndVector", "TransformAndVector", find + ", \"value\": \"(1, 2, 3)\"}", () => new object[] { Target.transform, a });
        }

        static void CustomTypes()
        {
            Vector3 a = new Vector3(1, 2, 3), b = new Vector3(4, 5, 6);
            Forms("Holder", () => new EngineTypeHolder { position = a, tint = Color.red, pivot = b, path = new[] { a, b }, Velocity = b },
                "{\"position\": [1, 2, 3], \"tint\": \"#FF0000\", \"pivot\": [4, 5, 6], \"path\": [[1, 2, 3], [4, 5, 6]], \"Velocity\": {\"x\": 4, \"y\": 5, \"z\": 6}}",
                "{position: \"(1, 2, 3)\", tint: [1, 0, 0], pivot: {x: 4, y: 5, z: 6}, path: [[1, 2, 3], \"(4, 5, 6)\"], Velocity: [4, 5, 6]}");
            Forms("Holder", () => new EngineTypeHolder { position = a }, "{\"position\": [1, 2, 3]}", "{\"position\": [1, 2, 3], \"pivot\": null, \"path\": null}");
            const string Leaf = "{\"leaf\": {\"at\": [1, 2, 3], \"area\": {\"x\": 1, \"y\": 2, \"width\": 3, \"height\": 4}}}";
            EngineTypeInner Inner() => new EngineTypeInner { leaf = new EngineTypeLeaf { at = a, area = new Rect(1, 2, 3, 4) } };
            Forms("Outer", () => new EngineTypeOuter { name = "n", inner = Inner(), items = new List<EngineTypeInner> { Inner() }, byName = new Dictionary<string, EngineTypeInner> { ["k"] = Inner() } },
                "{\"name\": \"n\", \"inner\": " + Leaf + ", \"items\": [" + Leaf + "], \"byName\": {\"k\": " + Leaf + "}}");
            Forms("Derived", () => new EngineTypeDerived { position = a, Velocity = b, cell = new Vector2Int(7, 8) },
                "{\"position\": [1, 2, 3], \"Velocity\": [4, 5, 6], \"cell\": [7, 8]}");
            Forms("Holder", () => new EngineTypeDerived { position = a, cell = new Vector2Int(7, 8) },
                "{\"$type\": \"EngineTypeDerived\", \"position\": [1, 2, 3], \"cell\": [7, 8]}");
            Forms("Box", () => a, "{\"value\": [1, 2, 3]}", "{value: \"(1, 2, 3)\"}");
            Forms("BoxOfList", () => new[] { a, b }, "{\"value\": [[1, 2, 3], [4, 5, 6]]}");
            Forms("Pair", () => new object[] { a, b }, "{\"first\": [1, 2, 3], \"second\": {\"x\": 4, \"y\": 5, \"z\": 6}}");
            Forms("Record", () => new object[] { a, new Quaternion(0, 1, 0, 0) }, "{\"Position\": [1, 2, 3], \"Rotation\": [0, 1, 0, 0]}");
            Forms("PositionalRecord", () => new object[] { a, Color.red }, "{\"Position\": {\"x\": 1, \"y\": 2, \"z\": 3}, \"Tint\": {\"r\": 1, \"g\": 0, \"b\": 0, \"a\": 1}}");
            Forms("CtorOnly", () => a, "{\"Position\": {\"x\": 1, \"y\": 2, \"z\": 3}}");
            Forms("ReadonlyStruct", () => a, "{\"Position\": {\"x\": 1, \"y\": 2, \"z\": 3}}");
            Forms("SeveralConstructors", () => a, "{\"position\": [1, 2, 3]}", "{position: \"(1, 2, 3)\"}");
            Forms("SeveralConstructors", () => "n3", "{\"name\": \"n\"}");
            Forms("SeveralConstructors", () => "n5", "{\"name\": \"n\", \"count\": 5}");
            Forms("ReadonlyMember", () => new object[] { "n", new Vector3(7, 8, 9) }, "{\"name\": \"n\"}");
            Forms("Span", () => new object[] { 1f, 2f, a }, "{\"min\": 1, \"max\": 2, \"at\": [1, 2, 3]}", "{min: 1, max: 2, at: \"(1, 2, 3)\"}");
            Forms("OwnVector3", () => new object[] { 1d, 2d, 3d }, "{\"x\": 1, \"y\": 2, \"z\": 3}", "{x: 1, y: 2, z: 3}");
            Takes("BothVector3", "BothVector3", "{\"engine\": [1, 2, 3], \"own\": {\"x\": 4, \"y\": 5, \"z\": 6}}", () => new object[] { a, 4d, 5d, 6d });
            Forms("NumericsVector3", () => new System.Numerics.Vector3(1, 2, 3), "{\"X\": 1, \"Y\": 2, \"Z\": 3}", "{X: 1, Y: 2, Z: 3}");
        }

        static void Wrong()
        {
            Refuses("Vector3", "two components in a list", "[1, 2]", "Vector3");
            Refuses("Vector3", "four components in a list", "[1, 2, 3, 4]", "Vector3");
            Refuses("Vector3", "empty list", "[]", "Vector3");
            Refuses("Vector3", "two components in a text", Text("(1, 2)"), "Vector3");
            Refuses("Vector3", "missing member in an object", "{\"x\": 1, \"y\": 2}", "Vector3");
            Refuses("Vector3", "empty object", "{}", "Vector3");
            Refuses("Vector3", "unknown member", "{\"x\": 1, \"y\": 2, \"z\": 3, \"w\": 4}", "'w'");
            Refuses("Vector3", "text", Text("up"), "Vector3");
            Refuses("Vector3", "garbage text", Text("][ not a vector"), "Vector3");
            Refuses("Vector3", "empty text", Text(""), "Vector3");
            Refuses("Vector3", "text components", "[\"a\", \"b\", \"c\"]", "Vector3");
            Refuses("Vector3", "null component", "[1, null, 3]", "Vector3");
            Refuses("Vector3", "text member", "{\"x\": \"a\", \"y\": 2, \"z\": 3}", "'x'");
            Refuses("Vector3", "number", "5", "Vector3");
            Refuses("Vector3", "bool", "true", "Vector3");
            Refuses("Vector3", "null", "null", "Vector3");
            Refuses("Vector3", "null text", Text("null"), "Vector3");
            RefusesArgs("Vector3", "omitted", "{}");
            Refuses("Default", "null for a parameter with a default", "null", "Vector3");
            Refuses("Vector3Int", "fraction", "[1.5, 2, 3]", "Vector3Int");
            Refuses("Vector3Int", "missing member in an object", "{\"x\": 1, \"y\": 2}", "Vector3Int");
            Refuses("Color", "name that is no color", Text("reddish"), "Color");
            Refuses("Color", "bad hex", Text("#GG0000"), "Color");
            Refuses("Quaternion", "three components", "[0, 90, 0]", "Quaternion");
            Refuses("LayerMask", "unknown layer", Text("NoSuchLayer"), "NoSuchLayer");
            Refuses("Gradient", "no keys", "[]", "Gradient");
            Refuses("Rect", "unknown member", "{\"x\": 1, \"depth\": 2}", "'depth'");
            Refuses("Rect", "missing member in an object", "{\"x\": 1, \"y\": 2}", "Rect");
            Refuses("Rect", "list", "[1, 2, 3, 4]", "Rect");
            Refuses("Rect", "null", "null", "Rect");
            Refuses("BoundsInt", "size that is not max - min", "{\"min\": [0, 0, 0], \"max\": [1, 1, 1], \"size\": [2, 2, 2]}", "size is not max - min");
            Refuses("Scene", "object", "{\"name\": \"NoSuchScene\"}", "Scene");
            Refuses("Array", "short element", "[[1, 2, 3], [4, 5]]", "[1]");
            Refuses("Array", "null element", "[[1, 2, 3], null]", "[1]");
            Refuses("List", "one object instead of a list", "{\"x\": 1, \"y\": 2, \"z\": 3}");
            Refuses("Map", "short value", "{\"start\": [1, 2]}", "start");
            Refuses("Holder", "short member", "{\"position\": [1, 2]}", "position");
            Refuses("Holder", "null member", "{\"position\": null}", "position");
            Refuses("Holder", "unknown member", "{\"positon\": [1, 2, 3]}", "positon");
            Refuses("ReadonlyMember", "read-only member", "{\"Fixed\": [1, 2, 3]}", "Fixed", "read-only");
            Refuses("CtorOnly", "unknown key", "{\"Positon\": [1, 2, 3]}", "Positon", "Expected EngineTypeCtorOnly {Position Vector3}");
            Refuses("SeveralConstructors", "keys of two constructors", "{\"position\": [1, 2, 3], \"name\": \"n\"}", "Expected EngineTypeSeveralConstructors {position Vector3} or {name string");
            Refuses("Nullable", "text", Text("up"), "Vector3");
        }
    }
}
