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
using System.Text.Json.Nodes;
using Rql.Execution;

namespace EngineTypesGame
{
    /// <summary>
    /// A game's own value with private state, and the RQL adapter and module the game writes for it in its own assembly: nothing
    /// in the plugin names them, RQL has to find the module (TypeCache in the Editor, the loaded assemblies in a player).
    /// </summary>
    public readonly struct BoardCell
    {
        readonly int _index;
        public BoardCell(int column, int row) { _index = row * 8 + column; }
        public int Column => _index % 8;
        public int Row => _index / 8;
        public override string ToString() => $"{(char)('A' + Column)}{Row + 1}";
    }

    public sealed class BoardCellAdapter : RqlTypeAdapter<BoardCell>
    {
        public override string Description => "a board cell such as \"C4\"";

        protected override JsonNode? Encode(BoardCell value, EncodeContext context) => JsonValue.Create(value.ToString());

        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = "expected a cell such as \"C4\"";
            if (!(value is string s) || s.Length != 2 || s[0] < 'A' || s[0] > 'H' || s[1] < '1' || s[1] > '8') return AdapterOutcome.Failed;
            result = new BoardCell(s[0] - 'A', s[1] - '1');
            reason = null;
            return AdapterOutcome.Ok;
        }
    }

    [UnityEngine.Scripting.Preserve] // found by reflection only: High stripping would drop it
    public sealed class BoardModule : IRqlModule
    {
        [UnityEngine.Scripting.Preserve] public BoardModule() { }
        public int Order => 0;
        public void Configure(RqlModuleContext ctx) => ctx.AddAdapter(new BoardCellAdapter());
    }
}
