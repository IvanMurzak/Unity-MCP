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

        protected abstract Reflector CreateReflector();

        /// <summary>Install the binding under test on <paramref name="tools"/>.</summary>
        protected abstract void Install(McpToolManager tools);

        protected abstract void Destroy(GameObject go);

        static MethodInfo[] ToolMethods => typeof(EngineTypeTools).GetMethods(BindingFlags.Public | BindingFlags.Static);

        [SetUp]
        public virtual void SetUp()
        {
            _created.Add(new GameObject(EngineTypeCases.TargetName));
            EngineTypeTools.Received = EngineTypeTools.NotCalled;
            Reflector = CreateReflector();
            var runners = new ToolRunnerCollection(Reflector, null);
            foreach (var method in ToolMethods)
                runners[method.Name] = RunTool.CreateFromStaticMethod(Reflector, null, method.Name, method);
            Tools = new McpToolManager(NullLogger<McpToolManager>.Instance, Reflector, runners);
            Install(Tools);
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
            yield return new[] { nameof(EngineTypeTools.GiveListAsync), "{\"value\": [[1, 2, 3], [4, 5, 6]]}", "(4, 5, 6)", "(1, 2, 3)" };
        }

        [UnityTest]
        public IEnumerator ToolsAddedAfterTheBindingAreBound()
        {
            var method = typeof(EngineTypeInstanceTools).GetMethod(nameof(EngineTypeInstanceTools.Move))!;
            var take = typeof(EngineTypeTools).GetMethod(nameof(EngineTypeTools.TakeVector3))!;
            var live = new EngineTypeInstanceTools { offset = new Vector3(10, 0, 0) };
            Assert.IsTrue(Tools.AddTool("late-static", RunTool.CreateFromStaticMethod(Reflector, null, "late-static", take)));
            Assert.IsTrue(Tools.AddTool("late-instance", RunTool.CreateFromInstanceMethod(Reflector, null, "late-instance", live, method)));
            Assert.IsTrue(Tools.AddTool("late-class", RunTool.CreateFromClassMethod(Reflector, null, "late-class", typeof(EngineTypeInstanceTools), method)));
            foreach (var (tool, expected) in new[] { ("late-static", new Vector3(1, 2, 3)), ("late-instance", new Vector3(11, 2, 3)), ("late-class", new Vector3(1, 2, 3)) })
                foreach (var form in new[] { "[1, 2, 3]", "\"(1, 2, 3)\"", "{\"x\": 1, \"y\": 2, \"z\": 3}" })
                {
                    EngineTypeTools.Received = EngineTypeTools.NotCalled;
                    var call = Call(tool, "{\"value\": " + form + "}");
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

        protected Task<ResponseData<ResponseCallTool>> Call(string tool, string json) =>
            Tools.RunCallTool(new RequestCallTool(tool, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!));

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
            if (a is IDictionary m && b is IDictionary n)
                return m.Count == n.Count && m.Keys.Cast<object>().All(k => n.Contains(k) && Same(m[k], n[k]));
            if (a is IEnumerable x && b is IEnumerable y)
            {
                var left = x.Cast<object?>().ToList();
                var right = y.Cast<object?>().ToList();
                return left.Count == right.Count && left.Zip(right, Same).All(s => s);
            }
            if (a.GetType() != b.GetType()) return false;
            return IsSuiteClass(a) ? Same(Members(a).Select(p => p.value), Members(b).Select(p => p.value)) : a.Equals(b);
        }

        static IEnumerable<object> Keys(AnimationCurve curve) => curve.keys.Select(k => (object)(k.time, k.value));

        static bool IsSuiteClass(object o) => o.GetType().IsClass && o.GetType().Namespace == typeof(EngineTypeBindingSuite).Namespace;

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
            return IsSuiteClass(value)
                ? value.GetType().Name + " {" + string.Join(", ", Members(value).Select(m => m.name + ": " + Show(m.value))) + "}"
                : value.GetType().Name + " " + value;
        }
    }
}
