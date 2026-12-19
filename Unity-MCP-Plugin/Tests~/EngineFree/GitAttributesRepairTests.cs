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
using com.IvanMurzak.Unity.MCP.Editor.Utils;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    public class GitAttributesRepairTests : IDisposable
    {
        readonly string _root = Path.Combine(Path.GetTempPath(), "gitattributes-repair-" + Guid.NewGuid().ToString("N"));

        // The Unity template from gitattributes/gitattributes (issue #1066), trimmed to the
        // macro definitions and one rule per macro.
        const string Template =
            "# Unity template\n" +
            "[attr]lfs               filter=lfs diff=lfs merge=lfs -text\n" +
            "[attr]unity-json        eol=lf linguist-language=json\n" +
            "[attr]unity-yaml        merge=unityyamlmerge eol=lf linguist-language=yaml\n" +
            "*.unity                 unity-yaml\n" +
            "*.json                  unity-json\n" +
            "*.png                   lfs\n";

        public void Dispose()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }

        string ProjectInRepo()
        {
            var project = Path.Combine(_root, "repo", "game");
            Directory.CreateDirectory(Path.Combine(_root, "repo", ".git"));
            Directory.CreateDirectory(project);
            return project;
        }

        [Fact]
        public void NestedProject_MacroDefinitionsAreExpandedInline()
        {
            var project = ProjectInRepo();
            var file = Path.Combine(project, ".gitattributes");
            File.WriteAllText(file, Template);

            Assert.True(GitAttributesRepair.RepairProjectGitAttributes(project));

            var result = File.ReadAllText(file);
            Assert.DoesNotContain("[attr]", result);
            Assert.Contains("*.unity                 merge=unityyamlmerge eol=lf linguist-language=yaml", result);
            Assert.Contains("*.json                  eol=lf linguist-language=json", result);
            Assert.Contains("*.png                   filter=lfs diff=lfs merge=lfs -text", result);
        }

        [Fact]
        public void NestedProject_RepairIsIdempotent()
        {
            var project = ProjectInRepo();
            var file = Path.Combine(project, ".gitattributes");
            File.WriteAllText(file, Template);

            Assert.True(GitAttributesRepair.RepairProjectGitAttributes(project));
            var once = File.ReadAllText(file);
            Assert.False(GitAttributesRepair.RepairProjectGitAttributes(project));
            Assert.Equal(once, File.ReadAllText(file));
        }

        [Fact]
        public void ProjectIsGitRoot_FileIsLeftUntouched()
        {
            var project = Path.Combine(_root, "game");
            Directory.CreateDirectory(Path.Combine(project, ".git"));
            var file = Path.Combine(project, ".gitattributes");
            File.WriteAllText(file, Template);

            Assert.False(GitAttributesRepair.RepairProjectGitAttributes(project));
            Assert.Equal(Template, File.ReadAllText(file));
        }

        [Fact]
        public void ProjectNotInAnyRepo_FileIsLeftUntouched()
        {
            var project = Path.Combine(_root, "game");
            Directory.CreateDirectory(project);
            var file = Path.Combine(project, ".gitattributes");
            File.WriteAllText(file, Template);

            Assert.False(GitAttributesRepair.RepairProjectGitAttributes(project));
            Assert.Equal(Template, File.ReadAllText(file));
        }

        [Fact]
        public void NestedProject_MissingFileIsNotCreated()
        {
            var project = ProjectInRepo();

            Assert.False(GitAttributesRepair.RepairProjectGitAttributes(project));
            Assert.False(File.Exists(Path.Combine(project, ".gitattributes")));
        }

        [Fact]
        public void NestedProject_FileWithoutMacrosIsLeftUntouched()
        {
            var project = ProjectInRepo();
            var file = Path.Combine(project, ".gitattributes");
            const string content = "*.unity merge=unityyamlmerge eol=lf\n";
            File.WriteAllText(file, content);

            Assert.False(GitAttributesRepair.RepairProjectGitAttributes(project));
            Assert.Equal(content, File.ReadAllText(file));
        }
    }
}
