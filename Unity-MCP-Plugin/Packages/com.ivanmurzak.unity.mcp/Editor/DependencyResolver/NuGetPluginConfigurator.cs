/*
+------------------------------------------------------------------+
|  Author: Ivan Murzak (https://github.com/IvanMurzak)             |
|  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    |
|  Copyright (c) 2025 Ivan Murzak                                  |
|  Licensed under the Apache License, Version 2.0.                 |
|  See the LICENSE file in the project root for more information.   |
+------------------------------------------------------------------+
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// Configures PluginImporter settings for NuGet DLLs.
    ///
    /// Handles four cases:
    ///   1. Unity provides the DLL + we need it in builds → include in builds, exclude from editor
    ///   2. Unity provides the DLL + editor-only → disable entirely
    ///   3. We provide the DLL + we need it in builds → include everywhere
    ///   4. We provide the DLL + editor-only → editor only
    ///
    /// Case 1: Unity's player and Editor compiles both reference the assembly outside the install
    /// folder (a BCL facade such as System.Memory) and the Editor loads it, so our copy only joins
    /// builds (Exclude Editor) to avoid duplicates in the Editor. A player-only reference is not
    /// enough (issue #725): the Editor compile may have no other provider.
    ///
    /// "Needed in builds" is <see cref="BuildInclusion"/>: what the runtime packages need reaches players only
    /// with the opt-in define <see cref="NuGetConfig.RuntimeOptInDefine"/> (a define constraint on the DLL),
    /// what a DLL outside the install folder needs reaches every player, and the rest (the Roslyn stack of
    /// csharp-exec) stays in the Editor.
    ///
    /// Since #733: DLLs sit FLAT under <see cref="NuGetConfig.InstallPath"/> with the
    /// versioned filename pattern <c>{stem}.{packageVersion}.dll</c>. The package → DLL
    /// owner mapping comes from <see cref="NuGetInstallManifest"/> (we can't infer the
    /// package ID from the on-disk path anymore — every DLL sits in the same folder).
    /// </summary>
    static class NuGetPluginConfigurator
    {
        const string Tag = NuGetConfig.LogTag;

        /// <summary>
        /// Configures PluginImporter for every DLL recorded in the NuGet install manifest.
        /// Called after packages are installed/restored and on every domain reload, which is also what migrates the
        /// importers of a project configured by an earlier plugin version (no define constraint, every transitive
        /// dependency in builds) on its first load.
        /// </summary>
        public static void ConfigureAll()
        {
            var installed = ClassifyInstalled();

            // Batch importer changes so Unity performs a single reimport pass at the end
            // instead of one reimport per DLL (which was dominating editor startup time
            // on projects with many NuGet packages).
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var dll in installed)
                    ConfigureDll(dll);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        /// <summary>An installed DLL: its assembly name, asset path, build inclusion and whether Unity provides it.</summary>
        internal readonly struct InstalledDll
        {
            public readonly string Name, AssetPath;
            public readonly BuildInclusion Inclusion;
            public readonly bool UnityProvides;

            public InstalledDll(string name, string assetPath, BuildInclusion inclusion, bool unityProvides)
            {
                Name = name;
                AssetPath = assetPath;
                Inclusion = inclusion;
                UnityProvides = unityProvides;
            }
        }

        /// <summary>
        /// Every DLL of the install manifest that is on disk, classified by <see cref="NuGetBuildInclusion.Classify"/>
        /// over the runtime roots of <see cref="NuGetConfig.Packages"/>, the cached .nuspec files, the DLLs' own assembly
        /// references and the references of the DLLs outside the install folder that go into player builds.
        /// </summary>
        internal static List<InstalledDll> ClassifyInstalled() => ClassifyInstalled(NuGetConfig.InstallPath);

        /// <summary>Test seam: <see cref="ClassifyInstalled()"/> of another install path.</summary>
        internal static List<InstalledDll> ClassifyInstalled(string installPath)
        {
            if (!Directory.Exists(installPath))
                return new List<InstalledDll>();

            var manifest = NuGetInstallManifest.Load(installPath);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (packageId, entry) in manifest.Packages)
            {
                if (NuGetRetiredPackages.IsRetired(packageId))
                    continue; // locked until the next reload: its importer stays disabled
                foreach (var dll in entry.Dlls)
                {
                    // Unity asset path: forward slashes, relative to the project
                    var assetPath = Path.Combine(installPath, dll).Replace('\\', '/');
                    if (!File.Exists(assetPath))
                        continue;
                    var name = NuGetInstallManifest.AssemblyNameOf(dll);
                    paths[name] = assetPath;
                    owners[name] = packageId;
                }
            }
            // Editor exclusion uses the intersection-based Provides (issue #725); build
            // classification below must not: a player-only provider still satisfies players.
            var editorProvided = paths.ToDictionary(p => p.Key, p => UnityAssemblyResolver.Provides(p.Key, p.Value), StringComparer.OrdinalIgnoreCase);

            var references = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> ReferencesOf(string name)
            {
                if (!references.TryGetValue(name, out var list))
                    references[name] = list = paths.TryGetValue(name, out var path)
                        ? AssemblyReferenceReader.TryRead(path) ?? Array.Empty<string>()
                        : Array.Empty<string>();
                return list;
            }

            IEnumerable<string>? DependenciesOf(string packageId)
            {
                if (!manifest.Packages.TryGetValue(packageId, out var entry))
                    return Array.Empty<string>(); // not installed (development-only, skipped): no DLL of it reaches a build
                var package = new NuGetPackage(packageId, entry.Version);
                if (!NuGetCache.IsCached(package))
                    return null;
                try
                {
                    return NuGetExtractor.GetDependencies(NuGetCache.GetCachedPath(package)).Select(d => d.Id).ToList();
                }
                catch (Exception)
                {
                    return null; // a corrupt cache entry: the assembly references still cover the package
                }
            }

            var roots = NuGetConfig.Packages.Where(p => p.IncludeInBuild).Select(p => p.Id);
            var inclusion = NuGetBuildInclusion.Classify(
                owners,
                NuGetBuildInclusion.PackageClosure(roots, DependenciesOf),
                ReferencesOf,
                ForeignPlayerReferences(),
                // Player-provided, not editorProvided: when another package ships a player-only
                // copy of an installed assembly and a player DLL references it, players already
                // have a provider. Passing the Editor intersection here would promote our copy
                // to Always, dropping the opt-in constraint and duplicating it in players.
                UnityAssemblyResolver.ProvidesToPlayers);
            return paths.Select(p => new InstalledDll(p.Key, p.Value, inclusion[p.Key], editorProvided[p.Key])).ToList();
        }

        /// <summary>
        /// The assemblies referenced by the managed DLLs outside <see cref="NuGetConfig.InstallPath"/> (Assets/ and
        /// packages) that go into player builds. A player build fails when one of them is missing ("The Assembly
        /// System.Text.Encodings.Web is referenced by System.Text.Json ... not allowed to be included"), so the NuGet
        /// DLLs they need are not tied to the player opt-in define.
        /// </summary>
        static IEnumerable<string> ForeignPlayerReferences()
        {
            var installRoot = NuGetConfig.InstallPath.TrimEnd('/') + "/";
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var importer in PluginImporter.GetAllImporters())
            {
                var assetPath = importer.assetPath;
                if (!assetPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    || assetPath.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase)
                    || importer.isNativePlugin
                    || !GoesIntoPlayers(importer))
                    continue;
                var referenced = AssemblyReferenceReader.TryRead(FileUtil.GetPhysicalPath(assetPath));
                if (referenced != null)
                    found.UnionWith(referenced);
            }
            return found;
        }

        /// <summary>The player build targets of this Editor's API: every <see cref="BuildTarget"/> that is not obsolete.</summary>
        static readonly BuildTarget[] PlayerTargets = typeof(BuildTarget)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => !field.IsDefined(typeof(ObsoleteAttribute), false))
            .Select(field => (BuildTarget)field.GetValue(null))
            .Where(target => target != BuildTarget.NoTarget)
            .Distinct()
            .ToArray();

        static bool GoesIntoPlayers(PluginImporter importer)
            => importer.GetCompatibleWithAnyPlatform()
                ? PlayerTargets.Any(target => !importer.GetExcludeFromAnyPlatform(target))
                : PlayerTargets.Any(importer.GetCompatibleWithPlatform);

        /// <summary>
        /// Configures a single DLL's PluginImporter settings.
        /// </summary>
        static void ConfigureDll(InstalledDll dll)
        {
            var importer = AssetImporter.GetAtPath(dll.AssetPath) as PluginImporter;
            if (importer == null)
                return;

            var inclusion = dll.Inclusion;
            var unityProvidesIt = dll.UnityProvides;
            var includeInBuild = inclusion != BuildInclusion.EditorOnly;

            bool anyPlatform;
            bool excludeEditor;
            bool editorOnly;

            if (unityProvidesIt && includeInBuild)
            {
                // Unity provides this DLL in the editor, but builds need our copy.
                anyPlatform = true;
                excludeEditor = true;
                editorOnly = false;
            }
            else if (unityProvidesIt)
            {
                // Unity provides it and we don't need it in builds — disable entirely.
                anyPlatform = false;
                excludeEditor = false;
                editorOnly = false;
            }
            else if (includeInBuild)
            {
                // Runtime DLL not provided by Unity: include everywhere.
                anyPlatform = true;
                excludeEditor = false;
                editorOnly = false;
            }
            else
            {
                // Editor-only DLL not provided by Unity.
                anyPlatform = false;
                excludeEditor = false;
                editorOnly = true;
            }

            // Player opt-in (UNITY_MCP_RUNTIME): a DLL that may reach player builds goes into a player only when the
            // developer added the define; the Editor (UNITY_EDITOR) always gets it.
            var expectedConstraints = ExpectedConstraints(inclusion);

            // Check if settings need to change
            var currentAnyPlatform = importer.GetCompatibleWithAnyPlatform();
            var currentEditor = importer.GetCompatibleWithEditor();
            var currentExcludeEditor = importer.GetExcludeEditorFromAnyPlatform();

            // When Any Platform is on, the Editor flag must also track !excludeEditor —
            // otherwise a stale Editor=0 left over from Unity's initial import silently
            // survives (this was the cause of "Unloading broken assembly" on startup).
            var expectedEditor = anyPlatform ? !excludeEditor : editorOnly;
            var needsChange = currentAnyPlatform != anyPlatform
                           || currentExcludeEditor != excludeEditor
                           || currentEditor != expectedEditor
                           || !(importer.DefineConstraints ?? Array.Empty<string>()).SequenceEqual(expectedConstraints);

            if (!needsChange)
                return;

            if (anyPlatform)
            {
                importer.SetCompatibleWithAnyPlatform(true);
                importer.SetExcludeEditorFromAnyPlatform(excludeEditor);
                // Explicitly sync the individual Editor platform flag. Unity's initial import
                // sometimes leaves Editor at enabled=0 even when Any Platform is on without
                // Exclude Editor; without this call, the stale 0 persists in the .meta and
                // Editor-side loading fails (e.g., "Unloading broken assembly ..." for DLLs
                // whose transitive deps are also editor-disabled).
                importer.SetCompatibleWithEditor(!excludeEditor);
            }
            else
            {
                importer.SetCompatibleWithAnyPlatform(false);
                // Clear an Exclude Editor left by an earlier configuration (a Unity-provided DLL that went into builds
                // before the player opt-in made it editor-only): Unity keeps the setting with Any Platform off, the check
                // above reads it, and a stale one would reconfigure and reimport the DLL on every domain reload.
                importer.SetExcludeEditorFromAnyPlatform(false);
                importer.SetCompatibleWithEditor(editorOnly);
            }

            importer.DefineConstraints = expectedConstraints;
            importer.SaveAndReimport();
            Debug.Log($"{Tag} Configured '{dll.Name}': {inclusion}, anyPlatform={anyPlatform}, excludeEditor={excludeEditor}, " +
                      $"editorOnly={editorOnly}, defineConstraints=[{string.Join(", ", expectedConstraints)}]");
        }

        /// <summary>The define constraints of a DLL with this inclusion (both including cases set Any Platform).</summary>
        static string[] ExpectedConstraints(BuildInclusion inclusion)
            => inclusion == BuildInclusion.OptIn ? new[] { NuGetConfig.PlayerBuildDefineConstraint } : Array.Empty<string>();

        /// <summary>How an importer compares with what <see cref="ConfigureDll"/> writes, as far as players are concerned.</summary>
        internal enum ImporterState
        {
            Configured,
            /// <summary>In players without the opt-in define, though it should not be.</summary>
            InPlayersWithoutOptIn,
            /// <summary>Behind the opt-in define or in no player, though a DLL outside the install folder needs it in every build.</summary>
            MissingFromPlayers,
        }

        /// <summary>
        /// Only a project whose importers <see cref="ConfigureAll"/> did not write since the plugin changed is off: CI (it
        /// never reconfigures; the importers come from the committed .meta files) or a build before the first domain reload.
        /// </summary>
        internal static ImporterState StateOf(InstalledDll dll)
        {
            if (!(AssetImporter.GetAtPath(dll.AssetPath) is PluginImporter importer))
                return ImporterState.Configured;
            var inPlayers = importer.GetCompatibleWithAnyPlatform();
            var constrained = (importer.DefineConstraints ?? Array.Empty<string>()).Contains(NuGetConfig.PlayerBuildDefineConstraint);
            if (dll.Inclusion == BuildInclusion.Always)
                return inPlayers && !constrained ? ImporterState.Configured : ImporterState.MissingFromPlayers;
            return constrained || !inPlayers ? ImporterState.Configured : ImporterState.InPlayersWithoutOptIn;
        }

        /// <summary>
        /// Sets the file's <see cref="PluginImporter"/> compatibility to "no
        /// platforms" so Unity unloads the DLL on the next domain reload,
        /// freeing the OS file handle. Used by the legacy-folder migration
        /// and the stale-flat sweep to recover from the case where Unity has
        /// the assembly loaded into the editor AppDomain and the file is
        /// therefore locked. Safe to call on non-DLL files or paths Unity
        /// hasn't imported (no-op).
        /// </summary>
        public static void DisableImporter(string filePath)
        {
            if (!filePath.EndsWith(".dll", System.StringComparison.OrdinalIgnoreCase))
                return;

            // Asset paths use forward slashes and are project-relative;
            // Windows Path APIs may have inserted '\' so normalise here.
            var assetPath = filePath.Replace('\\', '/');

            try
            {
                if (!(AssetImporter.GetAtPath(assetPath) is PluginImporter importer))
                    return;
                if (!importer.GetCompatibleWithAnyPlatform() && !importer.GetCompatibleWithEditor())
                    return; // an earlier pass did

                importer.SetCompatibleWithAnyPlatform(false);
                importer.SetCompatibleWithEditor(false);
                importer.SaveAndReimport();

                Debug.Log($"{Tag} Disabled PluginImporter for locked '{assetPath}'; deletion will be retried after the next domain reload.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{Tag} Could not disable PluginImporter for '{assetPath}': {ex.Message}");
            }
        }

        /// <summary>
        /// Deletes a DLL and its .meta. False = it is locked (the Editor has it loaded): its importer is disabled, so the
        /// next domain reload unloads it and the next pass can delete it.
        /// </summary>
        internal static bool TryDeleteDll(string path, out string? failureMessage)
        {
            failureMessage = null;
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                failureMessage = ex.Message;
                DisableImporter(path);
                return false;
            }
            TryDeleteFile(path + ".meta");
            return true;
        }

        /// <summary>
        /// Best-effort <see cref="File.Delete"/> that swallows missing-file
        /// races and logs a warning on any other failure. Shared between the
        /// migration and per-package install paths so the two surfaces don't
        /// drift on what counts as "best effort".
        /// </summary>
        internal static void TryDeleteFile(string path)
        {
            if (!File.Exists(path))
                return;
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{Tag} Failed to delete '{path}': {ex.Message}");
            }
        }
    }
}
