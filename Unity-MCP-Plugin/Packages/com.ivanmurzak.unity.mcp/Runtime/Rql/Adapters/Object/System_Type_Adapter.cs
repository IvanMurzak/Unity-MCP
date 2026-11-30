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
using System.Text.Json.Nodes;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// System.Type: shown as its full name. Written out as an object it is the whole reflection graph (assembly, module,
    /// every other type) behind getters of which many throw.
    /// </summary>
    public sealed class System_Type_Adapter : RqlTypeAdapter<Type>
    {
        protected override JsonNode? Encode(Type value, EncodeContext context) => JsonValue.Create(value.FullName ?? value.Name);

        protected override void Members(MemberTable<Type> m) =>
            m.HideWhere(a => a.Name != "Name" && a.Name != "FullName" && a.Name != "Namespace");
    }
}
