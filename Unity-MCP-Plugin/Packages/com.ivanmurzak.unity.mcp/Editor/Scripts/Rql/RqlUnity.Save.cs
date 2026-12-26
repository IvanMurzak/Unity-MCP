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
using System.Linq;
using com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters;
using Rql;
using Rql.Execution;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql
{
    public static partial class RqlUnity
    {
        private static int _mutating;

        // Error logs of the engine that one receipt quotes (the first line of each).
        private const int MaxLoggedErrors = 3;

        // Set by the engine's Committed hook: the running Mutate applied a set or call that changes project state.
        private static bool _wrote;

        /// <summary>
        /// Raised by <see cref="Mutate"/> once its query finished, before assets and scenes are saved: modules that defer
        /// their own file writes during a mutation (e.g. <c>.inputactions</c> files) flush them here.
        /// </summary>
        public static event Action? Saving;

        /// <summary>
        /// Raised by <see cref="Mutate"/> when its query ended without saving (nothing applied, a rolled-back set, a dry run, an
        /// error): modules drop the file writes they deferred during it (e.g. restore <c>.inputactions</c> files' state).
        /// </summary>
        public static event Action? Discarded;

        /// <summary>True while <see cref="Mutate"/> runs a query: writes may be deferred to <see cref="Saving"/>.</summary>
        public static bool InMutation => _mutating > 0;

        /// <summary>
        /// Run a set / call query and save the result to disk: changed assets, modified scenes and the open prefab. Saving
        /// runs after failed queries too when calls completed before the failure (they are not rolled back); a query that
        /// applied nothing (a parse error, no matching items, a set the engine rolled back) saves nothing, so it never
        /// persists unrelated unsaved edits. Untitled scenes (no path yet) stay in memory and are reported as a warning.
        /// Several statements (separated by ;) are one save: the statements before a failed one stay applied and are saved.
        /// </summary>
        public static QueryResult Mutate(string query, bool dryRun = false, int? maxTargets = null)
        {
            if (_mutating == 0) _wrote = false;
            _mutating++;
            QueryResult result;
            var completed = false;
            var logged = new List<string>();
            void Log(string text, string stack, LogType kind)
            {
                var line = text.Split('\n')[0];
                if (kind != LogType.Log && kind != LogType.Warning && logged.Count < MaxLoggedErrors && !logged.Contains(line)) logged.Add(line);
            }
            var outerDestroying = Destroying; // a Mutate nested in a call of an outer one leaves the outer stage's set in place
            try
            {
                var budgets = maxTargets.HasValue ? new Budgets { MaxMutationTargets = maxTargets.Value } : null;
                Application.logMessageReceived += Log;
                result = Engine.Execute(query, budgets, new QueryOptions { AllowMutation = true, DryRun = dryRun });
                completed = true;
                // Many engine setters refuse a value by logging an error and keeping the old one: the receipt says so.
                foreach (var text in logged)
                    result.Diagnostics.Add(Diagnostic.Warning("engine-error", "Unity logged an error during this " + (dryRun ? "dry run: " : "mutation, so a change may not have been applied: ") + text));
            }
            finally
            {
                Application.logMessageReceived -= Log;
                Destroying = outerDestroying; // after a dry run, or a stage that failed before its calls
                _mutating--;
                if (_mutating == 0)
                {
                    DestroyUnusedLiterals(); // a dry run, or a mutation that wrote none of them
                    CloseUndoGroup(); // a mutation that failed before Committed
                    // Execute threw: nothing gets saved. Raised here, like below, once InMutation is false again.
                    if (!completed)
                    {
                        Reimports.Clear();
                        Raise(Discarded);
                    }
                }
            }
            if (_mutating > 0) return result;
            if (dryRun || !_wrote)
            {
                Reimports.Clear();
                foreach (var problem in Raise(Discarded))
                    result.Diagnostics.Add(Diagnostic.Warning("not-discarded", problem));
                return result;
            }
            if (PlayModeNotice(EditorApplication.isPlaying) is { } notice)
                result.Diagnostics.Add(notice);
            List<string> problems;
            // The changes are applied: a save that throws must not turn the receipt into a tool error.
            try { problems = SaveChanges(); }
            catch (Exception ex) { problems = new List<string> { $"saving failed: {ex.GetType().Name}: {ex.Message}" }; }
            foreach (var problem in problems)
                result.Diagnostics.Add(Diagnostic.Warning("not-saved", problem));
            return result;
        }

        // Play Mode changes look applied (and are, until Play Mode exits): the receipt says they will not last.
        internal static Diagnostic? PlayModeNotice(bool isPlaying) => isPlaying
            ? Diagnostic.Warning("play-mode", "the Editor is in Play Mode: scene changes are temporary and are lost when Play Mode exits (asset changes stay)")
            : null;

        /// <summary>Hard ceiling of <c>max_targets</c> (RQL refuses a request outside 1 … this).</summary>
        public static int HardMaxTargets => Engine.Mutations.HardMaxTargets;

        /// <summary>
        /// The components the running call stage destroys, known to <see cref="ValidateBatch"/> before the first call (null
        /// otherwise): Destroy removes the ones that require a target first, and a requirement they meet does not block.
        /// </summary>
        internal static HashSet<Component>? Destroying { get; private set; }

        /// <summary>
        /// RQL's batch check (<see cref="MutationPolicy.ValidateBatch"/>): every planned change of a set / call stage, after each
        /// target passed its own validator and before anything runs, dry runs included. A reason refuses the whole stage.
        /// </summary>
        internal static string? ValidateBatch(IReadOnlyList<MutationRecord> records)
        {
            Destroying = null;
            if (EditorApplication.isPlaying && WritesProjectSettings(records))
                return "Project Settings are not changed in Play Mode (the save would keep the game's runtime values, e.g. a paused timeScale): exit Play Mode first (editor | set isPlaying = false)";
            if (Literals.Count > 0 && UnsavableLiteral(records) is { } unsavable)
                return unsavable;
            var prefabPaths = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var destroying = new HashSet<Component>();
            foreach (var record in records)
            {
                switch (record.Method?.Name)
                {
                    // Two targets saving to one prefab path (one GameObject reached twice included): the second save would fail
                    // after the first one happened.
                    case "SaveAsPrefab" when record.Item is GameObject && record.Args[0] is string text:
                        var path = UnityEngine_GameObject_EditorAdapter.PrefabPath(text);
                        if (prefabPaths.TryGetValue(path, out var earlier))
                            return $"'{path}' is also the path of {Engine.RefOf(earlier)} in this call: give each GameObject its own prefab path";
                        prefabPaths[path] = record.Item;
                        break;
                    case "Destroy" when record.Item is Component component && component != null: // a Transform never passed its validator
                        destroying.Add(component);
                        break;
                }
            }
            if (destroying.Count == 0) return null;
            Destroying = destroying;
            var refused = UnmetRequirement(destroying);
            if (refused != null) Destroying = null; // nothing will run
            return refused;
        }

        // The objects the literal factories built (a Material or data ScriptableObject literal) since the last commit: built while
        // a stage is planned, dry runs included, so the ones no write keeps are destroyed after the mutation.
        private static readonly List<UnityEngine.Object> Literals = new List<UnityEngine.Object>();

        /// <summary>Records an object a literal factory built for the running mutation (see <see cref="Literals"/>).</summary>
        internal static T TrackLiteral<T>(T built) where T : UnityEngine.Object
        {
            Literals.Add(built);
            return built;
        }

        /// <summary>The literals are referenced now (Committed): they are the scene's, no longer the mutation's.</summary>
        internal static void KeepLiterals() => Literals.Clear();

        private static void DestroyUnusedLiterals()
        {
            foreach (var o in Literals)
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            Literals.Clear();
        }

        /// <summary>
        /// A new object written into an asset or into the open prefab would not be saved with it (an asset file can reference
        /// only assets): the reference would be lost on reload. The holder is the nearest Unity object enclosing the write, so a
        /// field of a [Serializable] row inside an asset counts as the asset.
        /// </summary>
        private static string? UnsavableLiteral(IReadOnlyList<MutationRecord> records)
        {
            var built = new HashSet<UnityEngine.Object>(Literals);
            UnityEngine.Object? Built(object? value) => value switch
            {
                UnityEngine.Object o => built.Contains(o) ? o : null,
                string _ => null,
                System.Collections.IEnumerable items => items.Cast<object?>().Select(Built).FirstOrDefault(o => o != null),
                _ => null,
            };
            foreach (var record in records)
            {
                var literal = record.Method == null ? Built(record.New) : record.Args.Select(Built).FirstOrDefault(o => o != null);
                if (literal == null) continue;
                var holder = record.Method != null ? record.Item as UnityEngine.Object : record.Owners.OfType<UnityEngine.Object>().FirstOrDefault();
                if (holder == null) continue;
                var where = EditorUtility.IsPersistent(holder) ? $"the asset '{holder.name}'"
                    : EditorSceneManager.IsPreviewSceneObject(holder) ? $"the open prefab ('{holder.name}')"
                    : null;
                if (where != null)
                    return $"a new {literal.GetType().Name} written into {where} would not be saved with it (an asset references only assets): " +
                           "create the asset first (editor | call CreateMaterial(path) for a material) and pass its path";
            }
            return null;
        }

        // A write into a view whose undo owners are assets (the settings source's pages: ProjectSettings/*.asset).
        private static bool WritesProjectSettings(IReadOnlyList<MutationRecord> records)
        {
            foreach (var record in records)
                foreach (var owner in record.Owners)
                {
                    if (owner is UnityEngine.Object) break; // the nearest owner decides, as in Owners()
                    if (owner is IRqlUndoOwners view)
                    {
                        foreach (var o in view.UndoOwners)
                            if (o != null && EditorUtility.IsPersistent(o)) return true;
                        break;
                    }
                }
            return false;
        }

        // A component the call removes while another one that requires it stays, or components that require each other (no
        // order removes them; Unity keeps both): the reason, or null.
        private static string? UnmetRequirement(HashSet<Component> destroying)
        {
            static string Refused(Component target, string why) => $"cannot call Destroy() on {Engine.RefOf(target)}: {why}";
            var pending = new List<(Component Target, List<(Component Blocker, string Reason)> Blockers)>();
            var removed = new HashSet<Component>();
            foreach (var target in destroying)
            {
                var blockers = UnityEngine_Component_EditorAdapter.Blockers(target);
                foreach (var (blocker, reason) in blockers)
                    if (!destroying.Contains(blocker))
                        return Refused(target, reason + " (or in the same call)");
                if (blockers.Count > 0) pending.Add((target, blockers));
                else removed.Add(target);
            }
            // Every blocker is a target too: replay the removal order (dependents first); what never frees up is a cycle.
            for (var progress = true; progress && pending.Count > 0;)
            {
                progress = false;
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    if (!pending[i].Blockers.TrueForAll(b => removed.Contains(b.Blocker))) continue;
                    removed.Add(pending[i].Target);
                    pending.RemoveAt(i);
                    progress = true;
                }
            }
            return pending.Count == 0 ? null
                : Refused(pending[0].Target, pending[0].Blockers[0].Reason + " and they require each other: destroy their GameObject instead");
        }

        /// <summary>Invoke every handler of <paramref name="handlers"/>, even after one threw; returns the messages of those that did.</summary>
        private static List<string> Raise(Action? handlers)
        {
            var problems = new List<string>();
            if (handlers != null)
                foreach (Action handler in handlers.GetInvocationList())
                {
                    try { handler(); }
                    catch (Exception ex) { problems.Add(ex.Message); }
                }
            return problems;
        }

        // Importers written by the running Mutate: their settings reach the asset only through a reimport.
        internal static readonly HashSet<AssetImporter> Reimports = new HashSet<AssetImporter>();

        /// <summary>Write every pending change to disk; returns what could not be saved.</summary>
        public static List<string> SaveChanges()
        {
            var problems = Raise(Saving);
            foreach (var importer in Reimports)
            {
                if (importer == null) continue;
                try { importer.SaveAndReimport(); }
                catch (Exception ex) { problems.Add($"'{importer.assetPath}' was not reimported: {ex.Message}"); }
            }
            Reimports.Clear();
            AssetDatabase.SaveAssets();
            if (EditorApplication.isPlaying) return problems; // play mode scene changes are temporary by design

            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null && stage.scene.isDirty && SavePrefabStage(stage) is string prefabProblem)
                problems.Add(prefabProblem);
            SaveDirtyScenes(problems);
            return problems;
        }

        /// <summary>Save the prefab open in prefab editing mode and clear its dirty flag; the problem, or null when saved.</summary>
        internal static string? SavePrefabStage(PrefabStage stage)
        {
            if (stage.prefabContentsRoot == null) return $"the prefab '{stage.assetPath}' has no root object to save";
            PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot, stage.assetPath, out var saved);
            if (!saved) return $"the prefab '{stage.assetPath}' could not be saved";
            stage.ClearDirtiness();
            return null;
        }

        /// <summary>
        /// Save every modified loaded scene, adding what could not be saved to <paramref name="problems"/>. Untitled scenes are
        /// skipped (saving one would open the modal "Save Scene" dialog, which blocks the main thread).
        /// </summary>
        internal static void SaveDirtyScenes(List<string> problems)
        {
            foreach (var scene in Scenes())
            {
                if (!scene.isDirty) continue;
                if (string.IsNullOrEmpty(scene.path))
                    problems.Add($"scene '{Name(scene)}' has no file yet; save it with scenes | where path == \"\" | call SaveAs(\"Assets/Scenes/X.unity\")");
                else if (!EditorSceneManager.SaveScene(scene))
                    problems.Add($"scene '{scene.path}' could not be saved");
            }
        }

        private static string Name(Scene scene) => string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name;
    }
}
