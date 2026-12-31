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
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using com.IvanMurzak.Unity.MCP.Installer.SimpleJSON;

namespace com.IvanMurzak.Unity.MCP.Installer.Tests
{
    public class ManifestInstallerTests
    {
        const string PackageIdTag = "PACKAGE_ID";
        const string PackageVersionTag = "PACKAGE_VERSION";
        const string FilesRoot = "Assets/com.IvanMurzak/AI Game Dev Installer/Tests/Files";
        const string FilesCopyRoot = "Temp/com.IvanMurzak/AI Game Dev Installer/Tests/Files";
        static string CorrectManifestPath => $"{FilesRoot}/Correct/correct_manifest.json";

        // Fixture names are enumerated once at test-discovery time so each appears as
        // its own test case in the runner — a failure points at a specific fixture
        // instead of hiding inside a single combined "All" test.
        static IEnumerable<string> FixtureNames()
        {
            foreach (var path in Directory.GetFiles(FilesRoot, "*.json", SearchOption.TopDirectoryOnly))
                yield return Path.GetFileName(path);
        }

        [SetUp]
        public void SetUp() => Directory.CreateDirectory(FilesCopyRoot);

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(FilesCopyRoot))
                return;
            foreach (var file in Directory.GetFiles(FilesCopyRoot, "*.json", SearchOption.TopDirectoryOnly))
                File.Delete(file);
        }

        [TestCase("https://package.openupm.com")]
        [TestCase("https://PACKAGE.OPENUPM.COM/")]
        public void ReusesRegistryByUrl_RegardlessOfDisplayName(string url)
        {
            var path = Path.Combine(FilesCopyRoot, "registry.json");
            File.WriteAllText(path, "{\"dependencies\":{},\"scopedRegistries\":[{\"name\":\"OpenUPM\",\"url\":\"" + url + "\",\"scopes\":[\"com.example\"]}]}");

            Assert.IsTrue(Installer.AddScopedRegistryIfNeeded(path, Installer.Version));
            var manifest = JSONNode.Parse(File.ReadAllText(path));
            var registries = manifest[Installer.ScopedRegistries];
            Assert.AreEqual(1, registries.Count);
            Assert.AreEqual("OpenUPM", registries[0][Installer.Name].Value);
            Assert.AreEqual(url, registries[0][Installer.Url].Value);
            Assert.AreEqual(3, registries[0][Installer.Scopes].Count);
            Assert.AreEqual("com.example", registries[0][Installer.Scopes][0].Value);
            Assert.AreEqual("com.ivanmurzak", registries[0][Installer.Scopes][1].Value);
            Assert.AreEqual("extensions.unity", registries[0][Installer.Scopes][2].Value);
            Assert.AreEqual(Installer.Version, manifest[Installer.Dependencies][Installer.PackageId].Value);
            var saved = File.ReadAllText(path);
            Assert.IsTrue(Installer.AddScopedRegistryIfNeeded(path, Installer.Version));
            Assert.AreEqual(saved, File.ReadAllText(path));
        }

        [TestCase("https://registry.example.invalid")]
        [TestCase("https://package.openupm.com/private")]
        [TestCase("http://package.openupm.com")]
        public void RejectsNameConflict_WithoutWritingManifest(string url)
        {
            var path = Path.Combine(FilesCopyRoot, "registry.json");
            var original = "{\"dependencies\":{},\"scopedRegistries\":[{\"name\":\"package.openupm.com\",\"url\":\"" + url + "\",\"scopes\":[\"com.example.private\"]}]}";
            File.WriteAllText(path, original);
            LogAssert.Expect(LogType.Error, $"Scoped registry '{Installer.RegistryName}' points to a different URL. Configure {Installer.RegistryUrl} before installing OpenUPM packages.");

            Assert.IsFalse(Installer.AddScopedRegistryIfNeeded(path, Installer.Version));
            Assert.AreEqual(original, File.ReadAllText(path));
        }

        [TestCaseSource(nameof(FixtureNames))]
        public void NormalizesManifestTo_CorrectManifest(string fixtureName)
        {
            // Arrange — copy fixture to temp, substitute tags, keep Installer.Version
            // deterministic so tests don't depend on OpenUPM's live response.
            var src = Path.Combine(FilesRoot, fixtureName);
            var dst = Path.Combine(FilesCopyRoot, fixtureName);
            File.WriteAllText(dst, File.ReadAllText(src)
                .Replace(PackageVersionTag, Installer.Version)
                .Replace(PackageIdTag, Installer.PackageId));

            var expected = File.ReadAllText(CorrectManifestPath)
                .Replace(PackageVersionTag, Installer.Version)
                .Replace(PackageIdTag, Installer.PackageId);

            // Act — use the version-aware overload so the test is offline-safe.
            Installer.AddScopedRegistryIfNeeded(dst, Installer.Version);

            // Assert
            Assert.AreEqual(expected, File.ReadAllText(dst),
                $"Normalized manifest from '{fixtureName}' does not match the correct manifest.");
        }
    }
}
