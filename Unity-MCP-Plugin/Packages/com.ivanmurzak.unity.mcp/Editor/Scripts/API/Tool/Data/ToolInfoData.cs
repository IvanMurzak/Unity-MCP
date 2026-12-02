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
using System.ComponentModel;
using System.Text.Json.Serialization;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Model;
using AIGD;

namespace AIGD
{
    [Description("MCP tool information.")]
    public class ToolInfoData
    {
        [JsonInclude, JsonPropertyName("name")]
        [Description("Tool name.")]
        public string Name { get; set; } = string.Empty;

        [JsonInclude, JsonPropertyName("visible")]
        [Description("Offered to MCP clients (tools/list). false = hidden: not offered to MCP clients; the user can show it in the MCP Tools window.")]
        public bool Visible { get; set; }

        [JsonInclude, JsonPropertyName("description")]
        [Description("Tool description.")]
        public string? Description { get; set; }

        [JsonInclude, JsonPropertyName("inputs")]
        [Description("Tool input arguments.")]
        public ToolInputData[]? Inputs { get; set; }
    }

    /// <summary>
    /// <see cref="ToolInfoData"/> with the tool's MCP behaviour hints, listed when they are asked for (includeHints). A subclass
    /// rather than two more members: the agent text shows every member, null ones too, and unity-mcp-cli before DEV-369 reads
    /// only the four of <see cref="ToolInfoData"/>.
    /// </summary>
    [Description("MCP tool information with its behaviour hints.")]
    public class ToolInfoWithHintsData : ToolInfoData
    {
        [JsonInclude, JsonPropertyName("readOnlyHint")]
        [Description("MCP readOnlyHint: true = only reads, never changes the project. null when the tool does not declare it.")]
        public bool? ReadOnlyHint { get; set; }

        [JsonInclude, JsonPropertyName("destructiveHint")]
        [Description("MCP destructiveHint: true = may delete or overwrite; false = only adds or updates. null when the tool does not declare it.")]
        public bool? DestructiveHint { get; set; }
    }
}
