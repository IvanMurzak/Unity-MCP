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
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor.Tests
{
    /// <summary>The tools' own rules, on a gateway without the Asset Library package behind it.</summary>
    public class ToolAssetLibraryTests
    {
        sealed class FakeGateway : IAssetLibraryGateway
        {
            public AssetLibraryQuery? Query;
            public AssetLibrarySearchResult Found = new AssetLibrarySearchResult();
            public (string id, string? folder, bool allowScripts)? Imported;
            public int Imports;
            public Task<AssetLibraryImport> ImportTask = Task.FromResult(new AssetLibraryImport { Status = AssetLibraryImport.Imported });
            public byte[]? Rendered = { 1, 2, 3 };

            public Task<AssetLibrarySearchResult> Search(AssetLibraryQuery query)
            {
                Query = query;
                return Task.FromResult(Found);
            }
            public Task<AssetLibraryDetails> GetDetails(string assetId) => Task.FromResult(new AssetLibraryDetails { AssetId = assetId });
            public Task<AssetLibraryPreview> GetPreview(string assetId, string? view) => Task.FromResult(new AssetLibraryPreview
            {
                AssetName = "Barrel",
                View = view ?? "northeast",
                MimeType = "image/png",
                Image = new byte[] { 1 }
            });
            public Task<AssetLibraryImport> Import(string assetId, string? folder, bool allowScripts)
            {
                Imported = (assetId, folder, allowScripts);
                Imports++;
                return ImportTask;
            }
            public byte[]? RenderReference(UnityEngine.Object source) => Rendered;
        }

        readonly Tool_AssetLibrary _tool = new Tool_AssetLibrary();
        FakeGateway _gateway = null!;
        TimeSpan _importWait;

        [SetUp]
        public void SetUp()
        {
            _importWait = Tool_AssetLibrary.ImportWait;
            Tool_AssetLibrary.Gateway = _gateway = new FakeGateway();
        }

        [TearDown]
        public void TearDown()
        {
            Tool_AssetLibrary.ImportWait = _importWait;
            Tool_AssetLibrary.Gateway = null!;
            Tool_AssetLibrary.Imports.Clear();
        }

        static T Result<T>(Task<T> task)
        {
            Assert.IsTrue(task.IsCompleted, "a call on the main thread with an immediate answer did not complete");
            return task.GetAwaiter().GetResult();
        }

        [Test]
        public void Search_PassesTheFiltersNormalized()
        {
            Result(_tool.Search(" wooden barrel ", type: AssetLibraryType.Model3D, source: AssetLibrarySource.MyAssets,
                styles: new[] { " LowPoly", "" }, themes: Array.Empty<string>(), maxTriangles: 5000, maxResults: 1000, cursor: " "));

            Assert.AreEqual("wooden barrel", _gateway.Query!.Text);
            Assert.IsNull(_gateway.Query.ReferenceImage);
            Assert.AreEqual(AssetLibraryType.Model3D, _gateway.Query.Type);
            Assert.AreEqual(AssetLibrarySource.MyAssets, _gateway.Query.Source);
            Assert.AreEqual(new[] { "lowpoly" }, _gateway.Query.Styles);
            Assert.IsNull(_gateway.Query.Themes);
            Assert.AreEqual(5000, _gateway.Query.MaxTriangles);
            Assert.AreEqual(50, _gateway.Query.Limit);
            Assert.IsNull(_gateway.Query.Cursor);
        }

        [Test]
        public void Search_ShortensDescriptions()
        {
            _gateway.Found.Assets.Add(new AssetLibraryItem { Description = new string('a', 5000) });

            var result = Result(_tool.Search("barrel"));

            Assert.AreEqual(201, result.Assets[0].Description!.Length);
        }

        [TestCase(null, null)]
        [TestCase(" ", "")]
        [TestCase("barrel", "Assets/Barrel.prefab")]
        public void Search_NeitherOrBothOfQueryAndSimilarTo_IsRefused(string? query, string? similarTo)
        {
            StringAssert.Contains("similarTo", Assert.Throws<ArgumentException>(() => _tool.Search(query, similarTo))!.Message);
        }

        [TestCase(10, 5)]
        [TestCase(-1, null)]
        public void Search_ImpossibleTriangleRange_IsRefused(int? min, int? max)
        {
            Assert.Throws<ArgumentException>(() => _tool.Search("barrel", minTriangles: min, maxTriangles: max));
        }

        [Test]
        public void Search_SimilarToASceneObject_SearchesWithItsPicture()
        {
            var parent = new GameObject("AssetLibraryTestProps");
            new GameObject("Barrel").transform.SetParent(parent.transform);
            try
            {
                Result(_tool.Search(similarTo: "AssetLibraryTestProps/Barrel"));
            }
            finally { UnityEngine.Object.DestroyImmediate(parent); }

            Assert.IsNull(_gateway.Query!.Text);
            Assert.AreEqual(_gateway.Rendered, _gateway.Query.ReferenceImage);
        }

        [TestCase("Assets/NoSuchFolder/None.prefab", "asset")]
        [TestCase("NoSuchObject/None", "scene GameObject")]
        public void Search_SimilarToNothing_SaysWhatIsMissing(string similarTo, string kind)
        {
            var error = Assert.Throws<ArgumentException>(() => Result(_tool.Search(similarTo: similarTo)));

            StringAssert.Contains(kind, error!.Message);
            StringAssert.Contains(similarTo, error.Message);
            Assert.IsNull(_gateway.Query);
        }

        [Test]
        public void EmptyAssetId_IsRefused()
        {
            Assert.Throws<ArgumentException>(() => _tool.Details(" "));
            Assert.Throws<ArgumentException>(() => _tool.Preview(""));
            Assert.Throws<ArgumentException>(() => _tool.Import(""));
        }

        [TestCase(null, null)]
        [TestCase(" ", null)]
        [TestCase("Assets", "Assets")]
        [TestCase("Assets/Art/Props/", "Assets/Art/Props")]
        [TestCase("Assets\\Art\\My Props", "Assets/Art/My Props")]
        public void Import_FolderIsNormalized(string? folder, string? expected)
        {
            Result(_tool.Import("id", folder));

            Assert.AreEqual(("id", expected, false), _gateway.Imported);
        }

        [TestCase("Props")]
        [TestCase("/Assets/Props")]
        [TestCase("Assets/../Library")]
        [TestCase("Assets/./Props")]
        [TestCase("Assets//Props")]
        [TestCase("Assets/.hidden")]
        [TestCase("Assets/Art~/Props")]
        [TestCase("Assets/CVS")]
        [TestCase("Packages/com.example")]
        [TestCase("C:/Project/Assets")]
        public void Import_FolderOutsideAssets_IsRefused(string folder)
        {
            Assert.Throws<ArgumentException>(() => _tool.Import("id", folder));
            Assert.IsNull(_gateway.Imported);
        }

        [Test]
        public async Task Import_LongDownload_AnswersImporting()
        {
            Tool_AssetLibrary.ImportWait = TimeSpan.Zero;
            var download = new TaskCompletionSource<AssetLibraryImport>();
            _gateway.ImportTask = download.Task;

            var result = await _tool.Import("id");

            Assert.AreEqual(AssetLibraryImport.Importing, result.Status);
            Assert.AreEqual("id", result.AssetId);

            download.SetResult(new AssetLibraryImport { Status = AssetLibraryImport.Imported });
            var next = await _tool.Import("id");

            Assert.AreEqual(AssetLibraryImport.Imported, next.Status);
            Assert.AreEqual(1, _gateway.Imports);
            Assert.IsEmpty(Tool_AssetLibrary.Imports);
        }

        [Test]
        public async Task Import_LongDownloadThatFails_TellsTheNextCallOnce()
        {
            Tool_AssetLibrary.ImportWait = TimeSpan.Zero;
            var download = new TaskCompletionSource<AssetLibraryImport>();
            _gateway.ImportTask = download.Task;
            await _tool.Import("id");
            download.SetException(new InvalidOperationException("no space left"));

            var error = Assert.Throws<InvalidOperationException>(() => Result(_tool.Import("id")));
            Assert.AreEqual("no space left", error!.Message);
            Assert.AreEqual(1, _gateway.Imports);

            _gateway.ImportTask = Task.FromResult(new AssetLibraryImport { Status = AssetLibraryImport.Imported });
            Assert.AreEqual(AssetLibraryImport.Imported, (await _tool.Import("id")).Status);
            Assert.AreEqual(2, _gateway.Imports);
        }

        [Test]
        public async Task Import_JoinedWithAnotherFolder_SaysWhichFolderWins()
        {
            Tool_AssetLibrary.ImportWait = TimeSpan.Zero;
            var download = new TaskCompletionSource<AssetLibraryImport>();
            _gateway.ImportTask = download.Task;
            await _tool.Import("id");
            download.SetResult(new AssetLibraryImport { Status = AssetLibraryImport.Imported });

            var result = await _tool.Import("id", "Assets/Props");

            StringAssert.Contains("the folder of this call was not used", result.Notes.Single());
        }

        [Test]
        public async Task Import_LateResultWhoseFilesAreGone_ImportsAgain()
        {
            Tool_AssetLibrary.ImportWait = TimeSpan.Zero;
            var download = new TaskCompletionSource<AssetLibraryImport>();
            _gateway.ImportTask = download.Task;
            await _tool.Import("id");
            download.SetResult(new AssetLibraryImport { AssetPath = "Assets/deleted since.prefab" });

            await _tool.Import("id");

            Assert.AreEqual(2, _gateway.Imports);
        }
    }
}
