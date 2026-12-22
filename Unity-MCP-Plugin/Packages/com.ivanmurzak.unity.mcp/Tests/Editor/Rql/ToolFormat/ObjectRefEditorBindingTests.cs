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
using com.IvanMurzak.Unity.MCP.Editor.Rql.ToolFormat;
using com.IvanMurzak.Unity.MCP.Runtime.Tests;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.ToolFormat
{
    /// <summary>The cases of <see cref="ObjectRefTests"/> through the Editor binding.</summary>
    public class ObjectRefEditorBindingTests : ObjectRefTests
    {
        protected override void Install(McpToolManager tools) =>
            RqlToolBinding.Instance.Install(tools, RqlToolBinding.Instance.Escaping);
    }
}
