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
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace com.IvanMurzak.Unity.MCP.Editor.DependencyResolver
{
    /// <summary>
    /// The player opt-in: Unity-MCP (its runtime assemblies, the extensions' runtime assemblies and their NuGet DLLs)
    /// is in a player build only when <see cref="Define"/> is defined for it. The Editor always has it.
    /// </summary>
    public static class PlayerBuildOptIn
    {
        /// <summary>The scripting define that ships Unity-MCP in player builds.</summary>
        public const string Define = NuGetConfig.RuntimeOptInDefine;

        /// <summary>What a developer does to ship Unity-MCP in player builds (for messages).</summary>
        public const string HowToInclude = "enable 'Include in game builds' in Window/AI Game Dev, or add " + Define +
                                           " to the Scripting Define Symbols (Player Settings, a Build Profile or BuildPlayerOptions.extraScriptingDefines)";

        /// <summary>How many build targets carry <see cref="Define"/> in Player Settings.</summary>
        public enum State { None, Some, All }

        /// <summary>The <c>extraScriptingDefines</c> of the build in progress (<see cref="CaptureBuildOptions"/>).</summary>
        static string[] buildExtraDefines = Array.Empty<string>();

        /// <summary>Does the Player Settings define list of every build target carry <see cref="Define"/>?</summary>
        public static State PlayerSettingsState
        {
            get
            {
                int with = 0, total = 0;
                RecompileGate.ForEachTarget(target =>
                {
                    total++;
                    if (IsDefinedInPlayerSettings(target))
                        with++;
                    return false;
                });
                return with == 0 ? State.None : with == total ? State.All : State.Some;
            }
        }

        /// <summary>
        /// Adds <see cref="Define"/> to (or removes it from) the Scripting Define Symbols of every build target. The
        /// Editor recompiles after the change, like after any define change.
        /// </summary>
        public static void SetInPlayerSettings(bool enabled)
        {
            var changed = RecompileGate.ForEachTarget(target =>
            {
                if (IsDefinedInPlayerSettings(target) == enabled)
                    return false;
                try
                {
                    PlayerSettings.GetScriptingDefineSymbols(target, out var defines);
                    PlayerSettings.SetScriptingDefineSymbols(target, (enabled ? defines.Append(Define) : defines.Where(d => d != Define)).ToArray());
                    return true;
                }
                catch (Exception)
                {
                    return false; // a target this Editor cannot set defines for
                }
            });
            if (changed.Count > 0)
                UnityEngine.Debug.Log($"[Unity-MCP] {(enabled ? "Added" : "Removed")} {Define} {(enabled ? "to" : "from")} the Scripting Define Symbols of: " +
                                      $"{string.Join(", ", changed)}. Player builds {(enabled ? "now include" : "now exclude")} Unity-MCP.");
        }

        static bool IsDefinedInPlayerSettings(NamedBuildTarget target)
        {
            try
            {
                PlayerSettings.GetScriptingDefineSymbols(target, out var defines);
                return defines.Contains(Define);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Where the player build of <paramref name="report"/> gets <see cref="Define"/> from: its target's Player
        /// Settings, the active Build Profile (Unity 6) and <c>BuildPlayerOptions.extraScriptingDefines</c>. Empty: the
        /// build excludes Unity-MCP.
        /// </summary>
        public static IReadOnlyList<string> SourcesFor(BuildReport report)
        {
            var sources = new List<string>();
            var target = NamedBuildTargetOf(report);
            if (IsDefinedInPlayerSettings(target))
                sources.Add($"Player Settings ({target.TargetName})");
#if UNITY_6000_0_OR_NEWER
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            if (profile != null && (profile.scriptingDefines ?? Array.Empty<string>()).Contains(Define))
                sources.Add($"Build Profile '{profile.name}'");
#endif
            if (buildExtraDefines.Contains(Define))
                sources.Add("BuildPlayerOptions.extraScriptingDefines");
            return sources;
        }

        /// <summary>Does the player build of <paramref name="report"/> include Unity-MCP?</summary>
        public static bool IsIncludedIn(BuildReport report) => SourcesFor(report).Count > 0;

        static NamedBuildTarget NamedBuildTargetOf(BuildReport report)
        {
            var group = report.summary.platformGroup;
            if (group == BuildTargetGroup.Standalone && EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server)
                return NamedBuildTarget.Server;
            return NamedBuildTarget.FromBuildTargetGroup(group);
        }

        /// <summary>Records the <c>extraScriptingDefines</c> of the build that starts (<see cref="CaptureBuildOptions"/>).</summary>
        internal static void SetBuildExtraDefines(string[]? defines) => buildExtraDefines = defines ?? Array.Empty<string>();
    }

    /// <summary>
    /// Records <c>BuildPlayerOptions.extraScriptingDefines</c>: <see cref="IPreprocessBuildWithReport"/> only gets the
    /// build report, which does not have them.
    /// </summary>
    sealed class CaptureBuildOptions : BuildPlayerProcessor
    {
        public override int callbackOrder => int.MinValue;

        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
            => PlayerBuildOptIn.SetBuildExtraDefines(buildPlayerContext.BuildPlayerOptions.extraScriptingDefines);
    }
}
