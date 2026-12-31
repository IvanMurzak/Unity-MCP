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
using TypeInfo = Rql.Execution.TypeInfo;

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
            // cancellation tokens (MonoBehaviour.destroyCancellationToken), TransformHandle (Unity 6.x, every component), and
            // handles that are invalid outside their owner. Types, methods and assemblies RQL shows by their names itself.
            ctx.ExcludeTypes(t => t == typeof(IntPtr) || t == typeof(UIntPtr) || t.IsPointer || t == typeof(System.Threading.CancellationToken)
                                  || ExcludedNames.Contains((t.IsGenericType ? t.GetGenericTypeDefinition().FullName : t.FullName) ?? "")
                                  || (t.IsGenericType && (t.GetGenericTypeDefinition().FullName ?? "").StartsWith("Unity.Collections.Native", StringComparison.Ordinal)));

            RefuseEngineClassLiterals(engine);

            // UnityEngine.Object family
            ctx.AddAdapter(new EngineMembers_Adapter())
               .AddAdapter(new UnityEngine_Object_Adapter())
               .AddAdapter(new UnityEngine_GameObject_Adapter())
               .AddAdapter(new UnityEngine_Component_Adapter())
               .AddAdapter(new UnityEngine_MonoBehaviour_Adapter())
               .AddAdapter(new UnityEngine_Transform_Adapter())
               .AddAdapter(new UnityEngine_Renderer_Adapter())
               .AddAdapter(new UnityEngine_MeshFilter_Adapter())
               .AddAdapter(new UnityEngine_Mesh_Adapter())
               .AddAdapter(new UnityEngine_Material_Adapter());
#if UNITY_MCP_RQL_PHYSICS
            ctx.AddAdapter(new UnityEngine_Collider_Adapter());
#endif
#if UNITY_MCP_RQL_PHYSICS && !UNITY_6000_6_OR_NEWER
            ctx.AddAdapter(new UnityEngine_ArticulationBody_Adapter());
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
               .AddAdapter(new UnityEngine_Keyframe_Adapter())
               .AddAdapter(new UnityEngine_AnimationCurve_Adapter())
               .AddAdapter(new UnityEngine_Matrix4x4_Adapter())
               // A whitelist: reading every Scene member can crash a player natively (Scene.loadableSceneId).
               .AddAdapter(new UnityEngine_Scene_Adapter())
               .AddAdapter(new UnityEngine_Hash128_Adapter())
               .AddAdapter(new UnityEngine_PropertyName_Adapter())
               .AddAdapter(new Unity_Mathematics_Adapter());
#if UNITY_6000_5_OR_NEWER
            ctx.AddAdapter(new UnityEngine_EntityId_Adapter());
#endif

            foreach (var name in NativeHandles)
                if (Type.GetType(name) is { } handle) ctx.AddAdapter(new NativeHandle_Adapter(handle));

            // Tool argument types
            ctx.AddAdapter(new AIGD_GameObjectRef_Adapter());
        }

        // Found by the crash sweep (tests/rql-sweep); by name, as most exist in some Unity versions or modules only.
        private static readonly string[] NativeHandles =
        {
            "UnityEngine.Rendering.LocalKeyword, UnityEngine.CoreModule", // isDynamic, 2022.3
            "UnityEngine.Rendering.LocalKeywordSpace, UnityEngine.CoreModule", // 2022.3
            "UnityEngine.Audio.ControlContext, UnityEngine.AudioModule", // 6000.6
            "UnityEngine.Audio.ControlContext+Manual, UnityEngine.AudioModule", // 6000.6
            "UnityEngine.ModifiableContactPair, UnityEngine.PhysicsModule", // 2022.3
            "UnityEngine.IntegratedSubsystemDescriptor, UnityEngine.SubsystemsModule", // 2022.3
            "UnityEngine.IntegratedSubsystem, UnityEngine.SubsystemsModule",
            "UnityEngine.VFX.VFXSpawnerState, UnityEngine.VFXModule", // 2022.3
        };

        private static readonly HashSet<string> ExcludedNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.TransformHandle",
            "UnityEngine.LowLevelPhysics.GeometryHolder", // a union: reading the geometry it does not hold
            "Fusion.NetworkBehaviourBuffer", // Photon: IL-weaved
            "UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle", // Addressables
            "UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle`1",
        };

        /// <summary>The advice ending the refusal of a literal of an engine class (<see cref="RefuseEngineClassLiterals"/>).</summary>
        private const string EngineClassAdvice = "its constructors take arguments and may act on the engine, so only C# code creates one";

        /// <summary>
        /// RQL builds a class without a parameterless constructor through another one (ADR-0015), also while a mutation is only
        /// being planned (dry runs); for a class of the engine that may send a ping or open a keyboard. Those stay refused. A
        /// kind the host set, or an adapter that decides the kind or builds the class itself, keeps its say; a host's own
        /// CreateForLiteral cannot be asked beforehand and needs a LiteralKindOf answer too.
        /// </summary>
        private static void RefuseEngineClassLiterals(RqlEngine engine)
        {
            var kind = engine.Mutations.LiteralKindOf;
            var hint = engine.Mutations.LiteralRefusalHint;
            engine.Mutations.LiteralKindOf = type => kind?.Invoke(type) ?? (OnlyCodeBuilds(engine.Types.Info(type)) ? LiteralKind.Engine : (LiteralKind?)null);
            engine.Mutations.LiteralRefusalHint = type => type == typeof(UnityEngine.SceneManagement.Scene) ? UnityEngine_Scene_Adapter.HowToGive : kind?.Invoke(type) == null && OnlyCodeBuilds(engine.Types.Info(type)) ? EngineClassAdvice : hint?.Invoke(type);
        }

        /// <summary>
        /// A class of the UnityEngine / UnityEditor assemblies (packages' assemblies of these names, such as UnityEngine.UI,
        /// included) with no public parameterless constructor, or a YieldInstruction (a handle). UnityEngine.Objects have their adapters, an abstract class is
        /// never built, and structs are plain values.
        /// </summary>
        internal static bool OnlyCodeBuilds(TypeInfo info)
        {
            var type = info.Type;
            if (!type.IsClass || type.IsAbstract || type.IsArray || typeof(UnityEngine.Object).IsAssignableFrom(type)) return false;
            var assembly = type.Assembly.GetName().Name ?? "";
            if (!IsEngineAssembly(assembly)) return false;
            // An AsyncOperation of a literal would have no native object: reading it crashes or throws.
            if (typeof(YieldInstruction).IsAssignableFrom(type)) return true;
            try { if (type.GetConstructor(Type.EmptyTypes) != null) return false; }
            catch (Exception) { return false; } // signatures that do not load: RQL uses none of the constructors
            foreach (var adapter in info.Adapters)
                if (adapter.LiteralKindOf(type) != null || BuildsLiterals(adapter)) return false;
            return true;
        }

        internal static bool IsEngineAssembly(string name) => IsOrIn(name, "UnityEngine") || IsOrIn(name, "UnityEditor");

        private static bool IsOrIn(string assembly, string root) => assembly == root || assembly.StartsWith(root + ".", StringComparison.Ordinal);

        private static bool BuildsLiterals(RqlTypeAdapter adapter) =>
            adapter.GetType().GetMethod(nameof(RqlTypeAdapter.CreateForLiteral), new[] { typeof(Type), typeof(object) })!.DeclaringType != typeof(RqlTypeAdapter);
    }
}
