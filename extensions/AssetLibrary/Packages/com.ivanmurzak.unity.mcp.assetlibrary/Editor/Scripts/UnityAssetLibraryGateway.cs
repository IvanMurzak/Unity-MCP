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
#if UNITY_MCP_ASSET_LIBRARY_SUPPORTED
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Unity.AssetLibrary.Editor;
using Unity.AssetLibrary.Editor.API;
using Unity.AssetLibrary.Editor.Common;
using Unity.AssetLibrary.Editor.Content;
using UnityEditor;
using UnityEngine.Rendering;
#else
using System;
using System.Threading.Tasks;
#endif

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
#if UNITY_MCP_ASSET_LIBRARY_SUPPORTED
    /// <summary>
    /// The Asset Library package's own services, the ones its window uses: the same account, search ranking, cache,
    /// install folder and render pipeline rules. The only file that knows the package's types.
    /// </summary>
    internal sealed class UnityAssetLibraryGateway : IAssetLibraryGateway
    {
        internal const string DefaultFolder = "Assets/AssetStore";
        const int MaxListedFiles = 40;
        const int MaxErrorLength = 300;
        const string SignInHelp = "ask the user to sign in to Unity (Unity Hub) and to link the project to their Unity Cloud organization in " +
            "Edit > Project Settings > Services, then retry";

        readonly IAuthenticationService _authentication;
        readonly IContentProvider _content;
        readonly IContentInstaller _installer;
        readonly IContentImageProvider _images;
        readonly IObjectPreviewGenerator _previews;
        readonly IAssemblyLock _assemblyLock;

        /// <summary>Search results by asset id: details alone carry neither the ownership nor the main picture.</summary>
        readonly Dictionary<string, ContentItem> _found = new Dictionary<string, ContentItem>();
        readonly Dictionary<string, Task<AssetLibraryImport>> _imports = new Dictionary<string, Task<AssetLibraryImport>>();

        internal UnityAssetLibraryGateway(IAuthenticationService authentication, IContentProvider content, IContentInstaller installer,
            IContentImageProvider images, IObjectPreviewGenerator previews, IAssemblyLock assemblyLock)
        {
            _authentication = authentication;
            _content = content;
            _installer = installer;
            _images = images;
            _previews = previews;
            _assemblyLock = assemblyLock;
        }

        internal static IAssetLibraryGateway Create()
        {
            var services = ServiceRegistry.Instance;
            return new UnityAssetLibraryGateway(
                services.GetService<IAuthenticationService>(),
                services.GetService<IContentProvider>(),
                services.GetService<IContentInstaller>(),
                services.GetService<IContentImageProvider>(),
                services.GetService<IObjectPreviewGenerator>(),
                services.GetService<IAssemblyLock>());
        }

        public async Task<AssetLibrarySearchResult> Search(AssetLibraryQuery query)
        {
            var type = ToAssetType(query.Type);
            var found = await Request(() => _content.Search(new ContentSearchQuery
            {
                Query = query.Text,
                ReferenceImage = query.ReferenceImage,
                Source = ToAssetSource(query.Source),
                AssetTypes = type == null ? null : new List<AssetType> { type },
                // As the Asset Library window does: "3d" alone also returns materials, animations and effects.
                AssetClasses = query.Type == AssetLibraryType.Model3D ? new List<AssetClass> { AssetClass.Model } : null,
                Styles = query.Styles,
                Themes = query.Themes,
                MinTriangleCount = query.MinTriangles,
                MaxTriangleCount = query.MaxTriangles,
                Limit = query.Limit,
                Cursor = query.Cursor
            }));
            foreach (var item in found.Items)
                _found[item.AssetID] = item;
            return new AssetLibrarySearchResult
            {
                Total = found.Total,
                NextCursor = string.IsNullOrEmpty(found.NextCursor) ? null : found.NextCursor,
                Assets = found.Items.Select(item => Describe(item, new AssetLibraryItem())).ToList()
            };
        }

        public async Task<AssetLibraryDetails> GetDetails(string assetId)
        {
            var item = Item(assetId);
            var details = await Request(() => _content.GetContentItemDetails(item));
            var state = await Request(() => _installer.GetLocalState(item));
            var result = Describe(details, new AssetLibraryDetails());
            result.Publisher = details.Publisher?.Name;
            result.State = state switch
            {
                ContentLocalState.InProject => "in-project",
                ContentLocalState.RequiresImport => "downloaded",
                ContentLocalState.Downloading => "importing",
                _ => "not-downloaded"
            };
            result.AssetPath = state == ContentLocalState.InProject ? MainAssetPath(details) : null;
            result.Importable = details.Files.Count > 0;
            result.SizeMB = Math.Round(details.Files.Sum(f => (f.Size ?? 0) + (f.MetaSize ?? 0)) / (1024.0 * 1024.0), 2);
            result.FileCount = details.Files.Count;
            result.Files = details.Files.Select(f => f.Path).Take(MaxListedFiles).ToList();
            result.Scripts = details.Files.Where(f => f.RequiresCompilation).Select(f => f.Path).Take(MaxListedFiles).ToList();
            result.FilesRenderPipeline = details.RenderPipeline?.Value;
            result.Previews = Pictures(details.Previews).Select(p => p.Label.Value).Distinct().ToList();
            if (details.Model != null)
            {
                result.Model = new AssetLibraryModel
                {
                    Triangles = details.Model.Triangles,
                    Vertices = details.Model.Vertices,
                    Meshes = details.Model.Meshes,
                    Materials = details.Model.Materials,
                    Bones = details.Model.Bones,
                    LodLevels = details.Model.LodLevels,
                    TextureResolution = details.Model.TextureResolution,
                    Animated = details.Model.Animated,
                    Rigged = details.Model.Rigged
                };
            }
            return result;
        }

        public async Task<AssetLibraryPreview> GetPreview(string assetId, string? view)
        {
            var item = Item(assetId);
            var details = await Request(() => _content.GetContentItemDetails(item));
            var pictures = Pictures(details.Previews).ToList();
            var picture = view == null
                ? item.Thumbnail ?? pictures.FirstOrDefault(p => p.Label == PreviewLabel.Northeast) ?? pictures.FirstOrDefault()
                : pictures.FirstOrDefault(p => string.Equals(p.Label.Value, view, StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrEmpty(picture?.Url))
            {
                throw new ArgumentException(pictures.Count == 0
                    ? $"'{details.DisplayName}' has no picture" + (item.Thumbnail == null ? $": find it with '{Tool_AssetLibrary.SearchToolId}' again, some assets only have the picture of the search result" : "")
                    : $"'{details.DisplayName}' has no view '{view}': use one of {string.Join(", ", pictures.Select(p => p.Label.Value).Distinct())}");
            }
            return new AssetLibraryPreview
            {
                AssetName = details.DisplayName,
                View = picture!.Label?.Value ?? "main picture",
                MimeType = string.IsNullOrEmpty(picture.ContentType) ? "image/png" : picture.ContentType,
                Image = await Request(() => _images.GetBytes(picture.Url))
            };
        }

        public Task<AssetLibraryImport> Import(string assetId, string? folder, bool allowScripts)
        {
            if (_imports.TryGetValue(assetId, out var running))
                return running;
            var import = ImportNew(assetId, folder, allowScripts);
            if (!import.IsCompleted)
                _imports[assetId] = import;
            return import;
        }

        public byte[]? RenderReference(UnityEngine.Object source) => _previews.Generate(source);

        async Task<AssetLibraryImport> ImportNew(string assetId, string? folder, bool allowScripts)
        {
            var hasScripts = false;
            try
            {
                var item = Item(assetId);
                var details = await Request(() => _content.GetContentItemDetails(item));
                if (details.Files.Count == 0)
                    throw new InvalidOperationException($"the library has no files of '{details.DisplayName}' for this project (render pipeline: {ProjectPipeline()}): choose another asset");

                var isNew = await Request(() => _installer.GetLocalState(item)) != ContentLocalState.InProject;
                if (isNew)
                {
                    var scripts = details.Files.Where(f => f.RequiresCompilation).Select(f => f.Path).ToList();
                    if (scripts.Count > 0 && !allowScripts)
                        throw new ArgumentException($"'{details.DisplayName}' brings {scripts.Count} script or DLL file(s) ({string.Join(", ", scripts.Take(4))}), third-party code " +
                            "that runs in the Editor: ask the user first, then pass allowScripts: true");
                    hasScripts = scripts.Count > 0;
                    await Install(item);
                    // The import may have refreshed the details to a newer version of the asset.
                    details = await Request(() => _content.GetContentItemDetails(item));
                    if (folder != null)
                        await Request(async () => { await _installer.MoveToFolder(item, folder); return true; });
                }
                return Report(assetId, details, isNew, folder);
            }
            finally
            {
                _imports.Remove(assetId);
                if (hasScripts)
                    ResumeCompilation();
            }
        }

        async Task Install(ContentItem item)
        {
            // Install itself logs a failure and returns null; only this event carries the reason.
            Exception? error = null;
            void OnInstallEnded(ContentItem ended, Exception e)
            {
                if (ended.AssetID == item.AssetID)
                    error = e;
            }
            _installer.InstallEnded += OnInstallEnded;
            try
            {
                await Request(() => _installer.Install(item));
            }
            finally
            {
                _installer.InstallEnded -= OnInstallEnded;
            }
            if (error is OperationCanceledException)
                throw new InvalidOperationException("the import was cancelled in the Editor (Progress window): ask the user before trying again");
            if (error != null)
                throw Explain(error);
        }

        /// <summary>
        /// After importing a script the library blocks script reloads until someone presses Resume in its window. Nobody
        /// does that in an agent's import, and every later compilation would wait for it. Released a moment later: the
        /// reload drops the connection, and the answer of this call goes out first.
        /// </summary>
        void ResumeCompilation()
        {
            var resumeAt = EditorApplication.timeSinceStartup + 1;
            EditorApplication.update += Resume;

            void Resume()
            {
                if (EditorApplication.timeSinceStartup < resumeAt)
                    return;
                EditorApplication.update -= Resume;
                _assemblyLock.Unlock(UnlockReason.WindowNotice);
            }
        }

        static AssetLibraryImport Report(string assetId, ContentItemDetails details, bool isNew, string? folder)
        {
            var files = details.Files.Select(ProjectPath).Where(p => p != null).Select(p => p!).ToList();
            var result = new AssetLibraryImport
            {
                AssetId = assetId,
                Name = details.DisplayName,
                Status = isNew ? AssetLibraryImport.Imported : AssetLibraryImport.AlreadyInProject,
                AssetPath = MainAssetPath(details),
                Files = files.Take(MaxListedFiles).ToList(),
                FileCount = files.Count
            };
            if (!isNew)
                return result;

            var scripts = details.Files.Count(f => f.RequiresCompilation);
            if (scripts > 0)
                result.Notes.Add($"{scripts} script or DLL file(s): the Editor compiles them now and reloads scripts (retry a call that fails right after; " +
                    "console | where logType == \"Error\" shows compile errors)");
            var pipeline = ProjectPipeline();
            if (details.RenderPipeline == RenderPipeline.BuiltIn && pipeline != "Built-in")
                result.Notes.Add($"its files are made for the Built-in render pipeline, but this project renders with {pipeline}: the materials may show magenta until converted");
            if (folder != null && folder != DefaultFolder)
            {
                var left = files.Count(p => p.StartsWith(DefaultFolder + "/", StringComparison.Ordinal));
                if (left > 0)
                    result.Notes.Add($"{left} file(s) stayed in {DefaultFolder}: {folder} already has files with these names, or the project had them before");
            }
            return result;
        }

        static T Describe<T>(ContentItem item, T result) where T : AssetLibraryItem
        {
            result.AssetId = item.AssetID;
            result.Name = item.DisplayName;
            result.Type = item.Type?.Value;
            result.Category = item.Category;
            result.Style = item.Style;
            result.Themes = item.Themes;
            result.Description = item.Description;
            result.Collection = item.CollectionName;
            result.Owned = item.Owned;
            result.Price = item.PriceTier?.Value;
            result.Relevance = item.Relevance?.Value;
            result.RenderPipelines = item.RenderPipelines?.Where(p => p != null).Select(p => p.Value).ToList();
            result.AssetStoreUrl = item.AssetStoreUrl;
            return result;
        }

        /// <summary>The asset as the last search returned it. An id from before a script reload works too: it is enough for the details.</summary>
        ContentItem Item(string assetId) => _found.TryGetValue(assetId, out var item) ? item : new ContentItem { AssetID = assetId };

        static IEnumerable<ContentMedia> Pictures(List<ContentMedia>? previews)
            => (previews ?? new List<ContentMedia>()).Where(p => p.Label != null && !string.IsNullOrEmpty(p.Url)
                && (string.IsNullOrEmpty(p.ContentType) || p.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)));

        static string? MainAssetPath(ContentItemDetails details)
        {
            var main = details.Files.FirstOrDefault(f => f.Entrypoint && f.Guid != null);
            return main == null ? null : ProjectPath(main);
        }

        /// <summary>Where the file is now: the user may have moved it. The AssetDatabase still names deleted files, so the disk decides.</summary>
        static string? ProjectPath(ContentAssetFile file)
        {
            var path = file.Guid == null ? $"{DefaultFolder}/{file.Path}" : AssetDatabase.GUIDToAssetPath(file.Guid);
            return !string.IsNullOrEmpty(path) && File.Exists(path) ? path : null;
        }

        static string ProjectPipeline()
        {
            var type = GraphicsSettings.currentRenderPipeline == null ? null : GraphicsSettings.currentRenderPipeline.GetType().Name;
            return type == null ? "Built-in" : type.Contains("Universal") ? "URP" : type.Contains("HDRender") ? "HDRP" : type;
        }

        static AssetType? ToAssetType(AssetLibraryType type) => type switch
        {
            AssetLibraryType.Model3D => AssetType._3D,
            AssetLibraryType.Sprite => AssetType.Sprite,
            AssetLibraryType.Texture => AssetType.Texture,
            AssetLibraryType.Audio => AssetType.Audio,
            _ => null
        };

        static AssetSource ToAssetSource(AssetLibrarySource source) => source switch
        {
            AssetLibrarySource.MyAssets => AssetSource.MyAssets,
            AssetLibrarySource.AssetStore => AssetSource.AssetStore,
            _ => AssetSource.All
        };

        async Task<T> Request<T>(Func<Task<T>> request)
        {
            if (_authentication.AuthenticatedUser == null)
                throw new InvalidOperationException("Unity's Asset Library needs a signed-in Unity account and a linked project: " + SignInHelp);
            try
            {
                return await request();
            }
            catch (Exception e) when (e is ApiException || e is HttpRequestException || e is OperationCanceledException)
            {
                throw Explain(e);
            }
        }

        static Exception Explain(Exception error)
        {
            if (error is OperationCanceledException)
                return new InvalidOperationException("Unity's Asset Library service did not answer in time: retry in a moment", error);
            if (error is ApiException api)
            {
                var answer = api.Message.Length > MaxErrorLength ? api.Message.Substring(0, MaxErrorLength) + "…" : api.Message;
                var help = api.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => ": " + SignInHelp,
                    HttpStatusCode.Forbidden => ": the account may not use this asset or the Asset Library",
                    HttpStatusCode.NotFound => $": no such asset, take the assetId from '{Tool_AssetLibrary.SearchToolId}'",
                    _ => ""
                };
                return new InvalidOperationException($"Unity's Asset Library service answered {(int)api.StatusCode} {api.StatusCode}{help}. {answer}", error);
            }
            return error is HttpRequestException
                ? new InvalidOperationException($"Unity's Asset Library service could not be reached: {error.Message}", error)
                : new InvalidOperationException(error.Message, error);
        }
    }
