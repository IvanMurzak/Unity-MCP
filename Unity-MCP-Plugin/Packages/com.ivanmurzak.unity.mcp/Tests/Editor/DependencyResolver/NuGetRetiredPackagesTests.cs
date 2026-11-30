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

        bool Listed() => NuGetInstallManifest.Load(_dir).Packages.Keys.Any(NuGetRetiredPackages.IsRetired);

        bool Remove() => NuGetRetiredPackages.Remove(_dir, Retired, NuGetRetiredPackages.OwnsUntracked(_dir));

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
            Assert.IsTrue(Listed());

            Assert.IsTrue(Remove());

            CollectionAssert.AreEqual(new[] { "McpPlugin.dll", "McpPlugin.dll.meta" }, Files());
            CollectionAssert.AreEqual(new[] { "com.IvanMurzak.McpPlugin" }, NuGetInstallManifest.Load(_dir).Packages.Keys);
            Assert.IsFalse(Listed());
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
            Assert.IsFalse(Listed());
            Assert.IsFalse(Remove());
            CollectionAssert.Contains(Files(), Dll);
            CollectionAssert.Contains(Files(), Dll + ".meta");
        }

        [TestCase(true)]  // version control that skips dot files loses the manifest
        [TestCase(false)] // or it is damaged
        public void WithoutAManifestTheDllBesideTheResolversOwnIsItsOwn(bool missing)
        {
            Drop(Dll);
            Drop("McpPlugin.dll");
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true; // a damaged manifest is warned about
            if (!missing) File.WriteAllText(NuGetInstallManifest.GetPath(_dir), "{");
            Assert.IsTrue(Remove());
            CollectionAssert.AreEqual(new[] { "McpPlugin.dll", "McpPlugin.dll.meta" }, Files());
        }

        [Test]
        public void ARestoreRemovesIt()
        {
            Install(Id, "5.7.0", Dll);
            Assert.IsTrue(NuGetPackageRestorer.Restore(_dir, Array.Empty<NuGetPackage>()), "a refresh is asked for");
            CollectionAssert.IsEmpty(Files());
            Assert.IsFalse(NuGetPackageRestorer.Restore(_dir, Array.Empty<NuGetPackage>()), "and not again");
        }

        [Test] // ConfigureAll must not enable the importer of a locked file again
        public void ALockedFileIsNotConfigured()
        {
            Assert.IsTrue(NuGetRetiredPackages.IsRetired(Id));
            Assert.IsTrue(NuGetRetiredPackages.IsRetired("ReflectorNet")); // of a versioned file name
            Assert.IsFalse(NuGetRetiredPackages.IsRetired("com.IvanMurzak.McpPlugin"));
            Install(Id, "5.7.0", Dll);
            Install("com.IvanMurzak.McpPlugin", "9.0.0", "McpPlugin.dll");
            CollectionAssert.AreEqual(new[] { "McpPlugin" }, NuGetPluginConfigurator.ClassifyInstalled(_dir).Select(d => d.Name));
            NuGetPackageInstaller.RemoveUnnecessaryPackages(new System.Collections.Generic.Dictionary<string, string>(), _dir, null);
            Assert.IsTrue(Listed(), "the entry of the locked file stays");
        }

        [Test]
        public void AFileThatIsGoneAlreadyTakesItsEntryAlong()
        {
            Install(Id, "5.7.0", Dll);
            File.Delete(Path.Combine(_dir, Dll));
            File.Delete(Path.Combine(_dir, Dll + ".meta"));
            Assert.IsFalse(Remove(), "nothing was deleted");
            CollectionAssert.IsEmpty(NuGetInstallManifest.Load(_dir).Packages);
        }

        [Test]
        public void AnOlderRealDllIsDeleted()
        {
            Install(Id, "5.7.0", Dll);
            File.Copy(typeof(UnityEditor.Editor).Assembly.Location, Path.Combine(_dir, Dll), overwrite: true); // any managed DLL: its version is 0.0.0.0
            Assert.IsTrue(Remove());
            CollectionAssert.IsEmpty(Files());
        }

        [Test] // it would ask for a refresh on every domain reload
        public void AManifestThatCannotBeWrittenAsksForNoSecondRefresh()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("only Windows refuses to replace a read-only file");
            Install(Id, "5.7.0", Dll);
            var manifest = NuGetInstallManifest.GetPath(_dir);
            File.SetAttributes(manifest, FileAttributes.ReadOnly);
            try
            {
                Assert.IsTrue(Remove(), "the file went");
                Assert.IsFalse(Remove(), "nothing was deleted");
            }
            finally { File.SetAttributes(manifest, FileAttributes.Normal); }
        }

        [Test]
        public void ADllThatCannotBeDeletedIsNamedInAWarning()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("only Windows refuses to delete an open file");
            Install(Id, "5.7.0", Dll);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ReflectorNet.dll.*could not be deleted"));
            using (File.Open(Path.Combine(_dir, Dll), FileMode.Open, FileAccess.Read, FileShare.Read))
                Remove();
        }

        [TestCase("Assets/a.dll", true)]
        [TestCase("Assets/A.DLL", true)]
        [TestCase("Assets/a.txt", false)]
        [TestCase("Assets/a.so", false)]
        public void OnlyDllsAreLookedAt(string path, bool looked) => Assert.AreEqual(looked, NuGetRetiredPackages.IsDll(path));

        [Test]
        public void ALockedFileIsTriedAgain()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("only Windows refuses to delete an open file");
            Install(Id, "5.7.0", Dll);
            using (File.Open(Path.Combine(_dir, Dll), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.IsFalse(Remove(), "nothing changed, so no refresh (and no reload loop)");
            Assert.IsTrue(Listed());
            Assert.IsTrue(Remove());
            CollectionAssert.IsEmpty(Files());
        }

        [Test]
        public void ALockedFileWithoutAManifestIsTriedAgain()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("only Windows refuses to delete an open file");
            Drop(Dll);
            Drop("McpPlugin.dll");
            using (File.Open(Path.Combine(_dir, Dll), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.IsFalse(Remove(), "nothing was deleted, so no refresh");
            Assert.IsTrue(Listed());
            Assert.IsTrue(Remove());
            CollectionAssert.AreEqual(new[] { "McpPlugin.dll", "McpPlugin.dll.meta" }, Files());
        }

        [Test] // the user put the version that only forwards there
        public void AHarmlessCopyInPlaceOfTheInstalledOneStays()
        {
            Install(Id, "5.7.0", Dll);
            File.Copy(typeof(UnityEditor.Editor).Assembly.Location, Path.Combine(_dir, Dll), overwrite: true); // any managed DLL: its version is 0.0.0.0
            var any = new[] { new RetiredPackage(Id, Dll, "its types moved", harmlessSince: "0.0.0.0") };
            Assert.IsFalse(NuGetRetiredPackages.Remove(_dir, any, ownsUntracked: false), "nothing was deleted");
            Assert.IsFalse(Listed());
            CollectionAssert.Contains(Files(), Dll);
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

        [TestCase("ReflectorNet", "Assets/Other.dll", true)]
        [TestCase("ReflectorNet", "Assets/Old/ReflectorNet.dll", false)] // it is there
        [TestCase("McpPlugin", "Assets/Other.dll", false)]
        public void ACompiledDllThatNeedsItIsWarnedAbout(string reference, string other, bool warned)
        {
            var warning = NuGetRetiredPackages.NeedWarning("Assets/User.dll", NuGetRetiredPackages.Missing(new[] { "Assets/User.dll", other }), p => new[] { "netstandard", reference });
            Assert.AreEqual(warned, warning != null, warning);
            if (warning != null) StringAssert.Contains("'Assets/User.dll'", warning);
            Assert.IsNull(NuGetRetiredPackages.NeedWarning("Assets/User.dll", NuGetRetiredPackages.Missing(new[] { "Assets/User.dll", other }), p => null), "no managed DLL");
        }

        [Test]
        public void TheInstalledProjectHasNoRetiredPackage()
        {
            Assert.IsFalse(NuGetInstallManifest.Load(NuGetConfig.InstallPath).Packages.Keys.Any(NuGetRetiredPackages.IsRetired));
            foreach (var retired in NuGetConfig.RetiredPackages)
                Assert.IsFalse(File.Exists(Path.Combine(NuGetConfig.InstallPath, retired.Dll)), retired.Dll);
        }
    }
}
