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
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace com.IvanMurzak.Unity.MCP.Editor.UI
{
    internal enum AgentLaunchPlatform { Windows, MacOS, Linux }

    /// <summary>
    /// Opens supported agents in the project, independently of MCP configuration. Pure BCL: the view owns dialogs.
    /// Terminal agents get a new interactive terminal; IDE agents get the folder as a separate argument.
    /// </summary>
    internal static class AgentLauncher
    {
        internal static bool CanLaunch(string agentId) => Command(agentId) != null;

        private static string? Command(string agentId) => agentId switch
        {
            "vscode-copilot" => "code",
            "cursor" => "cursor",
            "claude-code" => "claude",
            "codex" => "codex",
            _ => null,
        };

        internal static async Task<string?> LaunchAsync(string agentId, string projectPath)
        {
            try
            {
                var platform = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? AgentLaunchPlatform.Windows
                    : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? AgentLaunchPlatform.MacOS
                    : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? AgentLaunchPlatform.Linux
                    : throw new PlatformNotSupportedException("Opening AI agents is supported on Windows, macOS and Linux.");
                var info = BuildStartInfo(agentId, projectPath, platform, command => FindExecutable(command, platform), out var waitForLauncher);
                using var process = Process.Start(info);
                if (process == null) throw new InvalidOperationException("The operating system did not start the application.");
                if (waitForLauncher)
                {
                    // Observe short-lived launchers (PowerShell / osascript), not the interactive agent itself.
                    // In particular, macOS can refuse Terminal automation after osascript has successfully started.
                    if (!await Task.Run(() => process.WaitForExit(15_000)))
                    {
                        try { process.Kill(); } catch { /* The launcher may have exited at the deadline. */ }
                        throw new TimeoutException("The agent launcher did not finish within 15 seconds. Check whether the application opened.");
                    }
                    if (process.ExitCode != 0)
                        throw new InvalidOperationException($"The agent launcher exited with code {process.ExitCode}. "
                            + (platform == AgentLaunchPlatform.MacOS
                                ? "Check macOS permission for Unity to control Terminal."
                                : "Check the agent's command-line launcher installation."));
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>Builds the actual launch request. The resolver seam tests missing installs without opening applications.</summary>
        internal static ProcessStartInfo BuildStartInfo(string agentId, string projectPath, AgentLaunchPlatform platform,
            Func<string, string?> resolve)
            => BuildStartInfo(agentId, projectPath, platform, resolve, out _);

        internal static ProcessStartInfo BuildStartInfo(string agentId, string projectPath, AgentLaunchPlatform platform,
            Func<string, string?> resolve, out bool waitForLauncher)
        {
            waitForLauncher = false;
            var command = Command(agentId) ?? throw new ArgumentException("This agent has no supported launch command.", nameof(agentId));
            var root = Path.GetFullPath(projectPath);
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Project folder does not exist: {root}");
            var executable = resolve(command)
                ?? throw new FileNotFoundException($"Cannot find '{command}'. Install the agent and its command-line launcher, then restart Unity so it receives the updated PATH.");
            var terminal = agentId == "claude-code" || agentId == "codex";
            var info = new ProcessStartInfo { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true };

            if (platform == AgentLaunchPlatform.Windows && (terminal || IsBatchFile(executable)))
            {
                // An encoded PowerShell command keeps project paths out of cmd.exe's parsing rules. npm .cmd launchers
                // receive only fixed arguments: the IDE opens '.', and the project is selected with -LiteralPath.
                info.FileName = resolve("powershell") ?? throw new FileNotFoundException("Windows PowerShell was not found.");
                var script = "$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'; Set-Location -LiteralPath " + PowerShellLiteral(root)
                    + "; & " + PowerShellLiteral(executable) + (terminal ? "" : " '--new-window' '.'");
                info.Arguments = JoinArguments("-NoLogo", "-NoProfile", terminal ? "-NoExit" : "-NonInteractive",
                    "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
                info.UseShellExecute = terminal;
                info.CreateNoWindow = !terminal;
                waitForLauncher = !terminal;
            }
            else if (!terminal)
            {
                info.FileName = executable;
                info.Arguments = JoinArguments("--new-window", root);
            }
            else
            {
                var script = "cd " + ShellLiteral(root) + " && exec " + ShellLiteral(executable);
                if (platform == AgentLaunchPlatform.MacOS)
                {
                    info.FileName = resolve("osascript") ?? throw new FileNotFoundException("osascript was not found; Terminal could not be opened.");
                    info.Arguments = JoinArguments("-e", "tell application \"Terminal\"\nactivate\ndo script "
                        + AppleScriptLiteral(script) + "\nend tell");
                    waitForLauncher = true;
                }
                else
                {
                    var terminals = new[] { "x-terminal-emulator", "gnome-terminal", "konsole", "xterm" };
                    var host = terminals.Select(name => (Name: name, Path: resolve(name))).FirstOrDefault(candidate => candidate.Path != null);
                    info.FileName = host.Path ?? throw new FileNotFoundException(
                        "No supported terminal found. Install x-terminal-emulator, gnome-terminal, konsole or xterm.");
                    info.Arguments = JoinArguments(host.Name == "gnome-terminal" ? "--" : "-e", "/bin/sh", "-c", script);
                }
            }
            return info;
        }

        private static bool IsBatchFile(string path) => path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

        private static string PowerShellLiteral(string value) => "'" + value.Replace("'", "''") + "'";
        private static string ShellLiteral(string value) => "'" + value.Replace("'", "'\"'\"'") + "'";
        private static string AppleScriptLiteral(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\r", "\\r").Replace("\n", "\\n") + "\"";

        // ProcessStartInfo.ArgumentList is not available on every Unity API compatibility profile. Quote every
        // argument using the backslash-before-quote rules used by ProcessStartInfo.Arguments (no shell involved).
        internal static string JoinArguments(params string[] args) => string.Join(" ", args.Select(QuoteArgument));

        private static string QuoteArgument(string value)
        {
            var result = new StringBuilder("\"");
            var slashes = 0;
            foreach (var character in value)
            {
                if (character == '\\') { slashes++; continue; }
                result.Append('\\', character == '"' ? slashes * 2 + 1 : slashes);
                result.Append(character);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        internal static string? FindExecutable(string command, AgentLaunchPlatform platform)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                // Never search the current project for an executable just because PATH has an empty/relative entry.
                .Select(p => p.Trim().Trim('"')).Where(Path.IsPathRooted)
                .Concat(new[] { Path.Combine(home, ".local", "bin"), Path.Combine(home, ".npm-global", "bin") });
            if (platform == AgentLaunchPlatform.Windows)
            {
                directories = directories.Concat(new[] {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "bin"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "cursor", "resources", "app", "bin"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "bin"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0"),
                });
            }
            else
            {
                directories = directories.Concat(new[] { "/usr/local/bin", "/usr/bin", "/opt/homebrew/bin", "/snap/bin" });
                if (platform == AgentLaunchPlatform.MacOS && (command == "code" || command == "cursor"))
                {
                    var app = command == "code" ? "Visual Studio Code.app" : "Cursor.app";
                    directories = directories.Concat(new[] {
                        Path.Combine("/Applications", app, "Contents", "Resources", "app", "bin"),
                        Path.Combine(home, "Applications", app, "Contents", "Resources", "app", "bin"),
                    });
                }
            }
            return FindInDirectories(command, platform, directories);
        }

        internal static string? FindInDirectories(string command, AgentLaunchPlatform platform, IEnumerable<string> directories)
        {
            var suffixes = platform == AgentLaunchPlatform.Windows ? new[] { ".exe", ".cmd", ".bat" } : new[] { "" };
            return directories.Where(Path.IsPathRooted).Distinct()
                .SelectMany(directory => suffixes.Select(suffix => Path.Combine(directory, command + suffix)))
                .FirstOrDefault(File.Exists);
        }
    }
}
