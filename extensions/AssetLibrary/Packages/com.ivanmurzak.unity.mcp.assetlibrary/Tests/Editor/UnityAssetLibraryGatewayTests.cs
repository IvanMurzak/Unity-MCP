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
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Unity.AssetLibrary.Editor;
using Unity.AssetLibrary.Editor.API;
using Unity.AssetLibrary.Editor.Common;
using Unity.AssetLibrary.Editor.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor.Tests
{
    /// <summary>The gateway on the Asset Library package's own interfaces, without its web service.</summary>
    public class UnityAssetLibraryGatewayTests
    {
#pragma warning disable CS0067 // events of the interfaces nobody raises here
        sealed class Authentication : IAuthenticationService
        {
            public AuthenticationDetails? User = new AuthenticationDetails("org", "Org", "project");
            public AuthenticationDetails AuthenticatedUser => User!;
            public void RequestAuthentication() { }
            public event Action<AuthenticationDetails>? OnAuthenticated;
            public event Action? OnDeauthenticated;
            public event Action? OnAuthenticationRequested;
        }

        sealed class Content : IContentProvider
        {
            public ContentSearchQuery? Query;
            public ContentSearchResult Found = new ContentSearchResult { Items = new List<ContentItem>() };
            public ContentItemDetails Details = new ContentItemDetails { AssetID = "id", DisplayName = "Barrel", Files = new List<ContentAssetFile>() };
            public Exception? Error;

            public Task<ContentSearchResult> Search(ContentSearchQuery query, CancellationToken cancellationToken = default)
            {
                Query = query;
                return Error == null ? Task.FromResult(Found) : Task.FromException<ContentSearchResult>(Error);
            }
            public Task<ContentItemDetails> GetContentItemDetails(ContentItem item, CancellationToken token = default)
                => Error == null ? Task.FromResult(Details) : Task.FromException<ContentItemDetails>(Error);
            public Task<ContentItemDetails> RefreshContentItemDetails(ContentItem item, ContentAction action, string? versionID = null) => Task.FromResult(Details);
        }

        sealed class Installer : IContentInstaller
        {
            public ContentLocalState State = ContentLocalState.RequiresDownload;
            public int Installs;
            public string? MovedTo;
            public Exception? Error;
            public Task Download = Task.CompletedTask;

            public async Task<UnityEngine.Object> Install(ContentItem item)
            {
                Installs++;
                await Download;
                InstallEnded?.Invoke(item, Error!);
                return null!;
            }
            public Task MoveToFolder(ContentItem item, string folder)
            {
                MovedTo = folder;
                return Task.CompletedTask;
            }
            public Task<ContentLocalState> GetLocalState(ContentItem item, CancellationToken token = default) => Task.FromResult(State);
            public Task<UnityEngine.Object> GetInstalled(ContentItem item, CancellationToken token = default) => Task.FromResult<UnityEngine.Object>(null!);
            public event Action<ContentItem>? InstallStarted;
            public event Action<ContentItem, ContentItemDetails, ContentLocalState>? LocalStateResolved;
            public event Action<ContentItem, ContentItemDetails>? Downloaded;
            public event Action<ContentItem>? ScriptImported;
            public event Action<ContentItem, Exception>? InstallEnded;
        }

        sealed class Images : IContentImageProvider
        {
            public string? Url;
            public Task<Texture2D> Acquire(string url) => throw new NotSupportedException();
            public void Release(string url) { }
            public Task<byte[]> GetBytes(string url)
            {
                Url = url;
                return Task.FromResult(new byte[] { 1, 2 });
            }
        }

        sealed class Previews : IObjectPreviewGenerator
        {
            public byte[] Generate(UnityEngine.Object source) => new byte[] { 3 };
        }

        sealed class ScriptLock : IAssemblyLock
        {
            public bool IsLocked => IsPersistentlyLocked;
            public bool IsPersistentlyLocked { get; set; }
            public void Lock() => IsPersistentlyLocked = true;
            public void Unlock(UnlockReason reason) => IsPersistentlyLocked = false;
            public IDisposable Acquire() => throw new NotSupportedException();
            public event Action? StateChanged;
            public event Action<UnlockReason>? Unlocked;
        }
#pragma warning restore CS0067

        Authentication _authentication = null!;
        Content _content = null!;
        Installer _installer = null!;
        Images _images = null!;
        ScriptLock _lock = null!;
        UnityAssetLibraryGateway _gateway = null!;

        [SetUp]
        public void SetUp()
        {
            _authentication = new Authentication();
            _content = new Content();
            _installer = new Installer();
            _images = new Images();
            _lock = new ScriptLock();
            _gateway = new UnityAssetLibraryGateway(_authentication, _content, _installer, _images, new Previews(), _lock);
        }

        static T Result<T>(Task<T> task)
        {
            Assert.IsTrue(task.IsCompleted, "immediate answers of the library did not complete the call");
            return task.GetAwaiter().GetResult();
        }

        static ContentMedia Picture(PreviewLabel label, string url, string type = "image/png")
            => new ContentMedia { Label = label, Url = url, ContentType = type };

        [Test]
        public void Create_FindsTheServicesOfTheInstalledPackage()
        {
            Assert.IsInstanceOf<UnityAssetLibraryGateway>(UnityAssetLibraryGateway.Create());
        }

        [Test]
        public void Search_TranslatesTheQueryAndTheResult()
        {
            _content.Found = new ContentSearchResult
            {
                Total = 7,
                NextCursor = "next",
                Items = new List<ContentItem> { new ContentItem
                {
                    AssetID = "id", DisplayName = "Barrel", Type = AssetType._3D, Owned = true, PriceTier = PriceTier.Paid,
                    Relevance = SearchRelevance.Match, RenderPipelines = new List<RenderPipeline> { RenderPipeline.Urp }
                } }
            };

            var result = Result(_gateway.Search(new AssetLibraryQuery { Text = "barrel", Type = AssetLibraryType.Model3D, Source = AssetLibrarySource.AssetStore, Limit = 3 }));

            Assert.AreEqual("barrel", _content.Query!.Query);
            Assert.AreEqual(new[] { AssetType._3D }, _content.Query.AssetTypes);
            Assert.AreEqual(new[] { AssetClass.Model }, _content.Query.AssetClasses);
            Assert.AreEqual(AssetSource.AssetStore, _content.Query.Source);
            Assert.AreEqual(3, _content.Query.Limit);
            Assert.AreEqual(7, result.Total);
            Assert.AreEqual("next", result.NextCursor);
            var asset = result.Assets[0];
            Assert.AreEqual(("id", "Barrel", "3d", "paid", "match"), (asset.AssetId, asset.Name, asset.Type, asset.Price, asset.Relevance));
            Assert.AreEqual(new[] { "urp" }, asset.RenderPipelines);
        }

        [Test]
        public void Search_AnyType_SendsNoTypeFilter()
        {
            Result(_gateway.Search(new AssetLibraryQuery { Text = "barrel" }));

            Assert.IsNull(_content.Query!.AssetTypes);
            Assert.IsNull(_content.Query.AssetClasses);
        }

        [Test]
        public void SignedOut_SaysHowToSignIn()
        {
            _authentication.User = null;

            var error = Assert.Throws<InvalidOperationException>(() => Result(_gateway.Search(new AssetLibraryQuery { Text = "barrel" })));

            StringAssert.Contains("sign in", error!.Message);
            Assert.IsNull(_content.Query);
        }

        [TestCase(HttpStatusCode.Unauthorized, "sign in")]
        [TestCase(HttpStatusCode.NotFound, "assetlibrary-search")]
        [TestCase(HttpStatusCode.InternalServerError, "500")]
        public void ServiceError_IsExplained(HttpStatusCode status, string expected)
        {
            using var response = new HttpResponseMessage(status) { Content = new StringContent(new string('x', 5000)) };
            _content.Error = new ApiException(response);

            var error = Assert.Throws<InvalidOperationException>(() => Result(_gateway.GetDetails("id")));

            StringAssert.Contains(expected, error!.Message);
            Assert.Less(error.Message.Length, 1000);
        }

        [Test]
        public void Details_ListFilesScriptsAndPreviews()
        {
            _content.Details.Files = new List<ContentAssetFile>
            {
                new ContentAssetFile { Path = "Pack/Barrel.prefab", Size = 1024 * 1024, Entrypoint = true, Guid = Guid.NewGuid().ToString("N") },
                new ContentAssetFile { Path = "Pack/Barrel.cs", Size = 512 * 1024 }
            };
            _content.Details.Model = new ContentModel { Triangles = 420 };
            _content.Details.Previews = new List<ContentMedia> { Picture(PreviewLabel.South, "s"), Picture(PreviewLabel.Turntable, "t", "video/mp4") };

            var details = Result(_gateway.GetDetails("id"));

            Assert.AreEqual("not-downloaded", details.State);
            Assert.IsNull(details.AssetPath);
            Assert.IsTrue(details.Importable);
            Assert.AreEqual(1.5, details.SizeMB);
            Assert.AreEqual(2, details.FileCount);
            Assert.AreEqual(new[] { "Pack/Barrel.cs" }, details.Scripts);
            Assert.AreEqual(420, details.Model!.Triangles);
            Assert.AreEqual(new[] { "south" }, details.Previews);
        }

        [Test]
        public void Preview_DefaultsToTheNortheastView()
        {
            _content.Details.Previews = new List<ContentMedia> { Picture(PreviewLabel.South, "s"), Picture(PreviewLabel.Northeast, "ne") };

            var preview = Result(_gateway.GetPreview("id", null));

            Assert.AreEqual("ne", _images.Url);
            Assert.AreEqual(("Barrel", "northeast", "image/png"), (preview.AssetName, preview.View, preview.MimeType));
        }

        [Test]
        public void Preview_PrefersThePictureOfTheSearchResult()
        {
            _content.Found.Items.Add(new ContentItem { AssetID = "id", DisplayName = "Barrel", Thumbnail = new ContentMedia { Url = "thumbnail", ContentType = "image/jpeg" } });
            Result(_gateway.Search(new AssetLibraryQuery { Text = "barrel" }));

            var preview = Result(_gateway.GetPreview("id", null));

            Assert.AreEqual("thumbnail", _images.Url);
            Assert.AreEqual("image/jpeg", preview.MimeType);
        }

        [Test]
        public void Preview_UnknownView_NamesTheOnesThereAre()
        {
            _content.Details.Previews = new List<ContentMedia> { Picture(PreviewLabel.South, "s"), Picture(PreviewLabel.East, "e") };

            var error = Assert.Throws<ArgumentException>(() => Result(_gateway.GetPreview("id", "top")));

            StringAssert.Contains("south, east", error!.Message);
        }

        [Test]
        public void Import_InstallsAndMovesToTheFolder()
        {
            _content.Details.Files.Add(new ContentAssetFile { Path = "Barrel.prefab" });

            var result = Result(_gateway.Import("id", "Assets/Props", false));

            Assert.AreEqual(1, _installer.Installs);
            Assert.AreEqual("Assets/Props", _installer.MovedTo);
            Assert.AreEqual(AssetLibraryImport.Imported, result.Status);
        }

        [Test]
        public void Import_AlreadyInProject_ChangesNothing()
        {
            _content.Details.Files.Add(new ContentAssetFile { Path = "Barrel.prefab" });
            _installer.State = ContentLocalState.InProject;

            var result = Result(_gateway.Import("id", "Assets/Props", false));

            Assert.AreEqual(0, _installer.Installs);
            Assert.IsNull(_installer.MovedTo);
            Assert.AreEqual(AssetLibraryImport.AlreadyInProject, result.Status);
        }

        [Test]
        public void Import_AssetWithoutFiles_IsRefused()
        {
            Assert.Throws<InvalidOperationException>(() => Result(_gateway.Import("id", null, false)));
            Assert.AreEqual(0, _installer.Installs);
        }

        [Test]
        public void Import_Scripts_NeedPermission()
        {
            _content.Details.Files.Add(new ContentAssetFile { Path = "Pack/Barrel.cs" });

            var error = Assert.Throws<ArgumentException>(() => Result(_gateway.Import("id", null, false)));

            StringAssert.Contains("Pack/Barrel.cs", error!.Message);
            StringAssert.Contains("allowScripts", error.Message);
            Assert.AreEqual(0, _installer.Installs);
        }

        [UnityTest]
        public IEnumerator Import_Scripts_ResumeCompilationAfterwards()
        {
            _content.Details.Files.Add(new ContentAssetFile { Path = "Pack/Barrel.cs" });
            _lock.Lock(); // as the library's installer does for every script it copies

            Result(_gateway.Import("id", null, true));

            Assert.IsTrue(_lock.IsPersistentlyLocked, "released before the answer could go out");
            var giveUp = EditorApplication.timeSinceStartup + 20;
            while (_lock.IsPersistentlyLocked && EditorApplication.timeSinceStartup < giveUp)
                yield return null;
            Assert.IsFalse(_lock.IsPersistentlyLocked, "script reloads stay blocked after the import");
        }

        [Test]
        public void Import_FailureOfTheInstaller_ReachesTheCaller()
        {
            _content.Details.Files.Add(new ContentAssetFile { Path = "Barrel.prefab" });
            _installer.Error = new InvalidOperationException("another asset already uses that path");

            var error = Assert.Throws<InvalidOperationException>(() => Result(_gateway.Import("id", "Assets/Props", false)));

            StringAssert.Contains("another asset already uses that path", error!.Message);
            Assert.IsNull(_installer.MovedTo);
        }

        [Test]
        public async Task Import_SecondCall_JoinsTheRunningOne()
        {
            _content.Details.Files.Add(new ContentAssetFile { Path = "Barrel.prefab" });
            var download = new TaskCompletionSource<bool>();
            _installer.Download = download.Task;

            var first = _gateway.Import("id", null, false);
            var second = _gateway.Import("id", null, false);
            Assert.AreSame(first, second);
            Assert.IsFalse(first.IsCompleted);
            download.SetResult(true);
            await first;

            Assert.AreEqual(1, _installer.Installs);
            Assert.AreNotSame(first, _gateway.Import("id", null, false));
        }
    }
}
#endif
