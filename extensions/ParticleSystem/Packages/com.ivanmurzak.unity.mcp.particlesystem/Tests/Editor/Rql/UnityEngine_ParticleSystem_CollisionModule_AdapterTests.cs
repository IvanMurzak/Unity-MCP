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

    public class UnityEngine_ParticleSystem_CollisionModule_AdapterTests : ParticleTestBase
    {
        [Test]
        public void PlanesAreReadAndWritten()
        {
            var floor = new GameObject("Floor").transform;
            AssertOk(M(P + " | set collision.planes = [unity.find(\"Floor\")]"));
            Assert.AreEqual(1, Ps.collision.planeCount);
            Assert.AreSame(floor, Ps.collision.GetPlane(0));
            StringAssert.Contains("Floor", Cell(Q(P + " | select collision.planes")));
            AssertOk(M(P + " | set collision.planes = append(collision.planes, gameObject.transform)"));
            Assert.AreSame(floor, Ps.collision.GetPlane(0));
            Assert.AreSame(Ps.transform, Ps.collision.GetPlane(1));
        }
    }
}
