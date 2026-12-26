/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.   │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using com.IvanMurzak.Unity.MCP.Editor.DependencyResolver;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    /// <summary>
    /// Which assemblies Unity effectively provides to the Editor (issue #725): a player compile
    /// reference outside the NuGet install folder is not enough, because on Unity 6 a DLL can be
    /// referenced by a player assembly (another package's player-only plugin, the player profile's
    /// BCL extensions) without being wired into any Editor compile. Excluding our installed copy
    /// from the Editor then leaves the Editor with no provider at all and locks the project in
    /// Safe Mode, where the resolver never runs again. Only the intersection of the player and
    /// Editor reference sets, outside the install folder, counts as provided to the Editor. The
    /// player references alone still count as provided to players for build classification: a
    /// player-only provider must not promote our copy into every player build as a duplicate.
    /// </summary>
    public class ProvidedAssembliesTests
    {
        static string Root => Path.Combine(Path.GetTempPath(), "provided-assemblies-tests").Replace('\\', '/');
        static string InstallRoot => Root + "/Assets/Plugins/NuGet/";
        static string Ours(string name) => InstallRoot + name + ".dll";
        static string Theirs(string name) => Root + "/Library/PackageCache/other/Runtime/Plugins/" + name + ".dll";
        static string Unity(string name) => Root + "/Editor/Data/NetStandard/compat/2.1.0/shims/netstandard/" + name + ".dll";

        [Fact]
        public void PlayerOnlyReference_IsNotProvided()
        {
            // The #725 shape: a player assembly references the other package's copy (or the player
            // profile's shim), the Editor compile only ever sees our installed copy.
            var provided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences: new[] { Theirs("Microsoft.AspNetCore.SignalR.Client"), Unity("System.Text.Json") },
                editorReferences: new[] { Ours("Microsoft.AspNetCore.SignalR.Client"), Ours("System.Text.Json") },
                installRootPrefix: InstallRoot);

            Assert.Empty(provided);
        }

        [Fact]
        public void ReferencedOutsideInstallRootByBothCompiles_IsProvided()
        {
            var provided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences: new[] { Unity("System.Memory"), Theirs("System.Text.Json") },
                editorReferences: new[] { Unity("System.Memory"), Theirs("System.Text.Json"), Ours("McpPlugin") },
                installRootPrefix: InstallRoot);

            Assert.Equal(new[] { "System.Memory", "System.Text.Json" },
                new System.Collections.Generic.SortedSet<string>(provided, StringComparer.OrdinalIgnoreCase));
        }

        [Fact]
        public void EditorReferenceOnlyFromInstallRoot_IsNotProvided()
        {
            var provided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences: new[] { Theirs("System.Text.Json") },
                editorReferences: new[] { Ours("System.Text.Json") },
                installRootPrefix: InstallRoot);

            Assert.DoesNotContain("System.Text.Json", provided);
        }

        [Fact]
        public void SiblingFolderOfInstallRoot_CountsAsOutside()
        {
            var sibling = Root + "/Assets/Plugins/NuGetExtra/System.Text.Json.dll";
            var provided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences: new[] { sibling },
                editorReferences: new[] { sibling },
                installRootPrefix: InstallRoot);

            Assert.Contains("System.Text.Json", provided);
        }

        [Fact]
        public void NamesMatchCaseInsensitively()
        {
            var provided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences: new[] { Theirs("system.text.json") },
                editorReferences: new[] { Theirs("System.Text.Json") },
                installRootPrefix: InstallRoot);

            Assert.Contains("System.Text.Json", provided);
        }

        [Fact]
        public void PlayerOnlyReference_IsProvidedToPlayers_ButNotToEditor()
        {
            var playerReferences = new[] { Theirs("System.Text.Json") };
            var editorReferences = new[] { Ours("System.Text.Json") };

            Assert.Contains("System.Text.Json", NuGetBuildInclusion.PlayerProvidedAssemblies(
                playerReferences, InstallRoot));
            Assert.DoesNotContain("System.Text.Json", NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences, editorReferences, InstallRoot));
            // Our own installed copy is never a player provider either.
            Assert.Empty(NuGetBuildInclusion.PlayerProvidedAssemblies(
                new[] { Ours("System.Text.Json") }, InstallRoot));
        }

        [Fact]
        public void PlayerOnlyProvider_DoesNotPromoteOurCopyToAlways()
        {
            // Another package ships a player-only System.Text.Json and a player DLL references
            // it, so it is a foreign player reference; the Editor compile only sees our copy.
            // Classifying with the Editor intersection promoted our copy to Always (opt-in
            // constraint dropped, duplicate assembly in players without the runtime define).
            var playerProvided = NuGetBuildInclusion.PlayerProvidedAssemblies(
                new[] { Theirs("System.Text.Json") }, InstallRoot);
            var owners = new Dictionary<string, string> { ["System.Text.Json"] = "pkg.Json" };

            var inclusion = NuGetBuildInclusion.Classify(
                owners,
                new HashSet<string> { "pkg.Json" },
                _ => Array.Empty<string>(),
                foreignReferences: new[] { "System.Text.Json" },
                providedToPlayers: playerProvided.Contains);

            Assert.Equal(BuildInclusion.OptIn, inclusion["System.Text.Json"]);
        }

        [Fact]
        public void NoEditorReferences_ProvidesNothing()
        {
            // Fail towards keeping our copies Editor-enabled: a duplicate can be reconfigured on
            // the next domain reload, a Safe Mode lockout cannot.
            var provided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences: new[] { Unity("System.Memory") },
                editorReferences: Array.Empty<string>(),
                installRootPrefix: InstallRoot);

            Assert.Empty(provided);
        }
    }
}
