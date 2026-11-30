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
using System.Text.Json.Nodes;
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
        // Texts of McpPlugin's fallback conversion and of System.Text.Json: an agent must never see them.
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

        protected abstract global::Rql.Execution.RqlEngine ValueEngine { get; }

        // Once per fixture: building the tools (their JSON schemas) is most of the suite's time.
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
            com.IvanMurzak.Unity.MCP.Runtime.Rql.RqlRuntime.AllGameObjects(); // makes the hidden probe of DontDestroyOnLoad once
        }

        [OneTimeTearDown]
        public virtual void OneTimeTearDown()
        {
            EngineTypeMatrix.DestroyObjects(Destroy);
            var missing = EngineTypeGolden.NotProduced(GoldenName);
            EngineTypeGolden.Save(GoldenName);
            Debug.Log($"[engine types] {(InEditor ? "Editor" : "runtime")} binding, {Application.unityVersion}, {(EngineTypeMatrix.Full ? "full product" : "default shapes")}: "
                + $"{EngineTypeMatrix.Types.Count()} types; " + string.Join(", ", Counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Key + " " + c.Value)));
            Counts.Clear();
            Assert.IsEmpty(missing, "goldens nothing produced: " + string.Join("; ", missing));
        }

        McpToolManager NewTools() => new McpToolManager(NullLogger<McpToolManager>.Instance, Reflector, new ToolRunnerCollection(Reflector, null)) { ToolBinding = Tools.ToolBinding };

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
            if (test.KnownIssue != null) LogAssert.ignoreFailingMessages = true;
            var call = Call(test.Tool, test.Json);
            yield return Wait(call);
            var (status, text) = Outcome(call);
            if (test.KnownIssue != null)
            {
                if (test.Expected == null && status == ResponseStatus.Error && test.Error.All(text.Contains)) Assert.Fail("holds now, so the known issue should go: " + test.KnownIssue);
                Assert.Ignore(test.KnownIssue);
            }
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
        /// One type in every shape (T?, T[], List&lt;T&gt;?, in a class …) and direction: the argument reaches the method or is
        /// refused by name (arg), the result reaches the agent, sync and async (result), what was returned is accepted back (back),
        /// the schema says what is required (schema); nothing is logged as an error and no object is made or destroyed. One test per
        /// type: a test per cell costs an Editor frame each (thousands). What does not hold is in <see cref="EngineTypeMatrix.Rules"/>.
        /// </summary>
        [UnityTest]
        public IEnumerator Matrix([ValueSource(typeof(EngineTypeMatrix), nameof(EngineTypeMatrix.Types))] string type)
        {
            var adapter = ForeignAdapter(type);
            LogAssert.ignoreFailingMessages = true; // refusals are logged as errors; the console is checked below
            _tools.Clear();
            var failures = new List<string>();
            var rules = new Dictionary<EngineTypeMatrix.Rule, bool>(); // the known issues met, and whether one of their cells failed
            var objects = CountObjects();
            foreach (var shape in EngineTypeMatrix.Shapes(type))
            {
                var cell = Cell(type, shape, failures, rules);
                while (cell.MoveNext()) yield return cell.Current;
            }
            foreach (var rule in rules.Where(r => r.Key.NamesTypes && !r.Value).Select(r => r.Key))
                failures.Add($"{type}: every cell of a known issue holds now, so it should go: {rule.Pattern}: {rule.Reason}");
            if (EngineTypeMatrix.RuleOf(type + ": objects", InEditor) == null)
            {
                var now = CountObjects();
                for (var i = 0; i < now.Length; i++)
                    if (now[i] != objects[i]) failures.Add($"{type}: {now[i] - objects[i]} {Counted[i].Name} objects were made or destroyed");
            }
            if (adapter != null && failures.Count > 0 && failures.All(f => (f.Contains(": result: ") || f.Contains(": back: ") || ExtensionLiterals.Any(f.Contains)) && !f.Contains(": console: ") && !f.Contains(": threw ") && !f.Contains(": the method received ")))
                Assert.Ignore($"{adapter} of an installed extension decides how {type} is written: {string.Join("\n", failures)}");
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        // The types our extensions have adapters of. Another adapter that changes a row fails it.
        static readonly string[] OfExtensions = { "UnityEngine_Animation", "UnityEngine_Keyframe_", "UnityEngine_Animator_", "UnityEngine_MinMax", "UnityEngine_ParticleSystem_", "MainModule", "EmissionModule", "ShapeModule", "Burst" };

        // The only refusals of a row's own literal that are theirs: the ParticleSystem extension has its own forms.
        static readonly string[] ExtensionLiterals = { "expected a number or [min, max]", "expected a color, [color, color] or gradient keys" };

        /// <summary>An adapter of one of our extensions for the row's type or a member of it (the ParticleSystem extension's MinMaxCurve): the rows are the plugin's own forms.</summary>
        string? ForeignAdapter(string type)
        {
            var info = ValueEngine.Types.Info(EngineTypeMatrix.Row(type).ValueType);
            return info.ImplicitMembers.Select(m => ValueEngine.Types.Info(m.Type)).Prepend(info).SelectMany(i => i.Adapters)
                .FirstOrDefault(a => a.GetType().Assembly.GetName().Name is var name && name.StartsWith("com.IvanMurzak.Unity.MCP.", StringComparison.Ordinal)
                    && !name.StartsWith("com.IvanMurzak.Unity.MCP.Editor", StringComparison.Ordinal) && !name.StartsWith("com.IvanMurzak.Unity.MCP.Runtime", StringComparison.Ordinal)
                    && !name.StartsWith("com.IvanMurzak.Unity.MCP.Tests", StringComparison.Ordinal)
                    && OfExtensions.Any(a.GetType().Name.StartsWith))?.GetType().Name;
        }

        // RQL's own limit is 64 KB of items.
        const int MaxText = 100000;

        static readonly Type[] Counted = { typeof(GameObject), typeof(Material), typeof(Mesh), typeof(Texture), typeof(ScriptableObject), typeof(AudioClip) };

        static int[] CountObjects() => Counted.Select(t => Resources.FindObjectsOfTypeAll(t).Length).ToArray();

        // What ran, for the report.
        static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

        static void Count(string what) => Counts[what] = Counts.TryGetValue(what, out var n) ? n + 1 : 1;

        IEnumerator Cell(string type, string shapeName, List<string> failures, Dictionary<EngineTypeMatrix.Rule, bool> rules)
        {
            var name = type + ": " + shapeName;
            var shape = EngineTypeMatrix.Shape(type, shapeName, RefOf);
            var tools = NewTools();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EngineTypeGolden.Outcome(name + ": tools", null);
            foreach (var method in shape.Gives.Prepend(shape.Take))
                tools.AddTool(method.Name, ToolOf(method, schemas: EngineTypeMatrix.BuildsSchemas(type, shapeName)));
            Count("cells");
            EngineTypeGolden.Outcome(name + ": tools", new List<string>(), clock.ElapsedMilliseconds);

            var texts = new System.Text.StringBuilder(); // of a shape other than the bare type
            string? last = null;
            void Golden(string what, string text)
            {
                if (!EngineTypeGolden.On) return;
                text = EngineTypeGolden.Normal(text);
                if (text == last && what == nameof(EngineTypeSlot<int>.GiveAsync)) return; // the same as Give
                last = text;
                if (shapeName == "T") EngineTypeGolden.Check(GoldenName, name + "|" + what, text, failures);
                else texts.Append(what).Append('\t').Append(text).Append('\n');
            }

            // Run a direction: its checks add what failed; the rules decide what that means.
            IEnumerator Direction(string direction, Func<List<string>, IEnumerator> run)
            {
                var cell = name + ": " + direction;
                var rule = EngineTypeMatrix.RuleOf(cell, InEditor);
                if (rule != null && rule.Why != EngineTypeMatrix.Why.KnownIssue)
                {
                    Count(direction + " " + rule.Why);
                    yield break;
                }
                EngineTypeGolden.Outcome(cell, null);
                clock.Restart();
                var found = new List<string>();
                var logged = new List<string>();
                void Log(string text, string stack, LogType kind)
                {
                    // The tool manager's own report of a refused call is no console error of ours.
                    if (kind != LogType.Log && kind != LogType.Warning && !text.Contains("Parameter validation failed") && !text.Contains("Tool execution failed")) lock (logged) logged.Add(text);
                }
                Application.logMessageReceivedThreaded += Log;
                var steps = run(found);
                try
                {
                    while (true)
                    {
                        bool more;
                        try { more = steps.MoveNext(); }
                        catch (Exception e) { found.Add("threw " + e); break; }
                        if (!more) break;
                        yield return steps.Current;
                    }
                }
                finally { Application.logMessageReceivedThreaded -= Log; }
                found.AddRange(logged.Distinct().Select(l => "console: " + l));
                EngineTypeGolden.Outcome(cell, found, clock.ElapsedMilliseconds);
                if (rule == null) failures.AddRange(found.Select(f => cell + ": " + f));
                else failures.AddRange(found.Where(f => !rule.Explains(f)).Select(f => cell + ": " + f + " (not what its known issue is about: " + rule.Reason + ")"));
                if (rule != null) rules[rule] = rules.TryGetValue(rule, out var failed) && failed || found.Count > 0;
                Count(direction + (rule != null && found.Count > 0 ? " KnownIssue" : direction == "arg" && shape.Refuse != null ? " refused" : " run"));
            }

            IEnumerator Schema(List<string> found)
            {
                var tool = tools.RunListTool(new RequestListTool()).Result.Value!.Single(t => t.Name == shape.Take.Name);
                var schema = tool.InputSchema;
                Golden("schema", tool.Description + "\n" + schema.GetRawText());
                var required = schema.TryGetProperty("required", out var names) && names.EnumerateArray().Any(n => n.GetString() == "value");
                if (required != shape.Required) found.Add($"required is {required}: {schema.GetRawText()}");
                var property = schema.GetProperty("properties").GetProperty("value").GetProperty("type");
                if (property.ValueKind != JsonValueKind.String || schema.GetRawText().Contains("\"null\"")) found.Add("schema type: " + schema.GetRawText());
                yield break;
            }

            IEnumerator Arguments(List<string> found)
            {
                foreach (var form in shape.Forms)
                {
                    var json = form == null ? "{}" : "{\"value\": " + form + "}";
                    EngineTypeTools.Received = EngineTypeTools.NotCalled;
                    var call = Call(tools, shape.Take.Name, json);
                    for (var wait = Wait(call); wait.MoveNext();) yield return wait.Current;
                    var (status, text) = Outcome(call);
                    if (EngineTypeGolden.On) Golden("arg " + EngineTypeGolden.Normal(json), status == ResponseStatus.Success ? "took " + Show(EngineTypeTools.Received) : text);
                    if (shape.Refuse == null)
                    {
                        if (status != ResponseStatus.Success) found.Add($"{json} refused: {text}");
                        else if (!Same(shape.Value, EngineTypeTools.Received)) found.Add($"{json}: expected {Show(shape.Value)}, the method received {Show(EngineTypeTools.Received)}");
                        continue;
                    }
                    if (status == ResponseStatus.Success) found.Add($"{json} was accepted as {Show(EngineTypeTools.Received)}");
                    else if (EngineTypeTools.Received != EngineTypeTools.NotCalled) found.Add($"{json}: the method ran and failed: {text}");
                    else if (!text.Contains("'value'") || !text.Contains(shape.Refuse)) found.Add($"{json}: the refusal does not name 'value' and {shape.Refuse}: {text}");
                    foreach (var foreign in ForeignErrors.Where(text.Contains)) found.Add($"{json}: a foreign error ({foreign}): {text}");
                }
            }

            IEnumerator Results(List<string> found)
            {
                shape.Store();
                foreach (var give in shape.Gives)
                {
                    var call = Call(tools, give.Name, "{}");
                    for (var wait = Wait(call); wait.MoveNext();) yield return wait.Current;
                    var (status, text) = Outcome(call);
                    Golden(give.Name, text);
                    if (status != ResponseStatus.Success) found.Add($"{give.Name} failed: {text}");
                    if (text.Length > MaxText) found.Add($"{give.Name}: a text of {text.Length} characters");
                    foreach (var part in shape.Texts)
                        if (!text.Contains(part)) found.Add($"{give.Name}: no {part} in {text}");
                }
            }

            IEnumerator Back(List<string> found)
            {
                shape.Store();
                var give = Call(tools, shape.Gives[0].Name, "{}");
                for (var wait = Wait(give); wait.MoveNext();) yield return wait.Current;
                // What the agent read, given back: an object as its $ref, a value as its text.
                var back = shape.Value is UnityEngine.Object o ? $"ref(\"{RefOf(o)}\")" : Outcome(give).text;
                if (back.Length > MaxText) yield break; // reported by Results
                EngineTypeTools.Received = EngineTypeTools.NotCalled;
                var call = Call(tools, shape.Take.Name, "{\"value\": " + JsonSerializer.Serialize(back) + "}");
                for (var wait = Wait(call); wait.MoveNext();) yield return wait.Current;
                var (status, text) = Outcome(call);
                if (EngineTypeGolden.On) Golden("back", status == ResponseStatus.Success ? "took " + Show(EngineTypeTools.Received) : text);
                if (status != ResponseStatus.Success) found.Add($"round trip of {back} refused: {text}");
                else if (!Same(shape.Value, EngineTypeTools.Received)) found.Add($"round trip of {back}: the method received {Show(EngineTypeTools.Received)}");
            }

            var directions = new List<(string, Func<List<string>, IEnumerator>)> { ("schema", Schema) };
            if (shape.Unsupported != null) Count("arg Unsupported");
            else if (shape.Forms.Length > 0) directions.Add(("arg", Arguments));
            if (shape.Gives.Length > 0) directions.Add(("result", Results));
            if (shape.RoundTrip) directions.Add(("back", Back));
            foreach (var (direction, run) in directions)
            {
                var steps = Direction(direction, run);
                while (steps.MoveNext()) yield return steps.Current;
            }
            if (texts.Length > 0) EngineTypeGolden.Check(GoldenName, name, texts.ToString(), failures, brief: true);
        }

        /// <summary>The tools the plugin itself lists.</summary>
        protected abstract IToolManager OwnTools();

        [Test]
        public void OwnToolsList()
        {
            if (!EngineTypeGolden.On) Assert.Ignore("goldens are opt-in (UNITY_MCP_GOLDEN)");
            var failures = new List<string>();
            var tools = OwnTools();
            var listed = tools.RunListTool(new RequestListTool()).Result.Value!;
            // Other packages' tools are theirs to pin.
            var own = tools.GetAllTools().OfType<RunTool>().Where(t => t.Method?.DeclaringType?.Assembly.GetName().Name is "com.IvanMurzak.Unity.MCP.Editor" or "com.IvanMurzak.Unity.MCP.Runtime")
                .Select(t => t.Name).ToHashSet();
            EngineTypeGolden.Check(GoldenName, "tools/list", string.Join(" ", own.OrderBy(n => n, StringComparer.Ordinal)), failures);
            foreach (var tool in listed.Where(t => own.Contains(t.Name)))
                EngineTypeGolden.Check(GoldenName, "tools/list|" + tool.Name, tool.Title + "\n" + tool.Description + "\n" + tool.InputSchema.GetRawText() + "\n" + tool.OutputSchema?.GetRawText(), failures);
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }

        readonly Dictionary<MethodInfo, IRunTool> _tools = new Dictionary<MethodInfo, IRunTool>(); // of the type under test

        IRunTool ToolOf(MethodInfo method, bool schemas)
        {
            if (_tools.TryGetValue(method, out var tool)) return tool;
            return _tools[method] = schemas ? RunTool.CreateFromStaticMethod(Reflector, null, method.Name, method) : new SchemalessTool(Reflector, method);
        }

        /// <summary>A tool without JSON schemas of its own, which the binding replaces and which take most of the time to make.</summary>
        sealed class SchemalessTool : RunTool
        {
            public SchemalessTool(Reflector reflector, MethodInfo method) : base(reflector, null, method.Name, method) { }
            protected override JsonNode? CreateInputSchema(Reflector reflector, MethodInfo methodInfo) => new JsonObject { ["type"] = "object" };
            protected override JsonNode? CreateOutputSchema(Reflector reflector, MethodInfo methodInfo) => null;
        }

        /// <summary>The file of the goldens of the binding under test.</summary>
        string GoldenName => InEditor ? "editor" : "runtime";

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
            var tools = NewTools();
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

        public static string TakePlain(int count, double rate, bool on, string text, DayOfWeek day, List<string> names, Vector3 at, Color? tint = null) =>
            $"{count} {rate} {on} {text} {day} {names.Count} {at.y} {tint?.g}";

        public static Dictionary<string, List<Vector3>> GivePlain(string name, Vector3 at) => new Dictionary<string, List<Vector3>> { [name] = new List<Vector3> { at } };

        /// <summary>A tool of plain data answers while the main thread is busy (a modal dialog, a long build).</summary>
        [Test]
        public void PlainDataNeedsNoMainThread()
        {
            var tools = NewTools();
            foreach (var (name, method) in new[] { ("plain-take", nameof(TakePlain)), ("plain-give", nameof(GivePlain)) })
                tools.AddTool(name, ToolOf(typeof(EngineTypeBindingSuite).GetMethod(method)!, schemas: true));
            tools.RunListTool(new RequestListTool()).Wait(); // the engine is made on the main thread
            foreach (var (tool, json, expected) in new[]
            {
                ("plain-take", "{\"count\": 3, \"rate\": 0.5, \"on\": true, \"text\": \"a b\", \"day\": 5, \"names\": [\"x\", \"y\"], \"at\": \"(1, 2, 3)\", \"tint\": [0, 0.5, 0, 1]}", "3 0.5 True a b Friday 2 2 0.5"),
                ("plain-give", "{\"name\": \"k\", \"at\": \"(1, 2, 3)\"}", "{k:[\"(1, 2, 3)\"]}"),
            })
            {
                var call = Task.Run(() => Call(tools, tool, json)); // and the main thread waits here
                Assert.IsTrue(call.Wait(10000), tool + " waited for the main thread");
                var (status, text) = Outcome(call);
                Assert.AreEqual(ResponseStatus.Success, status, text);
                Assert.AreEqual(expected, text.Trim());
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

        protected static IEnumerator Wait(Task task) => RqlRuntimeToolTests.Wait(task);

        protected static void AssertSame(object? expected, object? actual, string context) =>
            Assert.IsTrue(Same(expected, actual), $"{context}: expected {Show(expected)}, the method received {Show(actual)}");

        // Exact equality, member by member for the suite's classes and collections (Unity's == on vectors is approximate,
        // Equals is exact).
        static bool Same(object? a, object? b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (ViewOf(a) is {} view) return ViewOf(b) == view && Same(view(a), view(b));
            if (a is Gradient g && b is Gradient h) return Same(g.colorKeys, h.colorKeys) && Same(g.alphaKeys, h.alphaKeys);
            if (a is AnimationCurve c && b is AnimationCurve d) return Same(Keys(c), Keys(d));
            if (a is UnityEngine.Object || a is string) return a.Equals(b);
            if (a is IDictionary m && b is IDictionary n)
                return m.Count == n.Count && m.Keys.Cast<object>().All(k => n.Contains(k) && Same(m[k], n[k]));
            if (a is Array m1 && b is Array m2 && (m1.Rank != m2.Rank || Enumerable.Range(0, m1.Rank).Any(d => m1.GetLength(d) != m2.GetLength(d)))) return false;
            if (a is IEnumerable x && b is IEnumerable y)
            {
                var left = x.Cast<object?>().ToList();
                var right = y.Cast<object?>().ToList();
                return left.Count == right.Count && left.Zip(right, Same).All(s => s);
            }
            if (a.GetType() != b.GetType()) return false;
            return IsSuiteType(a) || IsTuple(a) ? Same(Members(a).Select(p => p.value), Members(b).Select(p => p.value)) : a.Equals(b);
        }

        // Values of types without value equality are compared by what their row says (EngineTypeTraits.View); a subclass by its base's.
        static Func<object, object?>? ViewOf(object o)
        {
            for (var t = o.GetType(); t != null; t = t.BaseType)
                if (EngineTypeMatrix.Views.TryGetValue(t, out var view)) return view;
            return null;
        }

        static IEnumerable<object> Keys(AnimationCurve curve) => curve.keys.Select(k => (object)(k.time, k.value));

        // Their own Equals compares the parts by Equals.
        static bool IsTuple(object o) => o.GetType().IsGenericType && (o is System.Runtime.CompilerServices.ITuple || o.GetType().GetGenericTypeDefinition() == typeof(KeyValuePair<,>));

        static bool IsSuiteType(object o) => !o.GetType().IsEnum && (o.GetType().Namespace ?? "").StartsWith(typeof(EngineTypeBindingSuite).Namespace!, StringComparison.Ordinal);

        static IEnumerable<(string name, object? value)> Members(object o)
        {
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;
            foreach (var f in o.GetType().GetFields(Flags).OrderBy(f => f.Name, StringComparer.Ordinal)) yield return (f.Name, f.GetValue(o));
            foreach (var p in o.GetType().GetProperties(Flags).Where(p => p.GetIndexParameters().Length == 0).OrderBy(p => p.Name, StringComparer.Ordinal)) yield return (p.Name, p.GetValue(o));
        }

        static string Show(object? value)
        {
            if (value != null && ViewOf(value) is {} view) return value.GetType().Name + " " + view(value);
            switch (value)
            {
                case null: return "null";
                case string s: return s;
                case UnityEngine.Object o: return o.GetType().Name + " " + (o == null ? "(destroyed)" : o.name);
                case Vector3 v: return $"Vector3({v.x:R}, {v.y:R}, {v.z:R})";
                case AnimationCurve c: return "AnimationCurve[" + string.Join(", ", Keys(c)) + "]";
                case IDictionary m: return "{" + string.Join(", ", m.Keys.Cast<object>().Select(k => k + ": " + Show(m[k]))) + "}";
                case IEnumerable list when !(value is UnityEngine.Object): return "[" + string.Join(", ", list.Cast<object?>().Take(20).Select(Show)) + "]";
            }
            return IsSuiteType(value) || IsTuple(value)
                ? value.GetType().Name + " {" + string.Join(", ", Members(value).Select(m => m.name + ": " + Show(m.value))) + "}"
                : value.GetType().Name + " " + value;
        }
    }
}
