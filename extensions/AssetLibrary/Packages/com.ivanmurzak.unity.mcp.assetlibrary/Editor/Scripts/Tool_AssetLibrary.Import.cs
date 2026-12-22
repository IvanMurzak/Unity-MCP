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
using System.Collections.Generic;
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

        /// <summary>
        /// Imports whose outcome no call has returned yet, by asset id. A call joins the running one, and the outcome of
        /// a download that outlived its call waits here: without it a failure would only start the download again.
        /// </summary>
        internal static readonly Dictionary<string, (string? folder, Task<AssetLibraryImport> task)> Imports
            = new Dictionary<string, (string? folder, Task<AssetLibraryImport> task)>();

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
                var isJoined = Imports.TryGetValue(id, out var import) && !IsOutdated(import.task);
                if (!isJoined)
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode)
                        throw new InvalidOperationException("importing is not possible in Play Mode (editor | set isPlaying = false)");
                    if (EditorApplication.isCompiling)
                        throw new InvalidOperationException("scripts are compiling: retry the import when they finished");
                    import = (target, Gateway.Import(id, target, allowScripts));
                    Imports[id] = import;
                }
                if (await Task.WhenAny(import.task, Task.Delay(ImportWait)) == import.task)
                {
                    if (Imports.TryGetValue(id, out var last) && last.task == import.task)
                        Imports.Remove(id);
                    var result = await import.task;
                    if (isJoined && import.folder != target)
                        result.Notes.Add("an earlier call started this import and chose the folder; the folder of this call was not used");
                    return result;
                }

                // Nobody waits for this task now: the next call returns its outcome.
                _ = import.task.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                return new AssetLibraryImport
                {
                    AssetId = id,
                    Status = AssetLibraryImport.Importing,
                    Notes = { $"the download still runs in the Editor: call '{ImportToolId}' again with the same arguments" }
                };
            }).Unwrap();
        }

        /// <summary>A finished import whose files were deleted since: the asset has to be imported again.</summary>
        static bool IsOutdated(Task<AssetLibraryImport> import)
            => import.Status == TaskStatus.RanToCompletion && import.Result.AssetPath != null && !System.IO.File.Exists(import.Result.AssetPath);

        /// <summary>The folder as the library expects it, "Assets/A/B"; null for its default one.</summary>
        internal static string? NormalizeFolder(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return null;
            var parts = folder!.Trim().Replace('\\', '/').TrimEnd('/').Split('/');
            var isValid = parts[0] == "Assets"
                // Unity does not import folders named ".x", "x~" or "cvs".
                && parts.All(p => p.Length > 0 && p.Trim() == p && p[0] != '.' && !p.EndsWith("~") && !p.Equals("cvs", StringComparison.OrdinalIgnoreCase)
                    && p.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0);
            if (!isValid)
                throw new ArgumentException($"folder '{folder}' is not a folder Unity imports: pass a path like \"Assets/Art/Props\"");
            return string.Join("/", parts);
        }
    }
}
