/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using NUnit.Framework;
using com.IvanMurzak.Unity.MCP.Editor.API;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    [TestFixture]
    public class SkillInitialSetupTests
    {
        [Test]
        public void SkillId_ShouldBe_UnityInitialSetup()
        {
            Assert.AreEqual("unity-initial-setup", Skill_InitialSetup.SkillId);
        }

        [Test]
        public void Markdown_ShouldNotBeNullOrEmpty()
        {
            var markdown = Skill_InitialSetup.Markdown;

            Assert.IsNotNull(markdown);
            Assert.IsNotEmpty(markdown);
        }

        // Windows names the .cmd launchers (npm.cmd), which PowerShell's execution policy does not block.
        static string Launcher(string name) => Skill_Cli.IsWindows ? name + ".cmd" : name;

        [TestCase(true, "npm.cmd")]
        [TestCase(false, "npm")]
        public void Markdown_ShouldContain_NodejsInstallInstructions(bool windows, string npm)
        {
            var markdown = Skill_Cli.BuildMarkdown(windows);

            Assert.That(markdown, Does.Contain("Node.js"));
            Assert.That(markdown, Does.Contain(npm + " install -g unity-mcp-cli"));
        }

        [Test]
        public void Markdown_IsThatOfTheHostPlatform()
        {
            Assert.AreEqual(Skill_Cli.BuildMarkdown(Skill_Cli.IsWindows), Skill_Cli.Markdown);
        }

        [Test]
        public void Markdown_ShouldContain_CliCommands()
        {
            var markdown = Skill_InitialSetup.Markdown;

            foreach (var command in new[] { "install-plugin", "configure", "setup-mcp", "setup-skills", "open" })
                Assert.That(markdown, Does.Contain($"{Launcher("unity-mcp-cli")} {command}"));
        }

        [Test]
        public void Markdown_ShouldContain_VersionRequirement()
        {
            var markdown = Skill_Cli.Markdown;

            Assert.That(markdown, Does.Contain("Node.js 22.14 or later"));
        }

        [Test]
        public void CliGuide_IsSelfContained_AndInitialSetupLinksToIt()
        {
            Assert.That(Skill_Cli.Markdown, Does.Contain("https://nodejs.org/"));
            Assert.That(Skill_Cli.Markdown, Does.Contain($"{Launcher("npx")} unity-mcp-cli"));
            Assert.That(Skill_Cli.Markdown, Does.Contain("--input-file args.json"));
            Assert.That(Skill_InitialSetup.Markdown, Does.Contain("unity-cli"));
            Assert.That(Skill_InitialSetup.Markdown, Does.Not.Contain("npm install"));
        }

        [Test]
        public void Markdown_ShouldContain_TroubleshootingSection()
        {
            var markdown = Skill_Cli.Markdown;

            Assert.That(markdown, Does.Contain("Troubleshooting"));
            Assert.That(markdown, Does.Contain("npm"));
        }
    }
}
