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
using com.IvanMurzak.Unity.MCP.Runtime.Rql.ToolFormat;
using Rql.Execution;
using UnityEngine;

namespace UnityMcp.RqlSweep
{
    /// <summary>The sweep over the runtime engine, in a player that sweep.py started.</summary>
    public sealed class RqlSweepPlayer : MonoBehaviour
    {
        private sealed class Host : SweepHost
        {
            public override RqlEngine Engine => RqlRuntime.Engine;
            public override RqlToolBindingCore Binding => RqlRuntime.Binding;
        }

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod]
        private static void Boot()
        {
            if (RqlSweep.Dir == null) return;
            var go = new GameObject("RQL sweep");
            DontDestroyOnLoad(go);
            go.AddComponent<RqlSweepPlayer>();
        }
#endif

        private RqlSweep? _sweep;

        private void Start()
        {
            Application.runInBackground = true;
            _sweep = new RqlSweep(new Host());
        }

        private void Update()
        {
            if (_sweep == null) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                if (_sweep.Step()) continue;
                _sweep = null;
                Application.Quit();
                return;
            }
            while (watch.ElapsedMilliseconds < 100);
        }
    }
}
