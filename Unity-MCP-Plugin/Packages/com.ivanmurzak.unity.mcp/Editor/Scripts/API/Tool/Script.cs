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
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Utils;
using UnityEditor;

namespace com.IvanMurzak.Unity.MCP.Editor.API
{
    [AiToolType]
    [InitializeOnLoad]
    public static partial class Tool_Script
    {
        static IEnumerable<Type> AllComponentTypes => TypeUtils.AllTypes
            .Where(type => typeof(UnityEngine.Component).IsAssignableFrom(type) && !type.IsAbstract);

        /// <summary>
        /// Checks an agent-supplied script path against the project boundary, returning the
        /// refusal or null when the path is usable. The script tools read, overwrite and
        /// delete files, so — like Skills/Create and the RQL asset API — they only accept a
        /// relative path under Assets/ or Packages/ with no '..' segment. Without this, an
        /// absolute or traversing path reaches any .cs file the editor process can access.
        /// </summary>
        internal static string? ValidateScriptPath(string? path)
        {
            if (string.IsNullOrEmpty(path))
                return Error.ScriptPathIsEmpty();

            var normalizedPath = path!.Replace('\\', '/');
            if (Path.IsPathRooted(path) || normalizedPath.StartsWith("/") || normalizedPath.Contains(":"))
                return $"Script path must be relative to the Unity project (e.g. 'Assets/Scripts/MyScript.cs'). Absolute paths are not allowed: '{path}'.";

            foreach (var segment in normalizedPath.Split('/'))
            {
                if (segment == "..")
                    return $"Script path must not contain '..' traversal segments. Use a path relative to the project root starting with 'Assets/' or 'Packages/': '{path}'.";
            }

            if (!normalizedPath.StartsWith("Assets/") && !normalizedPath.StartsWith("Packages/"))
                return $"Script path must start with 'Assets/' or 'Packages/' (e.g. 'Assets/Scripts/MyScript.cs'). Paths outside the project are not allowed: '{path}'.";

            return null;
        }

        public static class Error
        {
            static string ComponentsPrinted => string.Join("\n", AllComponentTypes.Select(type => type.FullName));

            public static string ScriptPathIsEmpty()
                => "Script path is empty. Please provide a valid path. Sample: \"Assets/Scripts/MyScript.cs\".";

            public static string ScriptFileNotFound(params string[] files)
                => $"File(s) not found: {string.Join(", ", files.Select(f => $"'{f}'"))}. Please check the path(s) and try again.";

            public static string FilePathMustEndsWithCs()
                => "File path must end with \".cs\". Please provide a valid C# file path.";
        }
    }
}
