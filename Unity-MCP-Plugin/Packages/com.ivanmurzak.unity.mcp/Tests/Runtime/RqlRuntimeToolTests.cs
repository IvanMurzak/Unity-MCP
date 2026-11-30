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
using System.Text.Json;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using com.IvanMurzak.McpPlugin.Rql;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Rql.Execution;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>A game's own runtime tool: a class argument with a Vector3, a Color and a GameObject inside, a class result.</summary>
    public static class RqlRuntimeTestTools
    {
        [Serializable]
        public class SpawnRequest
        {
            public string name = "";
            public Vector3 position;
            public Color color = Color.white;
            public GameObject? parent;
        }

        public class SpawnResult
        {
            public string name = "";
            public Vector3 position;
            public Color color;
            public string? parentName;
            public GameObject? spawned;
        }

        public static SpawnResult Spawn(SpawnRequest request)
        {
            var go = new GameObject(request.name);
            if (request.parent != null) go.transform.SetParent(request.parent.transform, worldPositionStays: false);
            go.transform.localPosition = request.position;
            return new SpawnResult { name = go.name, position = go.transform.localPosition, color = request.color, parentName = request.parent?.name, spawned = go };
        }
    }

    /// <summary>Members an object literal may write; user types with constructors, which literals build.</summary>
    public static class RqlRuntimeConstructed
    {
        public static string WaitFor(AsyncOperation operation, Marker marker) => "done";

        public class Holder
        {
            public ILogger? any;
            public TouchScreenKeyboard? keyboard;
            public List<Logger>? loggers;
            public Marker? marker;
            public Wait? wait;
            public Label label;
        }

        public sealed class Marker
        {
            public Marker(Vector3 position) { Position = position; }
            public Vector3 Position { get; }
        }

        /// <summary>A user's class derived from an engine class.</summary>
        public class Wait : CustomYieldInstruction
        {
            public Wait(float seconds) { Seconds = seconds; }
            public float Seconds { get; }
            public override bool keepWaiting => false;
        }

        public readonly struct Label
        {
            public Label(string text) { Text = text; }
            public string Text { get; }
        }

        /// <summary>A game's own way to build an engine class.</summary>
        public sealed class LoggerAdapter : RqlTypeAdapter
        {
            public LoggerAdapter() : base(typeof(Logger)) { }
            public override object? CreateForLiteral(Type type, object? outer) => new Logger(Debug.unityLogger.logHandler);
        }
    }

    /// <summary>
    /// The runtime plugin's data layer (RqlRuntime) in Play Mode and in a built player (the Standalone test leg builds one):
    /// a tool takes RQL values for a class with Unity values inside and returns its result as RQL text.
    /// </summary>
    public class RqlRuntimeToolTests
    {
        const string Spawn = "rql-runtime-spawn";
        const string ParentName = "RqlRuntimeParent";

        McpToolManager _tools = null!;
        readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            RqlRuntime.Reset();
            _created.Add(new GameObject(ParentName));
            var reflector = new Reflector();
            var runners = new ToolRunnerCollection(reflector, null)
            {
                [Spawn] = RunTool.CreateFromStaticMethod(reflector, null, Spawn, typeof(RqlRuntimeTestTools).GetMethod(nameof(RqlRuntimeTestTools.Spawn))!),
            };
            _tools = new McpToolManager(NullLogger<McpToolManager>.Instance, reflector, runners);
            RqlRuntime.Binding.Install(_tools, ToolTextEscaping.Minimal);
        }

        [TearDown]
        public void TearDown()
        {
            // The spawned Crate is a child of the parent: destroying the parent removes both.
            foreach (var go in _created)
                if (go != null) UnityEngine.Object.Destroy(go);
            _created.Clear();
        }

        [Test]
        public void TheBindingIsRql()
        {
            Assert.IsInstanceOf<RqlToolBinding>(_tools.ToolBinding);
            var listed = _tools.RunListTool(new RequestListTool()).Result.Value!.Single(t => t.Name == Spawn);
            StringAssert.Contains("SpawnRequest {", listed.Description, "the argument type is described in RQL terms");
            StringAssert.Contains("Vector3", listed.Description);
            // How to give the parent: what a player takes (no asset paths).
            CollectionAssert.Contains(listed.Description!.Split('\n'),
                "GameObject — GameObject: navigate with components / children; path is the hierarchy path; write active (SetActive), name, tag, " +
                "layer / layerName; give one as unity.find(\"Name\") or unity.find(\"Root/Child\"), not a bare name; ref(\"GameObject#12\") only with a $ref from a query result");
            Assert.AreEqual("string", listed.InputSchema.GetProperty("properties").GetProperty("request").GetProperty("type").GetString());
        }

        [UnityTest]
        public IEnumerator ARuntimeToolTakesAndReturnsRqlValues()
        {
            var args = new Dictionary<string, JsonElement>
            {
                ["request"] = JsonSerializer.SerializeToElement(
                    $"{{name: \"Crate\", position: [1, 2, 3], color: [1, 0, 0], parent: unity.find(\"{ParentName}\")}}"),
            };
            var call = _tools.RunCallTool(new RequestCallTool(Spawn, args));
            yield return Wait(call);
            var response = call.Result.Value!;
            var text = string.Join("\n", response.Content.Select(c => c.Text));
            Assert.AreEqual(ResponseStatus.Success, response.Status, text);

            var crate = GameObject.Find(ParentName + "/Crate");
            Assert.IsNotNull(crate, "the tool ran with the parent coerced from unity.find");
            Assert.AreEqual(new Vector3(1, 2, 3), crate!.transform.localPosition);
            // The result as RQL presents it: members by name, the Vector3 / Color as tuples, the GameObject as a $ref.
            StringAssert.Contains("Crate", text);
            StringAssert.Contains("(1, 2, 3)", text);
            StringAssert.Contains(ParentName, text);
            StringAssert.Contains("GameObject#", text);
            Debug.Log("[RqlRuntimeToolTests] spawn result: " + text);
        }

        [UnityTest]
        public IEnumerator ABadArgumentIsAnErrorNamingTheType()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs the failed call
            var args = new Dictionary<string, JsonElement> { ["request"] = JsonSerializer.SerializeToElement("{position: \"up\"}") };
            var call = _tools.RunCallTool(new RequestCallTool(Spawn, args));
            yield return Wait(call);
            var response = call.Result.Value!;
            Assert.AreEqual(ResponseStatus.Error, response.Status);
            StringAssert.Contains("request", string.Join("\n", response.Content.Select(c => c.Text)) + response.GetMessage());
        }

        // Eval: parent: ref("Spawner") (a name in ref) points to unity.find, in a player too.
        [UnityTest]
        public IEnumerator ANameInRefPointsToUnityFind()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs the failed call
            var args = new Dictionary<string, JsonElement>
            {
                ["request"] = JsonSerializer.SerializeToElement($"{{name: \"Crate\", parent: ref(\"{ParentName}\")}}"),
            };
            var call = _tools.RunCallTool(new RequestCallTool(Spawn, args));
            yield return Wait(call);
            var response = call.Result.Value!;
            Assert.AreEqual(ResponseStatus.Error, response.Status);
            StringAssert.Contains($"unity.find(\"{ParentName}\")", string.Join("\n", response.Content.Select(c => c.Text)) + response.GetMessage());
        }

        [Test]
        public void AnObjectKeptAcrossSceneLoadsIsReachable()
        {
            var kept = new GameObject("RqlRuntimeKept");
            _created.Add(kept);
            UnityEngine.Object.DontDestroyOnLoad(kept);
            var roots = RqlRuntime.RootGameObjects();
            CollectionAssert.Contains(roots, kept, "the DontDestroyOnLoad scene's roots are roots");
            Assert.IsFalse(roots.Any(g => g.name == "[RQL probe]"), "the probe that reads that scene is not listed");
            Assert.AreSame(kept, RqlRuntime.FindGameObject(new object?[] { "RqlRuntimeKept" }, RqlRuntime.Engine));
        }

        [Test]
        public void EditorOnlyModulesAreLeftOut()
        {
            var modules = RqlRuntime.Engine.Modules.Select(m => m.Module).ToList();
            CollectionAssert.Contains(modules, typeof(UnityRuntimeModule).FullName);
            Assert.IsFalse(modules.Any(m => m.StartsWith("com.IvanMurzak.Unity.MCP.Editor", StringComparison.Ordinal)), string.Join("\n", modules));
        }

        // RQL builds classes through constructors; an engine class's may act on the engine (Ping sends, TouchScreenKeyboard opens).
        [Test]
        public void AnEngineClassIsNotBuiltThroughItsConstructor()
        {
            var engine = RqlRuntime.Engine;
            foreach (var (text, name) in new[]
            {
                ("{keyboard: {text: \"a\", keyboardType: \"Default\"}}", "TouchScreenKeyboard"),
                ("{keyboard: {}}", "TouchScreenKeyboard"),
                ("{any: {$type: \"UnityEngine.Logger\", logHandler: null}}", "Logger"),
                ("{loggers: [{logHandler: null}]}", "Logger"),
            })
            {
                Assert.IsFalse(engine.TryEvaluateValue(text, typeof(RqlRuntimeConstructed.Holder), out var built, out var error), text + " built " + built);
                StringAssert.EndsWith(name + " is an engine object and cannot be built from an object literal; " +
                    "its constructors take arguments and may act on the engine, so only C# code creates one", error);
            }
#if !UNITY_WEBGL
            Assert.IsFalse(engine.TryEvaluateValue("{address: \"127.0.0.1\"}", typeof(Ping), out _, out var refused));
            StringAssert.StartsWith("Ping is an engine object and cannot be built from an object literal; ", refused);
            Assert.IsEmpty(engine.LiteralShapes(typeof(Ping)));
#endif
        }

        // The keys of a class no literal builds would say one can be written.
        [Test]
        public void AnEngineClassIsDescribedByHowToGiveItNotByKeys()
        {
            var method = typeof(RqlRuntimeConstructed).GetMethod(nameof(RqlRuntimeConstructed.WaitFor))!;
            var description = RqlRuntime.Binding.Describe("wait", method, null)!.Description!;
            StringAssert.Contains("\nAsyncOperation — only C# code creates one; ref(\"AsyncOperation@…\") from a query result", description);
            StringAssert.Contains("\nMarker {Position Vector3}", description);
            StringAssert.DoesNotContain("allowSceneActivation", description);
        }

        [Test]
        public void APropertyNameIsItsName()
        {
            var engine = RqlRuntime.Engine;
            var health = new PropertyName("health");
            var presented = engine.Present(health);
            var shown = (presented.HasValue ? presented.Value : presented.Items![0])!.ToJsonString();
            Assert.AreEqual(Application.isEditor ? "\"health\"" : health.GetHashCode().ToString(), shown);
            foreach (var text in new[] { "\"health\"", "health", shown })
            {
                Assert.IsTrue(engine.TryEvaluateValue(text, typeof(PropertyName), out var value, out var error), text + ": " + error);
                Assert.AreEqual(health, value, text);
            }
            Assert.IsFalse(engine.TryEvaluateValue("{name: \"health\"}", typeof(PropertyName), out _, out _));
            Assert.IsTrue(engine.TryEvaluateValue("-12", typeof(PropertyName), out var negative, out var why), why);
            Assert.AreEqual(new PropertyName(-12), negative);
            Assert.IsTrue(engine.TryEvaluateValue("{\"health\": 1}", typeof(System.Collections.Generic.Dictionary<PropertyName, int>), out var map, out why), why);
            Assert.AreEqual(1, ((System.Collections.Generic.Dictionary<PropertyName, int>)map!)[health]);
            engine = RqlRuntime.Create();
            engine.AddSource("names", () => new[] { health, new PropertyName("speed") }, null, typeof(PropertyName[]));
            Assert.AreEqual(1, engine.Execute("names | where $ == \"health\"").Items!.Count, "compared with text");
        }

