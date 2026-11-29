/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#if UNITY_MCP_RQL_PHYSICS
#nullable enable
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Collider (only with com.unity.modules.physics): <c>material</c> instantiates a copy, in the Editor and in a player,
    /// so it is explicit-only (<c>sharedMaterial</c> is the asset).
    /// </summary>
    public sealed class UnityEngine_Collider_Adapter : RqlTypeAdapter<Collider>
    {
        protected override void Members(MemberTable<Collider> m)
        {
            // Stripped from players whose own code never uses it: configuring a missing member fails every object result.
            if (m.Untyped.Contains("material")) m.Untyped.ExplicitOnly("material");
        }
    }
}
#endif
