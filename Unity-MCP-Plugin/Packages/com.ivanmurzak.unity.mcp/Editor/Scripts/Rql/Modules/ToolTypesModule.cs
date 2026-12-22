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
using com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql
{
    /// <summary>
    /// Adapters for the types Editor tool methods take (RqlToolBinding): csharp-exec's SnippetParameters. GameObjectRef and
    /// EntityId, which runtime tools take too, come from Runtime.Rql.UnityRuntimeModule.
    /// </summary>
    public sealed class ToolTypesModule : IRqlModule
    {
        public int Order => 10;

        public void Configure(RqlModuleContext ctx)
        {
            ctx.AddAdapter(new SnippetParameters_Adapter());
        }
    }
}
