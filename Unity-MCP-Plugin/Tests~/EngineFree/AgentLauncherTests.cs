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
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using com.IvanMurzak.Unity.MCP.Editor.UI;
using Xunit;

namespace com.IvanMurzak.Unity.MCP.EngineFree.Tests
{
    public sealed class AgentLauncherTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "AgentLauncher-" + Guid.NewGuid().ToString("N"), "O'Brien & $(project)");

        public AgentLauncherTests() => Directory.CreateDirectory(_root);
        public void Dispose() => Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);

        [Theory]
        [InlineData("vscode-copilot")]
        [InlineData("cursor")]
        [InlineData("claude-code")]
        [InlineData("codex")]
        public void KnownLaunchersAreOffered(string agent)
        {
            Assert.NotNull(com.IvanMurzak.McpPlugin.AgentConfig.AiAgentConfiguratorRegistry.GetByAgentId(agent));
            Assert.True(AgentLauncher.CanLaunch(agent));
        }

        [Theory]
        [InlineData("custom")]
        [InlineData("claude-desktop")]
        [InlineData("unity-ai")]
        [InlineData("")]
        public void OtherAgentsAreNotOffered(string agent) => Assert.False(AgentLauncher.CanLaunch(agent));

        [Theory]
        [InlineData("vscode-copilot", "code")]
        [InlineData("cursor", "cursor")]
        public void IdeGetsTheProjectAsOneArgumentAndDoesNotUseAShell(string agent, string command)
        {
            foreach (var platform in new[] { AgentLaunchPlatform.Windows, AgentLaunchPlatform.MacOS, AgentLaunchPlatform.Linux })
            {
                var info = AgentLauncher.BuildStartInfo(agent, _root, platform, name => name == command ? "/installed/" + command : null);
                Assert.Equal("/installed/" + command, info.FileName);
                Assert.Equal(_root, info.WorkingDirectory);
                Assert.Equal(AgentLauncher.JoinArguments("--new-window", _root), info.Arguments);
                Assert.False(info.UseShellExecute);
                Assert.True(info.CreateNoWindow);
            }
        }

        [Theory]
        [InlineData("claude-code", "claude")]
        [InlineData("codex", "codex")]
        public void WindowsTerminalIsInteractiveAndUsesLiteralPaths(string agent, string command)
        {
            var info = AgentLauncher.BuildStartInfo(agent, _root, AgentLaunchPlatform.Windows, name => "/installed/" + name);
            Assert.Equal("/installed/powershell", info.FileName);
            Assert.Contains("\"-NoExit\"", info.Arguments);
            Assert.True(info.UseShellExecute);
            Assert.False(info.CreateNoWindow);
            var script = DecodePowerShell(info);
            Assert.Contains("Set-Location -LiteralPath '" + _root.Replace("'", "''") + "'", script);
            Assert.EndsWith("& '/installed/" + command + "'", script);
        }

        [Theory]
        [InlineData("code.cmd")]
        [InlineData("code.bat")]
        public void WindowsIdeBatchLauncherReceivesOnlyFixedArguments(string executable)
        {
            var info = AgentLauncher.BuildStartInfo("vscode-copilot", _root, AgentLaunchPlatform.Windows,
                name => name == "code" ? "C:/installed/" + executable : "powershell.exe");
            Assert.False(info.UseShellExecute);
            Assert.True(info.CreateNoWindow);
            Assert.Contains("\"-NonInteractive\"", info.Arguments);
            var script = DecodePowerShell(info);
            Assert.Contains("-LiteralPath '" + _root.Replace("'", "''") + "'", script);
            Assert.EndsWith("' '--new-window' '.'", script);
        }

        [Theory]
        [InlineData("x-terminal-emulator", "-e")]
        [InlineData("gnome-terminal", "--")]
        [InlineData("konsole", "-e")]
        [InlineData("xterm", "-e")]
        public void LinuxUsesAnAvailableTerminalWithAQuotedWorkingDirectory(string terminal, string separator)
        {
            var info = AgentLauncher.BuildStartInfo("claude-code", _root, AgentLaunchPlatform.Linux,
                name => name == "claude" || name == terminal ? "/installed/" + name : null);
            Assert.Equal("/installed/" + terminal, info.FileName);
            var script = "cd '" + _root.Replace("'", "'\"'\"'") + "' && exec '/installed/claude'";
            Assert.Equal(AgentLauncher.JoinArguments(separator, "/bin/sh", "-c", script), info.Arguments);
            Assert.Equal(_root, info.WorkingDirectory);
        }

        [Fact]
        public void MacTerminalUsesAppleScriptRatherThanLaunchingTheAgentWithoutAConsole()
        {
            var info = AgentLauncher.BuildStartInfo("codex", _root, AgentLaunchPlatform.MacOS, name => "/installed/" + name);
            Assert.Equal("/installed/osascript", info.FileName);
            Assert.Contains("Terminal", info.Arguments);
            Assert.Contains("do script", info.Arguments);
            Assert.Contains("codex", info.Arguments);
            Assert.Equal(_root, info.WorkingDirectory);
            // Exercise both layers of escaping against a shell path with an apostrophe.
            var shell = "cd '" + _root.Replace("'", "'\"'\"'") + "' && exec '/installed/codex'";
            var literal = "\"" + shell.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            Assert.Equal(AgentLauncher.JoinArguments("-e", "tell application \"Terminal\"\nactivate\ndo script " + literal + "\nend tell"), info.Arguments);
        }

        [Fact]
        public void MissingAgentExplainsHowToInstallTheLauncher()
        {
            var error = Assert.Throws<FileNotFoundException>(() => AgentLauncher.BuildStartInfo("cursor", _root, AgentLaunchPlatform.Linux, _ => null));
            Assert.Contains("cursor", error.Message);
            Assert.Contains("restart Unity", error.Message);
        }

        [Fact]
        public void MissingTerminalIsReportedInsteadOfStartingAnInvisibleCli()
        {
            var error = Assert.Throws<FileNotFoundException>(() => AgentLauncher.BuildStartInfo("claude-code", _root,
                AgentLaunchPlatform.Linux, name => name == "claude" ? "/installed/claude" : null));
            Assert.Contains("No supported terminal", error.Message);
        }

        [Fact]
        public async Task MissingProjectAndUnknownAgentAreRejectedBeforeResolvingExecutables()
        {
            string? Unexpected(string _) => throw new Exception("Executable lookup should not happen");
            Assert.Throws<DirectoryNotFoundException>(() => AgentLauncher.BuildStartInfo("codex", Path.Combine(_root, "missing"), AgentLaunchPlatform.Linux, Unexpected));
            Assert.Throws<ArgumentException>(() => AgentLauncher.BuildStartInfo("custom", _root, AgentLaunchPlatform.Linux, Unexpected));
            Assert.Contains("no supported launch command", await AgentLauncher.LaunchAsync("custom", _root));
            Assert.Contains("does not exist", await AgentLauncher.LaunchAsync("codex", Path.Combine(_root, "missing")));
        }

        [Theory]
        [InlineData("codex", "Windows", false)]
        [InlineData("cursor", "Windows", true)]
        [InlineData("codex", "MacOS", true)]
        [InlineData("cursor", "MacOS", false)]
        [InlineData("codex", "Linux", false)]
        public void OnlyShortLivedHelpersAreWaitedFor(string agent, string platformName, bool expected)
        {
            var platform = Enum.Parse<AgentLaunchPlatform>(platformName);
            AgentLauncher.BuildStartInfo(agent, _root, platform,
                name => "/installed/" + name + (platform == AgentLaunchPlatform.Windows ? ".cmd" : ""), out var wait);
            Assert.Equal(expected, wait);
        }

        [Theory]
        [InlineData("", "\"\"")]
        [InlineData("a b", "\"a b\"")]
        [InlineData("a\"b", "\"a\\\"b\"")]
        [InlineData("C:\\project\\", "\"C:\\project\\\\\"")]
        public void ArgumentQuotingPreservesEmptyValuesQuotesAndTrailingBackslashes(string value, string quoted)
            => Assert.Equal(quoted, AgentLauncher.JoinArguments(value));

        [WindowsFact]
        public void WindowsBatchLaunchActuallyReceivesTheCorrectDirectoryAndArguments()
        {
            var batch = Path.Combine(_root, "test-code.cmd");
            File.WriteAllText(batch, "@echo off\r\ncd\r\necho %1\r\necho %2\r\n");
            var powershell = AgentLauncher.FindExecutable("powershell", AgentLaunchPlatform.Windows);
            Assert.NotNull(powershell);
            var info = AgentLauncher.BuildStartInfo("vscode-copilot", _root, AgentLaunchPlatform.Windows,
                name => name == "code" ? batch : powershell);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using var process = Process.Start(info)!;
            Assert.True(process.WaitForExit(15_000), "Headless batch-launch smoke test did not exit.");
            var output = process.StandardOutput.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(3, output.Length);
            Assert.Equal(_root, output[0], ignoreCase: true); // Windows resolves the casing of ancestor directories.
            Assert.Equal(new[] { "--new-window", "." }, output.Skip(1));
            Assert.Equal("", process.StandardError.ReadToEnd());
        }

        [Fact]
        public void ExecutableDiscoveryRespectsDirectoryOrderAndWindowsLaunchers()
        {
            var first = Directory.CreateDirectory(Path.Combine(_root, "first")).FullName;
            var second = Directory.CreateDirectory(Path.Combine(_root, "second")).FullName;
            File.WriteAllText(Path.Combine(first, "code.cmd"), "fixture");
            File.WriteAllText(Path.Combine(second, "code.exe"), "fixture");
            Assert.Equal(Path.Combine(first, "code.cmd"), AgentLauncher.FindInDirectories("code", AgentLaunchPlatform.Windows, new[] { first, second }));
            File.WriteAllText(Path.Combine(first, "code.exe"), "fixture");
            Assert.Equal(Path.Combine(first, "code.exe"), AgentLauncher.FindInDirectories("code", AgentLaunchPlatform.Windows, new[] { first, second }));
            Assert.Null(AgentLauncher.FindInDirectories("code", AgentLaunchPlatform.Linux, new[] { first, second }));
            File.WriteAllText(Path.Combine(first, "code"), "fixture");
            Assert.Equal(Path.Combine(first, "code"), AgentLauncher.FindInDirectories("code", AgentLaunchPlatform.Linux, new[] { first, second }));
        }

        [Fact]
        public void RelativePathEntriesCannotSelectAProjectExecutable()
        {
            File.WriteAllText(Path.Combine(_root, "code.exe"), "fixture");
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, _root);
            // On Windows the temp directory can be on another drive, where GetRelativePath returns an absolute path.
            if (Path.IsPathRooted(relative)) relative = "relative/bin";
            Assert.Null(AgentLauncher.FindInDirectories("code", AgentLaunchPlatform.Windows, new[] { "", ".", relative }));
        }

        [UnixFact]
        public void UnixTerminalActuallyStartsTheAgentInTheLiteralProjectDirectory()
        {
            if (OperatingSystem.IsWindows()) throw new InvalidOperationException("UnixFact must skip this test on Windows.");
            var terminal = Path.Combine(_root, "fake terminal");
            var agent = Path.Combine(_root, "fake agent");
            // Simulates only the terminal executable's documented '-e <command...>' interface. The launched
            // /bin/sh, cwd selection, shell quoting and agent execution are the real production request.
            File.WriteAllText(terminal, "#!/bin/sh\nshift\nexec \"$@\"\n");
            File.WriteAllText(agent, "#!/bin/sh\npwd\n");
            File.SetUnixFileMode(terminal, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(agent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var info = AgentLauncher.BuildStartInfo("claude-code", _root, AgentLaunchPlatform.Linux,
                name => name == "claude" ? agent : name == "xterm" ? terminal : null);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using var process = Process.Start(info)!;
            Assert.True(process.WaitForExit(15_000));
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(_root, process.StandardOutput.ReadToEnd().TrimEnd('\r', '\n'));
            Assert.Equal("", process.StandardError.ReadToEnd());
        }

        [UnixFact]
        public void UnixIdeActuallyReceivesTheWholeProjectPathAsOneArgument()
        {
            if (OperatingSystem.IsWindows()) throw new InvalidOperationException("UnixFact must skip this test on Windows.");
            var executable = Path.Combine(_root, "fake IDE");
            File.WriteAllText(executable, "#!/bin/sh\nprintf '%s\\n' \"$PWD\" \"$#\" \"$1\" \"$2\"\n");
            File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var info = AgentLauncher.BuildStartInfo("cursor", _root, AgentLaunchPlatform.Linux, _ => executable);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using var process = Process.Start(info)!;
            Assert.True(process.WaitForExit(15_000));
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(new[] { _root, "2", "--new-window", _root },
                process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries));
            Assert.Equal("", process.StandardError.ReadToEnd());
        }

        private static string DecodePowerShell(ProcessStartInfo info)
            => Encoding.Unicode.GetString(Convert.FromBase64String(info.Arguments.Split(' ').Last().Trim('"')));
    }

    internal sealed class WindowsFactAttribute : FactAttribute
    {
        public WindowsFactAttribute()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) Skip = "Requires Windows PowerShell and a .cmd launcher.";
        }
    }

    internal sealed class UnixFactAttribute : FactAttribute
    {
        public UnixFactAttribute()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) Skip = "Requires a Unix shell; runs on the ubuntu EngineFree CI job.";
        }
    }
}
