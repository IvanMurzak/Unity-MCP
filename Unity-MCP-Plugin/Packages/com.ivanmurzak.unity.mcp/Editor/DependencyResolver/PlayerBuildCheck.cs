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
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// Says in every player build whether it includes Unity-MCP (<see cref="PlayerBuildOptIn"/>), and turns the ways an
    /// excluding build fails into messages that say what to do:
    /// <list type="bullet">
    ///   <item>game code that uses a Unity-MCP type (or System.Text.Json, which only Unity-MCP's NuGet folder gave it)
    ///   without <c>#if UNITY_MCP_RUNTIME</c>: the compiler only reports CS0234/CS0246;</item>
    ///   <item>NuGet DLL importers not configured for this plugin version yet (CI uses the committed .meta files and
    ///   never reconfigures them).</item>
    /// </list>
    /// Lives in the resolver assembly, which compiles even while the plugin's own assemblies are gated off.
    /// </summary>
    [InitializeOnLoad]
    sealed class PlayerBuildCheck : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        const string Tag = "[Unity-MCP]";
        const string Define = PlayerBuildOptIn.Define;

        /// <summary>Names in a compiler error that show the failing code needs Unity-MCP or a DLL only it ships.</summary>
        static readonly string[] OurNames =
        {
            "'com.IvanMurzak", "com.IvanMurzak.Unity.MCP", "com.IvanMurzak.McpPlugin", "'McpPlugin", "'ReflectorNet", "'R3'", "'R3.",
            "'Microsoft.AspNetCore", "'SignalR'", "'Microsoft.Extensions", "'System.Text.Json", "'Json' does not exist in the namespace 'System.Text'",
        };

        static readonly HashSet<string> CompilerErrorCodes = new() { "CS0234", "CS0246", "CS0103", "CS0012", "CS1069" };

        /// <summary>The player build in progress excludes Unity-MCP.</summary>
        static bool excludingBuild;
        static readonly HashSet<string> hintedAssemblies = new(StringComparer.OrdinalIgnoreCase);

        static PlayerBuildCheck()
        {
            CompilationPipeline.assemblyCompilationFinished -= OnAssemblyCompiled;
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
        }

        public int callbackOrder => -1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            var sources = PlayerBuildOptIn.SourcesFor(report);
            var target = report.summary.platform;
            excludingBuild = sources.Count == 0;
            hintedAssemblies.Clear();
            if (!excludingBuild)
            {
                Debug.Log($"{Tag} Unity-MCP is INCLUDED in this {target} player build: {Define} is defined in {string.Join(", ", sources)}.");
                return;
            }
            Debug.Log($"{Tag} Unity-MCP is EXCLUDED from this {target} player build: {Define} is not defined for it. The Editor " +
                      $"keeps it. To ship it in players, enable 'Include in game builds' in Window/AI Game Dev, or add {Define} to the " +
                      "Scripting Define Symbols (Player Settings, a Build Profile or BuildPlayerOptions.extraScriptingDefines).");
            CheckNuGetImporters();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            excludingBuild = false;
            PlayerBuildOptIn.SetBuildExtraDefines(null);
        }

        static void CheckNuGetImporters()
        {
            var stale = new List<string>();
            var needed = new List<string>();
            foreach (var dll in NuGetPluginConfigurator.ClassifyInstalled())
            {
                switch (NuGetPluginConfigurator.Misconfigured(dll.AssetPath, dll.Inclusion))
                {
                    case true: stale.Add(dll.Name); break;
                    case false: needed.Add(dll.Name); break;
                }
            }
            const string reconfigure = "Open the project in the Editor (outside CI: the importers are configured on every domain reload) " +
                                       "or run Tools/AI Game Developer/Dependencies/Force Resolve NuGet DLLs, then commit the changed " +
                                       NuGetConfig.InstallPath + "/*.meta files";
            if (stale.Count > 0)
                Debug.LogWarning($"{Tag} {stale.Count} NuGet DLL(s) of Unity-MCP are not configured for the player opt-in yet and still go into " +
                                 $"this build ({string.Join(", ", stale)}). {reconfigure}.");
            if (needed.Count > 0)
                throw new BuildFailedException($"{Tag} DLLs outside {NuGetConfig.InstallPath} that go into players reference " +
                    $"{string.Join(", ", needed)}, which this build leaves out ({Define} is not defined): Unity fails the build with " +
                    $"\"... is referenced by ... not allowed to be included\". {reconfigure}: they are then kept in every build. Or define {Define}.");
        }

        static void OnAssemblyCompiled(string assemblyPath, CompilerMessage[] messages)
        {
            if (!excludingBuild || !BuildPipeline.isBuildingPlayer)
                return;
            var ours = messages
                .Where(m => m.type == CompilerMessageType.Error
                            && CompilerErrorCodes.Any(code => m.message.Contains("error " + code))
                            && OurNames.Any(name => m.message.Contains(name)))
                .ToList();
            var assembly = Path.GetFileNameWithoutExtension(assemblyPath);
            if (ours.Count == 0 || !hintedAssemblies.Add(assembly))
                return;
            var json = ours.Any(m => m.message.Contains("'Json'") || m.message.Contains("System.Text.Json"))
                ? " System.Text.Json came from Unity-MCP's NuGet folder: code that needs it without Unity-MCP must bring its own copy " +
                  "(Unity 6.6 and newer ship one)."
                : "";
            Debug.LogError($"{Tag} {assembly} uses Unity-MCP ({ours.Count} error(s), first: {ours[0].message}), which this player build " +
                           $"excludes: {Define} is not defined. Either wrap that code in #if {Define} ... #endif, or include Unity-MCP in " +
                           $"player builds ('Include in game builds' in Window/AI Game Dev, or add {Define} to the Scripting Define Symbols).{json}");
        }
    }
}
