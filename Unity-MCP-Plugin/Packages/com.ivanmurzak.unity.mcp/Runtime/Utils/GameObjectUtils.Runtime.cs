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
#if !UNITY_EDITOR
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace com.IvanMurzak.Unity.MCP.Runtime.Utils
{
    public static partial class GameObjectUtils
    {
        /// <summary>
        /// The root GameObjects of <paramref name="scene"/>, or of all loaded scenes and the DontDestroyOnLoad scene (a game
        /// often has several scenes loaded; the Editor searches the opened prefab or the active scene).
        /// </summary>
        public static GameObject[]? FindRootGameObjects(Scene? scene = null)
            => scene?.GetRootGameObjects() ?? RqlRuntime.RootGameObjects().ToArray();

        /// <summary>
        /// The first GameObject with that path under any root. Every object whose name matches a part is followed: roots of
        /// several scenes, and siblings, may share a name.
        /// </summary>
        private static GameObject? FindByPathInRoots(string[] parts)
        {
            foreach (var root in RqlRuntime.RootGameObjects())
            {
                var found = root.name == parts[0] ? Descend(root.transform, parts, 1) : null;
                if (found != null)
                    return found.gameObject;
            }
            return null;
        }

        private static Transform? Descend(Transform current, string[] parts, int depth)
        {
            if (depth == parts.Length)
                return current;

            for (var i = 0; i < current.childCount; i++)
            {
                var child = current.GetChild(i);
                var found = child.name == parts[depth] ? Descend(child, parts, depth + 1) : null;
                if (found != null)
                    return found;
            }
            return null;
        }

#if UNITY_6000_5_OR_NEWER
        /// <summary>
        /// The GameObject with that id: in a scene, or a prefab asset (one no longer in memory may be loaded again, see
        /// <see cref="RqlRuntime.ObjectById"/>).
        /// </summary>
        public static GameObject? FindByInstanceID(EntityId instanceID) => RqlRuntime.ObjectById(instanceID) as GameObject;
#endif
    }
}
#endif