#pragma warning disable CS0618 // Type or member is obsolete
        [Test]
        public void TheBindingsOldNameWorks()
        {
            Runtime.Rql.ToolFormat.RqlToolBindingCore old = new Runtime.Rql.ToolFormat.RqlToolBindingCore(() => RqlRuntime.Engine);
            Assert.IsTrue(old.TryPresent(new Vector3(1, 2, 3), out var text));
            Assert.AreEqual("(1,2,3)", text.Replace(" ", ""));
            Assert.IsInstanceOf<com.IvanMurzak.McpPlugin.Rql.RqlToolBinding>(old);
        }

        public static int TakesInt(int count) => count;

        [UnityTest] // its first call may be one of plain values: the engine is made on the main thread, as in 1.17
        public IEnumerator TheBindingsOldNameReadsItsEngineOnTheMainThread()
        {
            var main = System.Threading.Thread.CurrentThread.ManagedThreadId;
            var threads = new List<int>();
            var old = new Runtime.Rql.ToolFormat.RqlToolBindingCore(() =>
            {
                lock (threads) threads.Add(System.Threading.Thread.CurrentThread.ManagedThreadId);
                return RqlRuntime.Engine;
            });
            var method = typeof(RqlRuntimeToolTests).GetMethod(nameof(TakesInt))!;
            var call = Task.Run(() => old.TryConvert(method, method.GetParameters()[0], JsonDocument.Parse("5").RootElement, out var value) ? value : null);
            while (!call.IsCompleted) yield return null;
            Assert.AreEqual(5, call.Result);
            CollectionAssert.AreEqual(new[] { main }, threads.Distinct());
        }
