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
using com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters;
using Rql.Execution;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters
{
    /// <summary>
    /// Material in the Editor, on top of the shared adapter (the safe members, shader properties, main color / texture:
    /// <see cref="UnityEngine_Material_Adapter"/>): Material Variants, literals, and values by a built-in material's name:
    /// <c>set sharedMaterial = "Default-Material"</c> (the built-in materials are not project assets, so no path reaches them).
    /// </summary>
    public sealed class UnityEngine_Material_EditorAdapter : RqlTypeAdapter<Material>
    {
        public UnityEngine_Material_EditorAdapter() : base(priority: 1) { }

        public override string Description => "Material: " + UnityEngine_Material_Adapter.MembersText + "; a Material Variant: set parent = unity.asset(\"….mat\"); " +
                                               $"write as a ref, an asset path, or a built-in material's name ({BuiltinNames})";

        /// <summary>The material a new primitive gets (the render pipeline's default), by this name.</summary>
        internal const string DefaultMaterialName = "Default-Material";

        // Built-in extra resources that exist in every supported Editor (unity_builtin_extra). Default-Material is resolved
        // through a primitive instead, so that it is the active render pipeline's default material.
        internal static readonly string[] Builtins =
        {
            DefaultMaterialName, "Default-Line", "Default-Particle", "Default-ParticleSystem", "Default-Skybox",
            "Default-Terrain-Standard", "Default-Terrain-Diffuse", "Sprites-Default", "Sprites-Mask",
        };
        private static readonly string BuiltinNames = string.Join(", ", Builtins);

        private static Material? _defaultMaterial;
        private static Object? _defaultMaterialPipeline;

        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (!(value is string text) || UnityEngine_Object_Adapter.TryAssetPath(text, out _))
                return AdapterOutcome.NotHandled; // refs and asset paths: the Object adapter
            var name = Array.Find(Builtins, n => string.Equals(n, text.Trim(), StringComparison.OrdinalIgnoreCase));
            result = name == null ? null : BuiltinMaterial(name);
            if (result != null) return AdapterOutcome.Ok;
            reason = name != null
                ? $"the built-in material '{name}' is not available in this Editor"
                : $"'{text}' is neither an asset path nor a built-in material ({BuiltinNames})";
            return AdapterOutcome.Failed;
        }

        /// <summary>
        /// A Material is a value (RQL spec §4.5): a typed literal builds a new one with the render pipeline's default shader,
        /// e.g. <c>set sharedMaterial = {$type: "Material", color: "#ff0000"}</c>; written into a scene object it is saved with
        /// the scene. Into an asset or the open prefab it is refused: they would lose it (RqlUnity.ValidateBatch).
        /// </summary>
        public override LiteralKind? LiteralKindOf(Type type) => type == typeof(Material) ? LiteralKind.Value : (LiteralKind?)null;

        public override object? CreateForLiteral(Type type, object? outer) =>
            type == typeof(Material) ? RqlUnity.TrackLiteral(new Material(RqlEditorApi.DefaultShader())) : null;

        /// <summary>A built-in material by its name; <see cref="DefaultMaterialName"/> is the one GameObject > 3D Object gives.</summary>
        internal static Material? BuiltinMaterial(string name)
        {
            if (name != DefaultMaterialName) return AssetDatabase.GetBuiltinExtraResource<Material>(name + ".mat");
            var pipeline = GraphicsSettings.currentRenderPipeline;
            if (_defaultMaterial != null && ReferenceEquals(_defaultMaterialPipeline, pipeline)) return _defaultMaterial;
            // Read without creating anything: coercion also runs for dry runs, and a probe primitive would dirty the scene.
#pragma warning disable CS0618 // defaultMaterial is what CreatePrimitive assigns under a render pipeline
            _defaultMaterial = pipeline != null ? pipeline.defaultMaterial : null;
#pragma warning restore CS0618
            if (_defaultMaterial == null) _defaultMaterial = AssetDatabase.GetBuiltinExtraResource<Material>(DefaultMaterialName + ".mat");
            _defaultMaterialPipeline = pipeline;
            return _defaultMaterial;
        }

        protected override void Members(MemberTable<Material> m)
        {
            m.Add<Material?>("parent", o => o.parent, (o, v) => o.parent = v, (o, v) => ValidateParent(o, v),
                    "the material this one is a Material Variant of (it takes the parent's shader; properties set on it become overrides); null = a plain material")
             .Add<bool>("isVariant", o => o.isVariant, description: "true when this material is a Material Variant (has a parent)");
        }

        // Unity ignores a parent that would make a cycle (it logs an error and keeps the old one): refused before any write.
        internal static string? ValidateParent(Material material, Material? parent)
        {
            if (parent == material) return "a material cannot be its own parent";
            for (var p = parent; p != null; p = p.parent)
                if (p == material)
                    return $"'{parent!.name}' is already a variant of '{material.name}' (directly or through its parents): a cycle";
            return null;
        }
    }
}
