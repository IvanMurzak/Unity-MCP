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
using System.Linq;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>
    /// Copies of the curves and gradients a module returns. In Unity 6 they are views of the module's own memory: a later write
    /// changes them, so a list written back in another order, or a rolled back write, would store the wrong ones.
    /// </summary>
    internal static class Detached
    {
        public static ParticleSystem.MinMaxCurve Copy(ParticleSystem.MinMaxCurve value)
        {
            if (value.curveMin != null) value.curveMin = Copy(value.curveMin);
            if (value.curveMax != null) value.curveMax = Copy(value.curveMax);
            return value;
        }

        public static ParticleSystem.MinMaxGradient Copy(ParticleSystem.MinMaxGradient value)
        {
            if (value.gradientMin != null) value.gradientMin = Copy(value.gradientMin);
            if (value.gradientMax != null) value.gradientMax = Copy(value.gradientMax);
            return value;
        }

        /// <summary>
        /// Every curve and gradient member of a module is read as a copy. A write into the curve or gradient itself
        /// (<c>main.startColor.gradient.colorKeys</c>) is then assigned back through the member.
        /// </summary>
        public static MemberTable DetachCurvesAndGradients(this MemberTable members)
        {
            foreach (var member in members.Members.Where(m => m.CanRead).ToList())
            {
                Func<object, object?>? copy =
                    member.Type == typeof(ParticleSystem.MinMaxCurve) ? module => Copy((ParticleSystem.MinMaxCurve)member.Getter(module)!) :
                    member.Type == typeof(ParticleSystem.MinMaxGradient) ? module => Copy((ParticleSystem.MinMaxGradient)member.Getter(module)!) : null;
                if (copy != null) members.Wrap(member.Name, copy).CopyOnRead(member.Name);
            }
            return members;
        }

        private static AnimationCurve Copy(AnimationCurve curve) =>
            new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };

        private static Gradient Copy(Gradient gradient)
        {
            var copy = new Gradient { mode = gradient.mode, colorSpace = gradient.colorSpace };
            copy.SetKeys(gradient.colorKeys, gradient.alphaKeys);
            return copy;
        }
    }
}
