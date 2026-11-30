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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>
    /// Programmer tools with engine-type parameters, called as an agent calls them (McpToolManager.RunCallTool with an RQL
    /// binding installed). The Editor's binding (EditMode) and the runtime one (Play Mode, a built player) run the same cases.
    /// </summary>
    public abstract class EngineTypeBindingSuite
    {
        // Texts of ReflectorNet's fallback conversion and of System.Text.Json: an agent must never see them.
        static readonly string[] ForeignErrors =
        {
            "SerializedMember", "Unable to convert value to parameter", "Original exception", "ReflectorNet", "System.Text.Json",
            "JsonSerializer", "The JSON value", "type mismatch. Expected '"
        };

        protected McpToolManager Tools = null!;
        protected Reflector Reflector = null!;
        readonly List<GameObject> _created = new List<GameObject>();

        protected abstract bool InEditor { get; }

        protected abstract Reflector CreateReflector();

        /// <summary>Install the binding under test on <paramref name="tools"/>.</summary>
        protected abstract void Install(McpToolManager tools);

        protected abstract void Destroy(UnityEngine.Object o);

        static MethodInfo[] ToolMethods => typeof(EngineTypeTools).GetMethods(BindingFlags.Public | BindingFlags.Static);

        /// <summary>The $ref of an object in the engine under test.</summary>
        protected abstract string RefOf(object o);

        // Once per fixture: building the tools (their ReflectorNet schemas) is most of the suite's time.
        [OneTimeSetUp]
        public virtual void OneTimeSetUp()
        {
            Reflector = CreateReflector();
            var runners = new ToolRunnerCollection(Reflector, null);
            foreach (var method in ToolMethods)
                runners[method.Name] = RunTool.CreateFromStaticMethod(Reflector, null, method.Name, method);
            Tools = new McpToolManager(NullLogger<McpToolManager>.Instance, Reflector, runners);
            Install(Tools);
            EngineTypeMatrix.CreateObjects();
        }

        [OneTimeTearDown]
        public virtual void OneTimeTearDown() => EngineTypeMatrix.DestroyObjects(Destroy);

        [SetUp]
        public virtual void SetUp()
        {
            _created.Add(new GameObject(EngineTypeCases.TargetName));
            EngineTypeTools.Received = EngineTypeTools.NotCalled;
        }

        [TearDown]
        public virtual void TearDown()
        {
            foreach (var go in _created)
                if (go != null) Destroy(go);
            _created.Clear();
        }

        [UnityTest]
        public IEnumerator Argument([ValueSource(typeof(EngineTypeCases), nameof(EngineTypeCases.Names))] string name)
        {
            var test = EngineTypeCases.Get(name);
            if (test.KnownIssue != null) Assert.Ignore(test.KnownIssue);
            var call = Call(test.Tool, test.Json);
            yield return Wait(call);
            var (status, text) = Outcome(call);
            if (test.Expected != null)
            {
                Assert.AreEqual(ResponseStatus.Success, status, $"{test.Json} -> {text}");
                AssertSame(test.Expected(), EngineTypeTools.Received, test.Json);
                yield break;
            }
            Assert.AreEqual(ResponseStatus.Error, status, $"{test.Json} was accepted as {Show(EngineTypeTools.Received)}");
            Assert.AreSame(EngineTypeTools.NotCalled, EngineTypeTools.Received, "the method did not run");
            foreach (var foreign in ForeignErrors) StringAssert.DoesNotContain(foreign, text);
            foreach (var expected in test.Error) StringAssert.Contains(expected, text);
        }

        /// <summary>
        /// One type in every shape (T?, T[], List&lt;T&gt;?, in a class …): the argument reaches the method, the result reaches the
        /// agent, sync and async, what was returned is accepted back, and the schema says what is required. One test per type:
        /// a test per cell costs an Editor frame each (more than a thousand).
        /// </summary>
        [UnityTest]
        public IEnumerator Matrix([ValueSource(typeof(EngineTypeMatrix), nameof(EngineTypeMatrix.Types))] string type)
        {
            LogAssert.ignoreFailingMessages = true; // presenting a Matrix4x4 / Transform / Camera reads members Unity asserts on (ValidTRS)
            var failures = new List<string>();
            var cells = EngineTypeMatrix.Cells(type).Where(c => EngineTypeMatrix.KnownIssue(c, InEditor) == null).ToList();
            if (cells.Count == 0) Assert.Ignore(EngineTypeMatrix.KnownIssue(type + ": T", InEditor) ?? "");
            foreach (var name in cells)
            {
                var cell = Cell(name, failures);
                while (cell.MoveNext()) yield return cell.Current;
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        /// <summary>The cells <see cref="Matrix"/> leaves out, with the reason.</summary>
        [Test]
        public void MatrixKnownIssue([ValueSource(typeof(EngineTypeMatrix), nameof(EngineTypeMatrix.KnownIssueNames))] string name) =>
            Assert.Ignore(EngineTypeMatrix.KnownIssue(name, inEditor: true) ?? "");

        IEnumerator Cell(string name, List<string> failures)
        {
            void Fail(string why) => failures.Add(name + ": " + why);
            var shape = EngineTypeMatrix.Shape(name, RefOf);
            var tools = new McpToolManager(NullLogger<McpToolManager>.Instance, Reflector, new ToolRunnerCollection(Reflector, null)) { ToolBinding = Tools.ToolBinding };
            foreach (var method in new[] { shape.Take, shape.Give, shape.GiveAsync })
                if (method != null) tools.AddTool(method.Name, RunTool.CreateFromStaticMethod(Reflector, null, method.Name, method));

            var schema = tools.RunListTool(new RequestListTool()).Result.Value!.Single(t => t.Name == shape.Take.Name).InputSchema;
            var required = schema.TryGetProperty("required", out var names) && names.EnumerateArray().Any(n => n.GetString() == "value");
            if (required != shape.Required) Fail($"required is {required}: {schema.GetRawText()}");
            if (schema.GetProperty("properties").GetProperty("value").GetProperty("type").ValueKind != JsonValueKind.String || schema.GetRawText().Contains("\"null\""))
                Fail("schema type: " + schema.GetRawText());

            var json = shape.Json == null ? "{}" : "{\"value\": " + shape.Json + "}";
            EngineTypeTools.Received = EngineTypeTools.NotCalled;
            var call = Call(tools, shape.Take.Name, json);
            while (!call.IsCompleted) yield return null;
            var (status, text) = Outcome(call);
            if (status != ResponseStatus.Success) Fail($"{json} refused: {text}");
            else if (!Same(shape.Value, EngineTypeTools.Received)) Fail($"{json}: expected {Show(shape.Value)}, the method received {Show(EngineTypeTools.Received)}");

            shape.Store();
            foreach (var give in new[] { shape.Give, shape.GiveAsync })
            {
                if (give == null) continue;
                call = Call(tools, give.Name, "{}");
                while (!call.IsCompleted) yield return null;
                (status, text) = Outcome(call);
                if (status != ResponseStatus.Success) Fail($"{give.Name} failed: {text}");
                foreach (var part in shape.Texts)
                    if (!text.Contains(part)) Fail($"{give.Name}: no {part} in {text}");
            }
            if (!shape.RoundTrip) yield break;
            // What the agent read, given back: an object as its $ref, a value as its text.
            var back = shape.Value is UnityEngine.Object o ? $"ref(\"{RefOf(o)}\")" : text;
            EngineTypeTools.Received = EngineTypeTools.NotCalled;
            call = Call(tools, shape.Take.Name, "{\"value\": " + JsonSerializer.Serialize(back) + "}");
            while (!call.IsCompleted) yield return null;
            (status, text) = Outcome(call);
            if (status != ResponseStatus.Success) Fail($"round trip of {back} refused: {text}");
            else if (!Same(shape.Value, EngineTypeTools.Received)) Fail($"round trip of {back}: the method received {Show(EngineTypeTools.Received)}");
        }

        /// <summary>An asset the tool returned should be passable back; scene objects already are.</summary>
        [Test, Ignore("the text of a returned Material / Texture2D / Mesh / Sprite / AudioClip / ScriptableObject has its members but no $ref (RQL inlines a type without an id member)")]
        public void AnAssetResultHasItsRef() { }

        [Test]
        public void EveryToolIsDescribedInRqlTerms()
        {
            var listed = Tools.RunListTool(new RequestListTool()).Result.Value!;
            Assert.AreEqual(ToolMethods.Length, listed.Length);
            foreach (var tool in listed)
            {
                StringAssert.DoesNotContain("$defs", tool.InputSchema.GetRawText(), tool.Name);
                foreach (var p in tool.InputSchema.GetProperty("properties").EnumerateObject())
                    Assert.IsTrue(p.Value.TryGetProperty("type", out _), tool.Name + "." + p.Name);
            }
            StringAssert.Contains("Vector3: write as [x, y, z]", listed.Single(t => t.Name == nameof(EngineTypeTools.TakeVector3)).Description);
            StringAssert.Contains("Rect {", listed.Single(t => t.Name == nameof(EngineTypeTools.TakeRect)).Description);
            foreach (var (tool, type) in new[]
            {
                (nameof(EngineTypeTools.TakePositionalRecord), "EngineTypePositionalRecord {Position Vector3, Tint Color}"),
                (nameof(EngineTypeTools.TakeCtorOnly), "EngineTypeCtorOnly {Position Vector3}"),
                (nameof(EngineTypeTools.TakeReadonlyStruct), "EngineTypeReadonlyStruct {Position Vector3}"),
                (nameof(EngineTypeTools.TakeReadonlyMember), "EngineTypeReadonlyMember {name string}"),
                (nameof(EngineTypeTools.TakeSeveralConstructors), "EngineTypeSeveralConstructors {position Vector3} or {name string, count int (how many)} or {id int}"),
            })
                StringAssert.Contains(type + "\n", listed.Single(t => t.Name == tool).Description + "\n");
            // Two types named Vector3 in one tool: each is named so that the agent can tell them apart.
            var both = listed.Single(t => t.Name == nameof(EngineTypeTools.TakeBothVector3)).InputSchema.GetProperty("properties");
            Assert.AreNotEqual(both.GetProperty("engine").GetProperty("description").GetString(), both.GetProperty("own").GetProperty("description").GetString());
        }

        [UnityTest]
        public IEnumerator Result([ValueSource(nameof(Results))] string[] expected)
        {
            var call = Call(expected[0], expected[1]);
            yield return Wait(call);
            var (status, text) = Outcome(call);
            Assert.AreEqual(ResponseStatus.Success, status, text);
            foreach (var part in expected.Skip(2)) StringAssert.Contains(part, text);
        }

        protected static IEnumerable<string[]> Results()
        {
            yield return new[] { nameof(EngineTypeTools.GiveVector3), "{}", "(1, 2.5, -3)" };
            yield return new[] { nameof(EngineTypeTools.GiveList), "{}", "(1, 2, 3)", "(4, 5, 6)" };
            yield return new[] { nameof(EngineTypeTools.GiveRect), "{}", "width", "4" };
            yield return new[] { nameof(EngineTypeTools.GiveHolder), "{}", "(1, 2, 3)", "(4, 5, 6)" };
            yield return new[] { nameof(EngineTypeTools.GiveVector3Async), "{\"value\": [1, 2, 3]}", "(2, 4, 6)" };
#if UNITY_6000_5_OR_NEWER
            yield return new[] { nameof(EngineTypeTools.GiveEntityId), "{}", "12345" };
#endif
            yield return new[] { nameof(EngineTypeTools.GiveListAsync), "{\"value\": [[1, 2, 3], [4, 5, 6]]}", "(4, 5, 6)", "(1, 2, 3)" };
        }

        [UnityTest]
        public IEnumerator ToolsAddedAfterTheBindingAreBound()
        {
            var method = typeof(EngineTypeInstanceTools).GetMethod(nameof(EngineTypeInstanceTools.Move))!;
            var take = typeof(EngineTypeTools).GetMethod(nameof(EngineTypeTools.TakeVector3))!;
            var live = new EngineTypeInstanceTools { offset = new Vector3(10, 0, 0) };
            var tools = new McpToolManager(NullLogger<McpToolManager>.Instance, Reflector, new ToolRunnerCollection(Reflector, null)) { ToolBinding = Tools.ToolBinding };
            Assert.IsTrue(tools.AddTool("late-static", RunTool.CreateFromStaticMethod(Reflector, null, "late-static", take)));
            Assert.IsTrue(tools.AddTool("late-instance", RunTool.CreateFromInstanceMethod(Reflector, null, "late-instance", live, method)));
            Assert.IsTrue(tools.AddTool("late-class", RunTool.CreateFromClassMethod(Reflector, null, "late-class", typeof(EngineTypeInstanceTools), method)));
            foreach (var (tool, expected) in new[] { ("late-static", new Vector3(1, 2, 3)), ("late-instance", new Vector3(11, 2, 3)), ("late-class", new Vector3(1, 2, 3)) })
                foreach (var form in new[] { "[1, 2, 3]", "\"(1, 2, 3)\"", "{\"x\": 1, \"y\": 2, \"z\": 3}" })
                {
                    EngineTypeTools.Received = EngineTypeTools.NotCalled;
                    var call = Call(tools, tool, "{\"value\": " + form + "}");
                    yield return Wait(call);
                    var (status, text) = Outcome(call);
                    Assert.AreEqual(ResponseStatus.Success, status, $"{tool} {form}: {text}");
                    Assert.AreEqual(expected, EngineTypeTools.Received, tool + " " + form);
                }
        }

        /// <summary>A call off the main thread, as an MCP call arrives: the binding converts on the main thread.</summary>
        [UnityTest]
        public IEnumerator ACallFromABackgroundThreadConverts()
        {
            var call = Task.Run(() => Call(nameof(EngineTypeTools.TakeGameObjectAndVector),
                "{\"target\": " + JsonSerializer.Serialize($"unity.find(\"{EngineTypeCases.TargetName}\")") + ", \"value\": [1, 2, 3]}"));
            yield return Wait(call);
            var (status, text) = Outcome(call);
            Assert.AreEqual(ResponseStatus.Success, status, text);
            AssertSame(new object[] { _created[0], new Vector3(1, 2, 3) }, EngineTypeTools.Received, "");
        }

        protected Task<ResponseData<ResponseCallTool>> Call(string tool, string json) => Call(Tools, tool, json);

        protected static Task<ResponseData<ResponseCallTool>> Call(McpToolManager tools, string tool, string json) =>
            tools.RunCallTool(new RequestCallTool(tool, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!));

        protected static (ResponseStatus status, string text) Outcome(Task<ResponseData<ResponseCallTool>> call)
        {
            var response = call.Result.Value!;
            return (response.Status, string.Join("\n", response.Content.Select(c => c.Text)));
        }

        protected static IEnumerator Wait(Task task)
        {
            var until = Time.realtimeSinceStartup + 30;
            while (!task.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(task.IsCompleted, "the tool call finished");
        }

        protected static void AssertSame(object? expected, object? actual, string context) =>
            Assert.IsTrue(Same(expected, actual), $"{context}: expected {Show(expected)}, the method received {Show(actual)}");

        // Exact equality, member by member for the suite's classes and collections (Unity's == on vectors is approximate,
        // Equals is exact).
        static bool Same(object? a, object? b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a is Gradient g && b is Gradient h) return Same(g.colorKeys, h.colorKeys) && Same(g.alphaKeys, h.alphaKeys);
            if (a is AnimationCurve c && b is AnimationCurve d) return Same(Keys(c), Keys(d));
            if (a is UnityEngine.Object || a is string) return a.Equals(b);
            if (a is AIGD.GameObjectRef && b is AIGD.GameObjectRef) return a.ToString() == b.ToString();
            if (a is IDictionary m && b is IDictionary n)
                return m.Count == n.Count && m.Keys.Cast<object>().All(k => n.Contains(k) && Same(m[k], n[k]));
            if (a is IEnumerable x && b is IEnumerable y)
            {
                var left = x.Cast<object?>().ToList();
                var right = y.Cast<object?>().ToList();
                return left.Count == right.Count && left.Zip(right, Same).All(s => s);
            }
            if (a.GetType() != b.GetType()) return false;
            return IsSuiteType(a) ? Same(Members(a).Select(p => p.value), Members(b).Select(p => p.value)) : a.Equals(b);
        }

        static IEnumerable<object> Keys(AnimationCurve curve) => curve.keys.Select(k => (object)(k.time, k.value));

        static bool IsSuiteType(object o) => !o.GetType().IsEnum && o.GetType().Namespace == typeof(EngineTypeBindingSuite).Namespace;

        static IEnumerable<(string name, object? value)> Members(object o)
        {
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;
            foreach (var f in o.GetType().GetFields(Flags).OrderBy(f => f.Name, StringComparer.Ordinal)) yield return (f.Name, f.GetValue(o));
            foreach (var p in o.GetType().GetProperties(Flags).OrderBy(p => p.Name, StringComparer.Ordinal)) yield return (p.Name, p.GetValue(o));
        }

        static string Show(object? value)
        {
            switch (value)
            {
                case null: return "null";
                case string s: return s;
                case Vector3 v: return $"Vector3({v.x:R}, {v.y:R}, {v.z:R})";
                case AnimationCurve c: return "AnimationCurve[" + string.Join(", ", Keys(c)) + "]";
                case IDictionary m: return "{" + string.Join(", ", m.Keys.Cast<object>().Select(k => k + ": " + Show(m[k]))) + "}";
                case IEnumerable list when !(value is UnityEngine.Object): return "[" + string.Join(", ", list.Cast<object?>().Select(Show)) + "]";
            }
            return IsSuiteType(value)
                ? value.GetType().Name + " {" + string.Join(", ", Members(value).Select(m => m.name + ": " + Show(m.value))) + "}"
                : value.GetType().Name + " " + value;
        }
    }
}
