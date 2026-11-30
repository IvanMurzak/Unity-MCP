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
using System.Linq;
using System.Reflection;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Types over native memory whose getters crash the process when a value refers to nothing (a struct's default value, an
    /// object made by its public constructor): every property of such a value reads as null and no native getter runs.
    /// Structs that are handles get this by themselves (<see cref="GuardPointer"/>); this adapter is for the other types that
    /// crash (tests/rql-sweep) and their subclasses.
    /// </summary>
    public sealed class NativeHandle_Adapter : RqlTypeAdapter
    {
        private const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private readonly Func<object, bool> _refersToNothing;

        public NativeHandle_Adapter(Type type) : base(type)
        {
            if (type.IsValueType)
            {
                var none = Activator.CreateInstance(type);
                var isNull = IsHandle(type) ? PointerOf(type) : null; // this guard replaces the validation of GuardPointer's
                _refersToNothing = o => o.Equals(none) || isNull?.Invoke(o) == true;
                return;
            }
            var pointer = type.GetField("m_Ptr", Own);
            var owner = type.GetField("m_Owner", Own); // VFXSpawnerState: true when code made it, so no effect runs it
            _refersToNothing = o => IntPtr.Zero.Equals(pointer?.GetValue(o)) || true.Equals(owner?.GetValue(o));
        }

        public override void ConfigureMembers(MemberTable members) => Guard(members, _refersToNothing);

        /// <summary>
        /// The null-pointer guard of a struct that is a handle: native pointers, with the numbers and objects that go with them.
        /// A struct with other fields (a particle burst and its optional curve) is a value of its own, also when its pointer is null.
        /// </summary>
        internal static void GuardPointer(MemberTable members)
        {
            if (members.Type.IsValueType && IsHandle(members.Type) && PointerOf(members.Type) is { } isNull) Guard(members, isNull);
        }

        private static FieldInfo[] FieldsOf(Type type) =>
            type.GetFields(Own).Where(f => f.FieldType.FullName != "Unity.Collections.LowLevel.Unsafe.AtomicSafetyHandle").ToArray(); // in the Editor only

        private static bool IsPointer(Type t) => t == typeof(IntPtr) || t == typeof(UIntPtr) || t.IsPointer;

        private static bool IsHandle(Type type) =>
            FieldsOf(type).All(f => IsPointer(f.FieldType) || !f.FieldType.IsValueType
                || f.FieldType == typeof(bool) || f.FieldType == typeof(int) || f.FieldType == typeof(uint) || f.FieldType == typeof(long) || f.FieldType == typeof(ulong)
                || !f.FieldType.IsPrimitive && !f.FieldType.IsEnum && IsHandle(f.FieldType));

        private static Func<object, bool>? PointerOf(Type type)
        {
            var fields = FieldsOf(type);
            // A raw pointer cannot be compared without unsafe code: the object next to it, which owns the memory, is null instead.
            if (fields.Any(f => f.FieldType.IsPointer) && fields.FirstOrDefault(f => !f.FieldType.IsValueType && !f.FieldType.IsPointer) is { } owner)
                return o => owner.GetValue(o) == null;
            foreach (var field in fields)
            {
                var t = field.FieldType;
                if (t == typeof(IntPtr)) return o => IntPtr.Zero.Equals(field.GetValue(o));
                if (t == typeof(UIntPtr)) return o => UIntPtr.Zero.Equals(field.GetValue(o));
                if (t.IsValueType && !t.IsPrimitive && PointerOf(t) is { } inner)
                    return o => field.GetValue(o) is { } nested && inner(nested);
            }
            return null;
        }

        private static void Guard(MemberTable members, Func<object, bool> refersToNothing)
        {
            var properties = members.Members.Where(m => !(m.Member is FieldInfo) && m.CanRead).ToList();
            // A copy of the struct refers to the same native object, so its setters act on that (a public field's write would not).
            var writesThrough = members.Type.IsValueType && properties.Any(m => m.CanWrite) && !members.Members.Any(m => m.Member is FieldInfo && m.CanWrite);
            if (writesThrough) members.WritesThrough();
            foreach (var member in properties)
            {
                var get = member.Getter;
                var isValue = member.Type.IsValueType && Nullable.GetUnderlyingType(member.Type) == null;
                var type = isValue ? typeof(Nullable<>).MakeGenericType(member.Type) : member.Type;
                var set = member.CanWrite && (writesThrough || !members.Type.IsValueType) ? (Action<object, object?>)member.SetValue : null;
                members.Add(member.Name, type, o => refersToNothing(o) ? null : get(o), set,
                    (o, v) => refersToNothing(o) ? "the value refers to nothing (no native object)"
                        : v == null && isValue ? member.Name + " cannot be null" : null,
                    member.Description, member.Owning);
                if (member.ExplicitOnly) members.ExplicitOnly(member.Name);
                if (member.CopyOnRead) members.CopyOnRead(member.Name);
            }
        }
    }
}
