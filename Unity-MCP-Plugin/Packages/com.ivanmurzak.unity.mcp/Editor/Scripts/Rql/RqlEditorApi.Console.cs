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
using System.Linq;
using System.Reflection;
using Rql;
using UnityEditor;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Rql
{
    /// <summary>A component type the project can add (componentTypes source).</summary>
    public sealed class RqlComponentType
    {
        public RqlComponentType(Type type) { name = type.Name; fullName = type.FullName ?? type.Name; @namespace = type.Namespace ?? ""; }
        public string name { get; }
        public string fullName { get; }
        public string @namespace { get; }
    }

    public sealed partial class RqlEditorApi
    {
        /// <summary>Most entries the <c>console</c> source returns (newest kept).</summary>
        public const int MaxLogEntries = 1000;

        [RqlCallable("clear the Editor Console and the captured log entries")]
        [RqlNoAutoSave]
        public void ClearConsole()
        {
            Debug.ClearDeveloperConsole();
            UnityConsoleWindow.Clear();
            if (UnityMcpPluginEditor.HasInstance) UnityMcpPluginEditor.Instance.LogCollector?.Clear();
        }

        /// <summary>
        /// The <c>console</c> source: what the Unity Console window shows, merged with the captured Editor log entries, oldest
        /// first. The collector holds entries since the plugin started (with timestamps, stack traces and sequence numbers, kept
        /// across domain reloads); the Console window also holds what was logged before (assembly-load and compile errors).
        /// The plugin's echo of its own tool responses and of the failed tool calls the request caused (logged as a Warning; a
        /// fault of the plugin is an Error and stays) is left out of both
        /// (<see cref="UnityLogCollector.IsToolResponseEcho"/>, <see cref="UnityLogCollector.IsToolFailureEcho"/>), so all of
        /// them are real entries. A row the collector does not hold has sequence 0: a <c>sequence &gt; N</c> read does not see it,
        /// a <c>timestamp</c> filter does.
        /// </summary>
        public static IReadOnlyList<LogEntry> ConsoleEntries()
        {
            var logs = UnityMcpPluginEditor.HasInstance ? UnityMcpPluginEditor.Instance.LogCollector : null;
            var window = UnityConsoleWindow.Read();
            // A window row matches a captured entry only within the queried entries: ask for enough to cover every row.
            var captured = logs?.Query(maxEntries: MaxLogEntries + (window?.Count ?? 0), includeStackTrace: true) ?? Array.Empty<LogEntry>();
            if (window == null)
                return captured; // no Console window API: the captured entries only (no rows were added to the limit)
            var editorStarted = DateTime.Now - TimeSpan.FromSeconds(EditorApplication.timeSinceStartup);
            return MergeConsole(captured, window, MaxLogEntries, editorStarted, DateTime.Now);
        }

        /// <summary>
        /// Adds the Console window rows the collector does not hold to the captured entries; the newest <paramref name="max"/>
        /// are returned, oldest first. Both lists are walked newest first: a row matches the newest captured entry with the same
        /// <see cref="UnityLogCollector.ConsoleKey"/> that is older than the previous match and logged in this Editor session
        /// (the Console window starts empty with the Editor). An echo row of the plugin's own is skipped. A row of its own (logged
        /// before the plugin started, or while a domain reload had it stopped) has no time: it takes the time of the matched
        /// entry after it (<paramref name="now"/> when none) and is listed before that entry.
        /// </summary>
        internal static List<LogEntry> MergeConsole(IReadOnlyList<LogEntry> captured, IReadOnlyList<ConsoleWindowEntry> window,
            int max, DateTime editorStarted, DateTime now)
        {
            // Per key, the indexes of the captured entries of this session, newest on top.
            var byKey = new Dictionary<string, Stack<int>>();
            for (var i = 0; i < captured.Count; i++)
            {
                if (captured[i].Timestamp < editorStarted)
                    continue;
                var key = UnityLogCollector.ConsoleKey(captured[i].Message);
                if (!byKey.TryGetValue(key, out var indexes))
                    byKey[key] = indexes = new Stack<int>();
                indexes.Push(i);
            }

            var own = new List<LogEntry>();
            var cursor = captured.Count; // a match must be older than this captured index
            var time = now;
            for (var r = window.Count - 1; r >= 0; r--)
            {
                var row = window[r];
                if (byKey.TryGetValue(UnityLogCollector.ConsoleKey(row.Message), out var indexes))
                {
                    while (indexes.Count > 0 && indexes.Peek() >= cursor)
                        indexes.Pop(); // newer than an older row's match: cannot be matched any more
                    if (indexes.Count > 0)
                    {
                        cursor = indexes.Pop();
                        time = captured[cursor].Timestamp;
                        continue;
                    }
                }
                if (UnityLogCollector.IsToolResponseEcho(row.Message) || UnityLogCollector.IsLoggedToolFailureEcho(row.Message))
                    continue;
                own.Add(new LogEntry(row.LogType, row.Message, time, row.StackTrace));
            }
            own.Reverse();

            // OrderBy is stable: the rows of its own (first) stay before the captured entry whose time they took, in window order.
            var merged = own.Concat(captured).OrderBy(e => e.Timestamp).ToList();
            return merged.Count > max ? merged.GetRange(merged.Count - max, max) : merged;
        }

        /// <summary>The <c>shaders</c> source: every shader the Editor knows (built-in and project).</summary>
        public static ShaderInfo[] Shaders() => ShaderUtil.GetAllShaderInfo();

        // TypeCache cannot change within a domain (statics reset on reload): build the immutable list once.
        private static List<RqlComponentType>? _componentTypes;

        /// <summary>The <c>componentTypes</c> source: concrete component types that can be added (engine, packages, scripts).</summary>
        public static List<RqlComponentType> ComponentTypes() => new List<RqlComponentType>(_componentTypes ??=
            TypeCache.GetTypesDerivedFrom<Component>()
                .Where(t => t.IsVisible && !t.IsAbstract && !t.IsGenericTypeDefinition)
                .Select(t => new RqlComponentType(t))
                .OrderBy(t => t.name, StringComparer.Ordinal)
                .ToList());
    }

    /// <summary>One row of the Unity Console window: message without rich text, the stack trace apart.</summary>
    internal readonly struct ConsoleWindowEntry
    {
        public ConsoleWindowEntry(LogType logType, string message, string? stackTrace)
        {
            LogType = logType;
            Message = message;
            StackTrace = stackTrace;
        }
        public LogType LogType { get; }
        public string Message { get; }
        public string? StackTrace { get; }
    }

    /// <summary>
    /// Reads the Unity Console window (<c>UnityEditor.LogEntries</c>, what the window draws from). It is internal Editor API
    /// without a public counterpart, so it is reached by reflection (the owner's decision for the <c>console</c> source,
    /// DEV-358); when Unity changes it, <see cref="Read"/> returns null and the source falls back to the captured entries.
    /// </summary>
    internal static class UnityConsoleWindow
    {
        // UnityEditor.LogMessageFlags (LogEntry.mode)
        const int Error = 1 << 0, Assert = 1 << 1, Fatal = 1 << 4, AssetImportError = 1 << 6, AssetImportWarning = 1 << 7,
            ScriptingError = 1 << 8, ScriptingWarning = 1 << 9, ScriptCompileError = 1 << 11, ScriptCompileWarning = 1 << 12,
            ScriptingException = 1 << 17, GraphCompileError = 1 << 20, ScriptingAssertion = 1 << 21, VisualScriptingError = 1 << 22;
        const int ErrorModes = Error | Fatal | AssetImportError | ScriptingError | ScriptCompileError | GraphCompileError | VisualScriptingError;
        const int WarningModes = AssetImportWarning | ScriptingWarning | ScriptCompileWarning;

        // UnityEditor.ConsoleWindow.ConsoleFlags: the rows LogEntries hands out follow the window's collapse and level toggles.
        const int Collapse = 1 << 0, LogLevelLog = 1 << 7, LogLevelWarning = 1 << 8, LogLevelError = 1 << 9;

        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Most Console window rows read (the newest): bounds the reflection calls and the captured entries matched.</summary>
        internal const int MaxRows = 10 * RqlEditorApi.MaxLogEntries;

        static readonly Type? Entries = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntries");
        static readonly Type? Entry = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntry");
        static readonly MethodInfo? StartGettingEntries = Entries?.GetMethod("StartGettingEntries", Static, null, Type.EmptyTypes, null);
        static readonly MethodInfo? EndGettingEntries = Entries?.GetMethod("EndGettingEntries", Static, null, Type.EmptyTypes, null);
        static readonly MethodInfo? GetEntryInternal = Entry == null ? null
            : Entries?.GetMethod("GetEntryInternal", Static, null, new[] { typeof(int), Entry }, null);
        static readonly MethodInfo? ClearEntries = Entries?.GetMethod("Clear", Static, null, Type.EmptyTypes, null);
        static readonly PropertyInfo? ConsoleFlags = Entries?.GetProperty("consoleFlags", Static);
        static readonly MethodInfo? GetFilteringText = Entries?.GetMethod("GetFilteringText", Static, null, Type.EmptyTypes, null);
        static readonly MethodInfo? SetFilteringText = Entries?.GetMethod("SetFilteringText", Static, null, new[] { typeof(string) }, null);
        static readonly FieldInfo? MessageField = Entry?.GetField("message", Instance);
        static readonly FieldInfo? ModeField = Entry?.GetField("mode", Instance);
        // Where the stack trace starts in message (not in every Unity version: the whole text is the message then).
        static readonly FieldInfo? CallstackStart = Entry?.GetField("callstackTextStartUTF16", Instance);

        /// <summary>The LogType the Console window shows a row as, from its <c>LogEntry.mode</c> bits.</summary>
        internal static LogType LogTypeOf(int mode) =>
            (mode & ScriptingException) != 0 ? LogType.Exception
            : (mode & (Assert | ScriptingAssertion)) != 0 ? LogType.Assert
            : (mode & ErrorModes) != 0 ? LogType.Error
            : (mode & WarningModes) != 0 ? LogType.Warning
            : LogType.Log;

        /// <summary>Clears the Console window (sticky compile errors stay, as with its Clear button).</summary>
        public static void Clear()
        {
            try { ClearEntries?.Invoke(null, null); }
            catch (Exception) { /* the window keeps its rows; the collector is still cleared */ }
        }

        /// <summary>
        /// The rows of the Console window (the newest <see cref="MaxRows"/>), oldest first, whatever its collapse, level toggles and search text are (restored
        /// afterwards). Null when the internal API is not there. Main thread only.
        /// </summary>
        public static List<ConsoleWindowEntry>? Read()
        {
            if (StartGettingEntries == null || EndGettingEntries == null || GetEntryInternal == null || MessageField == null || ModeField == null)
                return null;
            int? flags = null;
            string? filter = null;
            try
            {
                if (ConsoleFlags?.GetValue(null) is int current)
                {
                    var all = (current & ~Collapse) | LogLevelLog | LogLevelWarning | LogLevelError;
                    if (all != current)
                    {
                        ConsoleFlags.SetValue(null, all);
                        flags = current;
                    }
                }
                if (SetFilteringText != null && GetFilteringText?.Invoke(null, null) is string text && text.Length > 0)
                {
                    SetFilteringText.Invoke(null, new object[] { string.Empty });
                    filter = text;
                }

                var rows = new List<ConsoleWindowEntry>();
                var count = (int)StartGettingEntries.Invoke(null, null)!;
                try
                {
                    var entry = Activator.CreateInstance(Entry!, nonPublic: true);
                    var args = new object[] { 0, entry! };
                    for (var i = Math.Max(0, count - MaxRows); i < count; i++)
                    {
                        args[0] = i;
                        if (GetEntryInternal.Invoke(null, args) is false)
                            continue;
                        rows.Add(ToRow((string?)MessageField.GetValue(entry) ?? string.Empty, (int)ModeField.GetValue(entry)!,
                            CallstackStart?.GetValue(entry) as int? ?? 0));
                    }
                }
                finally
                {
                    EndGettingEntries.Invoke(null, null);
                }
                return rows;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                try
                {
                    if (filter != null) SetFilteringText!.Invoke(null, new object[] { filter });
                    if (flags != null) ConsoleFlags!.SetValue(null, flags.Value);
                }
                catch (Exception) { /* the window shows every row until the user toggles a filter again */ }
            }
        }

        /// <summary>A Console window row from LogEntry's text, mode and where its stack trace starts (0: not known).</summary>
        internal static ConsoleWindowEntry ToRow(string text, int mode, int callstackStart)
        {
            var hasStack = callstackStart > 0 && callstackStart < text.Length;
            var message = (hasStack ? text.Substring(0, callstackStart) : text).TrimEnd('\r', '\n');
            var stackTrace = hasStack ? text.Substring(callstackStart) : null;
            return new ConsoleWindowEntry(LogTypeOf(mode), UnityLogCollector.StripRichText(message), stackTrace);
        }
    }
}
