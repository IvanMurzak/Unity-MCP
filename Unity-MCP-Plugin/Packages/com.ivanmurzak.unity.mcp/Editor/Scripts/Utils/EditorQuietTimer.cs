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
using UnityEditor;

namespace com.IvanMurzak.Unity.MCP.Editor.Utils
{
    /// <summary>
    /// Tells when no compilation, asset refresh or domain reload is coming anymore. Unity can start them some editor updates
    /// after the change that causes them, so a single update without compilation proves nothing.
    /// </summary>
    internal sealed class EditorQuietTimer
    {
        internal const double QuietSeconds = 1;
        /// <summary>In play mode a compilation can stay pending until play mode ends, so it is waited for only this long.</summary>
        internal const double PlayModeCompilationSeconds = 10;
        /// <summary>The most one update counts: a long one was busy (importing, compiling), not quiet.</summary>
        internal const double MaxUpdateSeconds = 0.25;

        double _quietSeconds;
        double? _lastUpdate;
        bool _wasPlaying;

        internal void Restart()
        {
            _quietSeconds = 0;
            _lastUpdate = null;
        }

        /// <summary>Call once per editor update. True once the editor has been quiet long enough.</summary>
        internal bool Update() => Update(EditorApplication.isCompiling, EditorApplication.isUpdating, EditorApplication.isPlaying,
            EditorApplication.timeSinceStartup);

        internal bool Update(bool isCompiling, bool isUpdating, bool isPlaying, double now)
        {
            if (isUpdating || (isCompiling && !isPlaying))
            {
                Restart();
                return false;
            }

            // Unity applies what waited for play mode to end
            if (isPlaying != _wasPlaying)
                Restart();
            _wasPlaying = isPlaying;

            _quietSeconds += Math.Min(now - (_lastUpdate ?? now), MaxUpdateSeconds);
            _lastUpdate = now;
            return _quietSeconds >= (isCompiling ? PlayModeCompilationSeconds : QuietSeconds);
        }
    }
}
