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

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.ToolFormat
{
    /// <summary>The Editor's tool binding: McpPlugin.Rql's over the Editor engine (<see cref="RqlUnity.Engine"/>).</summary>
    public sealed class RqlToolBinding : com.IvanMurzak.McpPlugin.Rql.RqlToolBinding
    {
        public static readonly RqlToolBinding Instance = new RqlToolBinding();

        private RqlToolBinding() : base(RqlUnity.Host) { }

        /// <summary>Install the Editor binding on <paramref name="tools"/> with <paramref name="escaping"/> for quoted result text.</summary>
        public static void Apply(IToolManager? tools, ToolTextEscaping escaping) => Instance.Install(tools, escaping);
    }
}
