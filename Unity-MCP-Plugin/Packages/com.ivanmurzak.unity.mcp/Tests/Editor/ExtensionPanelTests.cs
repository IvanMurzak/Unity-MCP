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
using System.IO;
using System.Text.Json.Nodes;
using com.IvanMurzak.Unity.MCP.Editor.UI;
using com.IvanMurzak.Unity.MCP.Editor.Utils;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    public class ExtensionPanelTests
    {
        private const string Unity60003 = "6000.3.1f1";
        private const string Unity60006 = "6000.6.4f1";
        private const string Animation = "com.ivanmurzak.unity.mcp.animation";
        private const string InputSystem = "com.ivanmurzak.unity.mcp.inputsystem";

        private static string[] Specs(JsonObject? dependencies, string unityVersion, string packageId, string installed, string? latest)
            => UpdateChecker.BuildExtensionUpdateSpecs(new[] { (packageId, installed, latest) }, dependencies, unityVersion);

        [Test]
        public void BuildExtensionUpdateSpecs_RegistryExtensionBehindLatest_IsUpdated()
        {
            var specs = Specs(null, Unity60003, Animation, "2.0.0", "2.1.1");

            Assert.AreEqual(new[] { $"{Animation}@2.1.1" }, specs);
        }

        [TestCase("2.1.1", "2.1.1")]
        [TestCase("2.1.1", null)]
        public void BuildExtensionUpdateSpecs_AtItsTargetOrNoneKnown_IsLeft(string installed, string? target)
        {
            var specs = Specs(null, Unity60003, Animation, installed, target);

            Assert.IsEmpty(specs);
        }

        [Test]
        public void BuildExtensionUpdateSpecs_TargetOlderThanInstalled_FollowsThePlugin()
        {
            // The installed one is built for a newer plugin: the version for this plugin is the one that compiles.
            var specs = Specs(null, Unity60003, Animation, "2.2.0", "2.1.1");

            Assert.AreEqual(new[] { $"{Animation}@2.1.1" }, specs);
        }

        [Test]
        public void BuildExtensionUpdateSpecs_UnityPackageFloorNotMet_IsBroughtAlong()
        {
            var dependencies = new JsonObject { ["com.unity.inputsystem"] = "1.17.0" };

            var specs = Specs(dependencies, Unity60006, InputSystem, "2.0.0", "2.1.1");

            Assert.AreEqual(new[] { $"{InputSystem}@2.1.1", "com.unity.inputsystem@1.19.0" }, specs);
        }

        [Test]
        public void BuildExtensionUpdateSpecs_UnityPackageFloorMet_IsNotDowngraded()
        {
            var dependencies = new JsonObject { ["com.unity.inputsystem"] = "1.20.0" };

            var specs = Specs(dependencies, Unity60006, InputSystem, "2.0.0", "2.1.1");

            Assert.AreEqual(new[] { $"{InputSystem}@2.1.1" }, specs);
        }

        [TestCase("https://package.openupm.com")]
        [TestCase("https://PACKAGE.OPENUPM.COM/")]
        public void AddToManifest_ReusesRegistryByUrl(string url)
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "{\"dependencies\":{},\"scopedRegistries\":[{\"name\":\"OpenUPM\",\"url\":\"" + url + "\",\"scopes\":[\"com.example\"]}]}");
                Assert.IsTrue(ExtensionPanel.AddToManifest(path, Animation, "2.1.1", Unity60003));
                var manifest = JsonNode.Parse(File.ReadAllText(path))!;
                var registries = manifest["scopedRegistries"]!.AsArray();
                Assert.AreEqual(1, registries.Count);
                Assert.AreEqual("OpenUPM", registries[0]!["name"]!.GetValue<string>());
                Assert.AreEqual(url, registries[0]!["url"]!.GetValue<string>());
                Assert.AreEqual("[\"com.example\",\"com.ivanmurzak\",\"extensions.unity\"]", registries[0]!["scopes"]!.ToJsonString());
                Assert.AreEqual("2.1.1", manifest["dependencies"]![Animation]!.GetValue<string>());
                var saved = File.ReadAllText(path);
                Assert.IsTrue(ExtensionPanel.AddToManifest(path, Animation, "2.1.1", Unity60003));
                Assert.AreEqual(saved, File.ReadAllText(path));
            }
            finally { File.Delete(path); }
        }

        [TestCase("https://registry.example.invalid")]
        [TestCase("https://package.openupm.com/private")]
        [TestCase("http://package.openupm.com")]
        public void AddToManifest_RejectsNameConflictWithoutWriting(string url)
        {
            var path = Path.GetTempFileName();
            try
            {
                var original = "{\"dependencies\":{},\"scopedRegistries\":[{\"name\":\"package.openupm.com\",\"url\":\"" + url + "\",\"scopes\":[\"com.example.private\"]}]}";
                File.WriteAllText(path, original);
                LogAssert.Expect(LogType.Error, "Scoped registry 'package.openupm.com' points to a different URL. Configure https://package.openupm.com before installing OpenUPM packages.");
                Assert.IsFalse(ExtensionPanel.AddToManifest(path, Animation, "2.1.1", Unity60003));
                Assert.AreEqual(original, File.ReadAllText(path));
            }
            finally { File.Delete(path); }
        }

        [TestCase("6000.0.85f1", "6000.0", true)]
        [TestCase("7000.0.0b1", "6000.0", true)]
        [TestCase("6000.0.85f1", "6000.10", false)]
        [TestCase("2022.3.62f3", "6000.0", false)]
        [TestCase("2022.3.62f3", null, true)]
        public void IsSupportedBy_ComparesTheEditorRelease(string unityVersion, string? minUnityVersion, bool expected)
        {
            Assert.AreEqual(expected, ExtensionPanel.IsSupportedBy(unityVersion, minUnityVersion));
        }

        [Test]
        public void AddToManifest_SeveralExtensions_KeepsEachOneAndRegistry()
        {
            var manifestPath = Path.GetTempFileName();
            try
            {
                File.WriteAllText(manifestPath, "{\"dependencies\":{\"com.unity.ugui\":\"2.0.0\"}}");

                Assert.IsTrue(ExtensionPanel.AddToManifest(manifestPath, Animation, "2.1.1", Unity60003));
                Assert.IsTrue(ExtensionPanel.AddToManifest(manifestPath, InputSystem, "2.1.1", Unity60006));

                var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
                Assert.AreEqual("2.1.1", manifest["dependencies"]![Animation]!.GetValue<string>());
                Assert.AreEqual("2.1.1", manifest["dependencies"]![InputSystem]!.GetValue<string>());
                Assert.AreEqual("1.19.0", manifest["dependencies"]!["com.unity.inputsystem"]!.GetValue<string>());
                Assert.AreEqual("2.0.0", manifest["dependencies"]!["com.unity.ugui"]!.GetValue<string>());
                Assert.AreEqual(1, manifest["scopedRegistries"]!.AsArray().Count);
            }
            finally
            {
                File.Delete(manifestPath);
            }
        }
    }
}
