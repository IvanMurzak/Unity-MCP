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
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    /// <summary>
    /// DEV-372: the tools removed in 1.0.0 are registered on McpPlugin with what to use instead, and the table is the one of
    /// docs/default-mcp-tools.md ("Tools removed in 1.0.0"): its "Now" cell is the replacement the caller reads.
    /// </summary>
    public class RemovedToolsTests
    {
        static readonly IReadOnlyDictionary<string, JsonElement> NoArgs = new Dictionary<string, JsonElement>();

        static string ReadDoc(string page)
        {
            static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
            return File.ReadAllText(Path.Combine(Here(), "..", "..", "..", "docs", page)).Replace("\r", "");
        }

        /// <summary>The removed-tools table of a docs page: each old id with its "Now" cell (markdown, `\|` read as `|`).</summary>
        static Dictionary<string, string> DocTable(string page)
        {
            var doc = ReadDoc(page);
            var section = doc.Substring(doc.IndexOf("\n## 🔁 ", StringComparison.Ordinal));
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in section.Split('\n').Where(l => l.StartsWith("| `", StringComparison.Ordinal)))
            {
                var cells = Regex.Split(line, @"(?<!\\)\|").Skip(1).SkipLast(1).Select(c => c.Trim()).ToArray();
                Assert.Equal(2, cells.Length);
                foreach (Match id in Regex.Matches(cells[0], "`([^`]+)`"))
                    table.Add(id.Groups[1].Value, cells[1].Replace("\\|", "|"));
            }
            return table;
        }

        [Fact]
        public void TheTableIsTheDocsTable()
        {
            var doc = DocTable("default-mcp-tools.md");
            Assert.NotEmpty(doc);
            Assert.Equal(doc.OrderBy(p => p.Key, StringComparer.Ordinal), RemovedTools.Replacements.OrderBy(p => p.Key, StringComparer.Ordinal));
        }

        [Theory]
        [InlineData("default-mcp-tools.zh-CN.md")]
        [InlineData("default-mcp-tools.ja.md")]
        [InlineData("default-mcp-tools.es.md")]
        [InlineData("default-mcp-tools.fa.md")]
        [InlineData("default-mcp-tools.hi.md")]
        [InlineData("default-mcp-tools.ar.md")]
        public void TheTranslationsListTheSameIds(string page)
            => Assert.Equal(RemovedTools.Replacements.Keys.OrderBy(k => k, StringComparer.Ordinal), DocTable(page).Keys.OrderBy(k => k, StringComparer.Ordinal));

        [Fact]
        public async Task ACallOfARemovedToolAnswersWhatToUseInstead()
        {
            var builder = new McpPluginBuilder(new com.IvanMurzak.McpPlugin.Common.Version());
            builder.WithConfig(config => config.KeepConnected = false);
            builder.WithRemovedTools(RemovedTools.Replacements);
            using var plugin = builder.Build(new Reflector());
            var tools = plugin.McpManager.ToolManager!;

            var removed = await tools.RunCallTool(new RequestCallTool("r-1", "gameobject-find", NoArgs));
            Assert.Equal(ResponseStatus.Error, removed.Status);
            Assert.Equal(ResponseErrorKind.NotFound, removed.ErrorKind);
            Assert.Equal("Tool 'gameobject-find' was removed; use `rql-query`: `objects | where name == \"…\" | select path name active`, "
                + "or `unity.find(\"Level/Player\")` instead.", removed.Message);

            var unknown = await tools.RunCallTool(new RequestCallTool("r-2", "no-such-tool", NoArgs));
            Assert.Equal(ResponseErrorKind.NotFound, unknown.ErrorKind);
            Assert.Equal("Tool with Name 'no-such-tool' not found.", unknown.Message);
        }
    }
}
