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

    public class UnityEngine_ParticleSystem_SubEmittersModule_AdapterTests : ParticleTestBase
    {
        private ParticleSystem _smoke = null!;

        [SetUp]
        public void AddSmoke()
        {
            _smoke = new GameObject("Smoke").AddComponent<ParticleSystem>();
            _smoke.transform.SetParent(Ps.transform);
        }

        private const string Sparks = P + " and gameObject.name == \"Sparks\"";

        [Test]
        public void EmittersAreReadAndWritten()
        {
            AssertOk(M(Sparks + " | set subEmitters.emitters = [{system: unity.find(\"Smoke\")}, " +
                "{system: unity.find(\"Smoke\"), type: \"Death\", properties: \"InheritColor, InheritSize\", emitProbability: 0.5}]"));
            var sub = Ps.subEmitters;
            Assert.AreEqual(2, sub.subEmittersCount);
            Assert.AreSame(_smoke, sub.GetSubEmitterSystem(0));
            Assert.AreEqual(ParticleSystemSubEmitterType.Birth, sub.GetSubEmitterType(0));
            Assert.AreEqual(ParticleSystemSubEmitterProperties.InheritNothing, sub.GetSubEmitterProperties(0));
            Assert.AreEqual(1f, sub.GetSubEmitterEmitProbability(0));
            Assert.AreEqual(ParticleSystemSubEmitterType.Death, sub.GetSubEmitterType(1));
            Assert.AreEqual(ParticleSystemSubEmitterProperties.InheritColor | ParticleSystemSubEmitterProperties.InheritSize, sub.GetSubEmitterProperties(1));
            Assert.AreEqual(0.5f, sub.GetSubEmitterEmitProbability(1));

            AssertOk(M(Sparks + " | set subEmitters.emitters[0].type = \"Collision\""));
            Assert.AreEqual(ParticleSystemSubEmitterType.Collision, Ps.subEmitters.GetSubEmitterType(0));
            Assert.AreEqual("Death", Cell(Q(Sparks + " | get subEmitters.emitters | select type"), row: 1));
        }

        /// <summary>AddSubEmitter throws on null: a refused write must leave the list as it was, also a write into an element.</summary>
        [Test]
        public void AnEntryWithoutASystemIsRefusedAndNothingIsLost()
        {
            Ps.subEmitters.AddSubEmitter(_smoke, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritNothing);
            AssertFails(M(Sparks + " | set subEmitters.emitters = [{type: \"Death\"}]"), "invalid-value", "[0] needs a system");
            Assert.IsFalse(M(Sparks + " | set subEmitters.emitters[0].system = null").Ok);
            Assert.IsFalse(M(Sparks + " | get subEmitters.emitters | set type = \"Death\"").Ok, "an entry taken out of the list is a copy");
            Assert.AreEqual(1, Ps.subEmitters.subEmittersCount);
            Assert.AreSame(_smoke, Ps.subEmitters.GetSubEmitterSystem(0));
        }

        [Test]
        public void EmptySlotsAreLeftOut()
        {
            var sub = Ps.subEmitters;
            sub.AddSubEmitter(_smoke, ParticleSystemSubEmitterType.Birth, ParticleSystemSubEmitterProperties.InheritNothing);
            sub.SetSubEmitterSystem(0, null);
            Assert.AreEqual("[]", Cell(Q(Sparks + " | select subEmitters.emitters")));
            AssertOk(M(Sparks + " | set subEmitters.emitters = append(subEmitters.emitters, {system: unity.find(\"Smoke\")})"));
            Assert.AreEqual(1, Ps.subEmitters.subEmittersCount);
            Assert.AreSame(_smoke, Ps.subEmitters.GetSubEmitterSystem(0));
        }
    }
}
