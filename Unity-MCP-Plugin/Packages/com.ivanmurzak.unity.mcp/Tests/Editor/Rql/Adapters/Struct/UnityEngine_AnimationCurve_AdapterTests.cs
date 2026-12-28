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
    /// The curve and keyframe literals of the plugin itself. On the runtime engine, which leaves Editor modules out: on the
    /// Editor's, the Animation extension's adapters answer first where it is installed (as in the shared test projects).
    /// </summary>
    public class UnityEngine_AnimationCurve_AdapterTests : AdapterTestBase
    {
        private RqlTestBehaviour _b = null!;
        private const string B = "objects | get components | where $ is RqlTestBehaviour";

        [SetUp]
        public void Holder()
        {
            RqlRuntime.Reset();
            _b = new GameObject("Holder").AddComponent<RqlTestBehaviour>();
        }

        private static QueryResult Set(string assignment) =>
            RqlRuntime.Engine.Execute(B + " | set " + assignment, null, new QueryOptions { AllowMutation = true });

        [Test]
        public void TheAdaptersAreThePluginsOwn()
        {
            foreach (var type in new[] { typeof(AnimationCurve), typeof(Keyframe) })
                foreach (var adapter in RqlRuntime.Engine.Types.Info(type).Adapters)
                    Assert.AreEqual(typeof(UnityEngine_AnimationCurve_Adapter).Assembly, adapter.GetType().Assembly, adapter.GetType().FullName);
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
