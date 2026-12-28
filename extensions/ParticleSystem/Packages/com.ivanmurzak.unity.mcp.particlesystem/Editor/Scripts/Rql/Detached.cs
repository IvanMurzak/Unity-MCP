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

    /// <summary>
    /// Copies of the curves and gradients a module returns. In Unity 6 they are views of the module's own memory: a later write
    /// changes them, so a list written back in another order, or a rolled back write, would store the wrong ones.
    /// </summary>
    internal static class Detached
    {
        public static ParticleSystem.MinMaxCurve Copy(ParticleSystem.MinMaxCurve value) => value.mode switch
        {
            ParticleSystemCurveMode.Curve => new ParticleSystem.MinMaxCurve(value.curveMultiplier, Copy(value.curve)),
            ParticleSystemCurveMode.TwoCurves => new ParticleSystem.MinMaxCurve(value.curveMultiplier, Copy(value.curveMin), Copy(value.curveMax)),
            _ => value,
        };

        public static ParticleSystem.MinMaxGradient Copy(ParticleSystem.MinMaxGradient value) => value.mode switch
        {
            ParticleSystemGradientMode.Gradient => new ParticleSystem.MinMaxGradient(Copy(value.gradient)),
            ParticleSystemGradientMode.TwoGradients => new ParticleSystem.MinMaxGradient(Copy(value.gradientMin), Copy(value.gradientMax)),
            ParticleSystemGradientMode.RandomColor => new ParticleSystem.MinMaxGradient(Copy(value.gradient)) { mode = ParticleSystemGradientMode.RandomColor },
            _ => value,
        };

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
