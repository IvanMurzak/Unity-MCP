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
using System.Collections.Generic;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// GameObject: components and children as members, <c>active</c> written through SetActive, name / tag / layer /
    /// layerName checked before the write, the hierarchy path. The Editor adds Static Editor Flags, AddComponent / Destroy /
    /// Duplicate (undoable) and the prefab members.
    /// </summary>
    public sealed class UnityEngine_GameObject_Adapter : RqlTypeAdapter<GameObject>
    {
        public override string Description => "GameObject: navigate with components / children; path is the hierarchy path; write active (SetActive), name, tag, layer / layerName";

        protected override void Members(MemberTable<GameObject> m)
        {
            m.Add("components", g => ComponentList(g),
                    description: "attached components (filter with $ is Light etc.)", owning: true)
             .Add("children", g => Children(g), description: "direct child GameObjects", owning: true)
             .Add<bool>("active", g => g.activeSelf, (g, v) => g.SetActive(v), description: "activeSelf; assigning calls SetActive")
             // Unity rejects a layer outside 0..31 by logging an error, not by throwing: checked before any write, so the receipt
             // never reports a change that did not happen and the other writes stay all-or-nothing. An empty name is legal in
             // Unity but a policy here: unity.find and paths cannot address such an object.
             .Add<string>("name", g => g.name, (g, v) => g.name = v, (g, v) => ValidateName(v), "the GameObject's name (not empty)")
             .Add<string>("tag", g => g.tag, (g, v) => g.tag = v, (g, v) => ValidateTag(v), "tag: one of the project's tags (Untagged, MainCamera, Player …)")
             .Add<int>("layer", g => g.layer, (g, v) => g.layer = v, (g, v) => ValidateLayer(v), "layer index 0..31 (by name: layerName)")
             .Add<string>("layerName", g => LayerMask.LayerToName(g.layer), (g, v) => g.layer = LayerMask.NameToLayer(v), (g, v) => ValidateLayerName(v),
                 "the layer's name, e.g. set layerName = \"Pickups\" (a defined layer)")
             .Add<string?>("path", g => g.GetPath(), description: "hierarchy path, e.g. \"Level/Props/Crate\" (for a scene object: what unity.find accepts; in a prefab: from its root)");
            m.Untyped.Reference("transform").Hide("gameObject").ExplicitOnly("path", "layerName");
        }

        /// <summary>Null when <paramref name="name"/> is a usable GameObject name, otherwise why not.</summary>
        public static string? ValidateName(string? name) =>
            string.IsNullOrWhiteSpace(name) ? "a GameObject name cannot be empty" : null;

        // A player cannot list the project's tags (the Editor adapter checks them): only an empty tag is refused here.
        internal static string? ValidateTag(string? tag) =>
            string.IsNullOrEmpty(tag) ? "a tag cannot be empty (use \"Untagged\")" : null;

        public static string? ValidateLayer(int layer) =>
            layer < 0 || layer > 31 ? $"layer {layer} is out of range: a layer index is 0..31" : null;

        private static string? ValidateLayerName(string? name) =>
            !string.IsNullOrEmpty(name) && LayerMask.NameToLayer(name) >= 0 ? null : $"layer '{name}' is not defined";

        public static List<Component> ComponentList(GameObject g)
        {
            var list = new List<Component>();
            g.GetComponents(list);
            list.RemoveAll(c => c == null); // missing scripts
            return list;
        }

        public static List<GameObject> Children(GameObject g)
        {
            var t = g.transform;
            var list = new List<GameObject>(t.childCount);
            for (int i = 0; i < t.childCount; i++) list.Add(t.GetChild(i).gameObject);
            return list;
        }
    }
}
