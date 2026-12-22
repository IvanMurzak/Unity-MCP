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
    /// <summary>
    /// Transform: parent / root are references; assigning parent keeps the world position. It is an object although it
    /// enumerates its children (<see cref="UnityRuntimeModule"/> registers TreatAsObject); a GameObject is accepted where a
    /// Transform is expected (the Component adapter's rule). The Editor writes parent through Undo and adds LookAt.
    /// </summary>
    public sealed class UnityEngine_Transform_Adapter : RqlTypeAdapter<Transform>
    {
        protected override void Members(MemberTable<Transform> m) => m
            .Add<Transform>("parent", t => t.parent, (t, v) => t.SetParent(v, worldPositionStays: true), ValidateParent,
                description: "parent Transform (null = scene root); assigning keeps the world position")
            .Reference("root");

        /// <summary>
        /// Unity rejects these parents by logging an error and leaving the hierarchy as it was; checked before any write so
        /// the mutation fails (and changes nothing) instead of reporting a reparent that did not happen.
        /// </summary>
        public static string? ValidateParent(Transform t, Transform? parent) =>
            parent != null && (parent == t || parent.IsChildOf(t))
                ? $"'{parent.name}' is '{t.name}' itself or one of its children: a GameObject cannot be parented under itself"
                : null;
    }
}
