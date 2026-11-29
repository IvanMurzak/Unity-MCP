/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
#if !UNITY_EDITOR && !UNITY_6000_5_OR_NEWER
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Utils
{
    public static partial class GameObjectUtils
    {
        /// <summary>
        /// The GameObject with that id: in a scene, or a prefab asset (one no longer in memory may be loaded again, see
        /// <see cref="RqlRuntime.ObjectById"/>).
        /// </summary>
        public static GameObject? FindByInstanceID(int instanceID) => RqlRuntime.ObjectById(instanceID) as GameObject;
    }
}
#endif
