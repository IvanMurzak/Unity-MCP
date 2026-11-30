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
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>TextAsset: <c>bytes</c> repeats <c>text</c> as a list of numbers (a copy per read), so it is explicit-only.</summary>
    public sealed class UnityEngine_TextAsset_Adapter : RqlTypeAdapter<TextAsset>
    {
        protected override void Members(MemberTable<TextAsset> m)
        {
            if (m.Untyped.Contains("bytes")) m.Untyped.ExplicitOnly("bytes"); // stripped from players whose own code never uses it
        }
    }
}
