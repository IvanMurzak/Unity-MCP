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
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>ExternalForcesModule: <c>influences</c>, which Unity gives only through GetInfluence / AddInfluence / RemoveInfluence.</summary>
    public sealed class UnityEngine_ParticleSystem_ExternalForcesModule_Adapter : RqlTypeAdapter<ParticleSystem.ExternalForcesModule>
    {
        protected override void Members(MemberTable<ParticleSystem.ExternalForcesModule> m) =>
            m.WritesThrough()
             .AddReferences("influences", f => f.influenceCount, (f, i) => f.GetInfluence(i), (f, field) => f.AddInfluence(field), (f, i) => f.RemoveInfluence(i),
                 "influenceFilter List: the ParticleSystemForceField components that act on the particles");
    }
}
