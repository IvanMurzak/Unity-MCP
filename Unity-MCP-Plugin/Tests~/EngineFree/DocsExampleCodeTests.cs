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
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    /// <summary>The example of docs/custom-tools*.md is the code that the package's tests compile and run (DocsExampleTests).</summary>
    public class DocsExampleCodeTests
    {
        /// <summary>A repository file, LF line ends.</summary>
        internal static string Read(params string[] path)
        {
            static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
            return File.ReadAllText(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(path).ToArray())).Replace("\r", "");
        }

        [Theory]
        [InlineData("custom-tools.md")]
        [InlineData("custom-tools.zh-CN.md")]
        [InlineData("custom-tools.ja.md")]
        [InlineData("custom-tools.es.md")]
        [InlineData("custom-tools.fa.md")]
        [InlineData("custom-tools.hi.md")]
        [InlineData("custom-tools.ar.md")]
        public void TheExampleIsTheTestedCode(string page)
        {
            var code = Read("Unity-MCP-Plugin", "Packages", "com.ivanmurzak.unity.mcp", "Tests", "RuntimeGameTools", "DocsExample.cs");
            code = code.Substring(code.IndexOf("#if UNITY_EDITOR", StringComparison.Ordinal)).Trim();
            Assert.Contains("```csharp\n" + code + "\n```", Read("docs", page));
        }
    }
}
