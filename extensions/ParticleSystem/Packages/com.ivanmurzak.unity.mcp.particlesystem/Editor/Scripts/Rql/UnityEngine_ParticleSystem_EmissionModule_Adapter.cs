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
using System.Collections.Generic;
using System.Linq;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>EmissionModule: <c>bursts</c>, which Unity gives only through GetBursts / SetBursts.</summary>
    public sealed class UnityEngine_ParticleSystem_EmissionModule_Adapter : RqlTypeAdapter<ParticleSystem.EmissionModule>
    {
        // SetBursts drops the rest without a word.
        private const int MaxBursts = 8;

        protected override void Members(MemberTable<ParticleSystem.EmissionModule> m) =>
            m.WritesThrough()
             .AddList("bursts", Read, (e, bursts) => e.SetBursts(bursts.ToArray()),
                 bursts => bursts.Count <= MaxBursts ? null : $"a particle system has at most {MaxBursts} bursts, not {bursts.Count}",
                 $"at most {MaxBursts} bursts: time, count (a number or [min, max]), cycleCount (0 = forever), repeatInterval, probability");

        private static List<ParticleSystem.Burst> Read(ParticleSystem.EmissionModule emission)
        {
            var bursts = new ParticleSystem.Burst[emission.burstCount];
            emission.GetBursts(bursts);
            return bursts.Select(burst =>
            {
                burst.count = Detached.Copy(burst.count);
                return burst;
            }).ToList();
        }
    }
}
