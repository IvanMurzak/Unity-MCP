/*
┌─────────────────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)                        │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-AI-ParticleSystem) │
│  Copyright (c) 2026 Ivan Murzak                                             │
│  Licensed under the MIT License.                                            │
│  See the LICENSE file in the project root for more information.             │
└─────────────────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Rql.Execution;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql.Particles
{
    using Object = UnityEngine.Object;

    /// <summary>
    /// Lists that a particle system module keeps behind methods only (count, Get(i), Add, Remove(i)), as members RQL reads and
    /// writes. A write into an element assigns the whole list back.
    /// </summary>
    internal static class ModuleList
    {
        /// <param name="check">A rejection reason or null. It also runs in the setter, before anything is removed: a write into an
        /// element does not pass the member's validation, and a list that fails halfway would lose its entries.</param>
        public static MemberTable<TModule> AddList<TModule, TItem>(this MemberTable<TModule> m, string name, Func<TModule, List<TItem>> read,
            Action<TModule, List<TItem>> write, Func<List<TItem>, string?> check, string description)
        {
            string? Reason(List<TItem>? items) => items == null ? "null is not a list ([] empties it)" : check(items);
            return m.Add(name, read, (module, items) =>
                {
                    if (Reason(items) is { } reason) throw new ArgumentException(reason);
                    write(module, items);
                }, (module, items) => Reason(items), description)
             .CopyOnRead(name);
        }

        /// <summary>
        /// A list of object references. Empty slots, which do nothing, are left out and refused: Unity's Add methods throw on null
        /// or fill the first empty slot instead of appending.
        /// </summary>
        public static MemberTable<TModule> AddReferences<TModule, TItem>(this MemberTable<TModule> m, string name, Func<TModule, int> count,
            Func<TModule, int, TItem> get, Action<TModule, TItem> add, Action<TModule, int> remove, string description, Func<TItem, string?>? check = null)
            where TItem : Object =>
            m.AddList(name, module => Read(count(module), i => get(module, i)).Where(item => item != null).ToList(),
                (module, items) => Replace(count(module), i => remove(module, i), item => add(module, item), items),
                items => FirstReason(items, item => item == null ? "is empty" : check?.Invoke(item)), description);

        public static List<T> Read<T>(int count, Func<int, T> get) => Enumerable.Range(0, count).Select(get).ToList();

        public static void Replace<T>(int count, Action<int> remove, Action<T> add, List<T> items)
        {
            for (int i = count - 1; i >= 0; i--) remove(i);
            items.ForEach(add);
        }

        public static string? FirstReason<T>(List<T> items, Func<T, string?> check) =>
            items.Select((item, i) => check(item) is { } reason ? $"[{i}] {reason}" : null).FirstOrDefault(reason => reason != null);
    }
}
