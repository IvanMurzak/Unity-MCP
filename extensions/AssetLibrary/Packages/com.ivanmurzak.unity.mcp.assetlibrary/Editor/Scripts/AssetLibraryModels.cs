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
using System.Collections.Generic;
using System.ComponentModel;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    public enum AssetLibraryType
    {
        [Description("Every type.")]
        Any,
        [Description("3D models and prefabs.")]
        Model3D,
        Sprite,
        Texture,
        Audio
    }

    public enum AssetLibrarySource
    {
        [Description("Everything this Editor may import: owned assets and free Asset Store assets.")]
        All,
        [Description("Only assets the signed-in account owns.")]
        MyAssets,
        [Description("Only free Asset Store assets the account does not own yet.")]
        AssetStore
    }

    /// <summary>A search as the tool received it, before it is translated for the Asset Library package.</summary>
    public sealed class AssetLibraryQuery
    {
        public string? Text { get; set; }
        public byte[]? ReferenceImage { get; set; }
        public AssetLibraryType Type { get; set; }
        public AssetLibrarySource Source { get; set; }
        public List<string>? Styles { get; set; }
        public List<string>? Themes { get; set; }
        public int? MinTriangles { get; set; }
        public int? MaxTriangles { get; set; }
        public int Limit { get; set; }
        public string? Cursor { get; set; }
    }

    [Description("Assets of Unity's Asset Library that match a search.")]
    public sealed class AssetLibrarySearchResult
    {
        [Description("Assets matching the search on the server, not only the ones returned here.")]
        public int Total { get; set; }

        [Description("Pass it as 'cursor' with the same arguments for the next page; null on the last page.")]
        public string? NextCursor { get; set; }

        public List<AssetLibraryItem> Assets { get; set; } = new List<AssetLibraryItem>();
    }

    public class AssetLibraryItem
    {
        [Description("Identifies the asset in the other assetlibrary-* tools.")]
        public string AssetId { get; set; } = "";
        public string Name { get; set; } = "";
        [Description("3d, sprite, texture or audio.")]
        public string? Type { get; set; }
        public string? Category { get; set; }
        public string? Style { get; set; }
        public List<string>? Themes { get; set; }
        [Description("The publisher's text (shortened in search results).")]
        public string? Description { get; set; }
        [Description("The Asset Store package the asset belongs to.")]
        public string? Collection { get; set; }
        [Description("The account owns the asset; null when unknown.")]
        public bool? Owned { get; set; }
        [Description("free or paid.")]
        public string? Price { get; set; }
        [Description("match: fits the search; related: only close to it.")]
        public string? Relevance { get; set; }
        public List<string>? RenderPipelines { get; set; }
        public string? AssetStoreUrl { get; set; }
    }

    [Description("One asset of Unity's Asset Library in full.")]
    public sealed class AssetLibraryDetails : AssetLibraryItem
    {
        public string? Publisher { get; set; }
        [Description("in-project, downloaded (cached, not imported), importing or not-downloaded.")]
        public string State { get; set; } = "";
        [Description("Path of the main asset when it is in the project.")]
        public string? AssetPath { get; set; }
        [Description("The import can be done with assetlibrary-import; false: the library has no files of it for this project.")]
        public bool Importable { get; set; }
        [Description("Size of all files the import brings.")]
        public double SizeMB { get; set; }
        [Description("Files the import brings, relative to its folder (first 40).")]
        public List<string> Files { get; set; } = new List<string>();
        public int FileCount { get; set; }
        [Description("Files that run code in the Editor (.cs, .dll, .asmdef …): assetlibrary-import needs allowScripts for them.")]
        public List<string> Scripts { get; set; } = new List<string>();
        [Description("Render pipeline of the files that would be imported.")]
        public string? FilesRenderPipeline { get; set; }
        [Description("Mesh numbers; null for an asset that is not a model.")]
        public AssetLibraryModel? Model { get; set; }
        [Description("Views assetlibrary-preview can show, e.g. northeast.")]
        public List<string> Previews { get; set; } = new List<string>();
    }

    public sealed class AssetLibraryModel
    {
        public int? Triangles { get; set; }
        public int? Vertices { get; set; }
        public int? Meshes { get; set; }
        public int? Materials { get; set; }
        public int? Bones { get; set; }
        public int? LodLevels { get; set; }
        public int? TextureResolution { get; set; }
        public bool? Animated { get; set; }
        public bool? Rigged { get; set; }
    }

    public sealed class AssetLibraryPreview
    {
        public string AssetName { get; set; } = "";
        public string View { get; set; } = "";
        public string MimeType { get; set; } = "";
        public byte[] Image { get; set; } = System.Array.Empty<byte>();
    }

    [Description("What an import from Unity's Asset Library brought into the project.")]
    public sealed class AssetLibraryImport
    {
        public const string Imported = "imported";
        public const string AlreadyInProject = "already-in-project";
        public const string Importing = "importing";

        public string AssetId { get; set; } = "";
        public string Name { get; set; } = "";
        [Description("imported; already-in-project (nothing changed); or importing (the download still runs: call again with the same arguments).")]
        public string Status { get; set; } = "";
        [Description("Path of the main asset (prefab, model, sprite, clip); null when the asset names none: see files.")]
        public string? AssetPath { get; set; }
        [Description("Project paths of the asset's files (first 40).")]
        public List<string> Files { get; set; } = new List<string>();
        public int FileCount { get; set; }
        [Description("What to know before using it.")]
        public List<string> Notes { get; set; } = new List<string>();
    }
}
