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
using System.Collections.Generic;
using System.Text.Json;
using com.IvanMurzak.McpPlugin.Rql;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.ReflectorNet.Utils;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using com.IvanMurzak.Unity.MCP.Utils;
using Microsoft.Extensions.Logging;
using Rql.Execution;
using UnityEngine;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using TypeInfo = Rql.Execution.TypeInfo;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql
{
    /// <summary>
    /// What RQL as the value layer of tools (McpPlugin.Rql) needs to know of Unity. One instance per RQL engine: the Editor's
    /// (RqlUnity.Host) and the runtime plugin's (<see cref="RqlRuntime.Host"/>), each shared by its tool binding and by the
    /// JSON converter of its plugin's Reflector (<see cref="UnityMcpPlugin.CreateDefaultReflector"/>). Another Reflector gets
    /// Unity's values, before its first use, with <c>reflector.JsonSerializer.AddConverter(new RqlJsonConverter(RqlRuntime.Host))</c>.
    /// </summary>
    public sealed class UnityRqlHost : RqlHost
    {
        private readonly Func<RqlEngine> _engine;
        private readonly Func<RqlEngine?>? _existing;
        private readonly bool _assetPaths;
        private volatile Reflector? _reflector;
        private ILogger? _logger;

        /// <param name="engine">The engine whose adapters describe, convert and present the values (read on the main thread).</param>
        /// <param name="existing">That engine if it exists already, read on any thread; null: the one last read on the main thread.</param>
        /// <param name="assetPaths">Whether the engine takes an asset path ("Assets/…") for a Unity object (the Editor's does).</param>
        public UnityRqlHost(Func<RqlEngine> engine, Func<RqlEngine?>? existing = null, bool assetPaths = false)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _existing = existing;
            _assetPaths = assetPaths;
        }

        /// <summary>The Reflector of the host's plugin: its options are what <c>[JsonConverter]</c>s of types and members get.</summary>
        internal void UseOptionsOf(Reflector reflector) => _reflector = reflector;

        protected override RqlEngine Engine => _engine();

        protected override RqlEngine EngineForPlainValues => _existing == null ? base.EngineForPlainValues
            : _existing() ?? MainThread.Instance.Run(_engine); // dropped (RqlRuntime.Reset): a new one is created on the main thread

        protected override void RunOnMainThread(Action action) => MainThread.Instance.Run(action);

#if UNITY_EDITOR
        protected override void RunThroughModalWindows(Action action) => UnityMainThread.RunThroughModalWindows(action);
#endif

        protected override JsonSerializerOptions? JsonOptions => _reflector?.JsonSerializerOptions;

        protected override ILogger Logger => _logger ??= UnityLoggerFactory.LoggerFactory.CreateLogger<UnityRqlHost>();

        // ------------------------------------------------------------ types

        protected override bool IsEngineObject(Type type) => typeof(UnityEngine.Object).IsAssignableFrom(type);

        /// <summary>Unity objects (the game's components and ScriptableObjects too), UnityEngine structs, Gradient, AnimationCurve, Unity.Mathematics.</summary>
        protected override bool IsEngineType(Type type)
        {
            if (IsEngineObject(type) || IsPlainValue(type)) return true;
            return type.IsValueType && !type.IsEnum && !type.IsPrimitive
                && type.Namespace is string ns && (ns == "UnityEngine" || ns.StartsWith("UnityEngine.", StringComparison.Ordinal));
        }

        protected override bool IsPlainValue(Type type) => Plain.ContainsKey(type) || IsMathematics(type);

        // By namespace (the package is optional): structs of numbers.
        private static bool IsMathematics(Type type) => type.IsValueType && !type.IsEnum && type.Namespace == "Unity.Mathematics";

        // Plain numbers (Unity's curve and gradient are thread-safe): converted on the calling thread. A call arrives on a
        // background thread and a main-thread hop costs up to a frame, per element of a list. The value names the members
        // JSON shows ("as=member" where RQL has another name) when a literal can set more (Rect.center); null = all of those.
        private static readonly Dictionary<Type, string[]?> Plain = new Dictionary<Type, string[]?>
        {
            [typeof(Vector2)] = null,
            [typeof(Vector3)] = null,
            [typeof(Vector4)] = null,
            [typeof(Vector2Int)] = null,
            [typeof(Vector3Int)] = null,
            [typeof(Quaternion)] = new[] { "x", "y", "z", "w" },
            [typeof(Color)] = null,
            [typeof(Color32)] = null,
            [typeof(Rect)] = new[] { "x", "y", "width", "height" },
            [typeof(RectInt)] = new[] { "x", "y", "width", "height" },
            [typeof(Bounds)] = new[] { "center", "size" },
            [typeof(BoundsInt)] = new[] { "position=min", "size" },
            [typeof(Matrix4x4)] = null,
            [typeof(Ray)] = null,
            [typeof(Plane)] = null,
            [typeof(Keyframe)] = null,
            [typeof(GradientColorKey)] = null,
            [typeof(GradientAlphaKey)] = null,
            [typeof(AnimationCurve)] = null,
            [typeof(Gradient)] = new[] { "colorKeys", "alphaKeys", "mode" },
        };

        // ------------------------------------------------------------ texts

        protected override string RefExample => "GameObject#12";

        protected override string FindFunction => "unity.find";

        /// <summary>
        /// How to give a Unity object: one in the scene by <c>unity.find</c> (a name or a hierarchy path; a GameObject stands for
        /// its component) or by a $ref already seen, an asset by ref or path. Null for other types, and for an asset type
        /// with a description of its own (Mesh, Material … say how themselves).
        /// </summary>
        protected override string? HowToGive(Type type, TypeInfo info)
        {
            if (!IsEngineObject(type))
                // Its keys would say a literal can be written; AsyncOperation, Ping …
                return string.IsNullOrEmpty(info.Description) && UnityRuntimeModule.OnlyCodeBuilds(info) && Engine.LiteralShapes(type).Count == 0
                    ? $"only C# code creates one; ref(\"{info.ShortName}@…\") from a query result" : null;
            var asset = _assetPaths ? " or an asset path \"Assets/…\"" : "";
            var component = typeof(Component).IsAssignableFrom(type);
            if (component || type.IsAssignableFrom(typeof(GameObject)))
                return "give one as unity.find(\"Name\") or unity.find(\"Root/Child\")" + (component ? " (the GameObject with it)" : "")
                    + $", not a bare name; ref(\"{info.ShortName}#12\") only with a $ref from a query result" + (_assetPaths ? "," : "") + asset;
            return !string.IsNullOrEmpty(info.Description) ? null : $"ref(\"{info.ShortName}#12\") from a query{asset}";
        }

        protected override string RefByNameHint(string name) => HintForNameInRef(name);

        /// <summary>
        /// For a failed argument whose <c>ref()</c> holds a name: what ref takes and the call that finds the object by name
        /// (<c>unity.find</c>, in the Editor and in players), or for an asset path the path as text; empty when
        /// <paramref name="name"/> is null.
        /// </summary>
        internal static string HintForNameInRef(string? name)
        {
            if (name == null) return "";
            const string Takes = "; ref() takes a $ref from a query result (\"GameObject#12\"), not ";
            return name.StartsWith("Assets/", StringComparison.Ordinal) || name.StartsWith("Packages/", StringComparison.Ordinal)
                ? Takes + $"a path: write an asset as its path, \"{name}\" (in the Editor)"
                : Takes + $"a name: find a GameObject by name or path with unity.find(\"{name}\")";
        }

        // "Root/Lamp" is refused as an expression (a division), as rql-mutate does.
        protected override bool ExplainsPlainText => false;

        protected override string Refusal(string? reason, string expected) => $"{reason}. Expected {expected}";

        // ------------------------------------------------------------ JSON

        protected override string ExpectedJson(TypeInfo info) => info.Description ?? info.Type.Name;

        /// <summary>The .NET members of a Unity.Mathematics type are its swizzles: more than a thousand, and seconds to describe.</summary>
        protected override string? JsonSchemaDescription(Type type) => IsMathematics(type) ? $"{type.Name} (Unity.Mathematics) as an RQL value" : null;

        protected override IReadOnlyList<KeyValuePair<string, MemberAccessor>>? JsonMembers(TypeInfo info) =>
            Plain.TryGetValue(info.Type, out var names) && names != null ? NamedMembers(info, names) : LiteralMembers(info);
    }
}
