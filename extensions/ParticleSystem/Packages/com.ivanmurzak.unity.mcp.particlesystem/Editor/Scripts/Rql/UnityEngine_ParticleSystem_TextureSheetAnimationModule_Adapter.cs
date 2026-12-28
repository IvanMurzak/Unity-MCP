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

    /// <summary>TextureSheetAnimationModule: <c>sprites</c>, which Unity gives only through GetSprite / AddSprite / RemoveSprite.</summary>
    public sealed class UnityEngine_ParticleSystem_TextureSheetAnimationModule_Adapter : RqlTypeAdapter<ParticleSystem.TextureSheetAnimationModule>
    {
        protected override void Members(MemberTable<ParticleSystem.TextureSheetAnimationModule> m) =>
            m.WritesThrough()
             .AddReferences("sprites", t => t.spriteCount, (t, i) => t.GetSprite(i), (t, s) => t.AddSprite(s), (t, i) => t.RemoveSprite(i),
                 "mode Sprites: the sprites in order");
    }
}
