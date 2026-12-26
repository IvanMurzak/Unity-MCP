/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#if UNITY_MCP_RQL_PHYSICS
#nullable enable
using System.Linq;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Collider (only with com.unity.modules.physics): the member of WheelCollider that crashes without a wheel
    /// (<c>material</c>, which instantiates a copy: <see cref="EngineMembers_Adapter"/>).
    /// </summary>
    public sealed class UnityEngine_Collider_Adapter : RqlTypeAdapter<Collider>
    {
        protected override void Members(MemberTable<Collider> m)
        {
            // WheelCollider (the vehicles module, so by name): its native wheel exists only on an active Rigidbody, and without
            // one this member crashes Unity (2022.3).
            const string Limited = "suspensionExpansionLimited";
            var member = m.Untyped.Type.FullName == "UnityEngine.WheelCollider" ? m.Untyped.Members.FirstOrDefault(a => a.Name == Limited) : null;
            if (member == null) return;
            var get = member.Getter;
            m.Add<bool?>(Limited, c => HasWheel(c) ? (bool?)get(c) : null, (c, v) => member.SetValue(c, v),
                (c, v) => v == null ? Limited + " cannot be null" : HasWheel(c) ? null : Limited + " needs an active WheelCollider with a Rigidbody",
                "null without an active Rigidbody: there is no wheel then");
        }

        private static bool HasWheel(Collider c) => c.enabled && c.gameObject.activeInHierarchy && c.attachedRigidbody != null;
    }
}
#endif
