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

    public class UnityEngine_ParticleSystem_CustomDataModule_AdapterTests : ParticleTestBase
    {
        [Test]
        public void BothStreamsAreReadAndWritten()
        {
            AssertOk(M(P + " | set customData.enabled = true, customData.custom1Mode = \"Vector\", customData.custom1Vector = [1, [0, 2]], " +
                "customData.custom2Mode = \"Color\", customData.custom2Color = \"#ff0000\""));
            var data = Ps.customData;
            Assert.AreEqual(ParticleSystemCustomDataMode.Vector, data.GetMode(ParticleSystemCustomData.Custom1));
            Assert.AreEqual(2, data.GetVectorComponentCount(ParticleSystemCustomData.Custom1));
            Assert.AreEqual(1f, data.GetVector(ParticleSystemCustomData.Custom1, 0).constant);
            Assert.AreEqual(2f, data.GetVector(ParticleSystemCustomData.Custom1, 1).constantMax);
            Assert.AreEqual(ParticleSystemCustomDataMode.Color, data.GetMode(ParticleSystemCustomData.Custom2));
            Assert.AreEqual(Color.red, data.GetColor(ParticleSystemCustomData.Custom2).color);

            AssertOk(M(P + " | set customData.custom1Vector[0] = 4"));
            Assert.AreEqual("[4,[0,2]]", Cell(Q(P + " | select customData.custom1Vector")));
        }

        [TestCase("[]")]
        [TestCase("[1, 2, 3, 4, 5]")]
        public void AVectorHasOneToFourComponents(string vector) =>
            AssertFails(M(P + " | set customData.custom1Vector = " + vector), "invalid-value", "1 to 4 components");

        /// <summary>The last assignment fails while it is written, so the others are rolled back.</summary>
        [Test]
        public void AFailedChangeRestoresCurveAndGradient()
        {
            var data = Ps.customData;
            data.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            data.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 1);
            data.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(2f, AnimationCurve.Linear(0f, 0.25f, 1f, 0.75f)));
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.red, 0f), new GradientColorKey(Color.blue, 1f) }, new[] { new GradientAlphaKey(1f, 0f) });
            data.SetMode(ParticleSystemCustomData.Custom2, ParticleSystemCustomDataMode.Color);
            data.SetColor(ParticleSystemCustomData.Custom2, new ParticleSystem.MinMaxGradient(gradient));
            Ps.collision.AddPlane(Ps.transform);

            AssertFails(M(P + " | set customData.custom1Vector = [1, 2], customData.custom2Color = [[\"#00ff00\", 0], [\"#ffffff\", 1]], collision.planes[0] = null"),
                "coercion-failed", "2 earlier write(s) were rolled back");
            Assert.AreEqual(1, data.GetVectorComponentCount(ParticleSystemCustomData.Custom1));
            Assert.AreEqual(0.75f, data.GetVector(ParticleSystemCustomData.Custom1, 0).curve.Evaluate(1f), 1e-4f);
            Assert.AreEqual(Color.red, data.GetColor(ParticleSystemCustomData.Custom2).gradient.Evaluate(0f));
            Assert.AreEqual(Color.blue, data.GetColor(ParticleSystemCustomData.Custom2).gradient.Evaluate(1f));
        }
    }
}
