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
using com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql
{
    /// <summary>
    /// The Unity value layer every RQL engine of the plugin shares, in the Editor and in players: the adapters of the
    /// UnityEngine core types and of the tool argument types, the scene sources, <c>unity.find</c> and the type blacklist.
    /// Editor-only behaviour (Undo, prefabs, assets, Editor sources) is layered on top by the Editor's modules, whose
    /// adapters for the same types take precedence.
    /// </summary>
    public sealed class UnityRuntimeModule : IRqlModule
    {
        public int Order => -10;

        public void Configure(RqlModuleContext ctx)
        {
            var engine = ctx.Engine;
            // Each source declares its type: RQL's known member names (typo warnings) never evaluate a source (spec §8), so a
            // source no query has read yet contributes only the declared type's names.
            ctx.AddSource("objects", RqlRuntime.AllGameObjects, "every GameObject in the loaded scenes (and DontDestroyOnLoad while playing), depth-first, inactive ones included", typeof(List<GameObject>))
               .AddSource("roots", RqlRuntime.RootGameObjects, "root GameObjects of the loaded scenes (and DontDestroyOnLoad while playing)", typeof(List<GameObject>))
               .AddSource("scenes", RqlRuntime.Scenes, "loaded scenes", typeof(List<UnityEngine.SceneManagement.Scene>))
               .AddFunction("unity.find", args => RqlRuntime.FindGameObject(args, engine),
                   "unity.find(name): the GameObject with that unique name or hierarchy path (\"Level/Pillar_1\"), e.g. set Follow = unity.find(\"Player\")");

            // Transform enumerates its children, but RQL must treat it as an object with members.
            ctx.TreatAsObject(typeof(Transform));

            // Never expose native pointers / unmanaged views (crash or garbage when read), nor engine plumbing members by type:
            // cancellation tokens (MonoBehaviour.destroyCancellationToken) and TransformHandle (Unity 6.x, every component).
            ctx.ExcludeTypes(t => t == typeof(IntPtr) || t == typeof(UIntPtr) || t.IsPointer || t == typeof(System.Threading.CancellationToken)
                                  || t.FullName == "UnityEngine.TransformHandle"
                                  || (t.IsGenericType && (t.GetGenericTypeDefinition().FullName ?? "").StartsWith("Unity.Collections.Native", StringComparison.Ordinal)));

            // UnityEngine.Object family
            ctx.AddAdapter(new UnityEngine_Object_Adapter())
               .AddAdapter(new UnityEngine_GameObject_Adapter())
               .AddAdapter(new UnityEngine_Component_Adapter())
               .AddAdapter(new UnityEngine_MonoBehaviour_Adapter())
               .AddAdapter(new UnityEngine_Transform_Adapter())
               .AddAdapter(new UnityEngine_Renderer_Adapter())
               .AddAdapter(new UnityEngine_MeshFilter_Adapter())
               .AddAdapter(new UnityEngine_Mesh_Adapter());
#if UNITY_MCP_RQL_PHYSICS
            ctx.AddAdapter(new UnityEngine_Collider_Adapter());
#endif

            // Structs
            ctx.AddAdapter(new UnityEngine_Vector2_Adapter())
               .AddAdapter(new UnityEngine_Vector3_Adapter())
               .AddAdapter(new UnityEngine_Vector4_Adapter())
               .AddAdapter(new UnityEngine_Vector2Int_Adapter())
               .AddAdapter(new UnityEngine_Vector3Int_Adapter())
               .AddAdapter(new UnityEngine_LayerMask_Adapter())
               .AddAdapter(new UnityEngine_BoundsInt_Adapter())
               .AddAdapter(new UnityEngine_Quaternion_Adapter())
               .AddAdapter(new UnityEngine_Color_Adapter())
               .AddAdapter(new UnityEngine_Gradient_Adapter())
               // A whitelist: reading every Scene member can crash a player natively (Scene.loadableSceneId).
               .AddAdapter(new UnityEngine_Scene_Adapter());
#if UNITY_6000_5_OR_NEWER
            ctx.AddAdapter(new UnityEngine_EntityId_Adapter());
#endif

            // Tool argument types
            ctx.AddAdapter(new AIGD_GameObjectRef_Adapter());
        }
    }
}
