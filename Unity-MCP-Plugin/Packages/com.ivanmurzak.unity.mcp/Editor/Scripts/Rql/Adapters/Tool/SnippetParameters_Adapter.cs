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
using com.IvanMurzak.Unity.MCP.Editor.API;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Adapters
{
    /// <summary>
    /// csharp-exec's <see cref="SnippetParameters"/>: an RQL map of named values <c>{go: ref("GameObject#12"), n: 6}</c>. The
    /// values stay as RQL evaluated them; csharp-exec coerces each one with this kernel once it knows the parameter's type.
    /// </summary>
    public sealed class SnippetParameters_Adapter : RqlTypeAdapter
    {
        public SnippetParameters_Adapter() : base(typeof(SnippetParameters)) { }

        public override string? Description =>
            "named values {go: unity.find(\"Player\"), n: 6, label: \"x\", \"Vector3 at\": [1, 2, 3]}; in snippet mode each is a variable " +
            "of the type written before its name, else of its value's type (a Unity object's, string, bool, int, float); in full mode " +
            "each goes to the method's parameter of that name and takes its declared type (Vector3 pos: [1, 2, 3])";

        public override AdapterOutcome TryCoerce(object? value, Type target, RqlKernel kernel, out object? result, out string? reason)
        {
            result = null;
            reason = null;
            if (!(value is ObjectValue named)) return AdapterOutcome.NotHandled;
            if (!SnippetParameters.TryCreate(named, kernel, out var parameters, out reason)) return AdapterOutcome.Failed;
            result = parameters;
            return AdapterOutcome.Ok;
        }
    }
}
