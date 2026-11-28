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
    /// <summary>Vector2: compact "(…)" output; "(…)" / [ … ] / object literal input.</summary>
    public sealed class UnityEngine_Vector2_Adapter : NumericTupleAdapter<Vector2>
    {
        public override string Description => "Vector2: write as [x, y] or {x: 1, y: 2} (or the quoted text \"(x, y)\")";
        protected override string Expected => "(x, y) or [x, y]";
        protected override int Width => 2;
        // Component-wise arithmetic: Scale * 1.5, Position + [0, 1, 0], -Velocity (RQL spec §4.2).
        protected override bool Arithmetic => true;
        protected override float Part(Vector2 v, int i) => i switch { 0 => v.x, _ => v.y };
        protected override Vector2? Make(float[] f) => f.Length == 2 ? new Vector2(f[0], f[1]) : (Vector2?)null;
    }
}
