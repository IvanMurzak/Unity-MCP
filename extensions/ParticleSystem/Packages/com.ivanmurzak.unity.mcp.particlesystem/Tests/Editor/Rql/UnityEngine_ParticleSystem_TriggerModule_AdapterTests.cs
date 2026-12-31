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
using NUnit.Framework;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    public class UnityEngine_ParticleSystem_TriggerModule_AdapterTests : ParticleTestBase
    {
        // By name: the test assembly does not depend on the physics modules either.
        private static Component AddCollider(string type, string module) =>
            new GameObject("Zone").AddComponent(Type.GetType($"UnityEngine.{type}, UnityEngine.{module}", throwOnError: true));

        [TestCase("BoxCollider", "PhysicsModule")]
        [TestCase("CircleCollider2D", "Physics2DModule")]
        public void CollidersAreReadAndWritten(string type, string module)
        {
            var zone = AddCollider(type, module);
            var id = Cell(Q($"objects | get components | where $ is {type} | select $ref"));
            AssertOk(M(P + $" | set trigger.colliders = [ref(\"{id}\")]"));
            Assert.AreEqual(1, Ps.trigger.colliderCount);
            Assert.AreSame(zone, Ps.trigger.GetCollider(0));
            StringAssert.Contains(type, Cell(Q(P + " | select trigger.colliders")));
            AssertOk(M(P + " | set trigger.colliders = []"));
            Assert.AreEqual(0, Ps.trigger.colliderCount);
        }

        [Test]
        public void OtherComponentsAndNullAreRefused()
        {
            Ps.trigger.AddCollider(AddCollider("BoxCollider", "PhysicsModule"));
            AssertFails(M(P + " | set trigger.colliders = [gameObject.transform]"), "invalid-value", "[0] is a Transform, not a Collider");
            AssertFails(M(P + " | set trigger.colliders = [null]"), "invalid-value", "[0] is empty");
            Assert.AreEqual(1, Ps.trigger.colliderCount);
        }
    }
}
