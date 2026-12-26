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
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    public sealed partial class Tool_AssetLibrary
    {
        const int MaxResultsLimit = 50;
        const int SearchDescriptionLength = 200;

        [AiTool(SearchToolId, Title = "Asset Library / Search", ReadOnlyHint = true, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = true, Visible = true)]
        [Description("Find single ready-made assets (3D models, sprites, textures, sounds) in Unity's Asset Library: the assets the " +
            "account owns and free Asset Store assets, matched by meaning and filtered to the project's render pipeline. Search by " +
            "text, or by likeness to an object of the project with similarTo. Then look at one with '" + PreviewToolId + "' and add it " +
            "with '" + ImportToolId + "'. For whole Asset Store packages the user owns use 'assetstore-library' instead.")]
        public Task<AssetLibrarySearchResult> Search
        (
            [Description("What to find, in plain words, e.g. \"wooden barrel\", \"rusty sci-fi door\". Leave out with similarTo.")]
            string? query = null,
            [Description("Find assets that look like this one: a project asset (\"Assets/Props/Barrel.prefab\", a prefab, model or " +
                "texture) or the path of an active scene GameObject (\"Props/Barrel\"). Replaces query.")]
            string? similarTo = null,
            [Description("Asset type. Default: Any. The likeness search of similarTo ignores it.")]
            AssetLibraryType type = AssetLibraryType.Any,
            [Description("Where to search. Default: All.")]
            AssetLibrarySource source = AssetLibrarySource.All,
            [Description("Any of: anime, isometric, lowpoly, pixel, psx, realistic, stylized, toon, voxel.")]
            string[]? styles = null,
            [Description("Any of: asian, cozy, cyberpunk, egyptian, fantasy, horror, industrial, medieval, military, pirate, " +
                "postapocalyptic, retro, scifi, steampunk, urban, victorian, viking, western.")]
            string[]? themes = null,
            [Description("Only models with at least this many triangles.")]
            int? minTriangles = null,
            [Description("Only models with at most this many triangles.")]
            int? maxTriangles = null,
            [Description("Maximum results, 1 to 50. Default: 10.")]
            int maxResults = 10,
            [Description("nextCursor of the previous page; the other arguments stay the same.")]
            string? cursor = null
        )
        {
            var hasText = !string.IsNullOrWhiteSpace(query);
            var hasReference = !string.IsNullOrWhiteSpace(similarTo);
            if (hasText == hasReference)
                throw new ArgumentException("pass either query (words) or similarTo (an object of the project), and not both");
            if (minTriangles < 0 || maxTriangles < 0 || minTriangles > maxTriangles)
                throw new ArgumentException($"triangle range {minTriangles}..{maxTriangles} is empty or negative");

            return MainThread.Instance.RunAsync(async () =>
            {
                var gateway = Gateway;
                var result = await gateway.Search(new AssetLibraryQuery
                {
                    Text = hasText ? query!.Trim() : null,
                    ReferenceImage = hasReference ? Reference(gateway, similarTo!.Trim()) : null,
                    Type = type,
                    Source = source,
                    Styles = Tags(styles),
                    Themes = Tags(themes),
                    MinTriangles = minTriangles,
                    MaxTriangles = maxTriangles,
                    Limit = Math.Min(MaxResultsLimit, Math.Max(1, maxResults)),
                    Cursor = string.IsNullOrWhiteSpace(cursor) ? null : cursor
                });
                foreach (var asset in result.Assets)
                {
                    if (asset.Description?.Length > SearchDescriptionLength)
                        asset.Description = asset.Description.Substring(0, SearchDescriptionLength) + "…";
                }
                return result;
            }).Unwrap();
        }

        static List<string>? Tags(string[]? values)
        {
            var tags = values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim().ToLowerInvariant()).ToList();
            return tags?.Count > 0 ? tags : null;
        }

        static byte[] Reference(IAssetLibraryGateway gateway, string path)
        {
            var isAsset = path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase);
            var source = isAsset ? AssetDatabase.LoadMainAssetAtPath(path) : GameObject.Find(path);
            if (source == null)
                throw new ArgumentException($"similarTo: no {(isAsset ? "asset" : "active scene GameObject")} at '{path}'");
            return gateway.RenderReference(source)
                ?? throw new ArgumentException($"similarTo: '{path}' has nothing to draw: pass a texture, or a GameObject or prefab with an active mesh");
        }
    }
}
