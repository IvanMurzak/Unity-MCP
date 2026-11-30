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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using com.IvanMurzak.McpPlugin.Rql;
using Rql;
using Rql.Execution;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityMcp.RqlSweep
{
    /// <summary>What differs between the Editor engine and the players' one.</summary>
    public abstract class SweepHost
    {
        public abstract RqlEngine Engine { get; }
        public abstract RqlToolBinding Binding { get; }

        /// <summary>The text of <c>rql-schema "type"</c>; null where the tool does not exist.</summary>
        public virtual string? Schema(Type type) => null;

        /// <summary>An existing object of a type that nothing creates.</summary>
        public virtual Object? Existing(Type type) => Resources.FindObjectsOfTypeAll(type).FirstOrDefault(o => o != null);

        /// <summary>A change of this number is a change of the object (or of its scene) that nobody asked for.</summary>
        public virtual int Changes(Object? o) => 0;

        /// <summary>False: the object belongs to the project or to the Editor, so it is only read.</summary>
        public virtual bool MayWrite(object value) => true;

        /// <summary>An object of the project: never destroyed.</summary>
        public virtual bool Keeps(Object o) => false;

        /// <summary>A clean state for the next type (an empty scene).</summary>
        public virtual void Clean() { }
    }

    /// <summary>
    /// Every public type of the engine's assemblies, member by member, through RQL: see tests/rql-sweep/AGENTS.md. Each
    /// operation is written to the journal before it runs, so the last line names what crashed or hung; sweep.py restarts
    /// the process after it. <see cref="Step"/> runs one type: the caller lets the engine tick in between.
    /// </summary>
    public sealed class RqlSweep
    {
        private const string Source = "sweep";
        private const int MaxShown = 20_000; // RQL's budget of a result is 16 KB; markers and the last member come on top

        private readonly SweepHost _host;
        private readonly StreamWriter _journal;
        private readonly HashSet<string> _skip;
        private readonly List<Type> _types;
        private readonly HashSet<Type> _nested = new HashSet<Type>();
        private readonly List<string> _logs = new List<string>();
        private readonly string _phase;
        private int _next;
        private bool _dirtied; // a whole-value operation on the current value changed it
        private bool _mayWrite; // the type's own object; the values its members give too
        private string _type = "";
        private object? _value;

        public static string? Env(string name) => Environment.GetEnvironmentVariable("RQL_SWEEP_" + name);

        /// <summary>The folder of the journal; null outside a sweep.</summary>
        public static string? Dir => Env("DIR");

        /// <summary>The type of the last <see cref="Step"/> ("" before the first): a sweep that lost its domain continues after it.</summary>
        public string Current => _type;

        /// <param name="resume"><see cref="Current"/> of the sweep a domain reload ended; null: a new process.</param>
        public RqlSweep(SweepHost host, string? resume = null)
        {
            _host = host;
            _phase = Env("PHASE") ?? "members";
            _journal = new StreamWriter(new FileStream(Path.Combine(Dir!, "journal.tsv"), FileMode.Append, FileAccess.Write, FileShare.Read), new UTF8Encoding(false)) { AutoFlush = true };
            var skip = Path.Combine(Dir!, "skip.txt");
            _skip = new HashSet<string>(File.Exists(skip) ? File.ReadAllLines(skip) : Array.Empty<string>(), StringComparer.Ordinal);
            var filter = Env("FILTER") is { Length: > 0 } f ? new System.Text.RegularExpressions.Regex(f) : null;
            _types = Types(_phase == "model").Where(t => filter == null || filter.IsMatch(Name(t))).ToList();
            var start = string.IsNullOrEmpty(resume) ? Env("START") : resume;
            if (!string.IsNullOrEmpty(start))
            {
                _next = _types.FindIndex(t => Name(t) == start);
                if (_next < 0) throw new ArgumentException("no type " + start);
                _type = start!;
                // The engine's loop after this type stopped the process: nothing names the operation, so the type is done. A reload
                // comes between types: the one before it is done too.
                if (!string.IsNullOrEmpty(resume) || _skip.Contains(start + "\tloop\t")) _next++;
            }
            Application.logMessageReceived += (text, stack, kind) =>
            {
                if (kind != LogType.Log && kind != LogType.Warning) { if (_logs.Count < 5) _logs.Add(kind + ": " + text); }
                else if (text.IndexOf("DisplayDialog", StringComparison.Ordinal) >= 0) _logs.Add("Dialog: " + text);
            };
            _host.Engine.AddSource(Source, () => _value, "the value under test", typeof(object));
            Line(resume == null ? "START" : "RELOAD", _next.ToString(), _types.Count.ToString(), Application.unityVersion + " " + Application.platform + " " + _phase + " " + SystemInfo.graphicsDeviceType);
        }

        // ------------------------------------------------------------ journal

        private void Line(params string[] cells) =>
            _journal.WriteLine(string.Join("\t", cells.Select(c => c.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '))));

        private static string Name(Type t) => t.Assembly.GetName().Name + "|" + (t.FullName ?? t.Name);

        private static string Cut(string? text, int max = 260) => text == null ? "" : text.Length <= max ? text : text.Substring(0, max) + "…";

        /// <summary>Run one operation: journal it, run it, note what it logged, threw or took. The body returns a problem or null.</summary>
        private bool Op(string op, string member, Func<string?> body)
        {
            var rest = "\t" + op + "\t" + member;
            if (_skip.Contains(_type.Split('@')[0] + rest)) return false; // whichever member gave the value
            _journal.WriteLine("B\t" + _type + rest);
            _logs.Clear();
            var watch = Stopwatch.StartNew();
            string? problem;
            try { problem = body(); }
            catch (Exception e)
            {
                var inner = e.GetBaseException();
                problem = "EXC " + inner.GetType().Name + ": " + inner.Message + " @ " + Frame(inner);
            }
            if (_logs.Count > 0) problem = Join(problem, "LOG " + string.Join(" / ", _logs.Select(l => Cut(l, 160))));
            if (watch.ElapsedMilliseconds > 3000) problem = Join(problem, "SLOW " + watch.ElapsedMilliseconds + " ms");
            if (problem != null) Line("E", _type, op, member, Cut(problem, 500));
            return true;
        }

        private static string Join(string? a, string b) => a == null ? b : a + " | " + b;

        private static string Frame(Exception e) => (e.StackTrace ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault() ?? "";

        // ------------------------------------------------------------ types

        private static readonly string[] Roots = { "UnityEngine", "UnityEditor", "Unity" };

        // Not the engine's: tools of the Editor that bring their own copies of libraries, and test frameworks.
        private static readonly string[] Left =
        {
            "Unity.Cecil", "Unity.Plastic", "Unity.Rider", "Unity.VisualStudio", "Unity.VSCode", "UnityEngine.TestRunner", "UnityEditor.TestRunner",
            "Unity.PerformanceTesting", "Unity.Burst.Cecil", "Unity.CollabProxy", "Unity.SerializationLogic", "Unity.IL2CPP", "Unity.TestTools", "Unity.BuildService", "Unity.Bee",
        };

        private static bool IsEngine(Type t)
        {
            var name = t.Assembly.GetName().Name ?? "";
            return Roots.Any(r => name == r || name.StartsWith(r + ".", StringComparison.Ordinal)) && !Left.Any(l => name.StartsWith(l, StringComparison.Ordinal));
        }

        private static List<Type> Types(bool all)
        {
            var types = new List<Type>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                foreach (var t in TypeModel.LoadableTypes(assembly))
                {
                    if (t.ContainsGenericParameters || t.IsByRefLike || t.IsPointer) continue;
                    if (all ? t.FullName != null : t.IsVisible && IsEngine(t) && !t.IsInterface && !(t.IsAbstract && t.IsSealed) && !typeof(Delegate).IsAssignableFrom(t))
                        types.Add(t);
                }
            }
            return types.OrderBy(Name, StringComparer.Ordinal).ToList();
        }

        // ------------------------------------------------------------ sweep

        /// <summary>The types of <paramref name="ms"/> milliseconds (one at least); false when there is none left, which a call of its own says.</summary>
        public bool Steps(int ms)
        {
            if (_next >= _types.Count) return Step();
            var watch = Stopwatch.StartNew();
            do Step();
            while (_next < _types.Count && watch.ElapsedMilliseconds < ms);
            return true; // the engine's loop runs after the last type too
        }

        private bool Step()
        {
            if (_next >= _types.Count)
            {
                Line("DONE", _types.Count.ToString());
                return false;
            }
            var type = _types[_next++];
            _type = Name(type);
            if (_phase == "model")
            {
                Op("model", "", () => { _host.Engine.Types.Info(type); return null; });
                return true;
            }
            Op("schema", "", () => { _host.Schema(type); return null; });
            Op("signature", "", () => { _host.Binding.Describe("probe", Probe.MakeGenericMethod(type), "probe"); return null; });
            if (type.IsAbstract || type.IsEnum) return true;
            Op("literal", "", () => _host.Engine.TryEvaluateValue("{}", type, out _, out var error) ? null : "REFUSED " + error);
            try { Sweep(type); }
            catch (Exception e) { Line("E", _type, "sweep", "", Cut("EXC " + e, 500)); } // between operations
            finally
            {
                _value = null;
                Op("clean", "", () => { _host.Clean(); return null; });
                _journal.WriteLine("T\t" + _type); // what it broke may show only in the engine's own loop
            }
            return true;
        }

        private static readonly MethodInfo Probe = typeof(RqlSweep).GetMethod(nameof(ProbeTool), BindingFlags.NonPublic | BindingFlags.Static)!;
        private static T ProbeTool<T>(T value, T[]? array = null, List<T>? list = null) => value;

        private void Sweep(Type type)
        {
            object? value = null;
            string? how = null;
            Op("create", "", () => { value = Create(type, out how); return value == null ? "NOINSTANCE " + how : null; });
            if (!Alive(value)) return;
            Line("I", _type, how ?? "");
            Implicit(value!);
            _mayWrite = _host.MayWrite(value!);
            Members(value!);
            if (how != "existing") Op("destroy", "", () => { Destroy(value); return null; });
        }

        private static bool Alive(object? value) => value is Object o ? o != null : value != null;

        /// <summary>Whole-object operations, which may touch nothing.</summary>
        private void Implicit(object value)
        {
            _value = value;
            _dirtied = false;
            foreach (var (op, body) in Whole(value))
                if (Alive(value)) Op(op, "", () => NoSideEffect(value, body));
        }

        private sealed class Box<T>
        {
            public T value;
            public Box(T value) { this.value = value; }
        }

        private sealed class Holder
        {
            public object? value;
            public List<object?> list = new List<object?>();
        }

        private IEnumerable<(string op, Func<string?> body)> Whole(object value)
        {
            var type = value.GetType();
            string? Shown(object? v) => !_host.Binding.TryPresent(v, out var text) ? "NOTSHOWN " + text
                : text.Length <= MaxShown ? GetterError(text) : "LONG " + text.Length + (GetterError(text) is { } threw ? " | " + threw : "");
            yield return ("describe", () => Run(Source + " | describe", false));
            yield return ("query", () => Run(Source, false));
            yield return ("present", () => Shown(value));
            yield return ("presentArray", () =>
            {
                var array = Array.CreateInstance(type, 1);
                array.SetValue(value, 0);
                return Shown(array);
            });
            yield return ("presentList", () =>
            {
                var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type))!;
                list.Add(value);
                return Shown(list);
            });
            yield return ("presentClass", () => Shown(new Holder { value = value, list = { value } }));
            yield return ("recurse", () => Run(Source + " | recurse max-depth=3 | first 2000 | count", false));
            yield return ("argument", () => Argument(value, type));
            yield return ("json", () =>
            {
                var converter = new RqlJsonConverter(_host.Binding.Host);
                if (!converter.CanConvert(type)) return null;
                var options = new JsonSerializerOptions { IncludeFields = true };
                options.Converters.Add(converter);
                var json = JsonSerializer.Serialize(value, type, options);
                JsonSerializer.Deserialize(json, type, options);
                return null;
            });
        }

        // The value as a tool argument: a $ref or an empty literal; bare, in an array, in a list, in a class.
        private string? Argument(object value, Type type)
        {
            var text = value is Object ? "ref(\"" + _host.Engine.RefOf(value) + "\")" : "{}";
            string? problem = null;
            foreach (var (form, target) in new[]
                     { (text, type), ("[" + text + "]", type.MakeArrayType()), ("[" + text + "]", typeof(List<>).MakeGenericType(type)), ("{value: " + text + "}", typeof(Holder)) })
                if (!_host.Engine.TryEvaluateValue(form, target, out _, out var error)) problem ??= "REFUSED " + error;
            return problem;
        }

        private void Members(object value)
        {
            var info = _host.Engine.Types.Info(value.GetType());
            if (info.IsList || info.IsMap) return;
            var before = Snapshot();
            bool dirtied = _dirtied;
            foreach (var m in info.Members.Where(m => m.CanRead).ToList())
            {
                if (!Alive(value)) return;
                _value = value;
                object? live = null;
                Op(m.ExplicitOnly ? "readExplicit" : "read", m.Name, () =>
                {
                    var problem = Run(Source + " | select v = $.`" + m.Name + "`", false);
                    live = _host.Engine.EvaluateLive(Source + " | get $.`" + m.Name + "`", out _).FirstOrDefault();
                    return problem;
                });
                Nested(live, m.Name);
            }
            // Which member left something behind: the same reads again, each on a fresh object and compared.
            if (Alive(value) && (dirtied || Added(before).Count > 0))
                foreach (var m in info.Members.Where(m => m.CanRead).ToList())
                {
                    if (!Alive(value)) return;
                    object? fresh = value;
                    string? created = null;
                    if (value is Object)
                    {
                        fresh = null;
                        Op("create", m.Name, () => { fresh = Create(value.GetType(), out created); return null; });
                    }
                    if (!Alive(fresh)) continue;
                    _value = fresh;
                    Op(m.ExplicitOnly ? "leakExplicit" : "leak", m.Name, () => NoSideEffect(fresh!, () => Run(Source + " | select v = $.`" + m.Name + "`", false)));
                    if (!ReferenceEquals(fresh, value) && created != "existing") Destroy(fresh);
                }
            if (!Alive(value) || !_mayWrite) return;
            // A struct is written in the object that has it.
            object owner = value;
            var path = "$";
            if (info.IsStruct && !info.WritesThrough)
            {
                try { owner = Activator.CreateInstance(typeof(Box<>).MakeGenericType(value.GetType()), value)!; }
                catch (Exception) { return; } // a player's AOT code has no Box of it
                path = "value";
            }
            foreach (var m in info.Members.Where(m => m.CanWrite).ToList())
            {
                if (!Alive(value)) return;
                _value = owner;
                var target = path + ".`" + m.Name + "`";
                if (m.CanRead) Op("writeOwn", m.Name, () => Run(Source + " | set " + target + " = " + target, true));
                if (!Alive(value)) return;
                if (Default(m.Type) is { } literal) Op("writeDefault", m.Name, () => Run(Source + " | set " + target + " = " + literal, true));
            }
            if (Alive(value)) Op("presentWritten", "", () => _host.Binding.TryPresent(owner, out _) ? null : "NOTSHOWN");
        }

        /// <summary>A value that only a member gives (a module, a handle, an entry without a constructor): shown and read once.</summary>
        private void Nested(object? live, string member)
        {
            if (live == null || live is string || live is Object || live is RqlError) return;
            var type = live.GetType();
            if (type.IsPrimitive || type.IsEnum || type.IsArray || type.IsGenericType || !IsEngine(type) || !_nested.Add(type)) return;
            var (owner, value) = (_type, _value);
            _type = Name(type) + "@" + owner + "." + member;
            try
            {
                Line("I", _type, "member");
                Implicit(live);
                Members(live);
            }
            finally { (_type, _value) = (owner, value); }
        }

        // ------------------------------------------------------------ running

        private string? Run(string query, bool mutate)
        {
            var r = _host.Engine.Execute(query, null, new QueryOptions { AllowMutation = mutate });
            if (!r.Ok) return "ERR " + string.Join("; ", r.Diagnostics.Select(d => d.Code + ": " + d.Message));
            return GetterError(AgentFormat.Render(r, OutputFormat.Table));
        }

        private static string? GetterError(string text)
        {
            int at = text.IndexOf("getter-threw", StringComparison.Ordinal);
            return at < 0 ? null : "THREW " + Cut(text.Substring(at), 200);
        }

        private string? Default(Type t)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            if (t == typeof(bool)) return "false";
            if (t == typeof(string)) return "\"\"";
            if (t.IsEnum) return Enum.GetNames(t).Length > 0 ? "\"" + Enum.GetNames(t)[0] + "\"" : null;
            if (t.IsPrimitive || t == typeof(decimal)) return t == typeof(char) ? "\"a\"" : "0";
            var info = _host.Engine.Types.Info(t);
            if (info.IsList) return "[]";
            if (info.IsMap || t.IsValueType) return "{}";
            return "null";
        }

        // ------------------------------------------------------------ side effects

        private static HashSet<int> Snapshot()
        {
            var ids = new HashSet<int>();
            foreach (var o in Resources.FindObjectsOfTypeAll(typeof(Object))) ids.Add(o.GetHashCode());
            return ids;
        }

        private static List<Object> Added(HashSet<int> before) =>
            Resources.FindObjectsOfTypeAll(typeof(Object)).Where(o => !before.Contains(o.GetHashCode())).ToList();

        private string? NoSideEffect(object value, Func<string?> body)
        {
            var o = value as Object;
            var before = Snapshot();
            int changes = _host.Changes(o);
            var problem = body();
            var added = Added(before);
            if (added.Count > 0) problem = Join(problem, "ADDED " + string.Join(", ", added.Take(4).Select(a => a.GetType().Name + " '" + a.name + "' " + a.hideFlags + (_host.Keeps(a) ? " (asset)" : ""))));
            if (o != null && _host.Changes(o) != changes)
            {
                problem = Join(problem, "DIRTIED");
                _dirtied = true;
            }
            return problem;
        }

        // ------------------------------------------------------------ instances

        private object? Create(Type type, out string how)
        {
            how = "ctor";
            if (!typeof(Object).IsAssignableFrom(type))
            {
                if (!type.IsValueType) return type.GetConstructor(Type.EmptyTypes) != null ? Activator.CreateInstance(type) : null;
                how = "default";
                return Activator.CreateInstance(type);
            }
            if (type == typeof(GameObject)) return new GameObject("sweep");
            if (typeof(Component).IsAssignableFrom(type))
            {
                how = "component";
                var go = new GameObject("sweep");
                var c = go.GetComponent(type);
                return c != null ? c : go.AddComponent(type);
            }
            if (typeof(ScriptableObject).IsAssignableFrom(type))
            {
                how = "ScriptableObject";
                return ScriptableObject.CreateInstance(type);
            }
            how = "new";
            if (type == typeof(Material)) return new Material(Shader.Find("Hidden/InternalErrorShader"));
            if (type == typeof(Texture2D)) return new Texture2D(4, 4);
            if (type == typeof(Texture3D)) return new Texture3D(2, 2, 2, TextureFormat.RGBA32, false);
            if (type == typeof(Texture2DArray)) return new Texture2DArray(2, 2, 2, TextureFormat.RGBA32, false);
            if (type == typeof(Cubemap)) return new Cubemap(2, TextureFormat.RGBA32, false);
            if (type == typeof(CubemapArray)) return new CubemapArray(2, 2, TextureFormat.RGBA32, false);
            if (type == typeof(RenderTexture)) return new RenderTexture(4, 4, 0);
            if (type == typeof(TextAsset)) return new TextAsset("text");
            if (type == typeof(Sprite)) return Sprite.Create(new Texture2D(4, 4), new Rect(0, 0, 4, 4), Vector2.zero);
            if (type.GetConstructor(Type.EmptyTypes) != null) return Activator.CreateInstance(type);
            how = "existing";
            return _host.Existing(type);
        }

        private void Destroy(object? value)
        {
            try
            {
                if (value is Component c && c != null) Object.DestroyImmediate(c.gameObject);
                else if (value is Object o && o != null && (o is GameObject || !_host.Keeps(o))) Object.DestroyImmediate(o);
            }
            catch (Exception) { } // the next type gets a clean scene anyway
        }
    }
}
