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
using System.Collections.Generic;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// AnimationCurve: a list of keyframes becomes a curve (<c>set curve = [[0, 0], [1, 1]]</c>). <c>keys</c> returns a copy, so
    /// element writes (<c>set curve.keys[1].value = 2</c>) are assigned back. The Animation extension registers its own copy of
    /// this adapter and of <see cref="UnityEngine_Keyframe_Adapter"/>: its releases also run with cores that have neither.
    /// </summary>
    public sealed class UnityEngine_AnimationCurve_Adapter : RqlTypeAdapter<AnimationCurve>
    {
        public override string Description =>
            "AnimationCurve: keys (Keyframe time value inTangent outTangent …), length, preWrapMode, postWrapMode; write a list of keyframes " +
            "[[time, value], …]";

        protected override void Members(MemberTable<AnimationCurve> m) => m.CopyOnRead("keys");

        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (!(value is IList<object?> list)) return AdapterOutcome.NotHandled; // {keys: […], postWrapMode: …} is constructed by the kernel
            var keys = new Keyframe[list.Count];
            for (int i = 0; i < keys.Length; i++)
            {
                if (!kernel.TryCoerce(list[i], typeof(Keyframe), out var key, out reason, path: $"[{i}]")) return AdapterOutcome.Failed;
                keys[i] = (Keyframe)key!;
            }
            result = new AnimationCurve(keys);
            return AdapterOutcome.Ok;
        }
    }
}
