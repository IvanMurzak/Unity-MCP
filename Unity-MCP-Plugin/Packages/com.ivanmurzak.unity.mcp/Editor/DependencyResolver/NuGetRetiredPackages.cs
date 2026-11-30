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
    /// it breaks. Packages of the closure (<c>required</c>) are not retired, whatever the list says.
    /// </summary>
    static class NuGetRetiredPackages
    {
        const string Tag = NuGetConfig.LogTag;

        /// <summary>Whether a retired package this resolver installed is still there.</summary>
        public static bool AnyInstalled() => AnyInstalled(NuGetConfig.InstallPath, NuGetConfig.RetiredPackages, NuGetConfig.Packages.Select(p => p.Id));

        internal static bool AnyInstalled(string installPath, IReadOnlyList<RetiredPackage> retired, IEnumerable<string> required)
        {
            var manifest = NuGetInstallManifest.Load(installPath);
            var keep = new HashSet<string>(required, StringComparer.OrdinalIgnoreCase);
            return retired.Any(r => !keep.Contains(r.Id) && EntriesOf(r, manifest).Any());
        }

        /// <summary>
        /// Deletes what the resolver installed of <paramref name="retired"/>. True = something was deleted. A file that cannot
        /// be deleted (locked) keeps its manifest entry, so the next pass tries again; its importer is disabled meanwhile.
        /// </summary>
        /// <param name="required">The ids of the resolved closure.</param>
        /// <param name="ownsUntracked">
        /// The manifest was missing (some version control setups skip dot files): the DLLs of the install folder, which
        /// is the resolver's alone, are its own then.
        /// </param>
        internal static bool Remove(string installPath, IReadOnlyList<RetiredPackage> retired, ICollection<string> required, bool ownsUntracked)
        {
            if (!Directory.Exists(installPath))
                return false;

            var manifest = NuGetInstallManifest.Load(installPath);
            var keep = new HashSet<string>(required, StringComparer.OrdinalIgnoreCase);
            var changed = false;
            foreach (var package in retired.Where(r => !keep.Contains(r.Id)))
            {
                foreach (var id in EntriesOf(package, manifest).ToList())
                {
                    var entry = manifest.Packages[id];
                    var left = entry.Dlls.Where(dll => !Delete(Path.Combine(installPath, dll))).ToList();
                    if (left.Count == 0)
                        manifest.Packages.Remove(id);
                    changed |= left.Count < entry.Dlls.Count || left.Count == 0;
                    if (left.Count == 0)
                        Debug.Log($"{Tag} Removed {package.Id} {entry.Version}: Unity-MCP does not use it any more ({package.Replacement}).");
                }
                var untracked = Path.Combine(installPath, package.Dll);
                if (ownsUntracked && File.Exists(untracked) && Delete(untracked))
                {
                    changed = true;
                    Debug.Log($"{Tag} Removed {package.Dll}: Unity-MCP does not use it any more ({package.Replacement}).");
                }
            }
            if (changed)
                NuGetInstallManifest.Save(installPath, manifest);
            return changed;
        }

        // The package's entry, and one TryRebuildFromDisk made of a versioned file name ("ReflectorNet.5.1.1.dll").
        static IEnumerable<string> EntriesOf(RetiredPackage package, InstallManifest manifest) =>
            manifest.Packages.Where(e => string.Equals(e.Key, package.Id, StringComparison.OrdinalIgnoreCase)
                || e.Value.Dlls.Count > 0 && e.Value.Dlls.All(dll => string.Equals(NuGetInstallManifest.AssemblyNameOf(dll) + ".dll", package.Dll, StringComparison.OrdinalIgnoreCase)))
                .Select(e => e.Key);

        static bool Delete(string path)
        {
            NuGetPluginConfigurator.TryDeleteFile(path);
            if (File.Exists(path))
            {
                NuGetPluginConfigurator.DisableImporter(path);
                return false;
            }
            NuGetPluginConfigurator.TryDeleteFile(path + ".meta");
            return true;
        }

        /// <summary>Warns, once per Editor session and file, about a retired package that the user installed some other way.</summary>
        public static void WarnAboutForeign()
        {
            var manifest = NuGetInstallManifest.Load(NuGetConfig.InstallPath);
            var own = new HashSet<string>(manifest.Packages.Values.SelectMany(e => e.Dlls).Select(dll => NuGetConfig.InstallPath + "/" + dll), StringComparer.OrdinalIgnoreCase);
            foreach (var importer in PluginImporter.GetAllImporters())
            {
                var path = importer.assetPath;
                if (importer.isNativePlugin || own.Contains(path) || !(ForeignWarning(path, VersionOf) is string warning))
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

        static Version? VersionOf(string path)
        {
            try { return AssemblyName.GetAssemblyName(path).Version; }
            catch (Exception) { return null; } // not a managed DLL, or not on disk
        }
    }
}
