/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Collections;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using com.IvanMurzak.Unity.MCP.Editor.API;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using com.IvanMurzak.Unity.MCP.Editor.Tests.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    [TestFixture]
    public class ToolListTests : BaseTest
    {
        bool? _originalToolListEnabled;

        [UnitySetUp]
        public override IEnumerator SetUp()
        {
            yield return base.SetUp();

            var toolManager = UnityMcpPluginEditor.Instance.Tools;
            Assert.IsNotNull(toolManager, "ToolManager should not be null");

            _originalToolListEnabled = toolManager!.IsToolVisible(Tool_Tool.ToolListId);
            toolManager.SetToolVisible(Tool_Tool.ToolListId, true);
            UnityMcpPluginEditor.Instance.Save();
        }

        [UnityTearDown]
        public override IEnumerator TearDown()
        {
            var toolManager = UnityMcpPluginEditor.Instance.Tools;
            if (toolManager != null && _originalToolListEnabled.HasValue)
            {
                toolManager.SetToolVisible(Tool_Tool.ToolListId, _originalToolListEnabled.Value);
                UnityMcpPluginEditor.Instance.Save();
            }

            yield return base.TearDown();
        }

        // Wave 6: asked which tools are hidden, an agent read the plugin's config file through csharp-exec; the list says it.
        [UnityTest]
        public IEnumerator List_ReportsVisibility()
        {
            yield return null;

            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            var hidden = Tool_Tool.ToolSetEnabledStateId;
            var wasVisible = toolManager.IsToolVisible(hidden);
            toolManager.SetToolVisible(hidden, false);
            try
            {
                var json = RunTool(Tool_Tool.ToolListId, "{}").Value!.ToolResultJson();
                using var doc = JsonDocument.Parse(json);
                bool? VisibleOf(string name)
                {
                    foreach (var t in GetResultArray(doc).EnumerateArray())
                        if (t.TryGetPropertyCI("name", out var n) && n.GetString() == name)
                            return t.TryGetPropertyCI("visible", out var v) ? v.GetBoolean() : (bool?)null;
                    return null;
                }
                Assert.AreEqual(false, VisibleOf(hidden), json);
                Assert.AreEqual(true, VisibleOf(Tool_Tool.ToolListId), json);
                var listTool = toolManager.GetAllTools().First(t => t.Name == Tool_Tool.ToolListId);
                StringAssert.Contains(Tool_Tool.HiddenToolHint, listTool.Description);
            }
            finally { toolManager.SetToolVisible(hidden, wasVisible); }
        }

        [UnityTest]
        public IEnumerator List_NoArgs_ReturnsAllTools()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, "{}").Value!.ToolResultJson();
            using var doc = JsonDocument.Parse(json);
            var root = GetResultArray(doc);

            Assert.IsTrue(root.GetArrayLength() > 0, "Should return at least one tool");
        }

        [UnityTest]
        public IEnumerator List_NoArgs_ContainsOnlyNames()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, "{}").Value!.ToolResultJson();
            using var doc = JsonDocument.Parse(json);
            var first = GetResultArray(doc)[0];

            Assert.IsTrue(first.TryGetPropertyCI("name", out _), "Each tool should have a name");

            var hasDescription = first.TryGetPropertyCI("description", out var desc) &&
                                 desc.ValueKind != JsonValueKind.Null;
            Assert.IsFalse(hasDescription, "Description should not be included by default");

            var hasInputs = first.TryGetPropertyCI("inputs", out var inputs) &&
                            inputs.ValueKind != JsonValueKind.Null;
            Assert.IsFalse(hasInputs, "Inputs should not be included by default");
        }

        [UnityTest]
        public IEnumerator List_IncludeDescription_ReturnsDescriptions()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""includeDescription"": true
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            var hasAnyDescription = false;
            for (int i = 0; i < arr.GetArrayLength(); i++)
            {
                if (arr[i].TryGetPropertyCI("description", out var desc) &&
                    desc.ValueKind == JsonValueKind.String &&
                    desc.GetString()!.Length > 0)
                {
                    hasAnyDescription = true;
                    break;
                }
            }

            Assert.IsTrue(hasAnyDescription, "At least one tool should have a description");
        }

        [UnityTest]
        public IEnumerator List_IncludeInputs_ReturnsInputNames()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""includeInputs"": ""Inputs""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            var hasAnyInputs = false;
            for (int i = 0; i < arr.GetArrayLength(); i++)
            {
                if (arr[i].TryGetPropertyCI("inputs", out var inputs) &&
                    inputs.ValueKind == JsonValueKind.Array &&
                    inputs.GetArrayLength() > 0)
                {
                    var firstInput = inputs[0];
                    Assert.IsTrue(firstInput.TryGetPropertyCI("name", out _), "Input should have name");

                    var hasInputDesc = firstInput.TryGetPropertyCI("description", out var desc) &&
                                       desc.ValueKind != JsonValueKind.Null;
                    Assert.IsFalse(hasInputDesc, "Input description should not be included with 'Inputs' mode");

                    hasAnyInputs = true;
                    break;
                }
            }

            Assert.IsTrue(hasAnyInputs, "At least one tool should have inputs");
        }

        [UnityTest]
        public IEnumerator List_IncludeInputsWithDescription_ReturnsInputDescriptions()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""includeInputs"": ""InputsWithDescription""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            var hasAnyInputDescription = false;
            for (int i = 0; i < arr.GetArrayLength(); i++)
            {
                if (arr[i].TryGetPropertyCI("inputs", out var inputs) &&
                    inputs.ValueKind == JsonValueKind.Array)
                {
                    for (int j = 0; j < inputs.GetArrayLength(); j++)
                    {
                        if (inputs[j].TryGetPropertyCI("description", out var desc) &&
                            desc.ValueKind == JsonValueKind.String &&
                            desc.GetString()!.Length > 0)
                        {
                            hasAnyInputDescription = true;
                            break;
                        }
                    }
                }
                if (hasAnyInputDescription) break;
            }

            Assert.IsTrue(hasAnyInputDescription, "At least one input should have a description");
        }

        // DEV-369: the cloud path of unity-mcp-cli `tools` reads the hints here, as the direct path reads MCP tools/list annotations.
        [UnityTest]
        public IEnumerator List_IncludeHints_ReturnsReadOnlyAndDestructiveHints()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""includeHints"": true,
                ""includeDescription"": true,
                ""includeInputs"": ""InputsWithDescription""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            var checkedTools = 0;
            foreach (var t in GetResultArray(doc).EnumerateArray())
            {
                var name = t.GetPropertyCI("name").GetString()!;
                var tool = toolManager.GetAllTools().First(x => x.Name == name);
                Assert.AreEqual(tool.ReadOnlyHint, HintOf(t, "readOnlyHint"), $"{name} readOnlyHint\n{json}");
                Assert.AreEqual(tool.DestructiveHint, HintOf(t, "destructiveHint"), $"{name} destructiveHint\n{json}");
                checkedTools++;
            }
            Assert.Greater(checkedTools, 0, json);

            var listTool = GetResultArray(doc).EnumerateArray().First(t => t.GetPropertyCI("name").GetString() == Tool_Tool.ToolListId);
            Assert.AreEqual(true, HintOf(listTool, "readOnlyHint"), json);
            Assert.AreEqual(false, HintOf(listTool, "destructiveHint"), json);
        }

        // unity-mcp-cli before DEV-369 parses this text with strict patterns ("name|false" rows of a call without arguments,
        // {Name:..,Visible:..,Description:..,Inputs:[..]} records of the cloud path): without includeHints it stays as it was.
        [UnityTest]
        public IEnumerator List_WithoutIncludeHints_TextIsUnchanged()
        {
            yield return null;

            foreach (var args in new[] { "{}", @"{ ""includeDescription"": true, ""includeInputs"": ""InputsWithDescription"" }" })
            {
                var text = string.Join("\n", RunTool(Tool_Tool.ToolListId, args).Value!.Content.Where(c => c.Text != null).Select(c => c.Text));
                StringAssert.DoesNotContain(",ReadOnlyHint:", text, args);
                StringAssert.DoesNotContain("|ReadOnlyHint", text, args);
                StringAssert.DoesNotContain(nameof(AIGD.ToolInfoWithHintsData), text, args);
                if (args == "{}") StringAssert.Contains("\nName|Visible\n", text);
                else StringAssert.IsMatch(@"\n\{Name:unity-tool-list,Visible:true,Description:""", text);
            }
        }

        static bool? HintOf(JsonElement tool, string name) =>
            tool.TryGetPropertyCI(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetBoolean() : (bool?)null;

        [UnityTest]
        public IEnumerator List_RegexSearch_FiltersByToolName()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""^unity-tool-list$""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            Assert.AreEqual(1, arr.GetArrayLength(), "Exact regex for 'unity-tool-list' should match one tool");
            Assert.AreEqual("unity-tool-list", arr[0].GetPropertyCI("name").GetString());
        }

        [UnityTest]
        public IEnumerator List_RegexSearch_NoMatch_ReturnsEmpty()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""^nonexistent-tool-xyz-99999$""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            Assert.AreEqual(0, arr.GetArrayLength(), "Non-matching regex should return empty array");
        }

        [UnityTest]
        public IEnumerator List_RegexSearch_MatchesDescription()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""Show or hide MCP tools""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            Assert.IsTrue(arr.GetArrayLength() > 0, "Should match tool by description content");

            var names = Enumerable.Range(0, arr.GetArrayLength())
                .Select(i => arr[i].GetPropertyCI("name").GetString())
                .ToList();
            Assert.Contains("tool-set-visibility", names,
                "tool-set-visibility description contains 'Show or hide MCP tools'");
        }

        [UnityTest]
        public IEnumerator List_RegexSearch_MatchesInputName()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""^regexSearch$""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            var names = Enumerable.Range(0, arr.GetArrayLength())
                .Select(i => arr[i].GetPropertyCI("name").GetString())
                .ToList();
            Assert.Contains("unity-tool-list", names, "unity-tool-list has input named 'regexSearch'");
        }

        [UnityTest]
        public IEnumerator List_RegexSearch_MatchesInputDescription()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""regex pattern to filter tools""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            var names = Enumerable.Range(0, arr.GetArrayLength())
                .Select(i => arr[i].GetPropertyCI("name").GetString())
                .ToList();
            Assert.Contains("unity-tool-list", names, "unity-tool-list input description contains 'regex pattern to filter tools'");
        }

        [UnityTest]
        public IEnumerator List_RegexSearch_CaseInsensitive()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""^UNITY-TOOL-LIST$""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            Assert.AreEqual(1, arr.GetArrayLength(), "Regex should match case-insensitively");
            Assert.AreEqual("unity-tool-list", arr[0].GetPropertyCI("name").GetString());
        }

        [UnityTest]
        public IEnumerator List_RegexWithIncludeOptions_ReturnsCombinedResult()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolListId, @"{
                ""regexSearch"": ""^unity-tool-list$"",
                ""includeDescription"": true,
                ""includeInputs"": ""InputsWithDescription""
            }").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var arr = GetResultArray(doc);

            Assert.AreEqual(1, arr.GetArrayLength());
            var tool = arr[0];

            Assert.AreEqual("unity-tool-list", tool.GetPropertyCI("name").GetString());

            Assert.IsTrue(
                tool.TryGetPropertyCI("description", out var desc) && desc.ValueKind == JsonValueKind.String,
                "Description should be included");

            Assert.IsTrue(
                tool.TryGetPropertyCI("inputs", out var inputs) &&
                inputs.ValueKind == JsonValueKind.Array &&
                inputs.GetArrayLength() > 0,
                "Inputs should be included");

            var firstInput = inputs[0];
            Assert.IsTrue(firstInput.TryGetPropertyCI("name", out _), "Input should have name");
            Assert.IsTrue(
                firstInput.TryGetPropertyCI("description", out var inputDesc) &&
                inputDesc.ValueKind == JsonValueKind.String,
                "Input description should be included with InputsWithDescription");
        }

        [UnityTest]
        public IEnumerator List_RegexSearch_InvalidPattern_ReturnsError()
        {
            yield return null;

            var originalLogLevel = UnityMcpPluginEditor.LogLevel;
            try
            {
                if (originalLogLevel > LogLevel.Warning)
                    UnityMcpPluginEditor.LogLevel = LogLevel.Warning;

                LogAssert.Expect(LogType.Warning, new Regex(@"Tool execution failed[\s\S]*ArgumentException")); // the agent's mistake: a warning, one entry
                LogAssert.Expect(LogType.Warning, new Regex("Error Response to AI"));

                var json = RunToolRaw(Tool_Tool.ToolListId, @"{
                    ""regexSearch"": ""[invalid""
                }");

                StringAssert.Contains("Invalid regex pattern", json);
            }
            finally
            {
                UnityMcpPluginEditor.LogLevel = originalLogLevel;
            }
        }

        static JsonElement GetResultArray(JsonDocument doc)
        {
            var root = doc.RootElement;

            if (root.TryGetPropertyCI("result", out var resultEl))
                root = resultEl;

            Assert.AreEqual(JsonValueKind.Array, root.ValueKind, "Result should be an array");
            return root;
        }
    }
}
