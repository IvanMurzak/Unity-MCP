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
using System;
using Rql.Execution;
using UnityEngine;
using Object = UnityEngine.Object;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Every UnityEngine.Object: identity ($ref "Type#id", <see cref="RqlRuntime.IdOf"/>), fake-null objects read as null,
    /// summaries show the lowercase <c>name</c>, private [SerializeField] fields are members, [Obsolete] / [NonSerialized]
    /// members are hidden. The Editor adds asset paths, import settings and data ScriptableObject literals.
    /// </summary>
    public sealed class UnityEngine_Object_Adapter : RqlTypeAdapter
    {
        public UnityEngine_Object_Adapter() : base(typeof(Object)) { }

        public override string? StableId(object value) => value is Object o ? RqlRuntime.IdOf(o) : null;

        public override bool? IsAlive(object value) => value is Object o ? o != null : (bool?)null;

        /// <summary>
        /// The advice ending RQL's engine-object refusal (spec §4.5) where there are no asset paths (a player): how to pass an
        /// existing object of that type. The Editor engine names asset paths too.
        /// </summary>
        public static string RefusalHint(Type type) =>
            typeof(GameObject).IsAssignableFrom(type) || typeof(Component).IsAssignableFrom(type)
                ? "use unity.find(\"Name\") or ref(\"Type#id\") for an object in the scene"
                : "use ref(\"Type#id\") for an existing object";

        /// <summary>
        /// Text naming a project asset ("Assets/…" or "Packages/…", either slash), normalized to forward slashes: adapters of
        /// asset types leave such text to the Editor's asset-path coercion (a player has no asset paths).
        /// </summary>
        public static bool TryAssetPath(string text, out string path)
        {
            path = text.Replace('\\', '/');
            return path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal);
        }

        public override void ConfigureMembers(MemberTable members) => members
            // Include the private [SerializeField] fields first, so the [Obsolete] / [NonSerialized] rule hides them too.
            .IncludeFields(f => f.IsPrivate && f.IsDefined(typeof(SerializeField), false))
            .HideWhere(m => m.Member != null && (m.Member.IsDefined(typeof(ObsoleteAttribute), true) || m.Member.IsDefined(typeof(NonSerializedAttribute), true)))
            .Hide("hideFlags")
            .Display("name");
    }
}
