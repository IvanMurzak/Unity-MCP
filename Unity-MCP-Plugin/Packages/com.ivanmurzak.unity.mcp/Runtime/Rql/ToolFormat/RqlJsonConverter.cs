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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using com.IvanMurzak.ReflectorNet.Utils;
using Rql;
using Rql.Execution;
using UnityEngine;
using TypeInfo = Rql.Execution.TypeInfo;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.ToolFormat
{
    /// <summary>
    /// Values of Unity types in System.Text.Json, through RQL: for what converts with a Reflector's JsonSerializerOptions
    /// instead of a tool binding (prompt arguments, a tool without a binding, a class of structured content). Reading takes
    /// every form RQL takes ([1, 2, 3], "(1, 2, 3)", {"x": 1, …}, unity.find("Name")); writing gives a JSON object of the
    /// members a literal sets ({"x": 1, "y": 2, "z": 3}) and, for a Unity object, its <c>$ref</c> and name, never its graph.
    /// <see cref="UnityMcpPlugin.CreateDefaultReflector"/> has it; another Reflector gets it, before its first use, with
    /// <c>reflector.JsonSerializer.AddConverter(new RqlJsonConverter())</c>. Where a game wants its own converter for such a type:
    /// <c>reflector.JsonSerializerOptions.Converters.Insert(0, …)</c> or <c>[JsonConverter]</c> on the type.
    /// One converter over object (as ReflectorNet's own): no generic instantiation per type for IL2CPP.
    /// </summary>
    public sealed class RqlJsonConverter : JsonConverter<object>
    {
        private readonly Func<RqlEngine> _engine;
        private RqlEngine? _last;
        private readonly ConcurrentDictionary<TypeInfo, List<(string name, MemberAccessor member)>?> _members =
            new ConcurrentDictionary<TypeInfo, List<(string name, MemberAccessor member)>?>();

        /// <summary>Over the runtime engine (<see cref="RqlRuntime.Engine"/>).</summary>
        public RqlJsonConverter() : this(() => RqlRuntime.Engine) { }

        /// <param name="engine">The engine that converts (read on the main thread, when a value is first converted).</param>
        public RqlJsonConverter(Func<RqlEngine> engine) { _engine = engine; }

        // Plain numbers (Unity's curve and gradient are thread-safe): converted on the calling thread. A call arrives on a
        // background thread and a main-thread hop costs up to a frame, per element of a list. The value names the members
        // written ("as=member" where RQL has another name) when a literal can set more (Rect.center); null = all of those.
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

        public override bool HandleNull => true;

        /// <summary>Unity objects (the game's components and ScriptableObjects too), UnityEngine structs, Gradient, AnimationCurve.</summary>
        public override bool CanConvert(Type typeToConvert)
        {
            var type = Nullable.GetUnderlyingType(typeToConvert) ?? typeToConvert;
            if (type.IsDefined(typeof(JsonConverterAttribute), false)) return false; // the type says how
            if (typeof(UnityEngine.Object).IsAssignableFrom(type) || Plain.ContainsKey(type)) return true;
            return type.IsValueType && !type.IsEnum && !type.IsPrimitive
                && type.Namespace is string ns && (ns == "UnityEngine" || ns.StartsWith("UnityEngine.", StringComparison.Ordinal));
        }

        public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var type = Nullable.GetUnderlyingType(typeToConvert) ?? typeToConvert;
            if (reader.TokenType == JsonTokenType.Null)
                return type.IsValueType && type == typeToConvert ? throw new JsonException($"null is not allowed for a {type.Name}") : (object?)null;

            var json = JsonElement.ParseValue(ref reader);
            // As RqlToolBindingCore.TryConvert: a JSON string carries RQL text, other JSON is RQL already.
            var text = json.ValueKind == JsonValueKind.String ? json.GetString()! : json.GetRawText();
            // A Unity object as Write gives it.
            if (json.ValueKind == JsonValueKind.Object && typeof(UnityEngine.Object).IsAssignableFrom(type)
                && json.TryGetProperty("$ref", out var reference) && reference.ValueKind == JsonValueKind.String)
                text = $"ref({reference.GetRawText()})";
            object? result = null;
            string? error = null;
            bool Evaluate() => Engine.TryEvaluateValue(text, typeToConvert, out result, out error)
                || (json.ValueKind == JsonValueKind.String && Engine.TryEvaluateValue(json.GetRawText(), typeToConvert, out result, out _));
            bool ok;
            try
            {
                // Text may name an object of the scene.
                if (json.ValueKind == JsonValueKind.String || !Plain.ContainsKey(type)) ok = MainThread.Instance.Run(Evaluate);
                else
                {
                    text = NonFinite(text);
                    // The names of an enum a curve or a gradient has are read on the main thread once (the Editor's aliases).
                    try { ok = Evaluate(); }
                    catch (Exception) when (!MainThread.Instance.IsMainThread) { ok = MainThread.Instance.Run(Evaluate); }
                }
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                ok = false;
                error = e.GetBaseException().Message;
            }
            return ok ? result : throw new JsonException($"{error}. Expected {Engine.Types.Info(type).Description ?? type.Name}");
        }

        // NaN and the infinities as Write gives them, as RQL numbers (it has no literal for them).
        private static string NonFinite(string json) => json.IndexOf('N') < 0 && json.IndexOf('I') < 0 ? json
            : json.Replace("\"NaN\"", "(1e300 * 1e300 - 1e300 * 1e300)").Replace("\"-Infinity\"", "(-1e300 * 1e300)").Replace("\"Infinity\"", "(1e300 * 1e300)");

        // Not left to the base class: for an object converter it asks for the converter of the value's type, this one, forever.
        public override void WriteAsPropertyName(Utf8JsonWriter writer, object value, JsonSerializerOptions options) =>
            throw new NotSupportedException($"A {value.GetType().Name} cannot be the key of a JSON object");

        public override void Write(Utf8JsonWriter writer, object? value, JsonSerializerOptions options)
        {
            if (value == null) writer.WriteNullValue();
            else if (Plain.ContainsKey(value.GetType())) WriteValue(writer, value, options);
            else MainThread.Instance.Run(() => WriteValue(writer, value, options));
        }

        private void WriteValue(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            var members = value is UnityEngine.Object ? null : _members.GetOrAdd(Engine.Types.Info(value.GetType()), Members);
            if (members == null)
            {
                // A summary of an object; what the agent reads of a handle or of a struct without writable members.
                var presented = Engine.Present(value, expand: 0);
                var node = presented.Kind == ResultKind.Scalar ? presented.Value : presented.Items?.FirstOrDefault();
                if (node == null) writer.WriteNullValue();
                else node.WriteTo(writer, options);
                return;
            }
            writer.WriteStartObject();
            foreach (var (name, m) in members)
            {
                object? member;
                try { member = m.Getter(value); }
                catch (Exception e) when (!(e is OutOfMemoryException)) { continue; }
                writer.WritePropertyName(name);
                if (member is float f) WriteNumber(writer, f, Shortest(f));
                else if (member is double d) WriteNumber(writer, d, Shortest(d));
                else
                    System.Text.Json.JsonSerializer.Serialize(writer, member, m.Type, options);
            }
            writer.WriteEndObject();
        }

        // NaN and the infinities as text (ReflectorNet's converters refuse them).
        private static void WriteNumber(Utf8JsonWriter writer, double value, string text)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) writer.WriteStringValue(text);
            else writer.WriteRawValue(value == 0 && double.IsNegative(value) ? "-0" : text); // Unity's runtimes write 0
        }

        // The shortest text that reads back as the same number: System.Text.Json writes 1.23456f as 1.23456001 on Unity's runtimes.
        private static string Shortest(float value)
        {
            for (int digits = Math.Abs(value) < 1.17549435E-38f ? 1 : 6; digits < 9; digits++) // fewer only below the normal floats
            {
                var text = value.ToString("G" + digits, CultureInfo.InvariantCulture);
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back.Equals(value)) return text;
            }
            return value.ToString("G9", CultureInfo.InvariantCulture);
        }

        private static string Shortest(double value)
        {
            for (int digits = Math.Abs(value) < 2.2250738585072014E-308 ? 1 : 15; digits < 17; digits++)
            {
                var text = value.ToString("G" + digits, CultureInfo.InvariantCulture);
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var back) && back.Equals(value)) return text;
            }
            return value.ToString("G17", CultureInfo.InvariantCulture);
        }

        // What a literal sets and the objects the struct refers to (RaycastHit.collider); null = not a value of writable members.
        private static List<(string name, MemberAccessor member)>? Members(TypeInfo info)
        {
            if (Plain.TryGetValue(info.Type, out var names) && names != null)
                return names.Select(n => n.Split('=')).Select(n => (n[0], info.Find(n[n.Length - 1])!)).ToList();
            if (info.WritesThrough) return null;
            var members = info.ImplicitMembers.Where(m => m.Member?.IsDefined(typeof(ObsoleteAttribute), true) != true)
                .Where(m => m.CanWrite || typeof(UnityEngine.Object).IsAssignableFrom(m.Type)).ToList();
            return members.Any(m => m.CanWrite) ? members.Select(m => (m.Name, m)).ToList() : null;
        }

        // Off the main thread: the engine of the last conversion there (the engine is created on the main thread).
        private RqlEngine Engine => MainThread.Instance.IsMainThread ? _last = _engine() : _last ?? MainThread.Instance.Run(() => _last = _engine());
    }
}
