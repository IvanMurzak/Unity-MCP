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
using System.IO;
using System.Linq;
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using com.IvanMurzak.Unity.MCP.Editor.Rql.ToolFormat;
using com.IvanMurzak.McpPlugin.Rql;
using Rql.Execution;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityMcp.RqlSweep
{
    /// <summary>The sweep over the Editor engine (batch mode, <c>-executeMethod</c>), and the build of its player.</summary>
    public static class RqlSweepEditor
    {
        private const string Assets = "Assets/RqlSweepAssets";

        private sealed class Host : SweepHost
        {
            private readonly Dictionary<Type, Object> _importers = new Dictionary<Type, Object>();

            public Host()
            {
                foreach (var path in AssetDatabase.FindAssets("", new[] { Assets }).Select(AssetDatabase.GUIDToAssetPath))
                    if (AssetImporter.GetAtPath(path) is { } importer) _importers[importer.GetType()] = importer;
            }

            public override RqlEngine Engine => RqlUnity.Engine;
            public override com.IvanMurzak.McpPlugin.Rql.RqlToolBinding Binding => com.IvanMurzak.Unity.MCP.Editor.Rql.ToolFormat.RqlToolBinding.Instance;

            // The tool's text where it finds the type by its name (for another name it walks all types, for seconds).
            public override string? Schema(Type type) => UnityTypes.Candidates(type.Name).Contains(type)
                ? RqlUnitySchema.Render(RqlUnity.Engine, type.Name)
                : AgentFormat.TypeSchema(RqlUnity.Engine, type, markExplicitOnly: true);

            public override Object? Existing(Type type)
            {
                if (_importers.TryGetValue(type, out var importer)) return importer;
                var found = AssetDatabase.FindAssets("t:" + type.Name, new[] { Assets })
                    .Select(g => AssetDatabase.LoadAssetAtPath(AssetDatabase.GUIDToAssetPath(g), type)).FirstOrDefault(o => o != null);
                return found != null ? found : base.Existing(type);
            }

            public override int Changes(Object? o) =>
                (o == null ? 0 : EditorUtility.GetDirtyCount(o)) * 2 + (EditorSceneManager.GetActiveScene().isDirty ? 1 : 0);

            // A window's setters act on the Editor of whoever uses the machine (preferences); settings are the project's.
            public override bool MayWrite(object value) => !(value is Object o)
                || !(o is EditorWindow) && (!EditorUtility.IsPersistent(o) || AssetDatabase.GetAssetPath(o).StartsWith(Assets, StringComparison.Ordinal));

            public override bool Keeps(Object o) => EditorUtility.IsPersistent(o);

            // Opening a scene unloads unused assets, which takes a while: not after a type that put nothing there.
            public override void Clean()
            {
                var scene = EditorSceneManager.GetActiveScene();
                if (scene.rootCount > 0 || scene.isDirty) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        private const string Running = "UnityMcp.RqlSweep.Running", At = "UnityMcp.RqlSweep.At"; // survive a reload of scripts

        private static RqlSweep? _sweep;

        public static void Run()
        {
            CreateAssets();
            SessionState.SetBool(Running, true);
            Start(null);
        }

        // A compilation (the plugin's resolver syncs the project's defines on the Editor's first tick) ends the domain, and the
        // sweep's handler with it.
        [InitializeOnLoadMethod]
        private static void Resume()
        {
            if (!SessionState.GetBool(Running, false) || AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.delayCall += () => Start(SessionState.GetString(At, ""));
        }

        private static void Start(string? resume)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _sweep = new RqlSweep(new Host(), resume);
            // One type after another with the Editor's own loop in between: what a type breaks may show only there.
            EditorApplication.update += Update;
        }

        private static void Update()
        {
            var more = _sweep!.Steps(200);
            SessionState.SetString(At, _sweep.Current);
            if (more) return;
            EditorApplication.update -= Update;
            EditorApplication.Exit(0);
        }

        private static void CreateAssets()
        {
            if (AssetDatabase.IsValidFolder(Assets)) return;
            Directory.CreateDirectory(Assets);
            File.WriteAllBytes(Assets + "/texture.png", new Texture2D(8, 8).EncodeToPNG());
            File.WriteAllText(Assets + "/text.txt", "text");
            File.WriteAllBytes(Assets + "/sound.wav", Wave());
            File.WriteAllText(Assets + "/model.obj", "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
            File.WriteAllText(Assets + "/shader.shader",
                "Shader \"Sweep/S\" { Properties { _Color (\"C\", Color) = (1,1,1,1) } SubShader { Pass { Color [_Color] } } }");
            AssetDatabase.Refresh();
            AssetDatabase.CreateAsset(new Material(Shader.Find("Sweep/S")), Assets + "/material.mat");
            AssetDatabase.CreateAsset(new AnimationClip(), Assets + "/clip.anim");
            PrefabUtility.SaveAsPrefabAsset(new GameObject("prefab"), Assets + "/prefab.prefab");
            AssetDatabase.SaveAssets();
        }

        private static byte[] Wave()
        {
            const int Bytes = 1600;
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write("RIFF".ToCharArray());
            w.Write(36 + Bytes);
            w.Write("WAVEfmt ".ToCharArray());
            w.Write(16);
            w.Write((short)1); // PCM, mono, 8000 Hz, 16 bit
            w.Write((short)1);
            w.Write(8000);
            w.Write(16000);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data".ToCharArray());
            w.Write(Bytes);
            w.Write(new byte[Bytes]);
            return stream.ToArray();
        }

        /// <summary>A release player that sweeps itself: RQL_SWEEP_BACKEND (mono, il2cpp) into RQL_SWEEP_PLAYER.</summary>
        public static void Build()
        {
            var il2cpp = RqlSweep.Env("BACKEND") == "il2cpp";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, il2cpp ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, il2cpp ? ManagedStrippingLevel.Minimal : ManagedStrippingLevel.Disabled);
            PlayerSettings.stripEngineCode = false;
            PlayerSettings.runInBackground = true;
            var report = BuildPipeline.BuildPlayer(new[] { "Assets/Scenes/SampleScene.unity" }, RqlSweep.Env("PLAYER")!,
                BuildTarget.StandaloneWindows64, BuildOptions.None);
            EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }
    }
}
