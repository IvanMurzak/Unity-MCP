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
using System.Globalization;
using System.Linq;
using Rql.Execution;
using UnityEngine;
using UnityEngine.Rendering;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Material: safe members plus every shader property as a typed, validated map: <c>properties["_Metallic"]</c>; color and
    /// mainTexture for the shader's main color / texture (Unity's own getters log an error when the shader has none). The
    /// Editor adds Material Variants, built-in materials by name, asset paths and literals.
    /// </summary>
    public sealed class UnityEngine_Material_Adapter : RqlTypeAdapter<Material>
    {
        public override string Description => "Material: " + MembersText + "; write as a ref";

        internal const string MembersText = "shader properties via properties[\"_Name\"] (colors, vectors, floats, textures, ints), " +
                                         "the main color / texture as color / mainTexture";

        private static readonly HashSet<string> Kept = new HashSet<string>
            { "name", "assetPath", "shader", "renderQueue", "enableInstancing", "doubleSidedGI", "globalIlluminationFlags", "passCount" };

        protected override void Members(MemberTable<Material> m)
        {
            m.HideWhere(a => !Kept.Contains(a.Name)); // not Only(…): a player may have stripped some
            m.Untyped.AddMixedMap("properties", o => Keys((Material)o), (o, k) => EntryType((Material)o, k),
                (o, k) => Get((Material)o, k), (o, k, v) => Set((Material)o, k, v), (o, k, v) => Validate((Material)o, k, v),
                "shader properties by name", has: (o, k) => ((Material)o).HasProperty(k));
            m.Add<Color?>("color", o => MainColor(o) is { } p ? o.GetColor(p) : (Color?)null,
                 (o, v) => o.SetColor(MainColor(o) ?? throw new InvalidOperationException(NoMain(o, ShaderPropertyType.Color)), v!.Value),
                 (o, v) => v == null ? "color cannot be null"
                     : MainColor(o) == null ? NoMain(o, ShaderPropertyType.Color) : null,
                 "the shader's main color: [MainColor], else _Color (unless hidden beside a visible _BaseColor), else a visible _BaseColor; null when the shader has none")
             .Add<Texture?>("mainTexture", o => MainTexture(o) is { } p ? o.GetTexture(p) : null,
                 (o, v) => o.SetTexture(MainTexture(o) ?? throw new InvalidOperationException(NoMain(o, ShaderPropertyType.Texture)), v),
                 (o, v) => MainTexture(o) == null ? NoMain(o, ShaderPropertyType.Texture) : null,
                 "the shader's main texture: [MainTexture], else _MainTex (unless hidden beside a visible _BaseMap), else a visible _BaseMap; null when the shader has none");
        }

        private static string? MainColor(Material m) => MainProperty(m, ShaderPropertyFlags.MainColor, "_Color", "_BaseColor", ShaderPropertyType.Color);
        private static string? MainTexture(Material m) => MainProperty(m, ShaderPropertyFlags.MainTexture, "_MainTex", "_BaseMap", ShaderPropertyType.Texture);

        // The main color / texture, found without Unity's "Material doesn't have a color property" error log: [MainColor] /
        // [MainTexture]; else the legacy _Color / _MainTex (what Material.color uses), unless it is a hidden stand-in next to a
        // visible _BaseColor / _BaseMap (a URP-style shader without the attribute renders that one); else that visible one.
        // A hidden legacy name alone stays the main one: URP 2D sprite shaders hide _Color and render it.
        internal static string? MainProperty(Material m, ShaderPropertyFlags flag, string legacy, string pipeline, ShaderPropertyType kind)
        {
            var shader = m.shader;
            if (shader == null) return null;
            int n = shader.GetPropertyCount();
            for (int i = 0; i < n; i++)
                if ((shader.GetPropertyFlags(i) & flag) != 0) return shader.GetPropertyName(i);
            int legacyAt = IndexOf(shader, legacy, kind), pipelineAt = IndexOf(shader, pipeline, kind);
            bool pipelineVisible = pipelineAt >= 0 && !IsHidden(shader, pipelineAt);
            if (legacyAt >= 0 && (!pipelineVisible || !IsHidden(shader, legacyAt))) return legacy;
            return pipelineVisible ? pipeline : null;
        }

        private static int IndexOf(Shader shader, string name, ShaderPropertyType kind)
        {
            int i = shader.FindPropertyIndex(name);
            return i >= 0 && shader.GetPropertyType(i) == kind ? i : -1;
        }

        private static bool IsHidden(Shader shader, int i) => (shader.GetPropertyFlags(i) & ShaderPropertyFlags.HideInInspector) != 0;

        // Shaders name their color freely (_Tint, _Diffuse, _BASE_COLOR): the refusal lists the candidates, so the next write
        // can name one instead of guessing.
        private static string NoMain(Material m, ShaderPropertyType kind)
        {
            var what = kind == ShaderPropertyType.Color ? "color" : "texture";
            var shader = m.shader;
            if (shader == null) return $"the material has no shader, so no main {what}";
            List<string> visible = new List<string>(), hidden = new List<string>();
            int n = shader.GetPropertyCount();
            for (int i = 0; i < n; i++)
                if (shader.GetPropertyType(i) == kind) (IsHidden(shader, i) ? hidden : visible).Add(shader.GetPropertyName(i));
            var head = $"shader '{shader.name}' has no main {what}";
            // Hidden ones are offered only when there is nothing else: they are often internal (and may not render).
            var names = visible.Count > 0 ? visible : hidden;
            if (names.Count == 0) return $"{head} and no {what} properties";
            var which = visible.Count > 0 ? $"its {what} properties" : $"its hidden {what} properties";
            return $"{head}: set one of {which} by name, properties[\"{names[0]}\"] ({Preview(names)})";
        }

        // The first names of a list, for messages.
        internal static string Preview(List<string> names) =>
            string.Join(", ", names.Take(5)) + (names.Count <= 5 ? "" : $" … (+{names.Count - 5})");

        private static IEnumerable<string> Keys(Material m)
        {
            var shader = m.shader;
            if (shader == null) yield break;
            int n = shader.GetPropertyCount();
            for (int i = 0; i < n; i++)
            {
                var name = shader.GetPropertyName(i);
                if (LegacyAliasOf(m, name) == null) yield return name; // listed once, by its rendered name
            }
        }

        private static ShaderPropertyType? Kind(Material m, string key)
        {
            var shader = m.shader;
            if (shader == null) return null;
            int i = shader.FindPropertyIndex(key);
            return i < 0 ? (ShaderPropertyType?)null : shader.GetPropertyType(i);
        }

        private static Type EntryType(Material m, string key) => Kind(m, key) switch
        {
            ShaderPropertyType.Color => typeof(Color),
            ShaderPropertyType.Vector => typeof(Vector4),
            ShaderPropertyType.Float => typeof(float),
            ShaderPropertyType.Range => typeof(float),
            ShaderPropertyType.Texture => typeof(Texture),
            ShaderPropertyType.Int => typeof(int),
            _ => typeof(object),
        };

        // The int property ids skip the per-call name hashing of the string overloads.
        private static object? Get(Material m, string key)
        {
            key = LegacyAliasOf(m, key) ?? key;
            var kind = Kind(m, key);
            if (kind == null) return null;
            int id = Shader.PropertyToID(key);
            return kind switch
            {
                ShaderPropertyType.Color => m.GetColor(id),
                ShaderPropertyType.Vector => m.GetVector(id),
                ShaderPropertyType.Float => m.GetFloat(id),
                ShaderPropertyType.Range => m.GetFloat(id),
                ShaderPropertyType.Texture => m.GetTexture(id),
                ShaderPropertyType.Int => m.GetInteger(id),
                _ => null,
            };
        }

        // URP / HDRP shaders keep the legacy _Color / _MainTex only for compatibility: they render _BaseColor / _BaseMap. The legacy
        // name reads the main property and a write goes to both, so the change shows (the receipt is not a false success) and a
        // relative write (properties["_Color"].a = 0.5) starts from the rendered value, not a stale legacy one.
        private static void Set(Material m, string key, object? value)
        {
            if (LegacyAliasOf(m, key) is { } main)
                SetProperty(m, main, value);
            SetProperty(m, key, value);
        }

        private static void SetProperty(Material m, string key, object? value)
        {
            int id = Shader.PropertyToID(key);
            switch (Kind(m, key))
            {
                case ShaderPropertyType.Color: m.SetColor(id, (Color)value!); break;
                case ShaderPropertyType.Vector: m.SetVector(id, (Vector4)value!); break;
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range: m.SetFloat(id, (float)value!); break;
                case ShaderPropertyType.Texture: m.SetTexture(id, (Texture?)value); break;
                case ShaderPropertyType.Int: m.SetInteger(id, (int)value!); break;
                default: throw new InvalidOperationException($"shader property '{key}' has an unsupported type");
            }
        }

        /// <summary>The main property a legacy <c>_Color</c> / <c>_MainTex</c> stands in for when the shader renders another one, else null.</summary>
        internal static string? LegacyAliasOf(Material m, string key)
        {
            var main = key switch
            {
                "_Color" => MainColor(m),
                "_MainTex" => MainTexture(m),
                _ => null,
            };
            if (main == null || main == key) return null;
            // Only a hidden legacy name is a stand-in: a visible one next to a [MainColor] elsewhere is a color of its own.
            var shader = m.shader;
            int at = shader != null ? shader.FindPropertyIndex(key) : -1;
            return at >= 0 && IsHidden(shader!, at) && Kind(m, main) == Kind(m, key) ? main : null;
        }

        private static string? Validate(Material m, string key, object? value)
        {
            if (Kind(m, key) != ShaderPropertyType.Range || !(value is float f)) return null;
            var limits = m.shader.GetPropertyRangeLimits(m.shader.FindPropertyIndex(key));
            return f < limits.x || f > limits.y
                ? $"{key} must be within [{limits.x.ToString(CultureInfo.InvariantCulture)}, {limits.y.ToString(CultureInfo.InvariantCulture)}]"
                : null;
        }
    }
}
