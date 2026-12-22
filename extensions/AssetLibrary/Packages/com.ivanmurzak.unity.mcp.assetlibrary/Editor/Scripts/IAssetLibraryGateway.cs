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
using System.Threading.Tasks;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    /// <summary>
    /// Everything the tools need from Unity's Asset Library package, without its types: the package is experimental
    /// and may change them in any release. Called on the main thread. A failure the agent can act on is an
    /// <see cref="System.InvalidOperationException"/> or <see cref="System.ArgumentException"/> with what to do.
    /// </summary>
    public interface IAssetLibraryGateway
    {
        Task<AssetLibrarySearchResult> Search(AssetLibraryQuery query);

        Task<AssetLibraryDetails> GetDetails(string assetId);

        /// <param name="view">A view of <see cref="AssetLibraryDetails.Previews"/>; null for the default one.</param>
        Task<AssetLibraryPreview> GetPreview(string assetId, string? view);

        /// <summary>
        /// Joins an import of the same asset that already runs. The task ends with the import, however long it takes.
        /// </summary>
        /// <param name="folder">Where the files go, e.g. "Assets/Props"; null for the library's own folder.</param>
        Task<AssetLibraryImport> Import(string assetId, string? folder, bool allowScripts);

        /// <summary>An image of a GameObject or texture to search similar assets with; null when it has nothing to draw.</summary>
        byte[]? RenderReference(UnityEngine.Object source);
    }
}
