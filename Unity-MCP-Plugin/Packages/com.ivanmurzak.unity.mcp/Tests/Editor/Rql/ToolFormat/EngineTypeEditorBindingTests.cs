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
        public override void SetUp()
        {
            UnityMcpPluginEditor.InitSingletonIfNeeded();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            base.SetUp();
        }

        protected override Reflector CreateReflector() => UnityMcpPluginEditor.Instance.Reflector!;

        protected override void Install(McpToolManager tools)
        {
            RqlUnity.Reset();
            RqlToolBinding.Instance.Reset();
            RqlToolBinding.Instance.Install(tools, RqlToolBinding.Instance.Escaping);
        }

        protected override void Destroy(GameObject go) => Object.DestroyImmediate(go);
    }
}
