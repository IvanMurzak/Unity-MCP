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
using System.Collections;
using System.Collections.Generic;
using System.Text.Json.Serialization;

using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests.Exotic
{
    // The user types of the matrix (EngineTypeMatrix): what programmers write, one oddity each.

    public class WriteOnly
    {
        int _v;
        public int V { set => _v = value; }
        public int Seen() => _v;
    }

    public class ReadOnlyMember
    {
        public int Name { get; set; }
        public int Fixed { get; } = 7;
    }

    public class ThrowingGetter
    {
        public int Good { get; set; }
        public int Bad => throw new InvalidOperationException("the getter threw");
    }

    public class ThrowingSetter
    {
        public int Bad { get => 0; set => throw new InvalidOperationException("the setter threw"); }
    }

    public class ThrowingCtor
    {
        public ThrowingCtor() => throw new InvalidOperationException("the constructor threw");
        public ThrowingCtor(int keep) { Keep = keep; }
        public int Keep;
    }

    public class PrivateCtor
    {
        PrivateCtor() { }
        public int V;
        public static PrivateCtor Make(int v) => new PrivateCtor { V = v };
    }

    public class NativeHandle
    {
        public int Number;
        public IntPtr Handle = new IntPtr(1234);
    }

    /// <summary>A type holding itself; the returned one is a cycle.</summary>
    public class Node
    {
        public string Label = "";
        public Node? Next;

        public static Node Cycle()
        {
            var a = new Node { Label = "first" };
            a.Next = new Node { Label = "second", Next = a };
            return a;
        }
    }

    /// <summary>Enumerable, but not a collection: it has a writable member and no Add.</summary>
    public class Pile : IEnumerable
    {
        public int Size;
        public IEnumerator GetEnumerator() { for (var i = 0; i < Size; i++) yield return i; }
    }

    /// <summary>The same without an end.</summary>
    public class EndlessPile : IEnumerable<int>
    {
        public int Start;
        public IEnumerator<int> GetEnumerator() { for (var i = Start; ; i++) yield return i; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A list without an end.</summary>
    public class Endless : IEnumerable<int>
    {
        public static Endless From(int start) => new Endless(start);
        readonly int _start;
        Endless(int start) { _start = start; }
        public IEnumerator<int> GetEnumerator() { for (var i = _start; ; i++) yield return i; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static class Delegates
    {
        public static void Run() { }
        public static string Text(int i) => "";
    }

    public class WithEvent
    {
        public int V;
        public Action? Callback;
        public event Action? Changed;
        public void Raise() => Changed?.Invoke();
    }

    public interface IAnimal { int Age { get; set; } }

    public abstract class Animal : IAnimal { public int Age { get; set; } }

    public class ExoticDog : Animal { public string Bark = ""; }

    public class ExoticCat : Animal { public bool Purrs; }

    public class ShadowBase { public int Value = 1; public int Kept; }

    public class Shadowing : ShadowBase { public new string Value = ""; }

    public record PlainRecord(int Count, Vector3 At);

    public readonly struct ReadonlyPoint
    {
        public ReadonlyPoint(int x, int y) { X = x; Y = y; }
        public int X { get; }
        public int Y { get; }
    }

    [Flags]
    public enum Elements { None = 0, Fire = 1, Ice = 2, Wind = 4 }

    [Serializable]
    public class SerializedData
    {
        public int Shown;
        [SerializeField] int _hidden = 5;
        [NonSerialized] public int Transient;
        [HideInInspector] public int OutOfInspector;
        public int Hidden() => _hidden;
    }

    public class ObsoleteMember
    {
        public int V;
        [Obsolete("use V")] public int Old = 3;
    }

    /// <summary>[SerializeReference] polymorphism outside a MonoBehaviour.</summary>
    [Serializable]
    public class Zoo { [SerializeReference] public List<IAnimal> Animals = new List<IAnimal>(); }

    public class RqlMarked
    {
        public int V;
        [global::Rql.RqlIgnore] public int Ignored = 11;
        [global::Rql.RqlReadOnly] public int Locked = 22;
    }

    public class JsonMarked
    {
        public int V;
        [JsonIgnore] public int Secret = 33;
    }

    [JsonConverter(typeof(CodeConverter))]
    public class Code
    {
        public Code(string text) { Text = text; }
        public string Text { get; }
        public override bool Equals(object? other) => other is Code c && c.Text == Text;
        public override int GetHashCode() => Text.GetHashCode();
    }

    public class CodeConverter : JsonConverter<Code>
    {
        public override Code Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options) => new Code(reader.GetString()!);
        public override void Write(System.Text.Json.Utf8JsonWriter writer, Code value, System.Text.Json.JsonSerializerOptions options) => writer.WriteStringValue(value.Text);
    }

    // The shapes a member takes.
    public class PropertyBox<T> { public T Value { get; set; } = default!; }

    public class InitBox<T> { public T Value { get; init; } = default!; }

    public class CtorBox<T>
    {
        public CtorBox(T value) { Value = value; }
        public T Value { get; }
    }

    public struct Inner<T> { public T value; }

    public struct Outer<T> { public Inner<T> inner; }

    public class Deep1<T> { public Deep2<T> a = new Deep2<T>(); }

    public class Deep2<T> { public Deep3<T> b = new Deep3<T>(); }

    public class Deep3<T> { public T c = default!; }

    public class ObjectBox { public object? value; }

    public interface IHas<T> { T Value { get; set; } }

    public class Has<T> : IHas<T> { public T Value { get; set; } = default!; }

    public class InterfaceBox<T> { public IHas<T>? item; }

    /// <summary>A component with the above as fields.</summary>
    public class ExoticBehaviour : MonoBehaviour
    {
        public SerializedData data = new SerializedData();
        [SerializeReference] public List<IAnimal> animals = new List<IAnimal> { new ExoticDog { Age = 4, Bark = "woof" } };
        public PropertyBox<PropertyBox<PropertyBox<int>>> boxes = new PropertyBox<PropertyBox<PropertyBox<int>>> { Value = new PropertyBox<PropertyBox<int>> { Value = new PropertyBox<int> { Value = 6 } } };
        public Elements elements = Elements.Fire | Elements.Ice;
        public Node node = Node.Cycle();
        public (int, string) tuple = (1, "a");
        public ThrowingGetter throws = new ThrowingGetter();
        public Action? callback;
        public int[,] grid = new int[1, 2];
        [SerializeField] int _private = 9;
        public int Private() => _private;
    }

    public abstract class ExoticAsset : ScriptableObject { public int level; }

    public class ExoticAssetA : ExoticAsset { public SerializedData data = new SerializedData(); }
}
