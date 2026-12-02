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
using com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Modules
{
    /// <summary>
    /// The Unity core in the Editor: the Editor sources, asset functions and the Editor part of the adapters for UnityEngine
    /// core types (Undo, prefabs, assets), on top of the value layer shared with players
    /// (<see cref="Runtime.Rql.UnityRuntimeModule"/>: scene sources, unity.find, adapters, the type blacklist). Optional
    /// Unity packages (Particle System, Terrain, Splines …) contribute their own modules from separate assemblies that only
    /// compile when the package is present, so they appear and disappear with the package.
    /// </summary>
    public sealed class UnityCoreModule : IRqlModule
    {
        public int Order => 0;

        public void Configure(RqlModuleContext ctx)
        {
            // Each source declares its type: RQL's known member names (typo warnings) never evaluate a source (spec §8), so a
            // source no query has read yet contributes only the declared type's names.
            ctx.AddSource("selection", RqlUnity.SelectedObjects, "objects selected in the Editor", typeof(List<UnityEngine.Object>))
               .AddSource("editor", () => RqlEditorApi.Instance,
                   "Editor state (isPlaying, isPaused, selection …) and operations: CreateGameObject, OpenScene, NewScene, SaveScenes, " +
                   "InstantiatePrefab, OpenPrefab / SavePrefab / ClosePrefab, CopyAsset / MoveAsset / DeleteAsset / CreateFolder, " +
                   "CreateMaterial, SaveAssets, RefreshAssets, AddTag / AddLayer, ClearConsole, ExecuteMenuItem (rql-schema \"editor\" for signatures)", typeof(RqlEditorApi))
               .AddSource("settings", () => RqlProjectSettings.Instance,
                   "Project Settings pages, writable and undoable, saved to ProjectSettings/: physics (gravity, defaultContactOffset, solver " +
                   "iterations …), time (fixedDeltaTime, timeScale …), quality (levels, currentLevel, vSyncCount, shadows …), player " +
                   "(productName, companyName, bundleVersion, colorSpace …), build (scenes in the build), e.g. settings | select physics.gravity time.fixedDeltaTime", typeof(RqlProjectSettings))
               .AddSource("prefab", RqlEditorApi.OpenPrefabRoot, "root GameObject of the prefab open in prefab editing mode (none otherwise)", typeof(GameObject))
               .AddSource("console", RqlEditorApi.ConsoleEntries, $"what the Unity Console window shows (also entries logged before the plugin started) plus the captured Editor log, oldest first (last {RqlEditorApi.MaxLogEntries}): logType message timestamp stackTrace sequence (0: a Console window row the plugin did not capture; filter those by timestamp)", typeof(List<LogEntry>))
               .AddSource("shaders", RqlEditorApi.Shaders, "every shader the Editor knows (built-in and project): name supported hasErrors", typeof(UnityEditor.ShaderInfo[]))
               .AddSource("componentTypes", RqlEditorApi.ComponentTypes, "component types that can be added (name fullName namespace)", typeof(List<RqlComponentType>))
               .AddSource("tests", RqlTests.All,
                   "test methods (fullName name fixture namespace assembly mode categories parameterized explicit ignored); run a selection " +
                   "with tests-run query, e.g. tests | where fixture == \"PlayerTests\"", typeof(List<RqlTest>))
               .AddSource("testResults", RqlTests.LastResults, "results of the last tests-run: name status durationMs message stackTrace", typeof(List<RqlTestResult>))
               .AddSource("profiler", () => RqlProfiler.Instance,
                   "Unity profiler: enabled supported memory rendering script frame modules (live snapshots, MB / ms); calls Start, Stop, " +
                   "ClearFrames, EnableModule, Save, Load (rql-schema \"profiler\" for signatures)", typeof(RqlProfiler))
               .AddFunction("unity.assets", RqlUnity.FindAssets,
                   $"unity.assets(filter, folder?): AssetDatabase search, e.g. \"t:Material\", \"t:Prefab Enemy\" (at most {RqlUnity.MaxAssets}, loaded as needed)")
               .AddFunction("unity.asset", RqlUnity.LoadAsset, "unity.asset(path): the main asset at a path, e.g. \"Assets/Mats/Red.mat\"");

            // The Editor part of the UnityEngine.Object family (priority 1: configured after the shared adapters, so its members
            // replace theirs, e.g. Transform.parent through Undo).
            ctx.AddAdapter(new UnityEngine_Object_EditorAdapter())
               .AddAdapter(new UnityEngine_GameObject_EditorAdapter())
               .AddAdapter(new UnityEngine_Component_EditorAdapter())
               .AddAdapter(new UnityEngine_Transform_EditorAdapter())
               .AddAdapter(new UnityEngine_Scene_EditorAdapter())
               .AddAdapter(new TransformOrPosition_Adapter());

            // Assets
            ctx.AddAdapter(new UnityEngine_Material_EditorAdapter())
               .AddAdapter(new UnityEngine_Sprite_Adapter())
               .AddAdapter(new UnityEngine_Mesh_EditorAdapter());
        }
    }
}
