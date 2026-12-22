/*
+------------------------------------------------------------------+
|  Author: Ivan Murzak (https://github.com/IvanMurzak)             |
|  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    |
|  Copyright (c) 2026 Ivan Murzak                                  |
|  Licensed under the Apache License, Version 2.0.                 |
|  See the LICENSE file in the project root for more information.   |
+------------------------------------------------------------------+
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// Deletes the retired packages the resolver installed itself (the DLL, its .meta and its manifest entry) when a project
    /// updates. A DLL of that name the resolver did not install is never touched: it is the user's, and a warning says what
    /// it breaks.
    /// </summary>
    static class NuGetRetiredPackages
    {
        const string Tag = NuGetConfig.LogTag;
        const string Help = "https://github.com/IvanMurzak/Unity-MCP/blob/main/docs/migration-reflectornet.md";

        /// <summary>Whether the manifest entry is of a retired package (a locked file of it may still be there).</summary>
        internal static bool IsRetired(string id) => NuGetConfig.RetiredPackages.Any(r => IsOf(r, id));

        /// <summary>Deletes what the resolver installed of the retired packages. True = something was deleted.</summary>
        public static bool Remove() => Remove(NuGetConfig.InstallPath, NuGetConfig.RetiredPackages, ownsUntracked: false);

        internal static bool IsDll(string path) => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Whether the DLLs of an install folder without a manifest (some version control setups skip dot files; or it is
        /// damaged) are the resolver's: its own DLL is there too. Ask before anything is installed.
        /// </summary>
        internal static bool OwnsUntracked(string installPath) =>
            NuGetInstallManifest.Load(installPath).Packages.Count == 0 && File.Exists(Path.Combine(installPath, "McpPlugin.dll"));

        /// <summary>
        /// Writes the untracked DLLs that are the resolver's (<see cref="OwnsUntracked"/>) into the manifest, so an Editor that
        /// ends before they are deleted does not make them the user's.
        /// </summary>
        internal static void Claim(string installPath, IReadOnlyList<RetiredPackage> retired)
        {
            var manifest = NuGetInstallManifest.Load(installPath);
            var claimed = retired.Where(r => !manifest.Packages.Keys.Any(id => IsOf(r, id)) && File.Exists(Path.Combine(installPath, r.Dll))).ToList();
            if (claimed.Count == 0)
                return;
            foreach (var package in claimed)
                manifest.Packages[package.Id] = new InstalledPackage("unknown", new[] { package.Dll });
            NuGetInstallManifest.Save(installPath, manifest);
        }

        /// <summary>
        /// Deletes what the resolver installed of <paramref name="retired"/>. True = a file was deleted. One that cannot be
        /// deleted (locked, read-only) keeps its manifest entry, so the next pass tries again; its importer is disabled meanwhile.
        /// </summary>
        internal static bool Remove(string installPath, IReadOnlyList<RetiredPackage> retired, bool ownsUntracked)
        {
            if (!Directory.Exists(installPath))
                return false;

            if (ownsUntracked)
                Claim(installPath, retired);
            var manifest = NuGetInstallManifest.Load(installPath);
            bool deleted = false, changed = false;
            foreach (var package in retired)
            {
                foreach (var (id, entry) in manifest.Packages.Where(e => IsOf(package, e.Key)).Select(e => (e.Key, e.Value)).ToList())
                {
                    // The user may have put the harmless version there meanwhile: theirs.
                    var left = new List<string>();
                    foreach (var dll in entry.Dlls)
                    {
                        var path = Path.Combine(installPath, dll);
                        var there = File.Exists(path);
                        if (there && IsHarmless(package, VersionOf(path))) // the user put the harmless version there meanwhile: theirs
                            continue;
                        if (!NuGetPluginConfigurator.TryDeleteDll(path, out var failure))
                        {
                            left.Add(dll);
                            WarnOnce("Undeletable." + path, $"{path} could not be deleted ({failure}). Unity-MCP does not use {package.Id} any more " +
                                $"({package.Replacement}), and scripts that use its types see every type twice (error CS0433) while it is there. " +
                                "The next domain reload tries again; or close Unity and delete it.");
                        }
                        else if (there)
                        {
                            deleted = true;
                            Debug.Log($"{Tag} Removed {dll}: Unity-MCP does not use it any more ({package.Replacement}).");
                        }
                    }
                    changed |= left.Count < entry.Dlls.Count || left.Count == 0;
                    if (left.Count > 0)
                        manifest.Packages[id] = new InstalledPackage(entry.Version, left);
                    else
                        manifest.Packages.Remove(id);
                }
            }
            if (changed)
            {
                try { NuGetInstallManifest.Save(installPath, manifest); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Debug.LogWarning($"{Tag} Could not write the install manifest: {ex.Message}"); // the next pass finds no file and tries again
                }
            }
            return deleted;
        }

        // The package's entry, or one TryRebuildFromDisk made of a versioned file name ("ReflectorNet.5.1.1.dll").
        static bool IsOf(RetiredPackage package, string id) =>
            string.Equals(id, package.Id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id + ".dll", package.Dll, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Warns, once per Editor session and version of a file, about a retired package that the user installed some other way, and about
        /// a compiled DLL that needs one that is not there (Unity does not load it, and player builds fail).
        /// </summary>
        public static void WarnAboutForeign()
        {
            var manifest = NuGetInstallManifest.Load(NuGetConfig.InstallPath);
            var own = new HashSet<string>(manifest.Packages.Values.SelectMany(e => e.Dlls).Select(dll => NuGetConfig.InstallPath + "/" + dll), StringComparer.OrdinalIgnoreCase);
            var paths = PluginImporter.GetAllImporters().Where(i => IsDll(i.assetPath) && !i.isNativePlugin && (i.GetCompatibleWithAnyPlatform() || i.GetCompatibleWithEditor()))
                .Select(i => i.assetPath).Where(p => !own.Contains(p)).ToList();
            var missing = Missing(paths);
            foreach (var path in paths)
            {
                // Every domain reload comes here: a file is read once while it stays what it is.
                if (FirstTime($"{path}.{missing.Count}.{WrittenAt(path)}") && (ForeignWarning(path, VersionOf) ?? NeedWarning(path, missing, ReferencesOf)) is string warning)
                    Debug.LogWarning($"{Tag} {warning}");
            }
        }

        static void WarnOnce(string about, string warning)
        {
            if (FirstTime(about))
                Debug.LogWarning($"{Tag} {warning}");
        }

        // In this Editor session.
        static bool FirstTime(string about)
        {
            var key = "Unity-MCP.RetiredPackage." + about;
            if (SessionState.GetBool(key, false))
                return false;
            SessionState.SetBool(key, true);
            return true;
        }

        /// <summary>The warning about a DLL the resolver did not install; null when it does no harm.</summary>
        internal static string? ForeignWarning(string path, Func<string, Version?> versionOf)
        {
            var package = NuGetConfig.RetiredPackages.FirstOrDefault(r => string.Equals(Path.GetFileName(path), r.Dll, StringComparison.OrdinalIgnoreCase));
            if (package == null || IsHarmless(package, versionOf(path)))
                return null;
            return $"'{path}' is {package.Id}, which Unity-MCP does not use any more ({package.Replacement}). Unity-MCP did not install this " +
                "copy, so it was left alone, but scripts that use its types see every type twice (error CS0433). " +
                $"Delete it, or update it to {package.HarmlessSince} or newer, which has no types of its own. See {Help}";
        }

        /// <summary>The retired packages of which no DLL is among <paramref name="paths"/>.</summary>
        internal static IReadOnlyList<RetiredPackage> Missing(IEnumerable<string> paths)
        {
            var names = new HashSet<string>(paths.Select(p => Path.GetFileName(p)), StringComparer.OrdinalIgnoreCase);
            return NuGetConfig.RetiredPackages.Where(r => !names.Contains(r.Dll)).ToList();
        }

        /// <summary>The warning about a compiled DLL that references one of the retired packages that are not there; else null.</summary>
        internal static string? NeedWarning(string path, IReadOnlyList<RetiredPackage> missing, Func<string, IReadOnlyList<string>?> referencesOf)
        {
            if (missing.Count == 0 || !(referencesOf(path) is IReadOnlyList<string> references))
                return null;
            var package = missing.FirstOrDefault(r => references.Any(n => string.Equals(n + ".dll", r.Dll, StringComparison.OrdinalIgnoreCase)));
            return package == null ? null
                : $"'{path}' was compiled against {package.Id}, which Unity-MCP does not install any more ({package.Replacement}), so Unity may " +
                  $"not load it and player builds that include it fail. Rebuild it against McpPlugin, or add {package.Dll} {package.HarmlessSince} from NuGet, " +
                  $"which forwards to McpPlugin, under Assets outside {NuGetConfig.InstallPath}. See {Help}";
        }

        static bool IsHarmless(RetiredPackage package, Version? version) => version != null && version >= package.HarmlessSince;

        static string PhysicalPath(string path) => Path.GetFullPath(FileUtil.GetPhysicalPath(path));

        static long WrittenAt(string path)
        {
            try { return File.GetLastWriteTimeUtc(PhysicalPath(path)).Ticks; }
            catch (Exception) { return 0; } // an odd path
        }

        static IReadOnlyList<string>? ReferencesOf(string path)
        {
            try { return AssemblyReferenceReader.TryRead(PhysicalPath(path)); }
            catch (Exception) { return null; } // an odd path
        }

        static Version? VersionOf(string path)
        {
            try { return AssemblyName.GetAssemblyName(PhysicalPath(path)).Version; }
            catch (Exception) { return null; } // not a managed DLL, or not on disk
        }
    }
}
