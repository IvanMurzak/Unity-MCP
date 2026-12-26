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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// Detects assemblies that Unity already provides (built-in BCL, engine modules, other packages).
    /// Based on NuGetForUnity's UnityPreImportedLibraryResolver, with the Editor compile as a
    /// second witness (issue #725):
    ///   1. Get all player and Editor assembly references via CompilationPipeline
    ///   2. Skip references that resolve from our NuGet install folder (those are our own duplicates)
    ///   3. Result = names referenced outside the install folder by BOTH compiles — a player-only
    ///      reference (another package's player-only plugin, the player profile's BCL extensions)
    ///      is not wired into the Editor compile, so excluding our copy from the Editor on its
    ///      strength leaves the Editor with no provider and locks the project in Safe Mode.
    ///
    /// The player references alone are kept as a second, wider set
    /// (<see cref="GetPlayerProvidedAssemblies"/>): build classification must still see a
    /// player-only provider, or it promotes our copy to every player build as a duplicate.
    /// The intersection decides Editor exclusion; the player set decides build inclusion.
    ///
    /// This prevents conflicts like CS1705 (version mismatch) and "multiple assemblies" errors
    /// without bricking the Editor compile.
    /// </summary>
    static class UnityAssemblyResolver
    {
        static HashSet<string>? cachedUnityAssemblies;
        static HashSet<string>? cachedPlayerAssemblies;

        // CoreCLR editors (Unity 7+) report ".NET ..."; Mono reports "Mono ...".
        static readonly bool isCoreClrEditor = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription
            .StartsWith(".NET", System.StringComparison.Ordinal);

        /// <summary>
        /// True when <paramref name="assemblyName"/> can actually be loaded by the EDITOR runtime from somewhere
        /// other than our NuGet install folder.
        ///
        /// <para>On Mono editors this always returns true: whether the Editor <em>compile</em> resolves
        /// the name without us is already decided by the player/Editor reference intersection in
        /// <see cref="GetUnityProvidedAssemblies"/>. On CoreCLR editors (Unity 7+, where
        /// <c>RuntimeInformation.FrameworkDescription</c> starts with ".NET") the player-profile BCLExtensions
        /// (<c>Editor/Data/BCLExtensions/runtime/netstandard2.1/*.dll</c>) that satisfy the player reference check
        /// are not part of the editor's load context. Marking our copy "Exclude Editor" then leaves the editor
        /// without the assembly at all: <c>Microsoft.Bcl.AsyncInterfaces, Version=8.0.0.0</c> (required by R3)
        /// threw <c>FileNotFoundException</c> while constructing <c>McpPlugin</c> on Unity 7000.0.0a7.</para>
        ///
        /// <para>The probe asks for at least the assembly version of the DLL at <paramref name="dllPath"/>: a
        /// lower-versioned runtime copy cannot satisfy references compiled against ours.</para>
        /// </summary>
        static bool IsResolvableInEditorRuntime(string assemblyName, string dllPath)
        {
            if (!isCoreClrEditor)
                return true; // Mono: original behaviour

            try
            {
                var requested = new System.Reflection.AssemblyName(assemblyName);
                if (File.Exists(dllPath))
                {
                    try { requested.Version = System.Reflection.AssemblyName.GetAssemblyName(Path.GetFullPath(dllPath)).Version; }
                    catch { /* unreadable metadata: fall back to a name-only probe */ }
                }

                var location = System.Reflection.Assembly.Load(requested).Location;
                if (string.IsNullOrEmpty(location))
                    return true; // in-memory / platform assembly without a path: provided by the runtime

                return !IsUnderInstallRoot(location, GetInstallRootPrefix());
            }
            catch
            {
                return false; // not loadable in the editor runtime: our copy must stay enabled for the Editor
            }
        }

        /// <summary>
        /// Does Unity provide <paramref name="assemblyName"/> so that our copy at <paramref name="dllPath"/> can leave the
        /// Editor? A player-profile reference alone is not enough: an Editor compile must actually
        /// reference the name outside the install folder (issue #725), and on CoreCLR editors
        /// (Unity 7+) the editor runtime must be able to load it too.
        /// </summary>
        public static bool Provides(string assemblyName, string dllPath)
            => IsAlreadyImported(assemblyName) && IsResolvableInEditorRuntime(assemblyName, dllPath);

        /// <summary>
        /// Is <paramref name="assemblyName"/> already provided to player builds — referenced by a
        /// player compile from outside the install folder, a player-only copy included? This is the
        /// predicate build classification needs (<c>NuGetBuildInclusion.Classify</c>), and it is
        /// deliberately not <see cref="Provides"/>: a player-only provider cannot take our copy out
        /// of the Editor, but players already have the assembly, so classifying our copy as needed
        /// in every build would ship a duplicate.
        /// </summary>
        public static bool ProvidesToPlayers(string assemblyName)
            => GetPlayerProvidedAssemblies().Contains(assemblyName);

        /// <summary>
        /// Returns true if the given assembly name is already provided by Unity
        /// (either as a BCL assembly or from another installed package).
        /// </summary>
        static bool IsAlreadyImported(string assemblyName)
        {
            return GetUnityProvidedAssemblies().Contains(assemblyName);
        }

        /// <summary>
        /// Invalidates the cached set of Unity-provided assemblies.
        /// Call this after installing or removing packages.
        /// </summary>
        public static void InvalidateCache()
        {
            cachedUnityAssemblies = null;
            cachedPlayerAssemblies = null;
        }

        /// <summary>
        /// Gets the set of assembly names Unity effectively provides to the Editor (the
        /// player/Editor intersection, issue #725).
        /// Caches the result for performance (invalidated between domain reloads).
        /// </summary>
        public static IReadOnlyCollection<string> GetUnityProvidedAssemblies()
        {
            EnsureProvidedAssembliesCached();
            return cachedUnityAssemblies!;
        }

        /// <summary>
        /// Gets the wider set of assembly names provided to player builds (player references
        /// outside the install folder, player-only copies included), for build classification.
        /// </summary>
        public static IReadOnlyCollection<string> GetPlayerProvidedAssemblies()
        {
            EnsureProvidedAssembliesCached();
            return cachedPlayerAssemblies!;
        }

        static void EnsureProvidedAssembliesCached()
        {
            if (cachedUnityAssemblies != null && cachedPlayerAssemblies != null)
                return;

            // Get all assemblies referenced by player builds (includes BCL, engine, other packages)
            var playerAssemblies = CompiledAssemblies(AssembliesType.PlayerWithoutTestAssemblies);
            // A project with no code of its own compiles nothing into players without the player opt-in: an empty set would
            // enable our copies of what Unity provides, and reconfigure them again with the first script or the opt-in.
            // The Editor's compile of the same assemblies references the same BCL.
            if (playerAssemblies.Length == 0)
                playerAssemblies = CompiledAssemblies(AssembliesType.Editor);

            // Every assembly the Editor compiles, Editor-only ones included: a reference from any
            // of them proves the Editor compile resolves that name without our installed copy.
            var editorAssemblies = CompilationPipeline.GetAssemblies(AssembliesType.Editor);

            // Canonicalize the install root to an absolute path once. `assembly.allReferences`
            // paths are typically absolute, while NuGetConfig.InstallPath is project-relative,
            // so a plain StartsWith comparison would never match for our own NuGet DLLs —
            // we'd incorrectly record them as Unity-provided and later disable them.
            // Only the player/Editor intersection counts as provided to the Editor (issue #725): a
            // name a player assembly references from outside the install folder, but no Editor
            // compile does, is not actually available to the Editor, and excluding our copy for it
            // bricks the Editor compile into Safe Mode. The player references alone stay available
            // for build classification, where a player-only provider must still count: players
            // already have that assembly, and promoting our copy to every build duplicates it.
            var installRootPrefix = GetInstallRootPrefix();
            var playerReferences = playerAssemblies.SelectMany(a => a.allReferences).ToArray();
            var unityProvided = NuGetBuildInclusion.EffectiveProvidedAssemblies(
                playerReferences,
                editorAssemblies.SelectMany(a => a.allReferences),
                installRootPrefix);
            var playerProvided = NuGetBuildInclusion.PlayerProvidedAssemblies(
                playerReferences,
                installRootPrefix);

            // Hard-coded additions (following NuGetForUnity's pattern), to both sets: these names
            // are provided to players and to the Editor alike, as they were before the split.
            var compatLevel = PlayerSettings.GetApiCompatibilityLevel(
                UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(
                    EditorUserBuildSettings.selectedBuildTargetGroup));

            if (compatLevel == ApiCompatibilityLevel.NET_Standard_2_0)
            {
                unityProvided.Add("NETStandard.Library");
                unityProvided.Add("Microsoft.NETCore.Platforms");
                playerProvided.Add("NETStandard.Library");
                playerProvided.Add("Microsoft.NETCore.Platforms");
            }
            unityProvided.Add("Microsoft.CSharp");
            playerProvided.Add("Microsoft.CSharp");

            cachedUnityAssemblies = unityProvided;
            cachedPlayerAssemblies = playerProvided;
        }

        /// <summary>The compiled assemblies that are not Editor-only.</summary>
        static Assembly[] CompiledAssemblies(AssembliesType type)
            => CompilationPipeline.GetAssemblies(type).Where(a => (a.flags & AssemblyFlags.EditorAssembly) == 0).ToArray();

        /// <summary>
        /// Absolute NuGet install root, forward-slashed, with a trailing '/' so sibling folders don't match.
        /// </summary>
        static string GetInstallRootPrefix()
        {
            var root = Path.GetFullPath(NuGetConfig.InstallPath).Replace('\\', '/');
            return root.EndsWith("/") ? root : root + "/";
        }

        static bool IsUnderInstallRoot(string path, string installRootPrefix)
            => Path.GetFullPath(path).Replace('\\', '/')
                .StartsWith(installRootPrefix, System.StringComparison.OrdinalIgnoreCase);

    }
}
