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
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// AsyncOperation, Coroutine and the like are handles of the engine's: a literal would be one without a native object (reading
    /// it crashes or throws).
    /// </summary>
    public sealed class UnityEngine_YieldInstruction_Adapter : RqlTypeAdapter
    {
        public UnityEngine_YieldInstruction_Adapter() : base(typeof(YieldInstruction)) { }

        public override LiteralKind? LiteralKindOf(Type type) => LiteralKind.Engine;
    }
}
