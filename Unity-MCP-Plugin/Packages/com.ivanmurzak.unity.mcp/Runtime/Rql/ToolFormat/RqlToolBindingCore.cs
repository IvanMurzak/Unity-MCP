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
using com.IvanMurzak.McpPlugin.Rql;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.ToolFormat
{
    /// <summary>The name this binding had before it moved to McpPlugin.Rql: for code that names it (releases up to 1.17).</summary>
    [Obsolete("Use com.IvanMurzak.McpPlugin.Rql.RqlToolBinding with a UnityRqlHost, or RqlRuntime.Binding.")]
    public class RqlToolBindingCore : RqlToolBinding
    {
        public RqlToolBindingCore(Func<RqlEngine> engine, bool assetPaths = false) : base(new UnityRqlHost(engine, assetPaths: assetPaths)) { }
    }
}
