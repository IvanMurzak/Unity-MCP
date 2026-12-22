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
using Rql.Execution;
using UnityEngine;
using Object = UnityEngine.Object;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters
{
    /// <summary>
    /// Every UnityEngine.Object in the Editor, on top of the shared adapter (identity, members:
    /// <see cref="Runtime.Rql.Adapters.UnityEngine_Object_Adapter"/>): an asset path is accepted wherever an asset is expected,
    /// <c>assetPath</c> / <c>importer</c> members, and data ScriptableObjects built from typed literals.
    /// </summary>
    public sealed class UnityEngine_Object_EditorAdapter : RqlTypeAdapter
    {
        public UnityEngine_Object_EditorAdapter() : base(typeof(Object), priority: 1) { }

        /// <summary>
        /// Literal kinds (RQL spec §4.5): a data ScriptableObject is a value, built fresh from a typed literal
        /// (<c>set data = {$type: "ItemData", price: 3}</c>); every other UnityEngine.Object (GameObjects, components, other
        /// assets) stays an engine object that only a ref, <c>unity.find(…)</c> or an asset path passes. Material: its adapter.
        /// </summary>
        public override LiteralKind? LiteralKindOf(Type type) => IsDataScriptableObject(type) ? LiteralKind.Value : (LiteralKind?)null;

        // Built while the mutation is planned (dry runs too): RqlUnity tracks it, refuses a write that an asset or the open
        // prefab could not save, and destroys it when the mutation applies nothing.
        public override object? CreateForLiteral(Type type, object? outer) =>
            IsDataScriptableObject(type) ? RqlUnity.TrackLiteral(ScriptableObject.CreateInstance(type)) : null;

        /// <summary>
        /// A ScriptableObject that holds game data: not an Editor type (windows, inspectors, settings singletons) and not one
        /// of Unity's own (UnityEngine / UnityEditor modules, Unity.* packages: Timeline, Input System, render pipeline assets
        /// …), which have dedicated creation paths.
        /// </summary>
        internal static bool IsDataScriptableObject(Type type)
        {
            if (!typeof(ScriptableObject).IsAssignableFrom(type) || type.IsAbstract || type.ContainsGenericParameters) return false;
            if (typeof(UnityEditor.EditorWindow).IsAssignableFrom(type) || typeof(UnityEditor.Editor).IsAssignableFrom(type)) return false;
            for (var t = type; t != null && t != typeof(ScriptableObject); t = t.BaseType)
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(UnityEditor.ScriptableSingleton<>)) return false;
            var assembly = type.Assembly.GetName().Name ?? "";
            return !assembly.StartsWith("UnityEngine", StringComparison.Ordinal) && !assembly.StartsWith("UnityEditor", StringComparison.Ordinal)
                && !assembly.StartsWith("Unity.", StringComparison.Ordinal);
        }

        /// <summary>The advice ending RQL's engine-object refusal (spec §4.5): how to pass an existing object of that type.</summary>
        internal static string RefusalHint(Type type) =>
            typeof(GameObject).IsAssignableFrom(type) || typeof(Component).IsAssignableFrom(type)
                ? "use unity.find(\"Name\") or ref(\"Type#id\") for an object in the scene"
                : "use an asset path (\"Assets/…\") or unity.asset(\"Assets/…\") for an existing asset, or ref(\"Type#id\")";

        /// <summary>
        /// Wherever an asset is expected, its path works too: <c>set sharedMaterial = "Assets/Mats/Red.mat"</c>,
        /// <c>call SetTile("(0, 0, 0)", "Assets/Tiles/Grass.asset")</c>. Sub-assets of the requested type are found as well.
        /// </summary>
        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (!(value is string text) || !Runtime.Rql.Adapters.UnityEngine_Object_Adapter.TryAssetPath(text, out var path)) return AdapterOutcome.NotHandled;
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath(path, target);
            if (asset == null)
                foreach (var sub in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
                    if (target.IsInstanceOfType(sub)) { asset = sub; break; }
            if (asset != null) { result = asset; return AdapterOutcome.Ok; }
            var main = UnityEditor.AssetDatabase.LoadMainAssetAtPath(path);
            reason = main == null ? $"no asset at '{path}'" : $"'{path}' is a {main.GetType().Name}, expected {target.Name}";
            return AdapterOutcome.Failed;
        }

        public override void ConfigureMembers(MemberTable members)
        {
            // Read only when named (it asks the AssetDatabase): unity.assets("t:Material") | select name assetPath. A type's own
            // assetPath member (AssetImporter, a script field) keeps its meaning.
            if (!members.Contains("assetPath"))
                members.Add("assetPath", typeof(string), o => AssetPathOf((Object)o), description: "the asset's project path (\"Assets/…/Red.mat\"); null for scene objects")
                       .ExplicitOnly("assetPath");
            // The import settings of an asset file (TextureImporter, ModelImporter, AudioImporter …): written like any object,
            // then saved and reimported by RqlUnity.SaveChanges.
            // Components are never asset files of their own.
            if (!members.Contains("importer") && !typeof(UnityEditor.AssetImporter).IsAssignableFrom(members.Type)
                && !typeof(UnityEngine.Component).IsAssignableFrom(members.Type))
                members.Add("importer", typeof(UnityEditor.AssetImporter), o => ImporterOf((Object)o),
                           description: "the asset file's import settings (TextureImporter, ModelImporter, AudioImporter …; writes are saved and the file reimported); null for scene objects")
                       .ExplicitOnly("importer");
        }

        private static string? AssetPathOf(Object o) =>
            o != null && UnityEditor.AssetDatabase.GetAssetPath(o) is { Length: > 0 } path ? path : null;

        // A sub-asset (a sprite of a sheet, a mesh inside an .fbx) shares its file's importer.
        private static UnityEditor.AssetImporter? ImporterOf(Object o) =>
            AssetPathOf(o) is { } path ? UnityEditor.AssetImporter.GetAtPath(path) : null;
    }
}
