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
using AIGD;
#if !UNITY_EDITOR
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
#endif

namespace com.IvanMurzak.Unity.MCP.Runtime.Extensions
{
    // The same lookups with the reason when nothing is found, as FindGameObject(out error) has it. A null reference is no error.

    public static partial class ExtensionsRuntimeObjectRef
    {
        /// <summary>The object, or null and why (<paramref name="error"/>).</summary>
        public static UnityEngine.Object? FindObject(this ObjectRef? objectRef, out string? error)
        {
#if UNITY_EDITOR
            if (objectRef == null || objectRef.InstanceID != default)
                return objectRef.OrError(objectRef.FindObject(), typeof(UnityEngine.Object), out error);

            error = NoId(objectRef);
            return null;
#else
            return objectRef.FindInPlayer(typeof(UnityEngine.Object), out error);
#endif
        }

#if UNITY_EDITOR
        internal static T? OrError<T>(this ObjectRef? objectRef, T? found, Type type, out string? error) where T : UnityEngine.Object
        {
            error = null;
            if (objectRef == null || found != null)
                return found;

            error = objectRef.InstanceID != default || HasAsset(objectRef)
                ? NotFound(objectRef, ExtensionsRuntimeObjectRef.FindObject(objectRef), type)
                : NoId(objectRef);
            return null;
        }
#else
        /// <summary>
        /// In a player: the object with that id if it is a <paramref name="type"/>, by a direct lookup (a scene object or an
        /// asset). An asset path and a GUID do not exist there: Resources.Load takes neither, and the same path can exist in
        /// several Resources folders, so it cannot find exactly the asset the path names.
        /// </summary>
        internal static UnityEngine.Object? FindInPlayer(this ObjectRef? objectRef, Type type, out string? error)
        {
            error = null;
            if (objectRef == null)
                return null;

            if (objectRef.InstanceID == default)
            {
                error = HasAsset(objectRef)
                    ? $"{objectRef} cannot be resolved in a built player, which has no asset paths and GUIDs: give the instanceID"
                    : NoId(objectRef);
                return null;
            }

            var found = RqlRuntime.ObjectById(objectRef.InstanceID);
            if (found != null && type.IsInstanceOfType(found))
                return found;

            error = NotFound(objectRef, found, type);
            return null;
        }
#endif

        // An asset path or GUID, and no hierarchy path or name (a GameObjectRef shows and uses those first).
        private static bool HasAsset(ObjectRef objectRef) => objectRef is AssetObjectRef asset
            && (!string.IsNullOrEmpty(asset.AssetPath) || !string.IsNullOrEmpty(asset.AssetGuid))
            && !(asset is GameObjectRef go && (!string.IsNullOrEmpty(go.Path) || !string.IsNullOrEmpty(go.Name)));

        private static string NoId(ObjectRef objectRef) => objectRef.IsValid(out var error)
            ? $"{objectRef} has no instanceID, the only thing this lookup takes"
            : error!;

        private static string NotFound(ObjectRef objectRef, UnityEngine.Object? other, Type type) => other != null
            ? $"The object of {objectRef} is a {other.GetType().Name} ('{other.name}'), not a {type.Name}"
            : $"Not found {type.Name} with {objectRef}";
    }

    public static partial class ExtensionsRuntimeAssetObjectRef
    {
        /// <inheritdoc cref="FindAssetObject{T}(AssetObjectRef?, out string?)"/>
        public static UnityEngine.Object? FindAssetObject(this AssetObjectRef? assetObjectRef, out string? error)
            => FindAssetObject<UnityEngine.Object>(assetObjectRef, out error);

        /// <inheritdoc cref="FindAssetObject{T}(AssetObjectRef?, out string?)"/>
        public static UnityEngine.Object? FindAssetObject(this AssetObjectRef? assetObjectRef, Type type, out string? error)
        {
            if (type == null)
                throw new ArgumentNullException(nameof(type));

#if UNITY_EDITOR
            return assetObjectRef.OrError(assetObjectRef.FindAssetObject(type), type, out error);
#else
            return assetObjectRef.FindInPlayer(type, out error);
#endif
        }

        /// <summary>The asset, or null and why (<paramref name="error"/>), an object of another type included.</summary>
        public static T? FindAssetObject<T>(this AssetObjectRef? assetObjectRef, out string? error) where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            return assetObjectRef.OrError(assetObjectRef.FindAssetObject<T>(), typeof(T), out error);
#else
            return assetObjectRef.FindInPlayer(typeof(T), out error) as T;
#endif
        }
    }
}
