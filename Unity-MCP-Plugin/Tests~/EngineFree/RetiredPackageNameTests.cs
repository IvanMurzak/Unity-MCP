/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    /// <summary>
    /// The plugin does not use the ReflectorNet package any more. No file names it, except what is about its retirement and
    /// history. Its namespaces (com.IvanMurzak.ReflectorNet.Utils …) live on in McpPlugin, so code may use them.
    /// </summary>
    public class RetiredPackageNameTests
    {
        static readonly Regex Name = new(@"ReflectorNet(?!\.(?:Utils|Json|Model|Extensions?|Reflector)\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Using = new(@"^\s*using\s+(?:static\s+)?com\.IvanMurzak\.ReflectorNet;", RegexOptions.CultureInvariant);

        // About the retirement, or history. A folder ends with '/'.
        static readonly string[] Allowed =
        {
            "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp/Editor/DependencyResolver/NuGetConfig.cs", // RetiredPackages
            "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp/Editor/DependencyResolver/NuGetRetiredPackages.cs",
            "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp/Tests/Editor/DependencyResolver/NuGetRetiredPackagesTests.cs",
            "Unity-MCP-Plugin/Tests~/EngineFree/RetiredPackageNameTests.cs",
            "Unity-MCP-Plugin/Packages/com.ivanmurzak.unity.mcp/Tests/Runtime/EngineTypes/EngineTypeBindingSuite.cs", // what no agent may read
            "commands/extensions.py", // the test asmdefs as they were migrated
            ".github/scripts/chain_feed.py", // vendored from the workspace
            "docs/migration-reflectornet", // + the language
        };

        // Comments the owner of the workflows changes with the release (no CI change in the retirement).
        static readonly string[] Comments = { ".github/workflows/" };

        static IEnumerable<string> Files(string root)
        {
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", "node_modules", "Library", "Temp", "Logs", "obj", "bin", "dist", "UserSettings", "prerelease-packages", "TestResults" };
            var folders = new Stack<string>(new[] { root });
            while (folders.Count > 0)
            {
                var folder = folders.Pop();
                foreach (var inner in Directory.GetDirectories(folder))
                    if (!skip.Contains(Path.GetFileName(inner))) folders.Push(inner);
                foreach (var file in Directory.GetFiles(folder))
                    yield return file;
            }
        }

        static string Root([CallerFilePath] string path = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", ".."));

        [Fact]
        public void NoFileNamesThePackage()
        {
            var root = Root();
            Assert.True(File.Exists(Path.Combine(root, "server.json")), root);
            var found = new List<string>();
            var seen = 0;
            foreach (var file in Files(root))
            {
                var name = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (Regex.IsMatch(name, "ReflectorNet", RegexOptions.IgnoreCase) && !Allowed.Any(a => name.StartsWith(a, StringComparison.Ordinal)))
                    found.Add(name);
                if (!Regex.IsMatch(name, @"\.(cs|md|py|yml|yaml|json|mjs|js|ts|tsx|csproj|props|targets|asmdef|asmref|xml|lock|txt|html|uxml|uss|sh|bat|ps1|meta|asset)$")) continue;
                if (Path.GetFileName(name) == "CHANGELOG.md" || Allowed.Any(a => name.StartsWith(a, StringComparison.Ordinal))) continue;
                seen++;
                var number = 0;
                foreach (var line in File.ReadLines(file))
                {
                    number++;
                    if (!Name.IsMatch(line) || Using.IsMatch(line)) continue;
                    if (Comments.Any(c => name.StartsWith(c, StringComparison.Ordinal)) && line.TrimStart().StartsWith('#')) continue;
                    found.Add($"{name}:{number}: {line.Trim()}");
                }
            }
            Assert.True(seen > 1000, $"only {seen} files read");
            Assert.True(found.Count == 0, string.Join("\n", found.Take(50)));
        }

        // The guard itself: what it must and must not see.
        [Theory]
        [InlineData("\"ReflectorNet.dll\",", true)]
        [InlineData("<assembly fullname=\"ReflectorNet\"/>", true)]
        [InlineData("new NuGetPackage(\"com.IvanMurzak.ReflectorNet\", \"5.7.0\")", true)]
        [InlineData("through reflectornet", true)]
        [InlineData("com.IvanMurzak.ReflectorNet.Utils.MainThread.Instance", false)]
        [InlineData("using com.IvanMurzak.ReflectorNet.Json;", false)]
        public void TheGuardSeesThePackageNotTheNamespaces(string line, bool named) => Assert.Equal(named, Name.IsMatch(line) && !Using.IsMatch(line));

        [Fact]
        public void TheNamespaceItselfMayBeUsed() => Assert.Matches(Using, "using com.IvanMurzak.ReflectorNet;");
    }
}
