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
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Matrix4x4 is its sixteen fields. What is computed from them (rotation, lossyScale, inverse, decomposeProjection …) is read
    /// only when a path names it: for a matrix that is no TRS (a projection) Unity logs "Assertion failed: 'ValidTRS()'".
    /// </summary>
    public sealed class UnityEngine_Matrix4x4_Adapter : RqlTypeAdapter<Matrix4x4>
    {
        protected override void Members(MemberTable<Matrix4x4> m) =>
            m.Untyped.ExplicitOnly(m.Untyped.Members.Where(x => x.Member is PropertyInfo).Select(x => x.Name).ToArray());
    }
}
