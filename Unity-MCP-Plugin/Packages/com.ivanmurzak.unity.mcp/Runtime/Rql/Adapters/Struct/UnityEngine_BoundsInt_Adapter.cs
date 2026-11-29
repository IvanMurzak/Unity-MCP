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
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// BoundsInt (Tilemap.cellBounds, grid regions): only min, max (exclusive) and size. The reflected members would also expose
    /// allPositionsWithin, an enumerator over every cell.
    /// </summary>
    public sealed class UnityEngine_BoundsInt_Adapter : RqlTypeAdapter<BoundsInt>
    {
        public override string Description => "BoundsInt: min, max (exclusive: the last cell is max - 1) and size, each \"(x, y, z)\"";

        protected override void Members(MemberTable<BoundsInt> m) => m.Only("min", "max", "size");

        /// <summary>
        /// A literal with min (or position), max and size, or two of them, in any order: assigned member by member, Unity's min
        /// setter would keep max and so change a size written before it.
        /// </summary>
        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (!(value is ObjectValue literal) || literal.Count < 2) return AdapterOutcome.NotHandled;
            Vector3Int? min = null, max = null, size = null;
            var probed = false;
            foreach (var kv in literal)
            {
                var key = kv.Key.ToLowerInvariant();
                if (key != "min" && key != "position" && key != "max" && key != "size") return AdapterOutcome.NotHandled;
                if (!kernel.TryCoerce(kv.Value, typeof(Vector3Int), out var part, out reason, path: kv.Key)) return AdapterOutcome.Failed;
                // An overload probe checks an object literal without building it.
                if (!(part is Vector3Int corner)) probed = true;
                else if (key == "max") max = corner;
                else if (key == "size") size = corner;
                else min = corner;
            }
            if (probed) return AdapterOutcome.Ok;
            if (min.HasValue && max.HasValue && size.HasValue && max.Value - min.Value != size.Value)
            {
                reason = "size is not max - min";
                return AdapterOutcome.Failed;
            }
            if (min.HasValue && size.HasValue) result = new BoundsInt(min.Value, size.Value);
            else if (min.HasValue && max.HasValue) result = new BoundsInt(min.Value, max.Value - min.Value);
            else if (max.HasValue && size.HasValue) result = new BoundsInt(max.Value - size.Value, size.Value);
            else return AdapterOutcome.NotHandled;
            return AdapterOutcome.Ok;
        }
    }
}
