/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using UnityEditor;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// A per-project Editor UI setting (the selected AI agent, foldout states, the first-run window) in
    /// <see cref="EditorPrefs"/>. Plugin versions up to 1.15 kept them in <see cref="PlayerPrefs"/> through the
    /// PlayerPrefsEx package (key <c>"&lt;type&gt;:&lt;key&gt;"</c>), which the game's own <c>PlayerPrefs.DeleteAll()</c>
    /// erased and which tied a runtime package to the plugin; such a value moves here on its first read.
    /// </summary>
    static class EditorPrefsValue
    {
        /// <summary>The EditorPrefs key: EditorPrefs are shared by every project, the settings belong to one.</summary>
        internal static string ProjectKey(string key) => $"Unity-MCP:{PlayerSettings.productGUID:N}:{key}";

        /// <summary>The PlayerPrefsEx key of the value (its default, non-device-unique format).</summary>
        internal static string LegacyKey(string typeName, string key) => $"{typeName}:{key}";

        internal static void MoveLegacyBool(string key)
        {
            var legacy = LegacyKey("Boolean", key);
            var projectKey = ProjectKey(key);
            if (EditorPrefs.HasKey(projectKey) || !PlayerPrefs.HasKey(legacy))
                return;
            EditorPrefs.SetBool(projectKey, PlayerPrefs.GetInt(legacy) == 1);
            PlayerPrefs.DeleteKey(legacy);
        }

        internal static void MoveLegacyString(string key)
        {
            var legacy = LegacyKey("String", key);
            var projectKey = ProjectKey(key);
            if (EditorPrefs.HasKey(projectKey) || !PlayerPrefs.HasKey(legacy))
                return;
            EditorPrefs.SetString(projectKey, PlayerPrefs.GetString(legacy));
            PlayerPrefs.DeleteKey(legacy);
        }
    }

    /// <summary>A per-project boolean Editor setting (<see cref="EditorPrefsValue"/>).</summary>
    readonly struct EditorPrefsBool
    {
        readonly string key;
        readonly bool defaultValue;

        public EditorPrefsBool(string key, bool defaultValue = false)
        {
            this.key = key;
            this.defaultValue = defaultValue;
        }

        public bool Value
        {
            get
            {
                EditorPrefsValue.MoveLegacyBool(key);
                return EditorPrefs.GetBool(EditorPrefsValue.ProjectKey(key), defaultValue);
            }
            set => EditorPrefs.SetBool(EditorPrefsValue.ProjectKey(key), value);
        }
    }

    /// <summary>A per-project string Editor setting (<see cref="EditorPrefsValue"/>).</summary>
    readonly struct EditorPrefsString
    {
        readonly string key;
        readonly string defaultValue;

        public EditorPrefsString(string key, string defaultValue = "")
        {
            this.key = key;
            this.defaultValue = defaultValue;
        }

        public string Value
        {
            get
            {
                EditorPrefsValue.MoveLegacyString(key);
                return EditorPrefs.GetString(EditorPrefsValue.ProjectKey(key), defaultValue);
            }
            set => EditorPrefs.SetString(EditorPrefsValue.ProjectKey(key), value);
        }
    }
}
