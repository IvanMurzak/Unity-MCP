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
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using com.IvanMurzak.Unity.MCP.Editor.Rql.ToolFormat;
using com.IvanMurzak.Unity.MCP.Runtime.Tests;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.ToolFormat
{
    /// <summary>Engine-type tool parameters through the Editor's binding (the cases are shared with the runtime binding).</summary>
    public class EngineTypeEditorBindingTests : EngineTypeBindingSuite
    {
        public override void OneTimeSetUp()
        {
            UnityMcpPluginEditor.InitSingletonIfNeeded();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            base.OneTimeSetUp();
        }

        public override void OneTimeTearDown()
        {
            base.OneTimeTearDown();
            RqlToolBinding.Instance.Reset(); // the signatures of the matrix' tools
        }

        protected override Reflector CreateReflector() => UnityMcpPluginEditor.Instance.Reflector!;

        protected override void Install(McpToolManager tools)
        {
            RqlUnity.Reset();
            RqlToolBinding.Instance.Reset();
            RqlToolBinding.Instance.Install(tools, RqlToolBinding.Instance.Escaping);
        }

        protected override bool InEditor => true;

        protected override IToolManager OwnTools()
        {
            UnityMcpPluginEditor.Instance.BuildMcpPluginIfNeeded();
            return UnityMcpPluginEditor.Instance.Tools!;
        }

        protected override string RefOf(object o) => RqlUnity.Engine.RefOf(o);

        protected override global::Rql.Execution.RqlEngine ValueEngine => RqlUnity.Engine;

        protected override void Destroy(Object o) => Object.DestroyImmediate(o);
    }
}
