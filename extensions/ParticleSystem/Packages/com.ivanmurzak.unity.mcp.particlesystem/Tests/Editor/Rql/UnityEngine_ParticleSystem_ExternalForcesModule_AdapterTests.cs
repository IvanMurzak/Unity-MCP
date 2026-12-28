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

    public class UnityEngine_ParticleSystem_ExternalForcesModule_AdapterTests : ParticleTestBase
    {
        [Test]
        public void InfluencesAreReadAndWritten()
        {
            var wind = new GameObject("Wind").AddComponent<ParticleSystemForceField>();
            AssertOk(M(P + " | set externalForces.influenceFilter = \"List\", externalForces.influences = [unity.find(\"Wind\")]"));
            Assert.AreEqual(1, Ps.externalForces.influenceCount);
            Assert.AreSame(wind, Ps.externalForces.GetInfluence(0));
            StringAssert.Contains("Wind", Cell(Q(P + " | select externalForces.influences")));
            AssertFails(M(P + " | set externalForces.influences = [null]"), "invalid-value", "[0] is empty");
            Assert.AreEqual(1, Ps.externalForces.influenceCount);
        }
    }
}
