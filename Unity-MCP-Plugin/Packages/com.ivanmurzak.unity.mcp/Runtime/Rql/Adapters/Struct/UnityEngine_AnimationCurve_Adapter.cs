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
    /// element writes (<c>set curve.keys[1].value = 2</c>) are assigned back. This adapter and <see cref="UnityEngine_Keyframe_Adapter"/>
    /// answer before the Animation extension's own copies, which it needs only while it is built for core 2.3.0 (that has neither).
    /// </summary>
    public sealed class UnityEngine_AnimationCurve_Adapter : RqlTypeAdapter<AnimationCurve>
    {
        public override string Description =>
            "AnimationCurve: write a list of keyframes [[time, value], …] or {keys: [Keyframe, …], preWrapMode: \"Loop\", postWrapMode: …} " +
            "(Default|Once|Loop|PingPong|ClampForever); a Keyframe is [time, value], [time, value, inTangent, outTangent] or " +
            "{time: 0, value: 1, inTangent outTangent inWeight outWeight, weightedMode: None|In|Out|Both}; length is read-only";

        protected override void Members(MemberTable<AnimationCurve> m) => m.CopyOnRead("keys");

        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (!(value is IList<object?> list)) return AdapterOutcome.NotHandled; // {keys: […], postWrapMode: …} is constructed by the kernel
            if (!kernel.TryCoerce(list, typeof(Keyframe[]), out var keys, out reason)) return AdapterOutcome.Failed;
            result = new AnimationCurve((Keyframe[])keys!);
            return AdapterOutcome.Ok;
        }
    }
}
