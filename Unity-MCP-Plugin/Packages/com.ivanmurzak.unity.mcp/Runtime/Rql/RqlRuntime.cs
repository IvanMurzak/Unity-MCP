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
using System.Globalization;
using System.Linq;
using System.Reflection;
using com.IvanMurzak.Unity.MCP.Runtime.Rql.ToolFormat;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using Rql.Execution;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql
{
    /// <summary>
    /// RQL over the live game: the value layer of the runtime plugin's tools (<see cref="UnityMcpPluginRuntime"/>) in a
    /// player, and in the Editor's Play Mode when the game starts that plugin. The shared Unity adapters and the
    /// <c>objects</c> / <c>roots</c> / <c>scenes</c> sources and <c>unity.find</c> come from <see cref="UnityRuntimeModule"/>
    /// (the Editor engine, RqlUnity, adds the same module plus its Editor modules); there is no Undo, no AssetDatabase and no
    /// mutation statement. One engine per domain; every call must run on the main thread.
    /// </summary>
    public static class RqlRuntime
    {
        private static RqlEngine? _engine;
        private static RqlToolBindingCore? _binding;

        public static RqlEngine Engine => _engine ??= Create();

        /// <summary>The tool binding of the runtime plugin: tool arguments and results as RQL values of <see cref="Engine"/>.</summary>
        public static RqlToolBindingCore Binding => _binding ??= new RqlToolBindingCore(() => Engine);

        /// <summary>Drop the engine and the binding's cached signatures (tests, or after changing modules).</summary>
        public static void Reset()
        {
            _engine = null;
            _binding?.Reset();
        }

        public static RqlEngine Create()
        {
            // Reflection accessors: IL2CPP players have no JIT (Compiled falls back to an interpreter there).
            var engine = new RqlEngine(AccessorMode.Reflection)
            {
                RuntimeName = "unity",
                FindHint = "unity.find(\"…\")",
            };
            engine.Defaults.BudgetsAdjustable = false;
            engine.ResolveStableRef = ResolveStableRef;
            // Typed literals in tool arguments ({$type: "Vector3", …}, a [Serializable] class) are built as for `set`.
            engine.Mutations.Enabled = true;
            engine.Mutations.LiteralRefusalHint = Adapters.UnityEngine_Object_Adapter.RefusalHint;
            var reports = engine.AddModules(RuntimeModules());
            foreach (var failed in reports.Where(r => !r.Ok)) Debug.LogWarning($"[RQL] module skipped: {failed}");
            return engine;
        }

        /// <summary>
        /// The modules of the loaded game assemblies: <see cref="UnityRuntimeModule"/> and any module a runtime assembly of a
        /// package or the game adds. Modules of Editor assemblies (those that reference UnityEditor) are left out, so Play Mode
        /// gets what a player gets.
        /// </summary>
        private static IEnumerable<Type> RuntimeModules()
        {
            var types = new List<Type> { typeof(UnityRuntimeModule) };
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic || !References(assembly, "Rql.Execution") || References(assembly, "UnityEditor")) continue;
                Type[] defined;
                try { defined = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { defined = e.Types.Where(t => t != null).ToArray()!; }
                foreach (var t in defined)
                    if (t != typeof(UnityRuntimeModule) && typeof(IRqlModule).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface)
                        types.Add(t);
            }
            return types;
        }

        private static bool References(Assembly assembly, string name) =>
            assembly.GetReferencedAssemblies().Any(a => a.Name == name || (a.Name?.StartsWith(name + ".", StringComparison.Ordinal) ?? false));

        // ------------------------------------------------------------ sources (shared with the Editor engine)

        public static List<Scene> Scenes() => SceneUtils.GetAllOpenedScenes().ToList();

        public static List<GameObject> RootGameObjects()
        {
            var roots = new List<GameObject>();
            foreach (var s in Scenes()) roots.AddRange(s.GetRootGameObjects());
            return roots;
        }

        /// <summary>Every GameObject of the loaded scenes, depth-first, inactive ones included (one native call per root).</summary>
        public static List<GameObject> AllGameObjects()
        {
            var all = new List<GameObject>();
            var transforms = new List<Transform>();
            foreach (var root in RootGameObjects())
            {
                root.GetComponentsInChildren(true, transforms);
                foreach (var t in transforms) all.Add(t.gameObject);
            }
            return all;
        }

        // ------------------------------------------------------------ functions

        /// <summary>
        /// <c>unity.find("Player")</c> / <c>unity.find("Level/Pillar_1")</c>: the GameObject with that hierarchy path or that
        /// unique name in the loaded scenes (inactive ones included); an error when there is none or several.
        /// </summary>
        public static object? FindGameObject(object?[] args, RqlEngine engine)
        {
            if (args.Length != 1 || !(args[0] is string key) || key.Length == 0)
                return new RqlError("type-mismatch", "unity.find(name) expects a GameObject name or hierarchy path such as \"Level/Pillar_1\"");
            // A path match ends with the object's own name: build paths only for those candidates.
            var candidates = AllGameObjects().Where(g => key.EndsWith(g.name, StringComparison.Ordinal)).ToList();
            var byPath = candidates.Where(g => g.GetPath() == key).ToList();
            var hits = byPath.Count > 0 ? byPath : candidates.Where(g => g.name == key).ToList();
            if (hits.Count == 1) return hits[0];
            return hits.Count == 0
                ? new RqlError("not-found", $"no GameObject named '{key}' in the loaded scenes")
                : new RqlError("ambiguous", $"{hits.Count} GameObjects are named '{key}': use one of them {Candidates(hits, engine)}");
        }

        // The ambiguous hits as follow-up arguments: their hierarchy path where it is unique, else their ref.
        private static string Candidates(List<GameObject> hits, RqlEngine engine)
        {
            const int Shown = 5;
            var paths = hits.Select(g => g.GetPath() ?? g.name).ToList();
            var parts = hits.Take(Shown).Select((g, i) =>
                paths.Count(p => p == paths[i]) == 1 ? $"unity.find(\"{paths[i]}\")" : $"ref(\"{engine.RefOf(g)}\") ({paths[i]})");
            return string.Join(", ", parts) + (hits.Count > Shown ? $" … (+{hits.Count - Shown})" : "");
        }

        // ------------------------------------------------------------ references

        /// <summary>
        /// <c>Type#id</c> in a player: the scene object (GameObject or component) with that id. A player has no id lookup for
        /// every object (the Editor's EditorUtility has), so the loaded scenes are searched; the engine checks the type.
        /// </summary>
        private static object? ResolveStableRef(string type, string id)
        {
#if UNITY_6000_5_OR_NEWER
            if (!ulong.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wanted)) return null;
            static bool Is(Object o, ulong wanted) => EntityId.ToULong(o.GetEntityId()) == wanted;
#else
            if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wanted)) return null;
            static bool Is(Object o, int wanted) => o.GetInstanceID() == wanted;
#endif
            // Every component of the loaded scenes (one native call per root); a GameObject is its Transform's.
            var components = new List<Component>();
            foreach (var root in RootGameObjects())
            {
                root.GetComponentsInChildren(true, components);
                foreach (var c in components)
                {
                    if (c == null) continue; // a missing script
                    if (c is Transform && Is(c.gameObject, wanted)) return c.gameObject;
                    if (Is(c, wanted)) return c;
                }
            }
            return null;
        }

        /// <summary>The "#id" of a <c>Type#id</c> reference, as <see cref="Adapters.UnityEngine_Object_Adapter"/> writes it.</summary>
        public static string IdOf(Object o) =>
#if UNITY_6000_5_OR_NEWER
            // The raw EntityId: EntityId.ToString() is "index:version" there and does not round-trip.
            EntityId.ToULong(o.GetEntityId()).ToString(CultureInfo.InvariantCulture);
#else
            o.GetInstanceID().ToString(CultureInfo.InvariantCulture);
#endif
    }
}
