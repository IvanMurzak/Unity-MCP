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
using System.Linq;
using Rql.Execution;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters
{
    /// <summary>
    /// Scene in the Editor, on top of the shared adapter (the member whitelist, roots, SetActive:
    /// <see cref="Runtime.Rql.Adapters.UnityEngine_Scene_Adapter"/>): Save / SaveAs / Close.
    /// </summary>
    public sealed class UnityEngine_Scene_EditorAdapter : RqlTypeAdapter<Scene>
    {
        public UnityEngine_Scene_EditorAdapter() : base(priority: 1) { }

        protected override void Members(MemberTable<Scene> m)
        {
            m
             // An untitled scene (or an empty path) would make SaveScene open the modal "Save Scene" dialog.
             .Function("Save", s => string.IsNullOrEmpty(s.path)
                 ? throw new System.InvalidOperationException($"scene '{s.name}' has no file yet; use SaveAs(\"Assets/Scenes/X.unity\")")
                 : EditorSceneManager.SaveScene(s), "save the scene to its asset (false when it failed)")
             .Function<string, bool>("SaveAs", (s, path) => SaveAs(s, path), "path",
                 "save the scene to a new asset path (missing folders are created; an existing file is not overwritten)",
                 (s, path) => RqlEditorApi.Rejection(() => SaveAsPath(path)))
             .Function("Close", s => EditorSceneManager.CloseScene(s, removeScene: true), "close the scene (one scene must stay open; unsaved changes are lost)");
        }

        private static bool SaveAs(Scene s, string path)
        {
            path = SaveAsPath(path);
            return RqlEditorApi.InFolderOf(path, () => EditorSceneManager.SaveScene(s, path)
                ? true
                : throw new System.InvalidOperationException($"Unity could not save scene '{s.name}' at '{path}' (the Console has the reason)"));
        }

        // The checks SaveAs makes before it writes (also its call validator, so dry runs report them).
        private static string SaveAsPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new System.ArgumentException("SaveAs needs a path such as \"Assets/Scenes/X.unity\"");
            path = RqlEditorApi.NewAssetPath(path, ".unity"); // Unity would overwrite an existing scene file
            RqlEditorApi.EnsureFolder(System.IO.Path.GetDirectoryName(path), create: false);
            return path;
        }
    }
}
