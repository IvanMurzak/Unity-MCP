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
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    public class UnityEngine_ParticleSystem_EmissionModule_AdapterTests : ParticleTestBase
    {
        [Test]
        public void BurstsAreReadAndWritten()
        {
            AssertOk(M(P + " | set emission.bursts = [{time: 0, count: 30}, {time: 1, count: [5, 10], cycleCount: 3, repeatInterval: 0.5, probability: 0.25}]"));
            Assert.AreEqual(2, Ps.emission.burstCount);
            Assert.AreEqual(30f, Ps.emission.GetBurst(0).count.constant);
            Assert.AreEqual(1f, Ps.emission.GetBurst(0).probability);
            var second = Ps.emission.GetBurst(1);
            Assert.AreEqual(1f, second.time);
            Assert.AreEqual(5f, second.count.constantMin);
            Assert.AreEqual(10f, second.count.constantMax);
            Assert.AreEqual(3, second.cycleCount);
            Assert.AreEqual(0.5f, second.repeatInterval);
            Assert.AreEqual(0.25f, second.probability);
            Assert.AreEqual("[5,10]", Cell(Q(P + " | get emission.bursts | select count"), row: 1));
        }

        [Test]
        public void OneBurstChangesInPlaceAndOneIsAppended()
        {
            Ps.emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 10), new ParticleSystem.Burst(1f, 20) });
            AssertOk(M(P + " | set emission.bursts[1].count = 50, emission.bursts[1].time = 1.5"));
            Assert.AreEqual(10f, Ps.emission.GetBurst(0).count.constant);
            Assert.AreEqual(50f, Ps.emission.GetBurst(1).count.constant);
            Assert.AreEqual(1.5f, Ps.emission.GetBurst(1).time);
            AssertOk(M(P + " | set emission.bursts = append(emission.bursts, {time: 2, count: 7})"));
            Assert.AreEqual(3, Ps.emission.burstCount);
            Assert.AreEqual(7f, Ps.emission.GetBurst(2).count.constant);
        }

        /// <summary>Unity keeps the first 8 and says nothing.</summary>
        [Test]
        public void MoreBurstsThanUnityKeepsAndNullAreRefused()
        {
            string Bursts(int n) => P + " | set emission.bursts = [" + string.Join(", ", Enumerable.Range(0, n).Select(i => $"{{time: {i}, count: 1}}")) + "]";
            AssertOk(M(Bursts(8)));
            Assert.AreEqual(8, Ps.emission.burstCount);
            Assert.IsFalse(M(P + " | set emission.bursts = null").Ok);
            AssertFails(M(Bursts(9), dryRun: true), "invalid-value", "at most 8 bursts");
            Assert.AreEqual(8, Ps.emission.burstCount);
        }

        /// <summary>A burst read before the write must not be a view of the slot it is moved out of.</summary>
        [Test]
        public void ACurveSurvivesMovingItsBurst()
        {
            AddBurstWithCurve();
            AssertOk(M(P + " | set emission.bursts = insert(emission.bursts, 0, {time: 0, count: 1})"));
            Assert.AreEqual(1f, Ps.emission.GetBurst(0).count.constant);
            AssertCurve(Ps.emission.GetBurst(1).count);

            var second = new ParticleSystem.Burst(2f, new ParticleSystem.MinMaxCurve(5f, AnimationCurve.Constant(0f, 1f, 1f)));
            Ps.emission.SetBursts(new[] { Ps.emission.GetBurst(1), second });
            AssertOk(M(P + " | set emission.bursts = [emission.bursts[1], emission.bursts[0]]"));
            Assert.AreEqual(5f, Ps.emission.GetBurst(0).count.curveMultiplier);
            Assert.AreEqual(1f, Ps.emission.GetBurst(0).count.curve.Evaluate(0f), 1e-4f);
            AssertCurve(Ps.emission.GetBurst(1).count);
        }

        /// <summary>The second assignment fails while it is written, so the first is rolled back.</summary>
        [Test]
        public void AFailedChangeRestoresTheBursts()
        {
            AddBurstWithCurve();
            Ps.collision.AddPlane(Ps.transform);
            var r = M(P + " | set emission.bursts = [{time: 0, count: 1}, {time: 1, count: 2}], collision.planes[0] = null");
            AssertFails(r, "coercion-failed", "1 earlier write(s) were rolled back");
            Assert.AreEqual(1, Ps.emission.burstCount);
            AssertCurve(Ps.emission.GetBurst(0).count);
        }

        private void AddBurstWithCurve() =>
            Ps.emission.SetBursts(new[] { new ParticleSystem.Burst(1f, new ParticleSystem.MinMaxCurve(20f, AnimationCurve.Linear(0f, 0.25f, 1f, 0.75f))) });

        private static void AssertCurve(ParticleSystem.MinMaxCurve count)
        {
            Assert.AreEqual(ParticleSystemCurveMode.Curve, count.mode);
            Assert.AreEqual(20f, count.curveMultiplier);
            Assert.AreEqual(0.25f, count.curve.Evaluate(0f), 1e-4f);
            Assert.AreEqual(0.75f, count.curve.Evaluate(1f), 1e-4f);
        }
    }
}
