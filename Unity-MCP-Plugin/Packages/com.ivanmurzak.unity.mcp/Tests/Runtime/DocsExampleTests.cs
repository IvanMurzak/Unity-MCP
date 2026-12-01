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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using Microsoft.Extensions.Logging.Abstractions;
using MyGame;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>What docs/custom-tools.md says the example "Your own class in a tool" does (Tests/RuntimeGameTools/DocsExample.cs).</summary>
    public class DocsExampleTests
    {
        GameObject _buyer = null!;
        IToolManager _tools = null!;

        class Probe : UnityMcpPluginRuntime { }

        [SetUp]
        public void SetUp()
        {
            _buyer = new GameObject("Trader");
            RqlRuntime.Reset();
            var reflector = new Probe().CreateDefaultReflector();
            var tools = new ToolRunnerCollection(reflector, null);
            foreach (var (name, method) in new[] { ("shop-buy", nameof(ShopTools.Buy)), ("shop-offer", nameof(ShopTools.Offer)) })
                tools[name] = RunTool.CreateFromStaticMethod(reflector, null, name, typeof(ShopTools).GetMethod(method)!);
            _tools = new McpToolManager(NullLogger<McpToolManager>.Instance, reflector, tools);
            RqlRuntime.Binding.Install(_tools, ToolTextEscaping.Minimal);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_buyer);
            RqlRuntime.Reset();
        }

        IEnumerator Call(string name, string json, System.Action<ResponseStatus, string> then)
        {
            var call = System.Threading.Tasks.Task.Run(() => _tools.RunCallTool(new RequestCallTool(name, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!)));
            yield return RqlRuntimeToolTests.Wait(call);
            var response = call.Result.Value!;
            then(response.Status, string.Join("\n", response.Content.Select(c => c.Text)));
        }

        [Test]
        public void TheAgentReadsTheTypes()
        {
            var description = _tools.RunListTool(new RequestListTool()).Result.Value!.Single(t => t.Name == "shop-buy").Description;
            foreach (var line in new[]
            {
                "Item {name string, count int, wear float (0 is new, 1 is broken), Note string (write-only)}",
                "Money — JSON that its converter MoneyConverter reads",
                "Cell — a board cell such as \"C4\"",
            })
                StringAssert.Contains("\n" + line, description);
        }

        [UnityTest]
        public IEnumerator TheArgumentsReachTheTool()
        {
            const string Args = "{\"items\": \"[{name: rope, count: 2, Note: \\\"dry\\\"}]\", \"price\": \"1.25\", \"at\": \"C4\", \"buyer\": \"unity.find(\\\"Trader\\\")\"}";
            yield return Call("shop-buy", Args, (status, text) =>
            {
                Assert.AreEqual(ResponseStatus.Success, status, text);
                Assert.AreEqual("1 x rope (dry) for 125 at C4 by Trader", text);
            });
        }

        [UnityTest]
        public IEnumerator WhatTheAttributesTakeAwayIsRefused()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs the refused call
            foreach (var (item, why) in new[] { ("{id: \\\"x\\\"}", "read-only"), ("{cachedWeight: 1}", "cachedWeight") })
                yield return Call("shop-buy", "{\"items\": \"[" + item + "]\", \"price\": 1, \"at\": \"C4\"}", (status, text) =>
                {
                    Assert.AreEqual(ResponseStatus.Error, status, text);
                    StringAssert.Contains(why, text);
                });
            yield return Call("shop-buy", "{\"items\": \"[{name: rope}]\", \"price\": 1, \"at\": \"Z9\"}", (status, text) =>
            {
                Assert.AreEqual(ResponseStatus.Error, status, text);
                StringAssert.Contains("'at': expected a cell such as \"C4\"", text);
            });
        }

        [UnityTest]
        public IEnumerator TheResultIsShown()
        {
            yield return Call("shop-offer", "{\"at\": \"C4\"}", (status, text) =>
            {
                Assert.AreEqual(ResponseStatus.Success, status, text);
                Assert.AreEqual("{C4:{name:rope,count:2,wear:0,id:\"i-1\"}}", text);
            });
        }
    }
}
