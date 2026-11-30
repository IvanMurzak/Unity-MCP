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
using System.Linq;
using System.Reflection;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    internal static class MemberTableFields
    {
        /// <summary>The fields are the value: what is computed from them is read only when a path names it.</summary>
        public static MemberTable PropertiesExplicitOnly(this MemberTable members) =>
            members.ExplicitOnly(members.Members.Where(m => m.Member is PropertyInfo).Select(m => m.Name).ToArray());
    }
}