#pragma warning restore CS0618

        [Test]
        public void UserTypesAndStructsAreBuiltThroughTheirConstructors()
        {
            Assert.IsTrue(RqlRuntime.Engine.TryEvaluateValue("{marker: {position: [1, 2, 3]}, wait: {seconds: 2}, label: {text: \"t\"}}",
                typeof(RqlRuntimeConstructed.Holder), out var value, out var error), error);
            var holder = (RqlRuntimeConstructed.Holder)value!;
            Assert.AreEqual(new Vector3(1, 2, 3), holder.marker!.Position);
            Assert.AreEqual(2f, holder.wait!.Seconds);
            Assert.AreEqual("t", holder.label.Text);
        }

        [Test]
        public void AHostsLiteralKindAndAnAdaptersFactoryKeepTheirSay()
        {
            var engine = new RqlEngine(AccessorMode.Reflection);
            engine.Mutations.Enabled = true;
            engine.Mutations.LiteralKindOf = t => t == typeof(Logger) ? LiteralKind.Engine : t == typeof(TouchScreenKeyboard) ? LiteralKind.Value : (LiteralKind?)null;
            engine.Mutations.LiteralRefusalHint = t => "host advice";
            engine.AddModules(new[] { typeof(UnityRuntimeModule) });
            Assert.AreEqual(LiteralKind.Engine, engine.Mutations.LiteralKindOf(typeof(Logger)));
            Assert.AreEqual(LiteralKind.Value, engine.Mutations.LiteralKindOf(typeof(TouchScreenKeyboard)));
            Assert.IsNull(engine.Mutations.LiteralKindOf(typeof(GameObject)));
            Assert.IsNull(engine.Mutations.LiteralKindOf(typeof(Material)), "UnityEngine.Objects have their adapters");
            Assert.AreEqual("host advice", engine.Mutations.LiteralRefusalHint(typeof(GameObject)));
            Assert.AreEqual("host advice", engine.Mutations.LiteralRefusalHint(typeof(Logger)), "the host refused it");

            engine = RqlRuntime.Create();
            engine.AddAdapter(new RqlRuntimeConstructed.LoggerAdapter());
            Assert.IsTrue(engine.TryEvaluateValue("{filterLogType: \"Warning\"}", typeof(Logger), out var logger, out var error), error);
            Assert.AreEqual(LogType.Warning, ((Logger)logger!).filterLogType);
        }

        internal static IEnumerator Wait(Task task)
        {
            var until = Time.realtimeSinceStartup + 30;
            while (!task.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(task.IsCompleted, "the tool call finished");
        }
    }
}
