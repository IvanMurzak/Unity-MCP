/*
┌─────────────────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)                        │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-AI-ParticleSystem) │
│  Copyright (c) 2026 Ivan Murzak                                             │
│  Licensed under the MIT License.                                            │
│  See the LICENSE file in the project root for more information.             │
└─────────────────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>
    /// One entry of <c>subEmitters.emitters</c>. A struct, so RQL refuses to change an entry taken out of its list, where the
    /// change would be lost.
    /// </summary>
    public struct SubEmitterView
    {
        public ParticleSystem? system;
        public ParticleSystemSubEmitterType type;
        public ParticleSystemSubEmitterProperties properties;
        public float emitProbability;
    }

    /// <summary>What a literal leaves out: type Birth, properties InheritNothing (their zero values) and emitProbability 1.</summary>
    public sealed class SubEmitterView_Adapter : RqlTypeAdapter<SubEmitterView>
    {
        public override object? CreateForLiteral(Type type, object? outer) => new SubEmitterView { emitProbability = 1f };
    }
}
