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
    /// Case 1 is critical: assemblies like System.Diagnostics.DiagnosticSource are
    /// available in the Unity Editor but NOT included in player builds automatically.
    /// Our NuGet copy must be included in builds while excluded from editor to avoid duplicates.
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
                    ConfigureDll(dll.AssetPath, dll.Inclusion);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        /// <summary>Every DLL of the install manifest that is on disk, with its asset path and build inclusion.</summary>
        internal static List<(string Name, string AssetPath, BuildInclusion Inclusion)> ClassifyInstalled()
        {
            var result = new List<(string, string, BuildInclusion)>();
            if (!Directory.Exists(NuGetConfig.InstallPath))
                return result;

            var manifest = NuGetInstallManifest.Load(NuGetConfig.InstallPath);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (packageId, entry) in manifest.Packages)
            {
                foreach (var dll in entry.Dlls)
                {
                    // Unity asset path: forward slashes, relative to the project
                    var assetPath = Path.Combine(NuGetConfig.InstallPath, dll).Replace('\\', '/');
                    if (!File.Exists(assetPath))
                        continue;
                    var name = AssemblyNameOf(assetPath);
                    paths[name] = assetPath;
                    owners[name] = packageId;
                }
            }

            var inclusion = Classify(manifest, paths, owners);
            foreach (var (name, assetPath) in paths)
                result.Add((name, assetPath, inclusion[name]));
            return result;
        }

        /// <summary>
        /// <see cref="NuGetBuildInclusion.Classify"/> over the runtime roots of <see cref="NuGetConfig.Packages"/>, the
        /// cached .nuspec files, the DLLs' own assembly references and the references of the DLLs outside the install
        /// folder that go into player builds.
        /// </summary>
        static Dictionary<string, BuildInclusion> Classify(InstallManifest manifest, Dictionary<string, string> paths, Dictionary<string, string> owners)
        {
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
            return NuGetBuildInclusion.Classify(
                owners,
                NuGetBuildInclusion.PackageClosure(roots, DependenciesOf),
                ReferencesOf,
                ForeignPlayerReferences(),
                name => paths.TryGetValue(name, out var path) && UnityProvides(name, path));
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
                if (importer.isNativePlugin
                    || !assetPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    || assetPath.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase)
                    || !GoesIntoPlayers(importer))
                    continue;
                var referenced = AssemblyReferenceReader.TryRead(FileUtil.GetPhysicalPath(assetPath));
                if (referenced != null)
                    found.UnionWith(referenced);
            }
            return found;
        }

        static readonly BuildTarget[] PlayerTargets =
        {
            BuildTarget.StandaloneWindows64, BuildTarget.StandaloneWindows, BuildTarget.StandaloneOSX, BuildTarget.StandaloneLinux64,
            BuildTarget.Android, BuildTarget.iOS, BuildTarget.WebGL, BuildTarget.tvOS, BuildTarget.WSAPlayer,
            BuildTarget.PS4, BuildTarget.PS5, BuildTarget.XboxOne, BuildTarget.Switch,
        };

        static bool GoesIntoPlayers(PluginImporter importer)
            => importer.GetCompatibleWithAnyPlatform() || PlayerTargets.Any(importer.GetCompatibleWithPlatform);

        /// <summary>
        /// The assembly name of an installed DLL. The DLL filename may carry the package version as a tail segment
        /// (e.g. "System.Memory.10.0.3.dll"): strip it so lookups match the assembly's manifest name.
        /// </summary>
        static string AssemblyNameOf(string assetPath)
            => NuGetInstallManifest.TryParseInstalledDllName(Path.GetFileName(assetPath), out var stem, out _) && stem != null
                ? stem
                : Path.GetFileNameWithoutExtension(assetPath);

        // A player-profile reference alone is not enough on CoreCLR editors (Unity 7+): the editor runtime
        // must be able to load it too, otherwise excluding our copy from the Editor breaks it there.
        static bool UnityProvides(string assemblyName, string assetPath)
            => UnityAssemblyResolver.IsAlreadyImported(assemblyName)
               && UnityAssemblyResolver.IsResolvableInEditorRuntime(assemblyName, assetPath);

        /// <summary>
        /// Configures a single DLL's PluginImporter settings.
        /// </summary>
        public static void ConfigureDll(string assetPath, BuildInclusion inclusion)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as PluginImporter;
            if (importer == null)
                return;

            var assemblyName = AssemblyNameOf(assetPath);
            var unityProvidesIt = UnityProvides(assemblyName, assetPath);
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
            var expectedConstraints = ExpectedConstraints(anyPlatform, inclusion);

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
                importer.SetCompatibleWithEditor(editorOnly);
            }

            importer.DefineConstraints = expectedConstraints;
            importer.SaveAndReimport();
            Debug.Log($"{Tag} Configured '{assemblyName}': {inclusion}, anyPlatform={anyPlatform}, excludeEditor={excludeEditor}, " +
                      $"editorOnly={editorOnly}, defineConstraints=[{string.Join(", ", expectedConstraints)}]");
        }

        static string[] ExpectedConstraints(bool anyPlatform, BuildInclusion inclusion)
            => anyPlatform && inclusion == BuildInclusion.OptIn
                ? new[] { NuGetConfig.PlayerBuildDefineConstraint }
                : Array.Empty<string>();

        /// <summary>
        /// Does the importer of a DLL go into players regardless of the opt-in define while it should not
        /// (<c>true</c>), or carry the define while a DLL outside the install folder needs it in every build
        /// (<c>false</c>)? <c>null</c>: it is configured for <paramref name="inclusion"/>. A project only lands here when
        /// <see cref="ConfigureAll"/> did not run since the plugin changed: CI (it never reconfigures; the importers
        /// come from the committed .meta files) or a build started before the first domain reload.
        /// </summary>
        internal static bool? Misconfigured(string assetPath, BuildInclusion inclusion)
        {
            if (!(AssetImporter.GetAtPath(assetPath) is PluginImporter importer) || !importer.GetCompatibleWithAnyPlatform())
                return null;
            var constrained = (importer.DefineConstraints ?? Array.Empty<string>()).Contains(NuGetConfig.PlayerBuildDefineConstraint);
            if (inclusion == BuildInclusion.Always)
                return constrained ? false : (bool?)null;
            return constrained ? (bool?)null : true;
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
