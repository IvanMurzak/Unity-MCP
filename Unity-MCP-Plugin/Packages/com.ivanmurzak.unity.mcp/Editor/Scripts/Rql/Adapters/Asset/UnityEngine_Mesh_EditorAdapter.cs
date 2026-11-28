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
using com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters
{
    /// <summary>
    /// Mesh in the Editor: the shared adapter (<see cref="UnityEngine_Mesh_Adapter"/>) plus asset paths, which the Editor's
    /// Object adapter resolves; only the description differs.
    /// </summary>
    public sealed class UnityEngine_Mesh_EditorAdapter : RqlTypeAdapter<Mesh>
    {
        public UnityEngine_Mesh_EditorAdapter() : base(priority: 1) { }

        public override string Description =>
            $"Mesh: write as a ref, an asset path, or a primitive's name ({UnityEngine_Mesh_Adapter.Names}) for Unity's built-in mesh";
    }
}
