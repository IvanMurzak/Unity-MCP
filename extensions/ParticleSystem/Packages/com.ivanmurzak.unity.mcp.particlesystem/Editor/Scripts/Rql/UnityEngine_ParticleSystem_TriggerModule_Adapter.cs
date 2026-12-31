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

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>TriggerModule: <c>colliders</c>, which Unity gives only through GetCollider / AddCollider / RemoveCollider.</summary>
    public sealed class UnityEngine_ParticleSystem_TriggerModule_Adapter : RqlTypeAdapter<ParticleSystem.TriggerModule>
    {
        protected override void Members(MemberTable<ParticleSystem.TriggerModule> m) =>
            m.WritesThrough()
             .AddReferences("colliders", t => t.colliderCount, (t, i) => t.GetCollider(i), (t, c) => t.AddCollider(c), (t, i) => t.RemoveCollider(i),
                 "the Collider / Collider2D components that trigger the particles",
                 c => IsCollider(c.GetType()) ? null : $"is a {c.GetType().Name}, not a Collider or Collider2D component");

        // By name: this package does not depend on the physics modules.
        private static bool IsCollider(Type? type)
        {
            for (; type != null; type = type.BaseType)
                if (type.FullName == "UnityEngine.Collider" || type.FullName == "UnityEngine.Collider2D") return true;
            return false;
        }
    }
}
