/*
+------------------------------------------------------------------+
| Author: Ivan Murzak (https://github.com/IvanMurzak)                 |
| Repository: https://github.com/IvanMurzak/Unity-MCP                 |
| Copyright (c) 2026 Ivan Murzak. Licensed under Apache-2.0.         |
+------------------------------------------------------------------+
*/
#nullable enable
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace UnityMcp.PlayerBuild.Tests
{
    /// <summary>
    /// A player holds Unity-MCP and its NuGet DLLs only when it is built with UNITY_MCP_RUNTIME. CI runs these tests in
    /// a player built with it and in one built without it, so each expectation is also the other one's control.
    /// </summary>
    [UnityPlatform(exclude = new[] { RuntimePlatform.LinuxEditor, RuntimePlatform.OSXEditor, RuntimePlatform.WindowsEditor })]
    public sealed class PlayerBuildContentTests
    {
        /// <summary>Assemblies that only Unity-MCP brings into the test projects.</summary>
        static readonly string[] OursPrefixes =
        {
            "com.IvanMurzak.", "McpPlugin", "Rql.", "R3.", "Microsoft.AspNetCore.", "Microsoft.Extensions.",
            "Microsoft.Bcl.TimeProvider.",
#if !UNITY_7000_0_OR_NEWER // part of the .NET runtime in a CoreCLR player
            "System.IO.Pipelines.", "System.Threading.Channels.",
#endif
#if !UNITY_6000_6_OR_NEWER // newer editors have their own copies
            "System.Text.Json.", "Microsoft.Bcl.AsyncInterfaces.",
#endif
        };

        /// <summary>One assembly of each kind: the plugin's own, and the direct and transitive NuGet DLLs.</summary>
        static readonly string[] Required =
        {
            "com.IvanMurzak.Unity.MCP.Runtime.dll", "McpPlugin.dll", "McpPlugin.Common.dll", "McpPlugin.Rql.dll", "Rql.Execution.dll", "R3.dll",
            "Microsoft.AspNetCore.SignalR.Client.dll", "Microsoft.Extensions.Logging.dll",
        };

        static string[] Assemblies()
        {
#if ENABLE_IL2CPP
            // Compiled to native code: no DLL in the player's folders. The runtime knows every assembly in its metadata.
            var names = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetName().Name + ".dll").ToArray();
#else
            // Mono players keep their assemblies in the data folder; CoreCLR players (Unity 7) next to the executable.
            var folders = new[] { Application.dataPath, Path.GetDirectoryName(Application.dataPath)! }
                .Select(folder => Path.Combine(folder, "Managed")).Where(Directory.Exists).ToArray();
            var names = folders.SelectMany(folder => Directory.GetFiles(folder, "*.dll")).Select(path => Path.GetFileName(path)!).ToArray();
#endif
            CollectionAssert.Contains(names, "UnityMcp.PlayerBuild.Tests.dll", $"{Application.dataPath}: not where this player keeps its assemblies");
            return names;
        }

#if UNITY_MCP_RUNTIME
        [Test]
        public void PlayerWithOptIn_HoldsUnityMcp() => CollectionAssert.IsSubsetOf(Required, Assemblies());
#else
        [Test]
        public void PlayerWithoutOptIn_HoldsNothingOfUnityMcp() =>
            CollectionAssert.IsEmpty(Assemblies().Where(name => OursPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))));
#endif

        /// <summary>The Roslyn stack of csharp-exec never leaves the Editor.</summary>
        [Test]
        public void Player_NeverHoldsRoslyn() =>
            CollectionAssert.IsEmpty(Assemblies().Where(name =>
                name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) || name == "System.Text.Encoding.CodePages.dll"));
    }
}
