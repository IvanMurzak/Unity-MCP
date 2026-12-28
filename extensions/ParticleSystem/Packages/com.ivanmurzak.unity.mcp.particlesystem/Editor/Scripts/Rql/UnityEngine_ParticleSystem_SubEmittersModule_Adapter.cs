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
using System.Linq;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>SubEmittersModule: <c>emitters</c>, which Unity gives only through GetSubEmitterSystem / AddSubEmitter ….</summary>
    public sealed class UnityEngine_ParticleSystem_SubEmittersModule_Adapter : RqlTypeAdapter<ParticleSystem.SubEmittersModule>
    {
        protected override void Members(MemberTable<ParticleSystem.SubEmittersModule> m) =>
            m.WritesThrough()
             .AddList("emitters",
                 s => ModuleList.Read(s.subEmittersCount, i => new SubEmitterView
                 {
                     system = s.GetSubEmitterSystem(i),
                     type = s.GetSubEmitterType(i),
                     properties = s.GetSubEmitterProperties(i),
                     emitProbability = s.GetSubEmitterEmitProbability(i),
                 }).Where(e => e.system != null).ToList(),
                 (s, emitters) => ModuleList.Replace(s.subEmittersCount, s.RemoveSubEmitter,
                     e => s.AddSubEmitter(e.system, e.type, e.properties, e.emitProbability), emitters),
                 emitters => ModuleList.FirstReason(emitters, e => e?.system == null ? "needs a system" : null),
                 "sub-emitters: system (a child ParticleSystem), type (Birth, Collision, Death …), properties (InheritColor …), emitProbability");
    }
}
