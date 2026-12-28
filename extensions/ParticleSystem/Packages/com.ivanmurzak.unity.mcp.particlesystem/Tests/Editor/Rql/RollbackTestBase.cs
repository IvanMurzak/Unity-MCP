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
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using NUnit.Framework;
using Rql;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Particles
{
    using ParticleSystem = UnityEngine.ParticleSystem;

    /// <summary>Changes that fail while they are written, after every check has passed.</summary>
    public abstract class RollbackTestBase : ParticleTestBase
    {
        /// <summary>Runs a <c>set</c> with one more assignment, which fails on write: the others are rolled back.</summary>
        protected static QueryResult SetAndFail(string assignments)
        {
            RqlUnity.Engine.AddAdapter(new FailingMember());
            return M(P + " | set " + assignments + ", failsOnWrite = true");
        }

        [TearDown]
        public void ForgetFailingMember() => RqlUnity.Reset();

        private sealed class FailingMember : RqlTypeAdapter<ParticleSystem>
        {
            protected override void Members(MemberTable<ParticleSystem> m) =>
                m.Add<bool>("failsOnWrite", _ => false, (_, _) => throw new InvalidOperationException("refused"));
        }
    }
}
