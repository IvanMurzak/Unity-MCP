/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#if UNITY_MCP_RQL_PHYSICS && !UNITY_6000_6_OR_NEWER
#nullable enable
using System;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// ArticulationBody: while it is inactive or disabled (a prefab asset always is) it has no native body, and these
    /// setters crash Unity (2022.3; not 6000.6): refused before the write.
    /// </summary>
    public sealed class UnityEngine_ArticulationBody_Adapter : RqlTypeAdapter<ArticulationBody>
    {
        protected override void Members(MemberTable<ArticulationBody> m)
        {
            foreach (var name in new[] { "automaticCenterOfMass", "automaticInertiaTensor" })
            {
                var index = -1;
                for (int i = 0; i < m.Untyped.Members.Count; i++)
                    if (m.Untyped.Members[i].Name == name) index = i;
                if (index < 0) continue; // stripped
                var member = m.Untyped.Members[index];
                var set = (Action<object, object?>)member.SetValue;
                m.Untyped.Add(name, member.Type, member.Getter, set,
                    (o, v) => ((ArticulationBody)o).isActiveAndEnabled ? null : $"{name} can be set only while the ArticulationBody is active and enabled: Unity crashes otherwise");
            }
        }
    }
}
#endif
