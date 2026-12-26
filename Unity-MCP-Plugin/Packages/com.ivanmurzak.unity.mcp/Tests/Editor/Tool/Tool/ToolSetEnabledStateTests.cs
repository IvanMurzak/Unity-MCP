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
using System.Collections.Generic;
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
    public class ToolSetEnabledStateTests : BaseTest
    {
        string? _testToolName;
        bool? _originalTestToolEnabled;
        bool? _originalSetEnabledStateEnabled;

        [UnitySetUp]
        public override IEnumerator SetUp()
        {
            yield return base.SetUp();

            var toolManager = UnityMcpPluginEditor.Instance.Tools;
            Assert.IsNotNull(toolManager, "ToolManager should not be null");

            var testTool = toolManager!.GetAllTools()
                .FirstOrDefault(t => t.Name != Tool_Tool.ToolSetEnabledStateId);

            Assert.IsNotNull(testTool, "Should have at least one tool other than SetEnabledState");

            _testToolName = testTool!.Name;
            _originalTestToolEnabled = toolManager.IsToolVisible(_testToolName);
            _originalSetEnabledStateEnabled = toolManager.IsToolVisible(Tool_Tool.ToolSetEnabledStateId);

            toolManager.SetToolVisible(_testToolName, true);
            toolManager.SetToolVisible(Tool_Tool.ToolSetEnabledStateId, true);
            UnityMcpPluginEditor.Instance.Save();
        }

        [UnityTearDown]
        public override IEnumerator TearDown()
        {
            var toolManager = UnityMcpPluginEditor.Instance.Tools;
            if (toolManager != null)
            {
                if (_testToolName != null && _originalTestToolEnabled.HasValue)
                    toolManager.SetToolVisible(_testToolName, _originalTestToolEnabled.Value);

                if (_originalSetEnabledStateEnabled.HasValue)
                    toolManager.SetToolVisible(Tool_Tool.ToolSetEnabledStateId, _originalSetEnabledStateEnabled.Value);

                UnityMcpPluginEditor.Instance.Save();
            }

            yield return base.TearDown();
        }

        internal static bool GetSuccessValue(string json, string toolName)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetPropertyCI("result", out var resultEl))
                root = resultEl;

            Assert.IsTrue(
                root.TryGetPropertyCI("Success", out var success) || root.TryGetPropertyCI("success", out success),
                "No 'Success' property found in JSON");

            Assert.IsTrue(success.TryGetPropertyCI(toolName, out var value), $"No entry for tool '{toolName}' in Success");
            return value.GetBoolean();
        }

        static int GetSuccessCount(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetPropertyCI("result", out var resultEl))
                root = resultEl;

            if (!root.TryGetPropertyCI("Success", out var success) && !root.TryGetPropertyCI("success", out success))
                return 0;

            var count = 0;
            foreach (var _ in success.EnumerateObject())
                count++;
            return count;
        }

        [UnityTest]
        public IEnumerator SetEnabled_SingleTool_ShouldDisable()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": false }}],
                ""includeLogs"": false
            }}").Value!.ToolResultJson();

            Assert.IsTrue(GetSuccessValue(json, _testToolName!), $"Should successfully disable tool '{_testToolName}'");

            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            Assert.IsFalse(toolManager.IsToolVisible(_testToolName!), $"Tool '{_testToolName}' should be disabled");
        }

        [UnityTest]
        public IEnumerator SetEnabled_SingleTool_ShouldEnable()
        {
            yield return null;

            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            toolManager.SetToolVisible(_testToolName!, false);
            UnityMcpPluginEditor.Instance.Save();

            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": true }}],
                ""includeLogs"": false
            }}").Value!.ToolResultJson();

            Assert.IsTrue(GetSuccessValue(json, _testToolName!), $"Should successfully enable tool '{_testToolName}'");
            Assert.IsTrue(toolManager.IsToolVisible(_testToolName!), $"Tool '{_testToolName}' should be enabled");
        }

        [UnityTest]
        public IEnumerator SetEnabled_AlreadyInDesiredState_ShouldReturnTrue()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": true }}],
                ""includeLogs"": false
            }}").Value!.ToolResultJson();

            Assert.IsTrue(GetSuccessValue(json, _testToolName!), "Should return true when tool is already in desired state");
        }

        [UnityTest]
        public IEnumerator SetEnabled_NonExistentTool_ShouldReturnFalse()
        {
            yield return null;

            var fakeName = "non-existent-tool-xyz-12345";
            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{fakeName}"", ""enabled"": true }}],
                ""includeLogs"": false
            }}").Value!.ToolResultJson();

            Assert.IsFalse(GetSuccessValue(json, fakeName), "Should return false for non-existent tool");
        }

        [UnityTest]
        public IEnumerator SetEnabled_CaseInsensitive_ShouldResolve()
        {
            yield return null;

            var wrongCase = _testToolName!.ToUpperInvariant();
            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{wrongCase}"", ""enabled"": false }}],
                ""includeLogs"": false
            }}").Value!.ToolResultJson();

            Assert.IsTrue(GetSuccessValue(json, wrongCase), $"Should resolve '{wrongCase}' to '{_testToolName}'");
        }

        [UnityTest]
        public IEnumerator SetEnabled_MultipleTools_ShouldProcessAll()
        {
            yield return null;

            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            var secondTool = toolManager.GetAllTools()
                .FirstOrDefault(t => t.Name != _testToolName && t.Name != Tool_Tool.ToolSetEnabledStateId);

            Assert.IsNotNull(secondTool, "Should have at least two tools for testing");

            var originalSecondState = toolManager.IsToolVisible(secondTool!.Name);

            try
            {
                var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                    ""tools"": [
                        {{ ""name"": ""{_testToolName}"", ""enabled"": false }},
                        {{ ""name"": ""{secondTool.Name}"", ""enabled"": false }}
                    ],
                    ""includeLogs"": false
                }}").Value!.ToolResultJson();

                Assert.AreEqual(2, GetSuccessCount(json), "Should have results for both tools");
                Assert.IsTrue(GetSuccessValue(json, _testToolName!), "Should have result for first tool");
                Assert.IsTrue(GetSuccessValue(json, secondTool.Name), "Should have result for second tool");
            }
            finally
            {
                toolManager.SetToolVisible(secondTool.Name, originalSecondState);
                UnityMcpPluginEditor.Instance.Save();
            }
        }

        [UnityTest]
        public IEnumerator SetEnabled_WithLogs_ShouldIncludeLogs()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": false }}],
                ""includeLogs"": true
            }}").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetPropertyCI("result", out var resultEl))
                root = resultEl;

            Assert.IsTrue(
                root.TryGetPropertyCI("Logs", out var logs) || root.TryGetPropertyCI("logs", out logs),
                "Should have Logs property");
            Assert.AreNotEqual(JsonValueKind.Null, logs.ValueKind, "Logs should not be null when includeLogs is true");
        }

        [UnityTest]
        public IEnumerator SetEnabled_WithoutLogs_ShouldExcludeLogs()
        {
            yield return null;

            var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": false }}],
                ""includeLogs"": false
            }}").Value!.ToolResultJson();

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetPropertyCI("result", out var resultEl))
                root = resultEl;

            var hasLogs = root.TryGetPropertyCI("Logs", out var logs) || root.TryGetPropertyCI("logs", out logs);
            Assert.IsTrue(!hasLogs || logs.ValueKind == JsonValueKind.Null,
                "Logs should be null or absent when includeLogs is false");
        }

        [UnityTest]
        public IEnumerator SetEnabled_EmptyArray_ShouldReturnError()
        {
            yield return null;

            var originalLogLevel = UnityMcpPluginEditor.LogLevel;
            try
            {
                // Ensure log level allows the warnings (failed calls) so LogAssert.Expect works
                if (originalLogLevel > LogLevel.Warning)
                    UnityMcpPluginEditor.LogLevel = LogLevel.Warning;

                LogAssert.Expect(LogType.Warning, new Regex(@"Tool execution failed[\s\S]*ArgumentException")); // the agent's mistake: a warning, one entry
                LogAssert.Expect(LogType.Warning, new Regex("Error Response to AI"));

                var jsonResult = RunToolRaw(Tool_Tool.ToolSetEnabledStateId, @"{
                    ""tools"": [],
                    ""includeLogs"": false
                }");

                StringAssert.Contains("Tools array is null or empty", jsonResult);
            }
            finally
            {
                UnityMcpPluginEditor.LogLevel = originalLogLevel;
            }
        }

        [UnityTest]
        public IEnumerator SetEnabled_NullArray_ShouldReturnError()
        {
            yield return null;

            var originalLogLevel = UnityMcpPluginEditor.LogLevel;
            try
            {
                // Ensure log level allows the warnings (failed calls) so LogAssert.Expect works
                if (originalLogLevel > LogLevel.Warning)
                    UnityMcpPluginEditor.LogLevel = LogLevel.Warning;

                LogAssert.Expect(LogType.Warning, new Regex(@"Tool execution failed[\s\S]*ArgumentException")); // the agent's mistake: a warning, one entry
                LogAssert.Expect(LogType.Warning, new Regex("Error Response to AI"));

                var jsonResult = RunToolRaw(Tool_Tool.ToolSetEnabledStateId, @"{
                    ""tools"": null,
                    ""includeLogs"": false
                }");

                StringAssert.Contains("Tools array is null or empty", jsonResult);
            }
            finally
            {
                UnityMcpPluginEditor.LogLevel = originalLogLevel;
            }
        }

        [UnityTest]
        public IEnumerator SetEnabled_AllToolsDisabled_ShouldStillWork()
        {
            yield return null;

            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            var allTools = toolManager.GetAllTools().ToList();
            var originalStates = allTools.ToDictionary(t => t.Name, t => toolManager.IsToolVisible(t.Name));

            try
            {
                // Disable ALL tools (simulates "disable all" in AI Game Developer window)
                foreach (var tool in allTools)
                    toolManager.SetToolVisible(tool.Name, false);
                UnityMcpPluginEditor.Instance.Save();

                // Re-enable only SetEnabledState so we can call it
                toolManager.SetToolVisible(Tool_Tool.ToolSetEnabledStateId, true);

                // SetEnabledState should still work and be able to enable a tool
                var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                    ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": true }}],
                    ""includeLogs"": false
                }}").Value!.ToolResultJson();

                Assert.IsTrue(GetSuccessValue(json, _testToolName!), $"Should enable tool '{_testToolName}' even when all tools start disabled");
                Assert.IsTrue(toolManager.IsToolVisible(_testToolName!), $"Tool '{_testToolName}' should be enabled after operation");
            }
            finally
            {
                foreach (var kvp in originalStates)
                    toolManager.SetToolVisible(kvp.Key, kvp.Value);
                UnityMcpPluginEditor.Instance.Save();
            }
        }

        [UnityTest]
        public IEnumerator SetEnabled_LogLevelNone_ShouldStillWork()
        {
            yield return null;

            var originalLogLevel = UnityMcpPluginEditor.LogLevel;

            try
            {
                // Set log level to None (suppresses all ILogger output)
                UnityMcpPluginEditor.LogLevel = LogLevel.None;

                var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                    ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": false }}],
                    ""includeLogs"": false
                }}").Value!.ToolResultJson();

                Assert.IsTrue(GetSuccessValue(json, _testToolName!), $"Should disable tool '{_testToolName}' even with LogLevel.None");
                Assert.IsFalse(UnityMcpPluginEditor.Instance.Tools!.IsToolVisible(_testToolName!), $"Tool '{_testToolName}' should be disabled");
            }
            finally
            {
                UnityMcpPluginEditor.LogLevel = originalLogLevel;
            }
        }

        [UnityTest]
        public IEnumerator SetEnabled_LogLevelNone_AllToolsDisabled_ShouldStillWork()
        {
            yield return null;

            var toolManager = UnityMcpPluginEditor.Instance.Tools!;
            var allTools = toolManager.GetAllTools().ToList();
            var originalStates = allTools.ToDictionary(t => t.Name, t => toolManager.IsToolVisible(t.Name));
            var originalLogLevel = UnityMcpPluginEditor.LogLevel;

            try
            {
                // Simulate real user scenario: LogLevel.None + all tools disabled
                UnityMcpPluginEditor.LogLevel = LogLevel.None;
                foreach (var tool in allTools)
                    toolManager.SetToolVisible(tool.Name, false);
                UnityMcpPluginEditor.Instance.Save();

                // Re-enable only SetEnabledState so we can call it
                toolManager.SetToolVisible(Tool_Tool.ToolSetEnabledStateId, true);

                var json = RunTool(Tool_Tool.ToolSetEnabledStateId, $@"{{
                    ""tools"": [{{ ""name"": ""{_testToolName}"", ""enabled"": true }}],
                    ""includeLogs"": false
                }}").Value!.ToolResultJson();

                Assert.IsTrue(GetSuccessValue(json, _testToolName!), $"Should enable tool '{_testToolName}' with LogLevel.None and all tools disabled");
                Assert.IsTrue(toolManager.IsToolVisible(_testToolName!), $"Tool '{_testToolName}' should be enabled after operation");
            }
            finally
            {
                UnityMcpPluginEditor.LogLevel = originalLogLevel;
                foreach (var kvp in originalStates)
                    toolManager.SetToolVisible(kvp.Key, kvp.Value);
                UnityMcpPluginEditor.Instance.Save();
            }
        }
    }
}
