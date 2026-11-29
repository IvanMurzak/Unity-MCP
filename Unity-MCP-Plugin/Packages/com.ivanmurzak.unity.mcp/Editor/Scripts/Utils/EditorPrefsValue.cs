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
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// A per-project Editor UI setting (the selected AI agent, foldout states, the first-run window) in
    /// <see cref="EditorPrefs"/>. Plugin versions up to 1.16 kept them in <see cref="PlayerPrefs"/> through the
    /// PlayerPrefsEx package (key <c>"&lt;type&gt;:&lt;key&gt;"</c>), which the game's own <c>PlayerPrefs.DeleteAll()</c>
    /// erased and which tied a runtime package to the plugin; such a value is copied here on its first read (and left in
    /// place, so an older plugin still reads it). The scope is the one Editor PlayerPrefs have: company and product name.
    /// </summary>
    static class EditorPrefsValue
    {
        /// <summary>Setting key -> its EditorPrefs key, for the keys already resolved (and copied) this session.</summary>
        static readonly Dictionary<string, string> projectKeys = new();

        /// <summary>
        /// The EditorPrefs key of <paramref name="key"/> (EditorPrefs are shared by every project). On the first call for
        /// a key it copies the PlayerPrefsEx value (<c>"&lt;legacyType&gt;:&lt;key&gt;"</c>) over. Not called from a
        /// constructor: the settings are static fields of windows, and Unity refuses its API in their initializers.
        /// </summary>
        internal static string Resolve(string key, string legacyType, bool isBool)
        {
            if (projectKeys.TryGetValue(key, out var projectKey))
                return projectKey;
            projectKeys[key] = projectKey = $"Unity-MCP:{PlayerSettings.companyName}/{PlayerSettings.productName}:{key}";
            var legacy = $"{legacyType}:{key}";
            if (EditorPrefs.HasKey(projectKey) || !PlayerPrefs.HasKey(legacy))
                return projectKey;
            if (isBool)
                EditorPrefs.SetBool(projectKey, PlayerPrefs.GetInt(legacy) == 1);
            else
                EditorPrefs.SetString(projectKey, PlayerPrefs.GetString(legacy));
            return projectKey;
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

        string ProjectKey => EditorPrefsValue.Resolve(key, "Boolean", isBool: true);

        public bool Value
        {
            get => EditorPrefs.GetBool(ProjectKey, defaultValue);
            set => EditorPrefs.SetBool(ProjectKey, value);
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

        string ProjectKey => EditorPrefsValue.Resolve(key, "String", isBool: false);

        public string Value
        {
            get => EditorPrefs.GetString(ProjectKey, defaultValue);
            set => EditorPrefs.SetString(ProjectKey, value);
        }
    }
}
