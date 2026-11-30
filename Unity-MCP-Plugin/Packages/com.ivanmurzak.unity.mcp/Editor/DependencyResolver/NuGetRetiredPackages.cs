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

        /// <summary>Whether a retired package this resolver installed is still there.</summary>
        internal static bool AnyInstalled(string installPath, IReadOnlyList<RetiredPackage> retired)
        {
            var manifest = NuGetInstallManifest.Load(installPath);
            return retired.Any(r => manifest.Packages.Any(e => IsOf(r, e.Key, e.Value)));
        }

        /// <summary>Whether the manifest entry is of a retired package (a locked file of it may still be there).</summary>
        internal static bool IsRetired(string id, InstalledPackage entry) => NuGetConfig.RetiredPackages.Any(r => IsOf(r, id, entry));

        /// <summary>Deletes what the resolver installed of the retired packages. True = something was deleted.</summary>
        public static bool Remove() => Remove(NuGetConfig.InstallPath, NuGetConfig.RetiredPackages, ownsUntracked: false);

        /// <summary>
        /// Whether the DLLs of an install folder without a manifest (some version control setups skip dot files; or it is
        /// damaged) are the resolver's: its own DLL is there too. Ask before anything is installed.
        /// </summary>
        internal static bool OwnsUntracked(string installPath) =>
            NuGetInstallManifest.Load(installPath).Packages.Count == 0 && File.Exists(Path.Combine(installPath, "McpPlugin.dll"));

        /// <summary>
        /// Deletes what the resolver installed of <paramref name="retired"/>. True = something was deleted. A file that cannot
        /// be deleted (locked) keeps its manifest entry, so the next pass tries again; its importer is disabled meanwhile.
        /// </summary>
        internal static bool Remove(string installPath, IReadOnlyList<RetiredPackage> retired, bool ownsUntracked)
        {
            if (!Directory.Exists(installPath))
                return false;

            var manifest = NuGetInstallManifest.Load(installPath);
            var changed = false;
            foreach (var package in retired)
            {
                foreach (var (id, entry) in manifest.Packages.Where(e => IsOf(package, e.Key, e.Value)).Select(e => (e.Key, e.Value)).ToList())
                {
                    var left = entry.Dlls.Where(dll => !NuGetPluginConfigurator.TryDeleteDll(Path.Combine(installPath, dll), out _)).ToList();
                    if (left.Count > 0)
                    {
                        changed |= left.Count < entry.Dlls.Count;
                        manifest.Packages[id] = new InstalledPackage(entry.Version, left);
                        continue;
                    }
                    changed = true;
                    manifest.Packages.Remove(id);
                    Debug.Log($"{Tag} Removed {package.Id} {entry.Version}: Unity-MCP does not use it any more ({package.Replacement}).");
                }
                var untracked = Path.Combine(installPath, package.Dll);
                if (ownsUntracked && File.Exists(untracked) && !(VersionOf(untracked) is Version version && version >= package.HarmlessSince)
                    && NuGetPluginConfigurator.TryDeleteDll(untracked, out _))
                {
                    changed = true;
                    Debug.Log($"{Tag} Removed {package.Dll}: Unity-MCP does not use it any more ({package.Replacement}).");
                }
            }
            if (changed)
                NuGetInstallManifest.Save(installPath, manifest);
            return changed;
        }

        // The package's entry, or one TryRebuildFromDisk made of a versioned file name ("ReflectorNet.5.1.1.dll").
        static bool IsOf(RetiredPackage package, string id, InstalledPackage entry) =>
            string.Equals(id, package.Id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(id + ".dll", package.Dll, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Warns, once per Editor session and file, about a retired package that the user installed some other way, and about
        /// a compiled DLL that needs one that is not there (Unity does not load it, and player builds fail).
        /// </summary>
        public static void WarnAboutForeign()
        {
            var manifest = NuGetInstallManifest.Load(NuGetConfig.InstallPath);
            var own = new HashSet<string>(manifest.Packages.Values.SelectMany(e => e.Dlls).Select(dll => NuGetConfig.InstallPath + "/" + dll), StringComparer.OrdinalIgnoreCase);
            var paths = PluginImporter.GetAllImporters().Where(i => !i.isNativePlugin).Select(i => i.assetPath).Where(p => !own.Contains(p)).ToList();
            foreach (var path in paths)
            {
                if (!((ForeignWarning(path, VersionOf) ?? NeedWarning(path, paths, p => AssemblyReferenceReader.TryRead(PhysicalPath(p)))) is string warning))
                    continue;
                var key = "Unity-MCP.RetiredPackage." + path;
                if (SessionState.GetBool(key, false))
                    continue;
                SessionState.SetBool(key, true);
                Debug.LogWarning($"{Tag} {warning}");
            }
        }

        /// <summary>The warning about a DLL the resolver did not install; null when it does no harm.</summary>
        internal static string? ForeignWarning(string path, Func<string, Version?> versionOf)
        {
            var package = NuGetConfig.RetiredPackages.FirstOrDefault(r => string.Equals(Path.GetFileName(path), r.Dll, StringComparison.OrdinalIgnoreCase));
            if (package == null || versionOf(path) is Version version && version >= package.HarmlessSince)
                return null;
            return $"'{path}' is {package.Id}, which Unity-MCP does not use any more ({package.Replacement}). Unity-MCP did not install this " +
                "copy, so it was left alone, but scripts that use its types see every type twice (error CS0433). " +
                $"Delete it, or update it to {package.HarmlessSince} or newer, which has no types of its own.";
        }

        /// <summary>The warning about a compiled DLL that references a retired package that is not among <paramref name="paths"/>; else null.</summary>
        internal static string? NeedWarning(string path, IReadOnlyCollection<string> paths, Func<string, IReadOnlyList<string>?> referencesOf)
        {
            bool Is(string p, RetiredPackage r) => string.Equals(Path.GetFileName(p), r.Dll, StringComparison.OrdinalIgnoreCase);
            var missing = NuGetConfig.RetiredPackages.Where(r => !paths.Any(p => Is(p, r))).ToList();
            if (missing.Count == 0 || !(referencesOf(path) is IReadOnlyList<string> references))
                return null;
            var package = missing.FirstOrDefault(r => references.Any(n => string.Equals(n + ".dll", r.Dll, StringComparison.OrdinalIgnoreCase)));
            return package == null ? null
                : $"'{path}' was compiled against {package.Id}, which Unity-MCP does not install any more ({package.Replacement}), so Unity does " +
                  $"not load it and player builds fail. Rebuild it against McpPlugin, or add {package.Dll} {package.HarmlessSince} from NuGet, " +
                  "which forwards to McpPlugin. See https://github.com/IvanMurzak/Unity-MCP/blob/main/docs/migration-reflectornet.md";
        }

        static string PhysicalPath(string path) => Path.GetFullPath(FileUtil.GetPhysicalPath(path));

        static Version? VersionOf(string path)
        {
            try { return AssemblyName.GetAssemblyName(PhysicalPath(path)).Version; }
            catch (Exception) { return null; } // not a managed DLL, or not on disk
        }
    }
}
