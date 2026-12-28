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
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    public class ParticleSystemGuideTests : ParticleTestBase
    {
        /// <summary>Every example query of the guide runs, in order.</summary>
        [Test]
        public void EveryGuideExampleRuns()
        {
            new GameObject("Smoke").AddComponent<ParticleSystem>();
            var skill = global::com.IvanMurzak.Unity.MCP.Editor.API.Skill_Rql.Render();
            var guide = skill.Substring(skill.IndexOf("## Particle systems", System.StringComparison.Ordinal));
            var queries = Regex.Match(guide, "```\\n(.*?)```", RegexOptions.Singleline).Groups[1].Value.Split('\n')
                .Select(l => Regex.Split(l, "\\s{3,}")[0].Trim()).Where(l => l.Length > 0).ToList();
            Assert.GreaterOrEqual(queries.Count, 9);
            foreach (var q in queries)
            {
                var r = M(q);
                Assert.IsTrue(r.Ok, q + "\n" + Table(r));
            }
            Assert.AreEqual(50f, Ps.emission.GetBurst(0).count.constant);
            Assert.AreEqual(1f, Ps.sizeOverLifetime.size.curve.Evaluate(1f), 1e-4f);
            Assert.AreEqual(1, Ps.subEmitters.subEmittersCount);
        }
    }
}
