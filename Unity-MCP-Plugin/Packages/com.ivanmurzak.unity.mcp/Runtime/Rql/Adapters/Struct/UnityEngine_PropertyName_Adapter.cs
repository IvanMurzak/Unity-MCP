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
using System.Globalization;
using System.Text.Json.Nodes;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// PropertyName is the number of a name; its state is internal, so without an adapter it reads as {}. The Editor knows the
    /// name of a number, a built game only the number: that is read there, and taken as well as a name.
    /// </summary>
    public sealed class UnityEngine_PropertyName_Adapter : RqlTypeAdapter<PropertyName>
    {
        public override string Description => "PropertyName: the name as text, \"health\" (or its number, as a built game shows it)";

        protected override JsonNode? Encode(PropertyName value, EncodeContext context)
        {
            var id = value.GetHashCode();
#if UNITY_EDITOR
            // "health:1234567"; another name's number would be shown wrong.
            var text = value.ToString();
            var end = ":" + id.ToString(CultureInfo.InvariantCulture);
            if (text.EndsWith(end, System.StringComparison.Ordinal) && text.Substring(0, text.Length - end.Length) is var name && new PropertyName(name) == value) return JsonValue.Create(name);
#endif
            return JsonValue.Create(id);
        }

        protected override bool? Equal(PropertyName value, object? other, RqlKernel kernel) =>
            kernel.TryCoerce(other, typeof(PropertyName), out var coerced, out _) && coerced is PropertyName name ? value == name : (bool?)null;

        public override AdapterOutcome TryCoerce(object? value, System.Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (value is string text) result = new PropertyName(text);
            else if (kernel.TryCoerce(value, typeof(int), out var id, out _)) result = new PropertyName((int)id!);
            else
            {
                reason = "expected a name as text, or a number";
                return AdapterOutcome.Failed;
            }
            return AdapterOutcome.Ok;
        }
    }
}