#else
    /// <summary>
    /// Another release of the experimental Asset Library package is installed than this extension is built for. Its API may
    /// differ, so nothing of it is compiled here: the project keeps compiling, and the tools say what to do.
    /// </summary>
    internal sealed class UnityAssetLibraryGateway : IAssetLibraryGateway
    {
        const string Package = "com.unity.asset-library";
        const string Supported = "0.1.0-exp.1";

        internal static IAssetLibraryGateway Create() => new UnityAssetLibraryGateway();

        public Task<AssetLibrarySearchResult> Search(AssetLibraryQuery query) => throw Unsupported();
        public Task<AssetLibraryDetails> GetDetails(string assetId) => throw Unsupported();
        public Task<AssetLibraryPreview> GetPreview(string assetId, string? view) => throw Unsupported();
        public Task<AssetLibraryImport> Import(string assetId, string? folder, bool allowScripts) => throw Unsupported();
        public byte[]? RenderReference(UnityEngine.Object source) => throw Unsupported();

        static Exception Unsupported()
        {
            var installed = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            var version = Array.Find(installed, p => p.name == Package)?.version ?? "none";
            return new NotSupportedException($"this version of the AI Asset Library extension works with {Package} {Supported}, the project has {version}: " +
                $"update the extension, or set {Package} to {Supported} in Packages/manifest.json");
        }
    }
#endif
}
