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
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using com.IvanMurzak.Unity.MCP.Runtime.Tests;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.ToolFormat
{
    /// <summary>The cases of <see cref="RqlJsonConverterTests"/> with the Reflector of the Editor plugin (the Editor engine).</summary>
    public class RqlJsonConverterEditorTests : RqlJsonConverterTests
    {
        protected override Reflector CreateReflector() => UnityMcpPluginEditor.Instance.CreateDefaultReflector();

        protected override void ResetEngine() => RqlUnity.Reset();
    }
}
