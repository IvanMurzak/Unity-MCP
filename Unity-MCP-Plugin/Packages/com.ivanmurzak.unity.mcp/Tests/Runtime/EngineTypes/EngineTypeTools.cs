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
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { } // `record` / `init` on Unity's BCL
}

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests.OtherNamespace
{
    /// <summary>A game's own type that happens to be named Vector3 (no adapter).</summary>
    public struct Vector3
    {
        public double x;
        public double y;
        public double z;
    }
}

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    public enum EngineTypeMode { Walk, Run }

    public class EngineTypeHolder
    {
        public Vector3 position;
        public Color tint = Color.white;
        public Vector3? pivot;
        public Vector3[]? path;
        public Vector3 Velocity { get; set; }
    }

    public class EngineTypeOuter
    {
        public string name = "";
        public EngineTypeInner inner = new EngineTypeInner();
        public List<EngineTypeInner>? items;
        public Dictionary<string, EngineTypeInner>? byName;
    }

    public class EngineTypeInner
    {
        public EngineTypeLeaf leaf = new EngineTypeLeaf();
    }

    public class EngineTypeLeaf
    {
        public Vector3 at;
        public Rect area;
    }

    public class EngineTypeDerived : EngineTypeHolder
    {
        public Vector2Int cell;
    }

    public class EngineTypeBox<T> { public T value = default!; }

    public struct EngineTypePair<T> { public T first; public T second; }

    public record EngineTypeRecord
    {
        public Vector3 Position { get; init; }
        public Quaternion Rotation { get; init; }
    }

    public record EngineTypePositionalRecord(Vector3 Position, Color Tint);

    public class EngineTypeCtorOnly
    {
        public EngineTypeCtorOnly(Vector3 position) { Position = position; }
        public Vector3 Position { get; }
    }

    public readonly struct EngineTypeReadonlyStruct
    {
        public EngineTypeReadonlyStruct(Vector3 position) { Position = position; }
        public Vector3 Position { get; }
    }

    public class EngineTypeSeveralConstructors
    {
        public EngineTypeSeveralConstructors(Vector3 position) { What = position; }
        public EngineTypeSeveralConstructors(string name, [System.ComponentModel.Description("how many")] int count = 3) { What = name + count; }
        public EngineTypeSeveralConstructors(int id) { What = id; }
        public EngineTypeSeveralConstructors(long id) { What = id; }
        public object What { get; }
    }

    /// <summary>A class with one read-only member beside a writable one.</summary>
    public class EngineTypeReadonlyMember
    {
        public string name = "";
        public Vector3 Fixed { get; } = new Vector3(7, 8, 9);
    }

    /// <summary>A game's own struct without an adapter.</summary>
    public struct EngineTypeSpan
    {
        public float min;
        public float max;
        public Vector3 at;
    }

    /// <summary>Plain programmer tools: each method takes engine types and keeps what it received.</summary>
    public static class EngineTypeTools
    {
        public static readonly object NotCalled = new object();

        /// <summary>What the last called tool received (<see cref="NotCalled"/> = no tool body ran).</summary>
        public static object? Received = NotCalled;

        static string Got(object? received)
        {
            Received = received;
            return "ok";
        }

        // Types with an RQL adapter
        public static string TakeVector2(Vector2 value) => Got(value);
        public static string TakeVector3(Vector3 value) => Got(value);
        public static string TakeVector4(Vector4 value) => Got(value);
        public static string TakeVector2Int(Vector2Int value) => Got(value);
        public static string TakeVector3Int(Vector3Int value) => Got(value);
        public static string TakeQuaternion(Quaternion value) => Got(value);
        public static string TakeColor(Color value) => Got(value);
        public static string TakeBoundsInt(BoundsInt value) => Got(value);
        public static string TakeLayerMask(LayerMask value) => Got(value.value);
        public static string TakeGradient(Gradient value) => Got(value);
        public static string TakeScene(UnityEngine.SceneManagement.Scene value) => Got(value);
#if UNITY_6000_5_OR_NEWER
        public static string TakeEntityId(EntityId value) => Got(value);
#endif

        // Common engine types without an adapter
        public static string TakeRect(Rect value) => Got(value);
        public static string TakeRectInt(RectInt value) => Got(value);
        public static string TakeBounds(Bounds value) => Got(value);
        public static string TakeColor32(Color32 value) => Got(value);
        public static string TakeMatrix4x4(Matrix4x4 value) => Got(value);
        public static string TakeRay(Ray value) => Got(value);
        public static string TakePlane(Plane value) => Got(value);
        public static string TakeRangeInt(RangeInt value) => Got(value);
        public static string TakeKeyframe(Keyframe value) => Got(new object[] { value.time, value.value });
        public static string TakeAnimationCurve(AnimationCurve value) => Got(value);

        // Nullable, collections, defaults, mixes
        public static string TakeNullable(Vector3? value) => Got(value);
        public static string TakeNullableDefault(Vector3? value = null) => Got(value);
        public static string TakeArray(Vector3[] value) => Got(value);
        public static string TakeList(List<Vector3> value) => Got(value);
        public static string TakeReadOnlyList(IReadOnlyList<Vector3> value) => Got(value);
        public static string TakeEnumerable(IEnumerable<Vector3> value) => Got(value);
        public static string TakeMap(Dictionary<string, Vector3> value) => Got(value);
        public static string TakeEnumMap(Dictionary<EngineTypeMode, Vector3> value) => Got(value);
        public static string TakeNested(List<Vector3[]> value) => Got(value);
        public static string TakeRectArray(Rect[] value) => Got(value);
        public static string TakeColor32List(List<Color32> value) => Got(value);
        public static string TakeParams(params Vector3[] value) => Got(value);
        public static string TakeDefault(Vector3 value = default) => Got(value);
        public static string TakeMixed(string name, Vector3 at, int count, Color tint, bool loud, float scale = 2f, Quaternion? rotation = null) =>
            Got(new object?[] { name, at, count, tint, loud, scale, rotation });
        public static string TakeEnumAndVector(EngineTypeMode mode, Vector3 value) => Got(new object[] { mode, value });
        public static string TakeGameObjectAndVector(GameObject target, Vector3 value) => Got(new object[] { target, value });
        public static string TakeTransformAndVector(Transform target, Vector3? value) => Got(new object?[] { target, value });

        // Custom types
        public static string TakeHolder(EngineTypeHolder value) => Got(value);
        public static string TakeOuter(EngineTypeOuter value) => Got(value);
        public static string TakeDerived(EngineTypeDerived value) => Got(value);
        public static string TakeBox(EngineTypeBox<Vector3> value) => Got(value.value);
        public static string TakeBoxOfList(EngineTypeBox<List<Vector3>> value) => Got(value.value);
        public static string TakePair(EngineTypePair<Vector3> value) => Got(new object[] { value.first, value.second });
        public static string TakeRecord(EngineTypeRecord value) => Got(new object[] { value.Position, value.Rotation });
        public static string TakePositionalRecord(EngineTypePositionalRecord value) => Got(new object[] { value.Position, value.Tint });
        public static string TakeCtorOnly(EngineTypeCtorOnly value) => Got(value.Position);
        public static string TakeReadonlyStruct(EngineTypeReadonlyStruct value) => Got(value.Position);
        public static string TakeSeveralConstructors(EngineTypeSeveralConstructors value) => Got(value.What);
        public static string TakeReadonlyMember(EngineTypeReadonlyMember value) => Got(new object[] { value.name, value.Fixed });
        public static string TakeSpan(EngineTypeSpan value) => Got(new object[] { value.min, value.max, value.at });
        public static string TakeOwnVector3(OtherNamespace.Vector3 value) => Got(new object[] { value.x, value.y, value.z });
        public static string TakeBothVector3(Vector3 engine, OtherNamespace.Vector3 own) => Got(new object[] { engine, own.x, own.y, own.z });
        public static string TakeNumericsVector3(System.Numerics.Vector3 value) => Got(value);

        // Results
        public static Vector3 GiveVector3() => new Vector3(1, 2.5f, -3);
        public static List<Vector3> GiveList() => new List<Vector3> { new Vector3(1, 2, 3), new Vector3(4, 5, 6) };
#if UNITY_6000_5_OR_NEWER
        public static EntityId GiveEntityId() => EntityId.FromULong(123456789012345);
#endif
        public static Rect GiveRect() => new Rect(1, 2, 3, 4);
        public static EngineTypeHolder GiveHolder() => new EngineTypeHolder { position = new Vector3(1, 2, 3), Velocity = new Vector3(4, 5, 6) };

        public static async Task<Vector3> GiveVector3Async(Vector3 value)
        {
            await Task.Delay(5).ConfigureAwait(false);
            return value * 2;
        }

        public static async Task<List<Vector3>> GiveListAsync(Vector3[] value)
        {
            await Task.Yield();
            var result = new List<Vector3>(value);
            result.Reverse();
            return result;
        }
    }

    /// <summary>An instance tool: on a live object, and on an instance McpPlugin makes per call.</summary>
    public class EngineTypeInstanceTools
    {
        public Vector3 offset;

        public string Move(Vector3 value)
        {
            EngineTypeTools.Received = offset + value;
            return "ok";
        }
    }
}
