/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters;
using com.IvanMurzak.Unity.MCP.TestFiles;
using NUnit.Framework;
using Rql;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Adapters
{
    /// <summary>
    /// The curve and keyframe literals of the plugin itself, on the runtime engine: it leaves Editor modules out, so no
    /// extension installed in the shared test projects takes part. Only <see cref="TheAdaptersAreThePluginsOwn"/> also
    /// looks at the Editor's engine, where no extension may add an adapter for these types.
    /// </summary>
    public class UnityEngine_AnimationCurve_AdapterTests : AdapterTestBase
    {
        private RqlTestBehaviour _b = null!;

        [SetUp]
        public void Holder()
        {
            RqlRuntime.Reset();
            _b = new GameObject("Holder").AddComponent<RqlTestBehaviour>();
        }

        private static QueryResult Set(string assignment) => SetOn(nameof(RqlTestBehaviour), assignment);

        private static QueryResult SetOn(string type, string assignment) =>
            RqlRuntime.Engine.Execute($"objects | get components | where $ is {type} | set {assignment}", null, new QueryOptions { AllowMutation = true });

        [Test]
        public void TheAdaptersAreThePluginsOwn()
        {
            // The Editor's engine has the modules of every extension installed in the test project.
            foreach (var engine in new[] { RqlRuntime.Engine, RqlUnity.Engine })
                foreach (var type in new[] { typeof(AnimationCurve), typeof(Keyframe) })
                {
                    var adapters = engine.Types.Info(type).Adapters;
                    Assert.IsNotEmpty(adapters, type.Name);
                    foreach (var adapter in adapters)
                        Assert.AreEqual(typeof(UnityEngine_AnimationCurve_Adapter).Assembly, adapter.GetType().Assembly, adapter.GetType().FullName);
                }
        }

        [Test]
        public void AListOfKeyframesIsACurve()
        {
            AssertOk(Set("curve = [[0, 1], [0.5, 2, 3, -3], \"(1, 4)\", {time: 2, value: 5, weightedMode: \"Both\", inWeight: 0.2}]"));
            var keys = _b.curve.keys;
            Assert.AreEqual(4, keys.Length);
            Assert.AreEqual(new Keyframe(0, 1), keys[0]);
            Assert.AreEqual(new Keyframe(0.5f, 2, 3, -3), keys[1]);
            Assert.AreEqual(new Keyframe(1, 4), keys[2]);
            Assert.AreEqual(5f, keys[3].value);
            Assert.AreEqual(WeightedMode.Both, keys[3].weightedMode);
            Assert.AreEqual(0.2f, keys[3].inWeight, 1e-5f);
        }

        [Test]
        public void ACurveIsAlsoAnObjectLiteral()
        {
            AssertOk(Set("curve = {keys: [[0, 0], [1, 3]], postWrapMode: \"Loop\"}"));
            Assert.AreEqual(3f, _b.curve.keys[1].value);
            Assert.AreEqual(WrapMode.Loop, _b.curve.postWrapMode);
        }

        [Test]
        public void AKeyIsWrittenInPlace()
        {
            AssertOk(Set("curve.keys[1].value = 5"));
            Assert.AreEqual(5f, _b.curve.keys[1].value);
            Assert.AreEqual(2, _b.curve.length);
        }

        // Engine properties return a new curve on every read: a change of a part is assigned back (DEV-1172).
        [Test]
        public void AKeyOfARenderersCurveIsAssignedBack()
        {
            var line = new GameObject("Line").AddComponent<LineRenderer>();
            var trail = new GameObject("Trail").AddComponent<TrailRenderer>();
            foreach (var type in new[] { nameof(LineRenderer), nameof(TrailRenderer) })
            {
                AssertOk(SetOn(type, "widthCurve = [[0, 0], [1, 1]]"));
                AssertOk(SetOn(type, "widthCurve.keys[1].value = 5, widthCurve.keys[0].value = 2"));
                AssertOk(SetOn(type, "widthCurve.postWrapMode = \"Loop\""));
            }
            foreach (var curve in new[] { line.widthCurve, trail.widthCurve })
            {
                Assert.AreEqual(2, curve.length);
                Assert.AreEqual(2f, curve.keys[0].value);
                Assert.AreEqual(5f, curve.keys[1].value);
                Assert.AreEqual(WrapMode.Loop, curve.postWrapMode);
            }
        }

        [Test]
        public void ABadKeyframeChangesNothing()
        {
            AssertFails(Set("curve = [[0, 1], [1]]"), "coercion-failed", "expected a keyframe");
            AssertFails(Set("curve = [[0, 1], \"x\"]"), "coercion-failed", "expected a keyframe");
            AssertFails(Set("curve = [[0, 1], [1, \"a\"]]"), "coercion-failed", "keyframe element 1 is not a number");
            Assert.AreEqual(1f, _b.curve.keys[1].value);
        }
    }
}
