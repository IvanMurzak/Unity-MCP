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
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Matrix4x4: its sixteen numbers. The derived members (rotation, lossyScale, decomposeProjection, inverse …) are
    /// explicit-only: some of them fail a native assertion (a logged error) on a matrix that is not a valid TRS.
    /// </summary>
    public sealed class UnityEngine_Matrix4x4_Adapter : RqlTypeAdapter<Matrix4x4>
    {
        protected override void Members(MemberTable<Matrix4x4> m) =>
            m.Untyped.ExplicitOnly(m.Untyped.Members.Where(a => a.Member is System.Reflection.PropertyInfo).Select(a => a.Name).ToArray());
    }
}
