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
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>Color: "(r, g, b, a)" output; "(r, g, b[, a])", [r, g, b[, a]], "#RRGGBB[AA]" or {r, g, b, a} input.</summary>
    public sealed class UnityEngine_Color_Adapter : NumericTupleAdapter<Color>
    {
        public override string Description => "Color: write as [r, g, b] or [r, g, b, a] with 0..1 components, or the quoted text \"#RRGGBB\" / \"(r, g, b, a)\"";
        protected override string Expected => "(r, g, b, a), [r, g, b] or #RRGGBB";
        protected override int Width => 4;
        // Component-wise arithmetic: Scale * 1.5, Position + [0, 1, 0], -Velocity (RQL spec §4.2).
        protected override bool Arithmetic => true;
        protected override float Part(Color c, int i) => i switch { 0 => c.r, 1 => c.g, 2 => c.b, _ => c.a };
        protected override Color? Make(float[] f) => f.Length == 4 ? new Color(f[0], f[1], f[2], f[3]) : f.Length == 3 ? new Color(f[0], f[1], f[2]) : (Color?)null;

        /// <summary>{r, g, b} without an alpha is opaque, as the list and text forms are (a Color constructed from a literal starts at alpha 0).</summary>
        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            if (!(value is ObjectValue literal) || literal.Count == 0 || !literal.Keys.All(k => k.Length == 1 && "rgbRGB".Contains(k)))
                return base.TryCoerce(value, target, kernel, out result, out reason);
            var opaque = new ObjectValue();
            foreach (var kv in literal) opaque[kv.Key] = kv.Value;
            opaque["a"] = 1d;
            // The kernel's own construction: it does not ask this adapter again for its own target type.
            return kernel.TryCoerce(opaque, target, out result, out reason) ? AdapterOutcome.Ok : AdapterOutcome.Failed;
        }

        protected override Color? ParseExtra(string text) =>
            text.TrimStart().StartsWith("#", System.StringComparison.Ordinal) && ColorUtility.TryParseHtmlString(text.Trim(), out var c) ? c : (Color?)null;
    }
}
