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

    /// <summary>CollisionModule: <c>planes</c>, which Unity gives only through GetPlane / AddPlane / RemovePlane.</summary>
    public sealed class UnityEngine_ParticleSystem_CollisionModule_Adapter : RqlTypeAdapter<ParticleSystem.CollisionModule>
    {
        protected override void Members(MemberTable<ParticleSystem.CollisionModule> m) =>
            m.WritesThrough()
             .AddReferences("planes", c => c.planeCount, (c, i) => c.GetPlane(i), (c, p) => c.AddPlane(p), (c, i) => c.RemovePlane(i),
                 "type Planes: the Transforms whose XZ planes the particles hit");
    }
}
