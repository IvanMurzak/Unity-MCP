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
using System.Linq;
using System.Reflection;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Every Unity.Mathematics struct, by namespace (the package is optional): its fields are its value. The swizzle properties
    /// (xx, xxyz …, more than a hundred, each of them a struct with its own) are read only when a path names one: writing them
    /// out made the text of one int3 millions of members long.
    /// </summary>
    public sealed class Unity_Mathematics_Adapter : RqlTypeAdapter
    {
        public Unity_Mathematics_Adapter() : base(typeof(ValueType)) { }

        public override void ConfigureMembers(MemberTable members)
        {
            if (members.Type.Namespace == "Unity.Mathematics") members.ExplicitOnly(members.Members.Where(m => m.Member is PropertyInfo).Select(m => m.Name).ToArray());
        }
    }
}
