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
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using com.IvanMurzak.Unity.MCP.Editor.DependencyResolver;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    /// <summary>
    /// The player opt-in: Unity-MCP reaches player builds only with <see cref="NuGetConfig.RuntimeOptInDefine"/>. Every
    /// player-compiled assembly definition we ship carries the constraint, and the NuGet DLLs are classified so that
    /// the Roslyn stack stays in the Editor and a DLL outside the install folder never loses a dependency.
    /// </summary>
    public class PlayerOptInTests
    {
        static string RepoRoot => Directory.GetParent(Path.GetDirectoryName(RepoFile.Require("extensions/manifest.json"))!)!.FullName;

        /// <summary>The asmdefs Unity compiles into players: every one that is not Editor-only.</summary>
        static IEnumerable<(string Path, JsonElement Root)> PlayerAsmdefs()
        {
            var roots = new[] { "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp", "extensions", "templates/extension/Unity-Package/Packages" };
            foreach (var root in roots)
            {
                foreach (var path in Directory.GetFiles(Path.Combine(RepoRoot, root), "*.asmdef", SearchOption.AllDirectories))
                {
                    var normalized = path.Replace('\\', '/');
                    if (root == "extensions" && !normalized.Contains("/Packages/"))
                        continue; // a module's Installer project and its tests: not shipped in the package
                    using var document = JsonDocument.Parse(File.ReadAllText(path));
                    var include = document.RootElement.TryGetProperty("includePlatforms", out var platforms)
                        ? platforms.EnumerateArray().Select(p => p.GetString()).ToArray()
                        : Array.Empty<string?>();
                    if (include.Length == 1 && include[0] == "Editor")
                        continue;
                    yield return (normalized, document.RootElement.Clone());
                }
            }
        }

        [Fact]
        public void TheConstraintIsTheOptInDefineOrTheEditor()
            => Assert.Equal("UNITY_EDITOR || UNITY_MCP_RUNTIME", NuGetConfig.PlayerBuildDefineConstraint);

        [Fact]
        public void EveryShippedPlayerAssemblyIsBehindTheOptIn()
        {
            var asmdefs = PlayerAsmdefs().ToList();
            // The plugin's Runtime, TestFiles and PlayMode tests, ten modules' Runtime and PlayMode tests, the template's two.
            Assert.True(asmdefs.Count >= 25, $"expected the plugin, all ten modules and the template, found {asmdefs.Count}");
            foreach (var (path, root) in asmdefs)
            {
                var constraints = root.TryGetProperty("defineConstraints", out var array)
                    ? array.EnumerateArray().Select(c => c.GetString()).ToList()
                    : new List<string?>();
                Assert.True(constraints.Contains(NuGetConfig.PlayerBuildDefineConstraint),
                    $"{path} compiles into players without \"{NuGetConfig.PlayerBuildDefineConstraint}\": a player build without the " +
                    "opt-in would compile it while the plugin's Runtime assembly is left out (CS0246)");
            }
        }

        [Fact]
        public void TheNamedPlayerAssembliesAreAmongThem()
        {
            var names = PlayerAsmdefs().Select(a => a.Root.GetProperty("name").GetString()).ToHashSet();
            Assert.Contains("com.IvanMurzak.Unity.MCP.Runtime", names);
            Assert.Contains("com.IvanMurzak.Unity.MCP.TestFiles", names);
            Assert.Contains("com.IvanMurzak.Unity.MCP.Animation.Runtime", names);
            Assert.Contains("YOUR_PACKAGE_ID.Runtime", names);
        }

        [Fact]
        public void NoAssemblyNeedsThePlayerPrefsExPackageAnyMore()
        {
            // PlayerPrefsEx was a runtime dependency only the Editor UI used.
            foreach (var path in Directory.GetFiles(Path.Combine(RepoRoot, "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp"), "*.asmdef", SearchOption.AllDirectories))
                Assert.DoesNotContain("PlayerPrefsEx", File.ReadAllText(path));
            using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot, "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp/package.json")));
            Assert.False(package.RootElement.GetProperty("dependencies").TryGetProperty("extensions.unity.playerprefsex", out _));
        }

        // ── classification ───────────────────────────────────────────────────────────────────────

        static readonly Dictionary<string, string[]> Graph = new()
        {
            ["Runtime"] = new[] { "Json", "Signal" },
            ["Json"] = new[] { "Encodings" },
            ["Signal"] = new[] { "Pipes" },
            ["Roslyn"] = new[] { "Metadata", "Encodings" },
            ["Metadata"] = Array.Empty<string>(),
            ["Encodings"] = new[] { "Memory" },
            ["Pipes"] = Array.Empty<string>(),
            ["Memory"] = Array.Empty<string>(),
        };

        static IEnumerable<string> References(string name) => Graph.TryGetValue(name, out var refs) ? refs : Array.Empty<string>();

        static Dictionary<string, BuildInclusion> Classify(ICollection<string> runtimePackages, IEnumerable<string> foreign, Func<string, bool>? providedToPlayers = null)
            => NuGetBuildInclusion.Classify(Graph.Keys.ToDictionary(k => k, k => "pkg." + k), runtimePackages, References, foreign, providedToPlayers ?? (_ => false));

        [Fact]
        public void TheRoslynStackStaysInTheEditor_ADependencyOfBothSidesReachesPlayers()
        {
            var result = Classify(new[] { "pkg.Runtime" }, Array.Empty<string>());
            Assert.Equal(BuildInclusion.OptIn, result["Runtime"]);
            Assert.Equal(BuildInclusion.OptIn, result["Json"]);
            Assert.Equal(BuildInclusion.OptIn, result["Pipes"]);
            Assert.Equal(BuildInclusion.OptIn, result["Encodings"]); // needed by the runtime and by Roslyn
            Assert.Equal(BuildInclusion.OptIn, result["Memory"]);
            Assert.Equal(BuildInclusion.EditorOnly, result["Roslyn"]);
            Assert.Equal(BuildInclusion.EditorOnly, result["Metadata"]);
        }

        [Fact]
        public void APackageTheNuspecsReachIsInPlayersEvenWithoutAnAssemblyReference()
        {
            var packages = NuGetBuildInclusion.PackageClosure(new[] { "pkg.Runtime" },
                id => id == "pkg.Runtime" ? new[] { "pkg.Metadata" } : Array.Empty<string>());
            Assert.Equal(BuildInclusion.OptIn, Classify(packages, Array.Empty<string>())["Metadata"]);
        }

        [Fact]
        public void APackageWhoseNuspecCannotBeReadAddsNothing_TheAssemblyReferencesStillCoverIt()
        {
            var packages = NuGetBuildInclusion.PackageClosure(new[] { "pkg.Runtime" }, _ => null);
            Assert.Equal(new[] { "pkg.Runtime" }, packages.ToArray());
            var result = Classify(packages, Array.Empty<string>());
            Assert.Equal(BuildInclusion.OptIn, result["Signal"]);
            Assert.Equal(BuildInclusion.EditorOnly, result["Roslyn"]);
        }

        [Fact]
        public void PackageClosureFollowsCyclesOnce()
        {
            var calls = 0;
            var packages = NuGetBuildInclusion.PackageClosure(new[] { "a" }, id => { calls++; return id == "a" ? new[] { "b" } : new[] { "a" }; });
            Assert.Equal(new[] { "a", "b" }, packages.OrderBy(p => p));
            Assert.Equal(2, calls);
        }

        [Fact]
        public void WhatAForeignPlayerDllNeedsIsInEveryBuild_UnlessProvidedToPlayers()
        {
            // A user's own System.Text.Json ("Json" is theirs, not ours here) references Encodings, which only we ship.
            var result = Classify(new[] { "pkg.Runtime" }, new[] { "Encodings", "mscorlib" }, providedToPlayers: name => name == "Memory");
            Assert.Equal(BuildInclusion.Always, result["Encodings"]);
            Assert.Equal(BuildInclusion.OptIn, result["Memory"]); // Unity gives players its own copy
            Assert.Equal(BuildInclusion.OptIn, result["Json"]);
            Assert.Equal(BuildInclusion.EditorOnly, result["Metadata"]);
        }

        [Fact]
        public void AForeignDllNeedsEvenAnEditorOnlyAssembly()
        {
            var result = Classify(new[] { "pkg.Runtime" }, new[] { "Metadata" });
            Assert.Equal(BuildInclusion.Always, result["Metadata"]);
            Assert.Equal(BuildInclusion.EditorOnly, result["Roslyn"]);
        }

        // ── the real NuGet set ──────────────────────────────────────────────────────────────────

        static string NuGetFolder => Path.Combine(RepoRoot, "Unity-MCP-Plugin/Assets/Plugins/NuGet");

        static IEnumerable<string> RealDlls() => Directory.GetFiles(NuGetFolder, "*.dll");

        [Fact]
        public void TheReaderReadsWhatSystemReflectionMetadataReads()
        {
            var dlls = RealDlls().ToList();
            Assert.True(dlls.Count >= 40, $"expected the committed NuGet DLLs, found {dlls.Count}");
            foreach (var dll in dlls)
            {
                using var stream = File.OpenRead(dll);
                using var pe = new PEReader(stream);
                var md = pe.GetMetadataReader();
                var expected = md.AssemblyReferences.Select(h => md.GetString(md.GetAssemblyReference(h).Name)).ToList();
                Assert.Equal(expected, AssemblyReferenceReader.TryRead(dll));
            }
        }

        [Fact]
        public void TheReaderSaysNullForWhatIsNoManagedAssembly()
        {
            var path = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(path, new byte[] { 0x4D, 0x5A, 1, 2, 3 });
                Assert.Null(AssemblyReferenceReader.TryRead(path));
                File.WriteAllText(path, "not a dll at all, but long enough to have a header where a PE file has one.......");
                Assert.Null(AssemblyReferenceReader.TryRead(path));
            }
            finally
            {
                File.Delete(path);
            }
            Assert.Null(AssemblyReferenceReader.TryRead(Path.Combine(NuGetFolder, "does-not-exist.dll")));
        }

        [Fact]
        public void OnTheRealNuGetSet_RoslynIsEditorOnlyAndTheRuntimeClosureIsInPlayers()
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(NuGetFolder, ".nuget-installed.json")));
            var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var package in manifest.RootElement.GetProperty("packages").EnumerateObject())
                foreach (var dll in package.Value.GetProperty("dlls").EnumerateArray())
                    owners[Path.GetFileNameWithoutExtension(dll.GetString()!)] = package.Name;
            IEnumerable<string> RefsOf(string name) => AssemblyReferenceReader.TryRead(Path.Combine(NuGetFolder, name + ".dll")) ?? Array.Empty<string>();

            // No .nuspec here (no NuGet cache in the repo): the roots plus their assembly references.
            var roots = NuGetConfig.Packages.Where(p => p.IncludeInBuild).Select(p => p.Id).ToList();
            var result = NuGetBuildInclusion.Classify(owners, NuGetBuildInclusion.PackageClosure(roots, _ => null), RefsOf, Array.Empty<string>(), _ => false);

            foreach (var editorOnly in new[] { "Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp", "System.Reflection.Metadata", "System.Text.Encoding.CodePages" })
                Assert.Equal(BuildInclusion.EditorOnly, result[editorOnly]);
            foreach (var runtime in new[] { "McpPlugin", "McpPlugin.Common", "McpPlugin.Rql", "R3", "System.Text.Json", "System.Text.Encodings.Web",
                                            "Microsoft.AspNetCore.SignalR.Client", "Microsoft.AspNetCore.SignalR.Protocols.Json", "Microsoft.Bcl.AsyncInterfaces",
                                            "System.IO.Pipelines", "Microsoft.Extensions.Logging" })
                Assert.Equal(BuildInclusion.OptIn, result[runtime]);
            foreach (var rql in new[] { "Rql.Contracts", "Rql.Parser", "Rql.Execution" }) // the runtime tools' value layer
                Assert.Equal(BuildInclusion.OptIn, result[rql]);
            // The committed importers (NuGetPluginConfigurator wrote them) carry it: a pin that becomes a runtime package
            // without its .meta files reconfigured goes into every player.
            foreach (var (name, inclusion) in result)
            {
                var meta = File.ReadAllText(Path.Combine(NuGetFolder, name + ".dll.meta"));
                var constrained = meta.Contains("- " + NuGetConfig.PlayerBuildDefineConstraint);
                var anyPlatform = Regex.IsMatch(meta, @"Any:\s+second:\s+enabled: 1");
                Assert.True(constrained == (inclusion == BuildInclusion.OptIn) && anyPlatform == (inclusion == BuildInclusion.OptIn),
                    $"{name}.dll.meta: {inclusion}, constrained={constrained}, anyPlatform={anyPlatform}");
            }
            // Nothing a runtime assembly references is left in the Editor.
            foreach (var name in result.Where(r => r.Value == BuildInclusion.OptIn).Select(r => r.Key))
                foreach (var reference in RefsOf(name).Where(owners.ContainsKey))
                    Assert.Equal(BuildInclusion.OptIn, result[reference]);
        }
    }
}
