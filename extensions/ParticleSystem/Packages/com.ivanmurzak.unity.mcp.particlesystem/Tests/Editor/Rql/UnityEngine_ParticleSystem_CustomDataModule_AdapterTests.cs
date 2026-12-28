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
    }
}
