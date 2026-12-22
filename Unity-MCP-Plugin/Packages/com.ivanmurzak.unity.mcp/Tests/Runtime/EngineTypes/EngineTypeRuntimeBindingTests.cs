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
using System.Text.Json;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using com.IvanMurzak.McpPlugin.Rql;
using EngineTypesGame;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>Engine-type tool parameters through the runtime plugin's binding, in Play Mode and in a built player.</summary>
    public class EngineTypeRuntimeBindingTests : EngineTypeBindingSuite
    {
        sealed class Probe : UnityMcpPluginRuntime { }

        protected override Reflector CreateReflector() => new Probe().CreateDefaultReflector();

        protected override void Install(McpToolManager tools)
        {
            RqlRuntime.Reset();
            RqlRuntime.Binding.Install(tools, ToolTextEscaping.Minimal);
        }

        protected override bool InEditor => false;

        UnityMcpPluginRuntime? _own;

        protected override IToolManager OwnTools() => (_own ??= UnityMcpPluginRuntime.Initialize(builder => builder.WithConfig(c => c.GenerateSkillFiles = false)).Build()).Tools!;

        public override void OneTimeTearDown()
        {
            base.OneTimeTearDown();
            RqlRuntime.Reset();
            if (_own != null) UnityMcpPluginRuntime.StaticDispose();
            _own = null;
        }

        protected override string RefOf(object o) => RqlRuntime.Engine.RefOf(o);

        protected override global::Rql.Execution.RqlEngine ValueEngine => RqlRuntime.Engine;

        protected override void Destroy(Object o) => Object.Destroy(o);

        /// <summary>A game's own tool type given to UnityMcpPluginRuntime as in a player: the built plugin's tools have the binding.</summary>
        [UnityTest]
        public IEnumerator AToolOfAGameAssemblyTakesEngineTypes()
        {
            var plugin = UnityMcpPluginRuntime.Initialize(builder => builder
                .WithConfig(c => c.GenerateSkillFiles = false)
                .WithTools(typeof(EngineTypeGameTools))).Build();
            try
            {
                var tools = plugin.Tools!;
                Assert.IsInstanceOf<RqlToolBinding>(tools.ToolBinding);
                var at = new Vector3(1, 2, 3);
                var area = new Bounds(new Vector3(0, 1, 0), new Vector3(2, 4, 6));
                foreach (var (tool, json, expected) in new (string, string, object)[]
                {
                    (EngineTypeGameTools.Teleport, "{\"position\": [1, 2, 3], \"area\": {\"center\": [0, 1, 0], \"size\": [2, 4, 6]}}", new object[] { at, area }),
                    (EngineTypeGameTools.Teleport, "{\"position\": \"(1, 2, 3)\", \"area\": \"{center: [0, 1, 0], size: [2, 4, 6]}\"}", new object[] { at, area }),
                    (EngineTypeGameTools.Shift, "{\"by\": {\"x\": 1, \"y\": 2, \"z\": 3}}", at),
                })
                {
                    EngineTypeGameTools.Received = null;
                    var call = Task.Run(() => tools.RunCallTool(new RequestCallTool(tool, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!)));
                    yield return Wait(call);
                    var (status, text) = Outcome(call);
                    Assert.AreEqual(ResponseStatus.Success, status, text);
                    AssertSame(expected, EngineTypeGameTools.Received, json);
                    StringAssert.Contains("(1, 2, 3)", text);
                }
            }
            finally { UnityMcpPluginRuntime.StaticDispose(); }
        }
    }
}
