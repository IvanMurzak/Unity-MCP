/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the MIT License.                                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Utils;
using UnityEditor;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    public sealed partial class Tool_AssetLibrary
    {
        /// <summary>How long a call waits for a download before it answers 'importing'. Shorter than MCP clients' own limits (60 s).</summary>
        internal static TimeSpan ImportWait = TimeSpan.FromSeconds(45);

        [AiTool(ImportToolId, Title = "Asset Library / Import", ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = true, Visible = true)]
        [Description("Download an Asset Library asset and import it into the project. Returns the path of its main asset and its files. " +
            "It does not touch the scene: place a prefab or model with rql-mutate, editor | call InstantiatePrefab(assetPath, {position: [0, 0, 0]}). " +
            "Status 'importing': a large download still runs, call again with the same arguments. The asset stays under its Asset Store license.")]
        public Task<AssetLibraryImport> Import
        (
            [Description("assetId of a '" + SearchToolId + "' result.")]
            string assetId,
            [Description("Folder for the files, e.g. \"Assets/Art/Props\"; created when missing. Default: Assets/AssetStore, where the Asset Library window puts them.")]
            string? folder = null,
            [Description("Also import an asset that brings scripts or DLLs: third-party code that runs in the Editor. Only after the user agreed. Default: false.")]
            bool allowScripts = false
        )
        {
            var id = RequireAssetId(assetId);
            var target = NormalizeFolder(folder);
            return MainThread.Instance.RunAsync(async () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("importing is not possible in Play Mode (editor | set isPlaying = false)");
                if (EditorApplication.isCompiling)
                    throw new InvalidOperationException("scripts are compiling: retry the import when they finished");

                var import = Gateway.Import(id, target, allowScripts);
                if (await Task.WhenAny(import, Task.Delay(ImportWait)) == import)
                    return await import;

                // Nobody waits for this task any more; the next call joins it, or finds the asset in the project.
                _ = import.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                return new AssetLibraryImport
                {
                    AssetId = id,
                    Status = AssetLibraryImport.Importing,
                    Notes = { $"the download still runs in the Editor: call '{ImportToolId}' again with the same arguments" }
                };
            }).Unwrap();
        }

        /// <summary>The folder as the library expects it, "Assets/A/B"; null for its default one.</summary>
        internal static string? NormalizeFolder(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return null;
            var parts = folder!.Trim().Replace('\\', '/').TrimEnd('/').Split('/');
            var isValid = parts[0] == "Assets"
                && parts.All(p => p.Length > 0 && p.Trim() == p && p.Trim('.').Length > 0 && p.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0);
            if (!isValid)
                throw new ArgumentException($"folder '{folder}' is not a project folder: pass a path like \"Assets/Art/Props\"");
            return string.Join("/", parts);
        }
    }
}
