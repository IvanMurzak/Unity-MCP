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
    /// Which NuGet DLLs player builds need. Pure: the Unity glue is <see cref="NuGetPluginConfigurator"/>.
    /// </summary>
    static class NuGetBuildInclusion
    {
        /// <summary>
        /// The packages the runtime roots depend on, walked through the .nuspec dependencies. A package whose
        /// dependencies cannot be read (<paramref name="dependenciesOf"/> returns <c>null</c>: its .nupkg is not cached)
        /// adds none; <see cref="Classify"/> follows the assembly references as well, which need no cache.
        /// </summary>
        public static HashSet<string> PackageClosure(IEnumerable<string> roots, Func<string, IEnumerable<string>?> dependenciesOf)
        {
            var closure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>(roots);
            while (pending.Count > 0)
            {
                var id = pending.Pop();
                if (!closure.Add(id))
                    continue;
                foreach (var dependency in dependenciesOf(id) ?? Enumerable.Empty<string>())
                    pending.Push(dependency);
            }
            return closure;
        }

        /// <summary>
        /// The assemblies of <paramref name="ours"/> that <paramref name="start"/> reaches through assembly references
        /// (<paramref name="referencesOf"/>, by assembly name), the start assemblies themselves included when they are ours.
        /// </summary>
        public static HashSet<string> AssemblyClosure(IEnumerable<string> start, Func<string, IEnumerable<string>> referencesOf, ICollection<string> ours)
        {
            var closure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>(start.Where(ours.Contains));
            while (pending.Count > 0)
            {
                var name = pending.Pop();
                if (!closure.Add(name))
                    continue;
                foreach (var reference in referencesOf(name))
                    if (ours.Contains(reference))
                        pending.Push(reference);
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
        /// <param name="providedByUnity">Does Unity give players this assembly without our copy?</param>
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
