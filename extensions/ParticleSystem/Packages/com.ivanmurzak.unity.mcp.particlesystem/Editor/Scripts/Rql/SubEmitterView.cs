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
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>One entry of <c>subEmitters.emitters</c>, with the defaults the Inspector gives a new one.</summary>
    public sealed class SubEmitterView
    {
        public ParticleSystem? system;
        public ParticleSystemSubEmitterType type = ParticleSystemSubEmitterType.Birth;
        public ParticleSystemSubEmitterProperties properties = ParticleSystemSubEmitterProperties.InheritNothing;
        public float emitProbability = 1f;
    }
}
