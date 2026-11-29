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
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common;
using UnityEngine;

namespace EngineTypesGame
{
    /// <summary>
    /// A game's tool type as a programmer writes it, in an assembly of its own (the plugin ignores its own test assemblies),
    /// which com.IvanMurzak.Unity.MCP.UnityMcpPluginRuntime takes with WithTools or WithToolsFromAssembly. Target Runtime: the
    /// Editor's own plugin never registers it.
    /// </summary>
    [UnityEngine.Scripting.Preserve] // reached by reflection only: High stripping would drop it
    [AiToolType(Target = ToolTarget.Runtime)]
    public class EngineTypeGameTools
    {
        public const string Teleport = "engine-types-game-teleport";
        public const string Shift = "engine-types-game-shift";

        public static object? Received;

        [AiTool(Teleport), UnityEngine.Scripting.Preserve]
        public static Vector3 TeleportTo(Vector3 position, Bounds area)
        {
            Received = new object[] { position, area };
            return position;
        }

        [AiTool(Shift), UnityEngine.Scripting.Preserve]
        public Vector3 ShiftBy(Vector3 by)
        {
            Received = by;
            return by;
        }
    }
}
