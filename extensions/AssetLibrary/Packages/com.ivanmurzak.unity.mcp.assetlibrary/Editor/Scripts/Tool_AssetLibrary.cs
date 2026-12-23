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
using com.IvanMurzak.McpPlugin;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    /// <summary>
    /// Single assets of Unity's Asset Library (package com.unity.asset-library): find, inspect, look at, import.
    /// Tools and not an RQL module: each call waits for a web service, and a preview is an image.
    /// </summary>
    [AiToolType]
    public sealed partial class Tool_AssetLibrary
    {
        public const string SearchToolId = "assetlibrary-search";
        public const string DetailsToolId = "assetlibrary-details";
        public const string PreviewToolId = "assetlibrary-preview";
        public const string ImportToolId = "assetlibrary-import";

        static IAssetLibraryGateway? _gateway;

        /// <summary>Replaced by tests; null returns to the installed Asset Library.</summary>
        internal static IAssetLibraryGateway Gateway
        {
            get => _gateway ??= UnityAssetLibraryGateway.Create();
            set => _gateway = value;
        }

        static string RequireAssetId(string assetId)
        {
            if (string.IsNullOrWhiteSpace(assetId))
                throw new ArgumentException($"assetId is empty: pass the assetId of a '{SearchToolId}' result");
            return assetId.Trim();
        }
    }
}
