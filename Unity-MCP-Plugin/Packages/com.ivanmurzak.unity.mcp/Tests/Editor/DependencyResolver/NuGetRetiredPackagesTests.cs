/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.IO;
using System.Linq;
using com.IvanMurzak.Unity.MCP.Editor.DependencyResolver;
using NUnit.Framework;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.DependencyResolverTests
{
    /// <summary>A package this plugin does not use any more: what the resolver installed of it goes, what the user installed stays.</summary>
    public class NuGetRetiredPackagesTests
    {
        const string Id = "com.IvanMurzak.ReflectorNet";
        const string Dll = "ReflectorNet.dll";
        static readonly RetiredPackage[] Retired = { new RetiredPackage(Id, Dll, "its types moved", harmlessSince: "6.0.0") };
        static readonly string[] Closure = { "com.IvanMurzak.McpPlugin", "com.IvanMurzak.McpPlugin.Common" };

        string _dir = string.Empty;

        [SetUp]
        public void SetUp() => Directory.CreateDirectory(_dir = Path.Combine(Path.GetTempPath(), "UnityMcp-Retired-" + Path.GetRandomFileName()));

        [TearDown]
        public void TearDown() => Directory.Delete(_dir, recursive: true);

        void Install(string id, string version, params string[] dlls)
        {
            var manifest = NuGetInstallManifest.Load(_dir);
            manifest.Packages[id] = new InstalledPackage(version, dlls);
            NuGetInstallManifest.Save(_dir, manifest);
            foreach (var dll in dlls) Drop(dll);
        }

        void Drop(string dll)
        {
            File.WriteAllText(Path.Combine(_dir, dll), dll);
            File.WriteAllText(Path.Combine(_dir, dll + ".meta"), "guid");
        }

        string[] Files() => Directory.GetFiles(_dir).Select(f => Path.GetFileName(f)!).Where(f => f != NuGetInstallManifest.FileName).OrderBy(f => f, StringComparer.Ordinal).ToArray();

        bool Remove(bool manifestWasMissing = false, params string[] required) =>
            NuGetRetiredPackages.Remove(_dir, Retired, required.Length > 0 ? required : Closure, manifestWasMissing);

        [Test]
        public void ThePluginRetiresReflectorNetAndDoesNotPinIt()
        {
            Assert.IsTrue(NuGetConfig.RetiredPackages.Any(r => r.Id == Id && r.Dll == Dll));
            foreach (var retired in NuGetConfig.RetiredPackages)
                Assert.IsFalse(NuGetConfig.Packages.Any(p => string.Equals(p.Id, retired.Id, StringComparison.OrdinalIgnoreCase)), retired.Id);
        }

        [TestCase(Dll, "5.7.0")]
        [TestCase("ReflectorNet.5.1.1.dll", "5.1.1")] // the versioned file names before #733's last step
        public void TheDllItsMetaAndItsEntryAreDeleted(string dll, string version)
        {
            Install(Id, version, dll);
            Install("com.IvanMurzak.McpPlugin", "9.0.0", "McpPlugin.dll");
            Assert.IsTrue(NuGetRetiredPackages.AnyInstalled(_dir, Retired, Closure));

            Assert.IsTrue(Remove());

            CollectionAssert.AreEqual(new[] { "McpPlugin.dll", "McpPlugin.dll.meta" }, Files());
            CollectionAssert.AreEqual(new[] { "com.IvanMurzak.McpPlugin" }, NuGetInstallManifest.Load(_dir).Packages.Keys);
            Assert.IsFalse(NuGetRetiredPackages.AnyInstalled(_dir, Retired, Closure));
            Assert.IsFalse(Remove(), "nothing left, so no refresh is asked for again");
        }

        [Test]
        public void AnIdInOtherCaseIsThePackage()
        {
            Install(Id.ToLowerInvariant(), "5.7.0", Dll);
            Assert.IsTrue(Remove());
            CollectionAssert.IsEmpty(Files());
        }

        [Test] // TryRebuildFromDisk names the entry after the file
        public void AnEntryRebuiltFromTheFileNameIsThePackage()
        {
            Drop("ReflectorNet.5.1.1.dll");
            NuGetInstallManifest.Save(_dir, NuGetInstallManifest.TryRebuildFromDisk(_dir));
            Assert.IsTrue(Remove());
            CollectionAssert.IsEmpty(Files());
            CollectionAssert.IsEmpty(NuGetInstallManifest.Load(_dir).Packages);
        }

        [Test]
        public void ADllTheManifestDoesNotNameIsNotTouched()
        {
            Install("com.IvanMurzak.McpPlugin", "9.0.0", "McpPlugin.dll");
            Drop(Dll);
            Assert.IsFalse(NuGetRetiredPackages.AnyInstalled(_dir, Retired, Closure));
            Assert.IsFalse(Remove());
            CollectionAssert.Contains(Files(), Dll);
            CollectionAssert.Contains(Files(), Dll + ".meta");
        }

        [Test] // version control that skips dot files loses the manifest; the install folder is the resolver's own
        public void WithoutAManifestTheDllInTheInstallFolderIsTheResolvers()
        {
            Drop(Dll);
            Drop("McpPlugin.dll");
            Assert.IsTrue(Remove(manifestWasMissing: true));
            CollectionAssert.AreEqual(new[] { "McpPlugin.dll", "McpPlugin.dll.meta" }, Files());
        }

        [Test]
        public void APackageOfTheClosureStays()
        {
            Install(Id, "6.0.0", Dll);
            Assert.IsFalse(NuGetRetiredPackages.AnyInstalled(_dir, Retired, Closure.Append(Id)));
            Assert.IsFalse(Remove(required: Closure.Append(Id).ToArray()));
            CollectionAssert.Contains(Files(), Dll);
        }

        [Test]
        public void AFileThatIsGoneAlreadyTakesItsEntryAlong()
        {
            Install(Id, "5.7.0", Dll);
            File.Delete(Path.Combine(_dir, Dll));
            File.Delete(Path.Combine(_dir, Dll + ".meta"));
            Assert.IsTrue(Remove());
            CollectionAssert.IsEmpty(NuGetInstallManifest.Load(_dir).Packages);
        }

        [Test]
        public void ALockedFileIsTriedAgain()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("only Windows refuses to delete an open file");
            Install(Id, "5.7.0", Dll);
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            using (File.Open(Path.Combine(_dir, Dll), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.IsFalse(Remove(), "nothing changed, so no refresh (and no reload loop)");
            Assert.IsTrue(NuGetRetiredPackages.AnyInstalled(_dir, Retired, Closure));
            Assert.IsTrue(Remove());
            CollectionAssert.IsEmpty(Files());
        }

        [TestCase("Assets/Packages/com.IvanMurzak.ReflectorNet.5.7.0/lib/netstandard2.1/ReflectorNet.dll", "5.7.0.0", true)]
        [TestCase("Assets/Plugins/NuGet/ReflectorNet.dll", "5.7.0.0", true)]
        [TestCase("Assets/reflectornet.DLL", null, true)]
        [TestCase("Assets/ReflectorNet.dll", "6.0.0.0", false)]
        [TestCase("Assets/ReflectorNet.Extras.dll", "1.0.0.0", false)]
        [TestCase("Assets/McpPlugin.dll", "9.0.0.0", false)]
        public void AForeignDllIsWarnedAbout(string path, string? version, bool warned)
        {
            var warning = NuGetRetiredPackages.ForeignWarning(path, _ => version == null ? null : new Version(version));
            Assert.AreEqual(warned, warning != null, warning);
            if (warning == null) return;
            StringAssert.Contains(path, warning);
            StringAssert.Contains("CS0433", warning);
            StringAssert.Contains("6.0.0", warning);
        }

        [Test]
        public void TheInstalledProjectHasNoRetiredPackage()
        {
            Assert.IsFalse(NuGetRetiredPackages.AnyInstalled());
            foreach (var retired in NuGetConfig.RetiredPackages)
                Assert.IsFalse(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name + ".dll" == retired.Dll), retired.Dll);
        }
    }
}
