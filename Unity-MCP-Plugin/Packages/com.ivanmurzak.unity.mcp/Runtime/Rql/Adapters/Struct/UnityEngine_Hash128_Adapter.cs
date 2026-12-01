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
using System.Linq;
using System.Text.Json.Nodes;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>Hash128 is its 32 hexadecimal digits: its state is private, so without an adapter it reads as {isValid: true}.</summary>
    public sealed class UnityEngine_Hash128_Adapter : RqlTypeAdapter<Hash128>
    {
        public override string Description => "Hash128: 32 hexadecimal digits as text";

        protected override JsonNode? Encode(Hash128 value, EncodeContext context) => JsonValue.Create(value.ToString());

        // isValid is no part of the value: comparing and grouping would compare only it.
        protected override void Members(MemberTable<Hash128> m) => m.Untyped.PropertiesExplicitOnly();

        protected override bool? Equal(Hash128 value, object? other, RqlKernel kernel) =>
            kernel.TryCoerce(other, typeof(Hash128), out var coerced, out _) && coerced is Hash128 hash ? value == hash : (bool?)null;

        public override AdapterOutcome TryCoerce(object? value, System.Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            // Hash128.Parse makes a zero or a short hash of other text.
            var ok = value is string s && s.Length == 32 && s.All(System.Uri.IsHexDigit);
            result = ok ? Hash128.Parse((string)value!) : (object?)null;
            reason = ok ? null : "expected 32 hexadecimal digits as text";
            return ok ? AdapterOutcome.Ok : AdapterOutcome.Failed;
        }
    }
}
