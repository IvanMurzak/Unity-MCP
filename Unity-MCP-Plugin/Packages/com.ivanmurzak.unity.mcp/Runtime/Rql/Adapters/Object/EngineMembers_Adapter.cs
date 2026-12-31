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
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Every type (the least specific adapter): members of engine types that nothing may read unasked (by name, because a
    /// module or a package may be missing, and a player may have stripped the member), and those that return a copy.
    /// </summary>
    public sealed class EngineMembers_Adapter : RqlTypeAdapter
    {
        public EngineMembers_Adapter() : base(typeof(object)) { }

        /// <summary>Big or useless data: a member of such a type (or a list of it) is read only when it is named.</summary>
        private static readonly HashSet<string> HeavyTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.TextCore.Text.FontFeatureTable", "UnityEngine.TextCore.Glyph", "UnityEngine.TextCore.GlyphRect", "UnityEngine.TextCore.GlyphMetrics",
            "TMPro.TMP_TextInfo", "TMPro.TMP_TextElement", "TMPro.TMP_FontFeatureTable", "TMPro.TMP_FontWeightPair", "TMPro.FaceInfo_Legacy",
            "UnityEngine.Rendering.RTHandle",
        };

        /// <summary>
        /// Getters that make or change something (a copy of an asset, a component, a material), or log an error outside their
        /// one valid moment. Read only when named. (Renderer and MeshFilter: their adapters.)
        /// </summary>
        private static readonly Dictionary<string, string[]> Making = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["UnityEngine.Collider"] = new[] { "material" }, // makes a copy; sharedMaterial is the asset
            ["UnityEngine.TextAsset"] = new[] { "bytes" }, // repeats text, as a copy per read
            ["UnityEngine.EventSystems.BaseInputModule"] = new[] { "input" }, // adds a BaseInput component
            ["UnityEngine.Rendering.Volume"] = new[] { "profile" }, // sharedProfile is the asset
            ["TMPro.TMP_Text"] = new[] { "fontMaterial", "fontMaterials" }, // fontSharedMaterial(s) are the assets
            ["TMPro.TextMeshPro"] = new[] { "mesh", "meshFilter", "canvasRenderer", "depth" }, // adds a MeshFilter and its mesh, a CanvasRenderer
            ["TMPro.TMP_SubMeshUI"] = new[] { "mesh", "material" },
            ["TMPro.TMP_SubMesh"] = new[] { "mesh", "meshFilter", "material" },
            ["UnityEngine.RenderTexture"] = new[] { "colorBuffer", "depthBuffer" }, // creates the texture on the GPU
            ["UnityEngine.AnimationEvent"] = new[] { "animationState", "animatorStateInfo", "animatorClipInfo" }, // errors outside the event's own call
            ["UnityEngine.SkinnedMeshRenderer"] = new[] { "bounds", "localBounds" }, // computes and stores them, which marks it changed
            ["UnityEngine.ParticleSystem"] = new[] { "collision" }, // 2022.3: creates its data, which marks it changed
            ["UnityEngine.TerrainData"] = new[] { "heightmapTexture", "holesTexture" }, // renders them
            ["UnityEngine.SocialPlatforms.GameCenter.GameCenterPlatform"] = new[] { "localUser" }, // makes the user's image
            ["UnityEngine.SocialPlatforms.Impl.Leaderboard"] = new[] { "loading" }, // an error before sign-in
            ["UnityEngine.UI.Graphic"] = new[] { "materialForRendering" }, // a stencil material under a Mask
            ["UnityEngine.AI.NavMeshAgent"] = new[] { "remainingDistance", "isStopped" }, // errors off the NavMesh
        };

        private const string UvCost = "x and y only; setting them drops a third and fourth coordinate";

        /// <summary>
        /// Types whose arrays must not be assigned back after a change of one element, and what setting such an array whole costs
        /// (the member's description: the schema shows it, and so does the refusal's hint with an RQL newer than 0.7.0).
        /// </summary>
        private static readonly Dictionary<string, Dictionary<string, string>> LossySetters = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["UnityEngine.Mesh"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["uv"] = UvCost, ["uv2"] = UvCost, ["uv3"] = UvCost, ["uv4"] = UvCost, ["uv5"] = UvCost, ["uv6"] = UvCost, ["uv7"] = UvCost, ["uv8"] = UvCost,
                ["triangles"] = "of all submeshes; setting them merges the submeshes into one",
                ["boneWeights"] = "at most 4 per vertex; setting them drops the others",
                ["colors32"] = "8 bits per channel; setting them drops the precision of finer colors",
            },
            ["UnityEngine.PolygonCollider2D"] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["points"] = "of the first path; setting them removes the other paths",
            },
        };

        public override void ConfigureMembers(MemberTable members)
        {
            for (var t = members.Type; t != null && t != typeof(object); t = t.BaseType)
            {
                if (Making.TryGetValue(t.FullName ?? "", out var making))
                    members.ExplicitOnly(making.Where(members.Contains).ToArray());
                if (LossySetters.TryGetValue(t.FullName ?? "", out var lossy))
                    foreach (var cost in lossy.Where(c => members.Contains(c.Key)))
                        members.Describe(cost.Key, cost.Value);
            }
            var engine = IsEngine(members.Type);
            if (engine)
                members.HideWhere(m => m.Member != null && m.Member.IsDefined(typeof(ObsoleteAttribute), true));
            // A struct's swizzles (int4.xyzw …) are values of the same types, so showing one value shows 340 per level. A field is the value.
            members.ExplicitOnly(members.Members.Where(m => IsHeavy(m.Type) || members.Type.IsValueType && IsHiddenInCode(m)).Select(m => m.Name).ToArray());
            if (engine)
            {
                members.CopyOnRead(members.Members.Where(ReturnsCopy).Select(m => m.Name).ToArray());
                NativeHandle_Adapter.GuardPointer(members); // a release player checks nothing: the null pointer is read
            }
        }

        /// <summary>
        /// The engine makes a new curve, gradient or array on every read (LineRenderer.widthCurve, Camera.layerCullDistances), so a
        /// change of a part is lost unless the value is assigned back. Where a class returns its own object, that changes nothing.
        /// Not where the setter drops what the getter leaves out (<see cref="LossySetters"/>).
        /// </summary>
        private static bool ReturnsCopy(MemberAccessor m) => m.Member is PropertyInfo && m.CanWrite && !LossySetters.ContainsKey(m.Member.DeclaringType?.FullName ?? "")
            && (m.Type == typeof(AnimationCurve) || m.Type == typeof(Gradient) || m.Type.IsArray && IsKeptByArray(m.Type.GetElementType()!));

        /// <summary>
        /// A plain value, a reference to a UnityEngine.Object (SkinnedMeshRenderer.bones, Cloth.sphereColliders[0].first) or a struct of
        /// them. A change inside such an object is the object's own: the array is not assigned. An object of any other class may be a
        /// copy itself.
        /// </summary>
        private static bool IsKeptByArray(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || typeof(UnityEngine.Object).IsAssignableFrom(t)
            || t.IsValueType && t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).All(f => IsKeptByArray(f.FieldType));

        private static bool IsHiddenInCode(MemberAccessor m) => m.Member is PropertyInfo p
            && p.GetCustomAttributes(typeof(EditorBrowsableAttribute), true).OfType<EditorBrowsableAttribute>().Any(a => a.State == EditorBrowsableState.Never);

        private static bool IsHeavy(Type t) =>
            HeavyTypes.Contains(t.FullName ?? "")
            || t.IsArray && IsHeavy(t.GetElementType()!)
            || t.IsGenericType && t.GetGenericArguments().Any(IsHeavy);

        private static bool IsEngine(Type t)
        {
            var assembly = t.Assembly.GetName().Name ?? "";
            return UnityRuntimeModule.IsEngineAssembly(assembly) || assembly.StartsWith("Unity.", StringComparison.Ordinal);
        }
    }
}
