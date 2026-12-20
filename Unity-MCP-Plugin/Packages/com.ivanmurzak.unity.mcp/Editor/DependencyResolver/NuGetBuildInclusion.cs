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
using System.Linq;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>How a DLL of the NuGet install folder may reach player builds.</summary>
    enum BuildInclusion
    {
        /// <summary>Editor only: no runtime assembly needs it.</summary>
        EditorOnly,
        /// <summary>In player builds only with the opt-in define (<see cref="NuGetConfig.PlayerBuildDefineConstraint"/>).</summary>
        OptIn,
        /// <summary>
        /// In every player build: a DLL outside the install folder that goes into players needs it (a user's own
        /// System.Text.Json needs our System.Text.Encodings.Web), and Unity fails such a build when it is missing.
        /// </summary>
        Always,
    }

    /// <summary>
    /// Which NuGet DLLs player builds need, and which assemblies Unity already provides to the
    /// Editor. Pure: the Unity glue is <see cref="NuGetPluginConfigurator"/> and
    /// <c>UnityAssemblyResolver</c>.
    /// </summary>
    static class NuGetBuildInclusion
    {
        /// <summary>
        /// The assembly names Unity effectively provides: referenced from outside the NuGet install
        /// folder by BOTH a player compile (<paramref name="playerReferences"/>) and an Editor
        /// compile (<paramref name="editorReferences"/>), each a set of reference paths.
        ///
        /// <para>A player reference alone does not prove the Editor can compile against that copy
        /// (issue #725): on Unity 6 a player assembly can reference e.g. System.Text.Json from
        /// another package's player-only plugin folder or from the player profile's BCL extensions,
        /// while no Editor compile is wired to it. Treating the name as provided then excludes our
        /// installed copy from the Editor, the Editor compile loses its only provider, and the
        /// project locks into Safe Mode where the resolver never runs to undo it. The intersection
        /// is the set the Editor compile demonstrably resolves without us, so only those copies may
        /// leave the Editor. With no Editor references at all nothing is provided: keeping our
        /// copies Editor-enabled can be reconfigured on the next domain reload, a lockout cannot.</para>
        /// </summary>
        /// <param name="installRootPrefix">Absolute NuGet install root, forward-slashed, with a
        /// trailing '/' so sibling folders do not match.</param>
        public static HashSet<string> EffectiveProvidedAssemblies(
            IEnumerable<string> playerReferences,
            IEnumerable<string> editorReferences,
            string installRootPrefix)
        {
            var provided = OutsideInstallRoot(playerReferences, installRootPrefix);
            provided.IntersectWith(OutsideInstallRoot(editorReferences, installRootPrefix));
            return provided;
        }

        static HashSet<string> OutsideInstallRoot(IEnumerable<string> references, string installRootPrefix)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var reference in references)
            {
                if (string.IsNullOrEmpty(reference))
                    continue;
                // Reference paths are typically absolute; canonicalize before the prefix check so
                // our own NuGet DLLs are never recorded as provided by someone else.
                var path = System.IO.Path.GetFullPath(reference).Replace('\\', '/');
                if (path.StartsWith(installRootPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                var name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!string.IsNullOrEmpty(name))
                    names.Add(name);
            }
            return names;
        }

        /// <summary>
        /// The packages the runtime roots depend on, walked through the .nuspec dependencies. A package whose
        /// dependencies cannot be read (<paramref name="dependenciesOf"/> returns <c>null</c>: its .nupkg is not cached)
        /// adds none; <see cref="Classify"/> follows the assembly references as well, which need no cache.
        /// </summary>
        public static HashSet<string> PackageClosure(IEnumerable<string> roots, Func<string, IEnumerable<string>?> dependenciesOf)
            => Closure(roots, id => dependenciesOf(id) ?? Enumerable.Empty<string>());

        /// <summary>
        /// The assemblies of <paramref name="ours"/> that <paramref name="start"/> reaches through assembly references
        /// (<paramref name="referencesOf"/>, by assembly name), the start assemblies themselves included when they are ours.
        /// </summary>
        public static HashSet<string> AssemblyClosure(IEnumerable<string> start, Func<string, IEnumerable<string>> referencesOf, ICollection<string> ours)
            => Closure(start.Where(ours.Contains), name => referencesOf(name).Where(ours.Contains));

        static HashSet<string> Closure(IEnumerable<string> start, Func<string, IEnumerable<string>> next)
        {
            var closure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>(start);
            while (pending.Count > 0)
            {
                var item = pending.Pop();
                if (!closure.Add(item))
                    continue;
                foreach (var following in next(item))
                    pending.Push(following);
            }
            return closure;
        }

        /// <summary>
        /// The inclusion of every installed assembly (keyed by assembly name). An assembly a runtime package ships, or
        /// that one of those references, may reach players (<see cref="BuildInclusion.OptIn"/>): the assembly references
        /// are followed too, so a dependency a .nuspec does not declare is never missing in a player. An assembly a DLL
        /// outside the install folder needs is in every build (<see cref="BuildInclusion.Always"/>), unless Unity
        /// provides it to players itself. Everything else stays in the Editor (the Roslyn compiler stack of
        /// <c>csharp-exec</c>: Microsoft.CodeAnalysis, System.Reflection.Metadata, ...).
        /// </summary>
        /// <param name="owners">Installed assembly name → its package id.</param>
        /// <param name="runtimePackages">The runtime package closure (<see cref="PackageClosure"/>).</param>
        /// <param name="referencesOf">Assembly references of an installed assembly, by assembly name.</param>
        /// <param name="foreignReferences">The assembly names referenced by DLLs outside the install folder that go
        /// into player builds.</param>
        /// <param name="providedByUnity">Does Unity provide this assembly (<c>UnityAssemblyResolver.Provides</c>: referenced outside the install folder by both the
        /// player and the Editor compiles, and loadable by the Editor runtime)? Such an assembly is not forced into
        /// every build for a foreign DLL: Unity's own copy satisfies it.</param>
        public static Dictionary<string, BuildInclusion> Classify(
            IReadOnlyDictionary<string, string> owners,
            ICollection<string> runtimePackages,
            Func<string, IEnumerable<string>> referencesOf,
            IEnumerable<string> foreignReferences,
            Func<string, bool> providedByUnity)
        {
            var ours = new HashSet<string>(owners.Keys, StringComparer.OrdinalIgnoreCase);
            var runtime = AssemblyClosure(owners.Where(o => runtimePackages.Contains(o.Value)).Select(o => o.Key), referencesOf, ours);
            var needed = new HashSet<string>(ours.Where(name => !providedByUnity(name)), StringComparer.OrdinalIgnoreCase);
            var always = AssemblyClosure(foreignReferences, referencesOf, needed);
            return owners.Keys.ToDictionary(
                name => name,
                name => always.Contains(name) ? BuildInclusion.Always
                    : runtime.Contains(name) ? BuildInclusion.OptIn
                    : BuildInclusion.EditorOnly,
                StringComparer.OrdinalIgnoreCase);
        }
    }
}
