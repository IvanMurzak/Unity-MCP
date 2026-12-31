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
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>
    /// CustomDataModule: the mode, vector and color of both streams, which Unity gives only through GetMode / SetMode,
    /// GetVector / SetVector and GetColor / SetColor.
    /// </summary>
    public sealed class UnityEngine_ParticleSystem_CustomDataModule_Adapter : RqlTypeAdapter<ParticleSystem.CustomDataModule>
    {
        private const int MaxComponents = 4;

        protected override void Members(MemberTable<ParticleSystem.CustomDataModule> m)
        {
            m.WritesThrough();
            AddStream(m, "custom1", ParticleSystemCustomData.Custom1);
            AddStream(m, "custom2", ParticleSystemCustomData.Custom2);
        }

        private static void AddStream(MemberTable<ParticleSystem.CustomDataModule> m, string name, ParticleSystemCustomData stream) =>
            m.Add(name + "Mode", d => d.GetMode(stream), (d, mode) => d.SetMode(stream, mode), description: "Disabled, Vector or Color")
             .AddList(name + "Vector", d => ModuleList.Read(d.GetVectorComponentCount(stream), i => Detached.Copy(d.GetVector(stream, i))),
                 (d, components) => SetVector(d, stream, components),
                 components => components.Count >= 1 && components.Count <= MaxComponents ? null : $"1 to {MaxComponents} components, not {components.Count}",
                 $"mode Vector: 1 to {MaxComponents} components, each a number or [min, max]")
             .Add(name + "Color", d => Detached.Copy(d.GetColor(stream)), (d, color) => d.SetColor(stream, color), description: "mode Color: a color, [color, color] or gradient keys")
             .CopyOnRead(name + "Color");

        private static void SetVector(ParticleSystem.CustomDataModule data, ParticleSystemCustomData stream, List<ParticleSystem.MinMaxCurve> components)
        {
            data.SetVectorComponentCount(stream, components.Count);
            for (int i = 0; i < components.Count; i++) data.SetVector(stream, i, components[i]);
        }
    }
}
