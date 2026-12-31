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
using NUnit.Framework;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>
    /// The curves and gradients of the modules are read as copies. In Unity 6 what a module returns is a view of its memory: the
    /// old value changed with the new one.
    /// </summary>
    public class DetachedTests : RollbackTestBase
    {
        private const string GreenToWhite = "[[\"#00ff00\", 0], [\"#ffffff\", 1]]";

        private static Gradient RedToBlue()
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.red, 0f), new GradientColorKey(Color.blue, 1f) }, new[] { new GradientAlphaKey(1f, 0f) });
            return gradient;
        }

        private static void AssertRedToBlue(Gradient gradient)
        {
            Assert.AreEqual(Color.red, gradient.Evaluate(0f));
            Assert.AreEqual(Color.blue, gradient.Evaluate(1f));
        }

        [Test]
        public void AFailedChangeRestoresGradientsAndCurves()
        {
            var main = Ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(RedToBlue());
            main.startSize = new ParticleSystem.MinMaxCurve(2f, AnimationCurve.Linear(0f, 0.25f, 1f, 0.75f));
            var overLifetime = Ps.colorOverLifetime;
            overLifetime.color = new ParticleSystem.MinMaxGradient(RedToBlue(), RedToBlue());
            var trails = Ps.trails;
            trails.colorOverLifetime = new ParticleSystem.MinMaxGradient(RedToBlue());

            AssertFails(SetAndFail($"main.startColor = {GreenToWhite}, main.startSize.curve = [[0, 1], [1, 0]], colorOverLifetime.color = {GreenToWhite}, trails.colorOverLifetime = {GreenToWhite}"),
                "coercion-failed", "4 earlier write(s) were rolled back");
            AssertRedToBlue(Ps.main.startColor.gradient);
            Assert.AreEqual(2f, Ps.main.startSize.curveMultiplier);
            Assert.AreEqual(0.25f, Ps.main.startSize.curve.Evaluate(0f), 1e-4f);
            Assert.AreEqual(0.75f, Ps.main.startSize.curve.Evaluate(1f), 1e-4f);
            Assert.AreEqual(ParticleSystemGradientMode.TwoGradients, Ps.colorOverLifetime.color.mode);
            AssertRedToBlue(Ps.colorOverLifetime.color.gradientMin);
            AssertRedToBlue(Ps.colorOverLifetime.color.gradientMax);
            AssertRedToBlue(Ps.trails.colorOverLifetime.gradient);
        }

        [Test]
        public void TheReceiptShowsTheOldGradient()
        {
            var main = Ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(RedToBlue());
            var before = Cell(Q(P + " | select main.startColor"));
            var r = M(P + $" | set main.startColor = {GreenToWhite}");
            Assert.AreEqual(before, Cell(r, col: 2));
            Assert.AreNotEqual(before, Cell(r, col: 3));
        }

        /// <summary>The gradient and the curve are copies: a write into one is assigned back.</summary>
        [Test]
        public void AWriteIntoAGradientOrCurveIsKept()
        {
            var main = Ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(RedToBlue());
            main.startSize = new ParticleSystem.MinMaxCurve(2f, AnimationCurve.Linear(0f, 0.25f, 1f, 0.75f));
            var data = Ps.customData;
            data.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Color);
            data.SetColor(ParticleSystemCustomData.Custom1, new ParticleSystem.MinMaxGradient(RedToBlue()));
            AssertOk(M(P + " | set main.startColor.gradient.mode = \"Fixed\", main.startSize.curve.preWrapMode = \"Loop\", customData.custom1Color.gradient.mode = \"Fixed\""));
            Assert.AreEqual(GradientMode.Fixed, Ps.main.startColor.gradient.mode);
            AssertRedToBlue(Ps.main.startColor.gradient);
            Assert.AreEqual(WrapMode.Loop, Ps.main.startSize.curve.preWrapMode);
            Assert.AreEqual(GradientMode.Fixed, data.GetColor(ParticleSystemCustomData.Custom1).gradient.mode);
        }

        /// <summary>What another mode uses is kept: a mode can be changed there and back, and set before its curve.</summary>
        [Test]
        public void TheModeChangesBeforeTheCurve()
        {
            AssertOk(M(P + " | set sizeOverLifetime.enabled = true, sizeOverLifetime.size.mode = \"Curve\", sizeOverLifetime.size.curve = [[0, 0], [1, 1]]"));
            Assert.AreEqual(ParticleSystemCurveMode.Curve, Ps.sizeOverLifetime.size.mode);
            Assert.AreEqual(0.5f, Ps.sizeOverLifetime.size.curve.Evaluate(0.5f), 0.01f);
            AssertOk(M(P + " | set main.startSize.mode = \"TwoConstants\", main.startSize.constantMin = 1, main.startSize.constantMax = 3"));
            Assert.AreEqual(1f, Ps.main.startSize.constantMin);
            Assert.AreEqual(3f, Ps.main.startSize.constantMax);
        }
    }
}
