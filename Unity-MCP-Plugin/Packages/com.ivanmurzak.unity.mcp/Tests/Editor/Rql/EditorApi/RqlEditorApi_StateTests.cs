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
using System.Text.Json;
using System.Text.RegularExpressions;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.Unity.MCP.Editor.API;
using com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Adapters;
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.EditorApi
{
    public class RqlEditorApi_StateTests : AdapterTestBase
    {
        [Test]
        public void EditorStateIsReadable()
        {
            Assert.AreEqual("false", Cell(Q("editor | select isPlaying")));
            Assert.AreEqual(Application.unityVersion, Cell(Q("editor | select unityVersion")));
        }

        [Test]
        public void SelectionIsReadAndWritten()
        {
            var a = new GameObject("A");
            var b = new GameObject("B");
            var aRef = Cell(Q("objects | where name == \"A\" | select $ref"));
            var bRef = Cell(Q("objects | where name == \"B\" | select $ref"));
            AssertOk(M($"editor | set selection = [ref(\"{aRef}\"), ref(\"{bRef}\")]"));
            CollectionAssert.AreEquivalent(new Object[] { a, b }, Selection.objects);
            Assert.AreEqual("2", Cell(Q("editor | select selection.count()")));
            AssertOk(M("editor | set selection = []"));
            Assert.AreEqual(0, Selection.objects.Length);
        }

        [Test]
        public void SchemaDescribesSourcesByName()
        {
            var editor = RqlUnitySchema.Render(RqlUnity.Engine, "editor");
            StringAssert.Contains("OpenScene(", editor);
            StringAssert.Contains("isPlaying", editor);
            StringAssert.Contains("Message", RqlUnitySchema.Render(RqlUnity.Engine, "console"));
        }

        [Test]
        public void ComponentTypesListAddableTypes()
        {
            Assert.AreEqual("Rigidbody", Cell(Q("componentTypes | where name == \"Rigidbody\" | select name")));
            Assert.AreEqual(0, Q("componentTypes | where name == \"Component\" | select name").Rows!.Count);
        }

        [Test]
        public void ShadersIncludeBuiltIns()
        {
            Assert.Greater(Q("shaders | where name starts-with \"Hidden/\" | select name").Rows!.Count, 0);
        }

        [Test]
        public void ConsoleEntriesAreQueryableAndClearable()
        {
            Debug.Log("rql console probe 1234");
            Assert.AreEqual("rql console probe 1234", Cell(Q("console | where message contains \"probe 1234\" | select message")));
            AssertOk(M("editor | call ClearConsole()"));
            Assert.AreEqual(0, Q("console | where message contains \"probe 1234\" | select message").Rows!.Count);
        }

        [Test]
        public void ConsoleSequenceSupportsIncrementalReads()
        {
            var marker = System.Guid.NewGuid().ToString("N");
            Debug.Log($"cursor-first {marker}");
            UnityMcpPluginEditor.Instance.LogCollector!.Save();
            var first = Cell(Q($"console | where message contains \"cursor-first {marker}\" | select sequence"));
            Debug.Log($"cursor-second {marker}");
            UnityMcpPluginEditor.Instance.LogCollector!.Save();
            var newer = Table(Q($"console | where sequence > {first} and message contains \"{marker}\" | select message"));
            StringAssert.Contains("cursor-second", newer);
            StringAssert.DoesNotContain("cursor-first", newer);
        }

        [Test]
        public void CreateGameObjectAtAPosition()
        {
            AssertOk(M("editor | call CreateGameObject(\"Spot\", null, \"Sphere\", \"(1, 2, 3)\")"));
            var go = GameObject.Find("Spot");
            Assert.AreEqual(new Vector3(1, 2, 3), go.transform.localPosition);
            Assert.IsNotNull(go.GetComponent<MeshFilter>());
        }

        // The echo McpToolManager logs for each tool response stays out of the console source (an agent's own failed call is
        // not an Editor error); other entries stay.
        [Test]
        public void ConsoleLeavesOutTheToolResponseEchoes()
        {
            var marker = System.Guid.NewGuid().ToString("N");
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            Debug.LogError($"fail: [AI] McpToolManager Error Response to AI:\nerror syntax-error {marker}");
            Debug.LogError($"real error {marker}");
            UnityMcpPluginEditor.Instance.LogCollector!.Save();
            var rows = Table(Q($"console | where message contains \"{marker}\" | select message"));
            StringAssert.Contains("real error", rows);
            StringAssert.DoesNotContain("McpToolManager", rows);
        }

        // McpPlugin logs a failed tool call as the exception plus an error line ("Tool execution failed for '…'"): both stay
        // out of the console source (the agent got that answer already); other plugin errors stay.
        [Test]
        public void ConsoleLeavesOutTheToolFailureEchoes()
        {
            var marker = System.Guid.NewGuid().ToString("N");
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var logger = new com.IvanMurzak.Unity.MCP.Utils.UnityLogger("com.IvanMurzak.McpPlugin.ToolRunnerCollection");
            Microsoft.Extensions.Logging.LoggerExtensions.LogError(logger, new System.InvalidOperationException($"boom {marker}"),
                $"Tool execution failed for 'C# / Execute': boom {marker}");
            Microsoft.Extensions.Logging.LoggerExtensions.LogError(logger, $"Parameter validation failed for tool 'RQL / Query': bad {marker}");
            Microsoft.Extensions.Logging.LoggerExtensions.LogError(logger, $"plugin error {marker}");
            UnityMcpPluginEditor.Instance.LogCollector!.Save();
            var rows = Table(Q($"console | where message contains \"{marker}\" | select logType message"));
            StringAssert.Contains("plugin error", rows);
            StringAssert.DoesNotContain("boom", rows);
            StringAssert.DoesNotContain("Parameter validation", rows);
        }

        // The echoes are never captured, so they cannot take the entry limit: a busy session that logged MaxLogEntries echoes
        // after a real entry still returns it.
        [Test]
        public void ConsoleLeavesOutTheEchoesBeforeItsLimit()
        {
            var marker = System.Guid.NewGuid().ToString("N");
            Debug.Log($"real entry {marker}");
            for (int i = 0; i < RqlEditorApi.MaxLogEntries; i++)
                Debug.Log($"[AI] McpToolManager Success Response to AI: {marker} {i}");
            UnityMcpPluginEditor.Instance.LogCollector!.Save();
            var rows = Q($"console | where message contains \"{marker}\" | select message");
            Assert.AreEqual(1, rows.Rows!.Count, Table(rows));
            Assert.AreEqual($"real entry {marker}", Cell(rows));
        }

        // DEV-358: an entry the collector never captured (logged before the plugin started, such as an assembly-load error)
        // is still in the Unity Console window, and so in the console source.
        [Test]
        public void ConsoleShowsTheConsoleWindowEntriesTheCollectorMissed()
        {
            var marker = System.Guid.NewGuid().ToString("N");
            LogAssert.ignoreFailingMessages = true;
            Debug.LogError($"logged before the plugin {marker}");
            UnityMcpPluginEditor.Instance.LogCollector!.Clear(); // the collector no longer has it; the window still does
            Assert.IsNotNull(UnityConsoleWindow.Read(), "UnityEditor.LogEntries is not readable");
            var rows = Q($"console | where message contains \"{marker}\" | select logType message sequence");
            Assert.AreEqual(1, rows.Rows!.Count, Table(rows));
            Assert.That(Cell(rows, 0, 0), Is.EqualTo("Error").Or.EqualTo("0")); // LogType.Error, as name or number
            Assert.AreEqual($"logged before the plugin {marker}", Cell(rows, 0, 1));
            Assert.AreEqual("0", Cell(rows, 0, 2));
        }

        // A Console window row the collector holds is listed once; rows of the window's own come in order, at the time of
        // the matched entry before them; the echoes are skipped; the newest entries are kept.
        [Test]
        public void ConsoleMergesTheWindowWithTheCapturedEntries()
        {
            var started = new System.DateTime(2026, 1, 1, 10, 0, 0);
            var captured = new[]
            {
                new LogEntry(LogType.Log, "first", started.AddMinutes(1)) { Sequence = 1 },
                new LogEntry(LogType.Warning, "second\nmore lines", started.AddMinutes(2)) { Sequence = 2 },
            };
            var window = new[]
            {
                new ConsoleWindowEntry(LogType.Error, "Assembly 'Broken' failed to load"),
                new ConsoleWindowEntry(LogType.Log, "first"),
                new ConsoleWindowEntry(LogType.Exception, "InvalidOperationException: boom"),
                new ConsoleWindowEntry(LogType.Error, "fail: [10:01:30:0000] [AI] ToolRunnerCollection Tool execution failed for 'X': boom"),
                new ConsoleWindowEntry(LogType.Log, "fail: [AI] McpToolManager Error Response to AI: x"),
                new ConsoleWindowEntry(LogType.Error, "after first"),
                new ConsoleWindowEntry(LogType.Warning, "second\nmore lines"),
                new ConsoleWindowEntry(LogType.Error, "after second"),
            };
            var leftOut = new System.Collections.Generic.Dictionary<string, int> { ["InvalidOperationException: boom"] = 1 };

            var merged = RqlEditorApi.MergeConsole(captured, window, leftOut, 10, started);
            CollectionAssert.AreEqual(
                new[] { "Assembly 'Broken' failed to load", "first", "after first", "second\nmore lines", "after second" },
                System.Linq.Enumerable.Select(merged, e => e.Message));
            Assert.AreEqual(started, merged[0].Timestamp);
            Assert.AreEqual(LogType.Error, merged[0].LogType);
            Assert.AreEqual(0, merged[0].Sequence);
            Assert.AreEqual(started.AddMinutes(1), merged[2].Timestamp);
            Assert.AreEqual(started.AddMinutes(2), merged[4].Timestamp);

            // A second occurrence of a left-out line is a real entry; the limit keeps the newest.
            var twice = new[] { window[2], window[2] };
            var leftOutOnce = new System.Collections.Generic.Dictionary<string, int> { ["InvalidOperationException: boom"] = 1 };
            Assert.AreEqual(1, RqlEditorApi.MergeConsole(System.Array.Empty<LogEntry>(), twice, leftOutOnce, 10, started).Count);
            var newest = RqlEditorApi.MergeConsole(captured, window, new System.Collections.Generic.Dictionary<string, int>(), 2, started);
            CollectionAssert.AreEqual(new[] { "second\nmore lines", "after second" }, System.Linq.Enumerable.Select(newest, e => e.Message));
        }

        // The Console window's mode bits map to the LogType it shows; the stack trace is split off the row text.
        [Test]
        public void ConsoleWindowRowsMapModeAndStackTrace()
        {
            Assert.AreEqual(LogType.Error, UnityConsoleWindow.LogTypeOf(1 << 11)); // ScriptCompileError
            Assert.AreEqual(LogType.Error, UnityConsoleWindow.LogTypeOf(1 << 8));  // ScriptingError
            Assert.AreEqual(LogType.Exception, UnityConsoleWindow.LogTypeOf((1 << 8) | (1 << 17)));
            Assert.AreEqual(LogType.Assert, UnityConsoleWindow.LogTypeOf(1 << 21));
            Assert.AreEqual(LogType.Warning, UnityConsoleWindow.LogTypeOf(1 << 12)); // ScriptCompileWarning
            Assert.AreEqual(LogType.Log, UnityConsoleWindow.LogTypeOf(1 << 10));    // ScriptingLog

            var row = UnityConsoleWindow.ToRow("<b>bold</b> text\nUnityEngine.Debug:Log (object)\n", 1 << 10, "<b>bold</b> text\n".Length);
            Assert.AreEqual("bold text", row.Message);
            Assert.AreEqual("UnityEngine.Debug:Log (object)\n", row.StackTrace);
            Assert.AreEqual("Assets/A.cs(1,1): error CS1002", UnityConsoleWindow.ToRow("Assets/A.cs(1,1): error CS1002\n", 1 << 11, 0).Message);
        }

        // Tags and Layers: read the lists, add a layer / tag, and use the layer by name. The test project's TagManager is
        // restored afterwards.
        [Test]
        public void LayersAndTagsAreListedAndAdded()
        {
            var manager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0];
            var saved = EditorJsonUtility.ToJson(manager);
            try
            {
                StringAssert.Contains("Default", Table(Q("editor | select layers")));
                StringAssert.Contains("MainCamera", Table(Q("editor | select tags")));

                var index = int.Parse(Cell(M("editor | call AddLayer(\"RqlTestLayer\")"), 0, 2));
                Assert.AreEqual(index, LayerMask.NameToLayer("RqlTestLayer"));
                Assert.GreaterOrEqual(index, 8);
                Assert.AreEqual(index.ToString(), Cell(M("editor | call AddLayer(\"RqlTestLayer\")"), 0, 2)); // already there
                AssertFails(M("editor | call AddLayer(\"\")"), "invalid-value", "cannot be empty");

                var go = new GameObject("Layered");
                AssertOk(M("objects | where name == \"Layered\" | set layerName = \"RqlTestLayer\""));
                Assert.AreEqual(index, go.layer);

                Assert.AreEqual("true", Cell(M("editor | call AddTag(\"RqlTestTag\")"), 0, 2));
                Assert.AreEqual("false", Cell(M("editor | call AddTag(\"RqlTestTag\")"), 0, 2));
                AssertOk(M("objects | where name == \"Layered\" | set tag = \"RqlTestTag\""));
                Assert.AreEqual("RqlTestTag", go.tag);
            }
            finally
            {
                EditorJsonUtility.FromJsonOverwrite(saved, manager);
                EditorUtility.SetDirty(manager);
                AssetDatabase.SaveAssets();
            }
            Assert.AreEqual(-1, LayerMask.NameToLayer("RqlTestLayer"), "the TagManager was restored");
        }

        // rql-mutate's limit of 200 targets: the hint names the tool's max_targets argument with the matched count, which
        // raises it.
        [Test]
        public void MaxTargetsRaisesTheMutationLimit()
        {
            const int Count = RqlUnity.DefaultMaxTargets + 5;
            var root = new GameObject("Many");
            for (int i = 0; i < Count; i++) new GameObject("M" + i).transform.SetParent(root.transform, false);
            const string Query = "objects | where name == \"Many\" | get children | set active = false";
            var limited = RqlUnity.Mutate(Query);
            AssertFails(limited, "mutation-limit");
            StringAssert.Contains($"pass max_targets = {Count}", Table(limited));
            StringAssert.DoesNotContain("budgets.", Table(limited));
            Assert.IsTrue(root.transform.GetChild(0).gameObject.activeSelf);
            AssertOk(RqlUnity.Mutate(Query, maxTargets: Count));
            Assert.IsFalse(root.transform.GetChild(Count - 1).gameObject.activeSelf);
            // Fewer than the default needs no max_targets.
            AssertOk(RqlUnity.Mutate("objects | where name == \"Many\" | get children | first 160 | set active = true"));
            Assert.IsTrue(root.transform.GetChild(159).gameObject.activeSelf);
            Assert.IsFalse(root.transform.GetChild(160).gameObject.activeSelf);
        }

        // max_targets outside 1 … the host ceiling is refused before anything runs; the tool's omitted argument is the default.
        [Test]
        public void MaxTargetsOutOfRangeIsRefused()
        {
            var go = new GameObject("Limited");
            const string Query = "objects | where name == \"Limited\" | set active = false";
            AssertFails(RqlUnity.Mutate(Query, maxTargets: 0), "invalid-value", "max_targets");
            AssertFails(RqlUnity.Mutate(Query, maxTargets: RqlUnity.HardMaxTargets + 1), "invalid-value");
            Assert.IsTrue(go.activeSelf);

            // The plugin logs every error reply it sends to the agent.
            LogAssert.Expect(LogType.Error, new Regex("invalid-value: max_targets must be from 1"));
            var zero = CallThroughMcpPlugin(Tool_Rql.MutateToolId, JsonSerializer.Serialize(new { query = Query, max_targets = 0 }));
            Assert.AreEqual(ResponseStatus.Error, zero.Value!.Status, Text(zero.Value));
            StringAssert.Contains("invalid-value", Text(zero.Value));
            Assert.IsTrue(go.activeSelf);
            var omitted = CallThroughMcpPlugin(Tool_Rql.MutateToolId, JsonSerializer.Serialize(new { query = Query }));
            Assert.AreEqual(ResponseStatus.Success, omitted.Value!.Status, Text(omitted.Value));
            Assert.IsFalse(go.activeSelf);
        }

        [Test]
        public void ExecuteMenuItemReportsMissingItems()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("no menu named 'No/Such/Menu'"));
            var r = M("editor | call ExecuteMenuItem(\"No/Such/Menu\")");
            AssertOk(r);
            StringAssert.Contains("false", Table(r));
        }
    }
}
