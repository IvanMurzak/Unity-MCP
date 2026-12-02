/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin.Common;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.ReflectorNet.Utils;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP
{
    /// <summary>
    /// Collects Unity log messages and manages saving/loading them to/from a cache file.
    /// </summary>
    public class UnityLogCollector : IDisposable
    {
        private static readonly Regex RichTextRegex = new Regex(@"</?(b|i|size|color|material|quad|a)\b[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        readonly ILogStorage _logStorage;
        readonly ThreadSafeBool _isDisposed = new(false);

        public UnityLogCollector(ILogStorage logStorage)
        {
            if (!MainThread.Instance.IsMainThread)
                throw new Exception($"{GetType().GetTypeShortName()} constructor must be initialized on the main thread.");

            _logStorage = logStorage ?? throw new ArgumentNullException(nameof(logStorage));

            Application.logMessageReceivedThreaded += OnLogMessageReceived;
        }

        public void Clear()
        {
            if (_isDisposed.Value)
                return;

            _logStorage.Clear();
        }

        /// <summary>
        /// Synchronously saves all current log entries to the cache file.
        /// </summary>
        public void Save()
        {
            if (_isDisposed.Value)
                return;

            _logStorage.Flush();
        }

        /// <summary>
        /// Asynchronously saves all current log entries to the cache file.
        /// </summary>
        /// <returns>A task that completes when the save operation is finished.</returns>
        public Task SaveAsync()
        {
            if (_isDisposed.Value)
                return Task.CompletedTask;

            return _logStorage.FlushAsync();
        }

        public Task<LogEntry[]> QueryAsync(
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            return _logStorage.QueryAsync(maxEntries, logTypeFilter, includeStackTrace, lastMinutes);
        }

        public LogEntry[] Query(
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            return _logStorage.Query(maxEntries, logTypeFilter, includeStackTrace, lastMinutes);
        }

        public Task<LogEntry[]> QuerySinceAsync(
            long sinceSequence,
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            return _logStorage.QuerySinceAsync(sinceSequence, maxEntries, logTypeFilter, includeStackTrace, lastMinutes);
        }

        public LogEntry[] QuerySince(
            long sinceSequence,
            int maxEntries = 100,
            LogType? logTypeFilter = null,
            bool includeStackTrace = false,
            int lastMinutes = 0)
        {
            return _logStorage.QuerySince(sinceSequence, maxEntries, logTypeFilter, includeStackTrace, lastMinutes);
        }

        /// <summary>
        /// McpPlugin's McpToolManager logs every tool response it sends ("[AI] McpToolManager Error / Success / Processing
        /// Response to AI: …"). These echoes are not captured: an agent checking "errors after my change" would find its own
        /// failed calls, and the large responses would push real entries out of the stored window.
        /// </summary>
        internal static bool IsToolResponseEcho(string? message) =>
            message != null && message.Contains("McpToolManager ") && message.Contains(" Response to AI:");

        /// <summary>
        /// McpPlugin also logs every tool (and prompt) call that fails (RunTool: "Tool execution failed for '…'" and the other refusals
        /// below), as an error line preceded by the exception itself. The agent already has that answer: like the response
        /// echoes, neither entry is captured (an agent reading "errors after my change" found dozens of its own retries).
        /// </summary>
        internal static bool IsToolFailureEcho(string? message) =>
            message != null && ToolFailureEchoRegex.IsMatch(message);

        const string ToolFailurePrefixes =
            @"(Tool execution failed for '|Prompt execution failed for '|Parameter validation failed for (tool|prompt) '|JSON parameter parsing failed for (tool|prompt) '|Parameter count mismatch for (tool|prompt) ')";

        static readonly Regex ToolFailureEchoRegex = new Regex("^" + ToolFailurePrefixes, RegexOptions.Compiled);

        /// <summary>
        /// <see cref="IsToolFailureEcho"/> on the line <c>UnityLogger</c> wrote ("fail: [time] [AI] Category Tool execution failed for '…"),
        /// rich text stripped: how the echo reads in the Unity Console window.
        /// </summary>
        internal static bool IsLoggedToolFailureEcho(string? cleanMessage) =>
            cleanMessage != null && LoggedToolFailureEchoRegex.IsMatch(cleanMessage);

        static readonly Regex LoggedToolFailureEchoRegex = new Regex(@"^\w+: \[[^\]]*\] \[AI\] \S+ " + ToolFailurePrefixes, RegexOptions.Compiled);

        /// <summary>The message without Unity rich-text tags (what the collector stores).</summary>
        internal static string StripRichText(string message) => RichTextRegex.Replace(message, string.Empty);

        /// <summary>
        /// The key that matches a captured entry to its row in the Unity Console window: the first line of the message without
        /// rich text (the Console keeps the raw text and appends the stack trace).
        /// </summary>
        internal static string ConsoleKey(string? message)
        {
            if (string.IsNullOrEmpty(message))
                return string.Empty;
            var clean = StripRichText(message!);
            var newline = clean.IndexOfAny(LineBreaks);
            return (newline < 0 ? clean : clean.Substring(0, newline)).Trim();
        }

        static readonly char[] LineBreaks = { '\r', '\n' };

        /// <summary>Most left-out entries remembered (oldest forgotten first).</summary>
        internal const int MaxLeftOut = 1000;

        // ConsoleKey of each entry left out on purpose (the echoes): the Console window still shows them, so the console source
        // skips them there too. A count per key, plus the order to forget the oldest.
        readonly Dictionary<string, int> _leftOut = new();
        readonly Queue<string> _leftOutOrder = new();

        void LeaveOut(string message)
        {
            var key = ConsoleKey(message);
            lock (_leftOut)
            {
                _leftOut[key] = _leftOut.TryGetValue(key, out var count) ? count + 1 : 1;
                _leftOutOrder.Enqueue(key);
                if (_leftOutOrder.Count > MaxLeftOut)
                {
                    var oldest = _leftOutOrder.Dequeue();
                    if (--_leftOut[oldest] == 0)
                        _leftOut.Remove(oldest);
                }
            }
        }

        /// <summary>A copy of the left-out entries: <see cref="ConsoleKey"/> → how many were left out (since this collector started).</summary>
        internal Dictionary<string, int> LeftOutSnapshot()
        {
            lock (_leftOut)
                return new Dictionary<string, int>(_leftOut);
        }

        // Debug.Log* raises logMessageReceivedThreaded synchronously on the logging thread: a flag set around the calls marks
        // their entries (the exception entry carries no text that would identify it).
        [ThreadStatic] static bool notCaptured;

        /// <summary>Runs <paramref name="log"/> (Debug.Log* calls) without capturing what it logs (no closure: logging is hot).</summary>
        internal static void LogUncaptured<T1, T2, T3>(Action<T1, T2, T3> log, T1 a, T2 b, T3 c)
        {
            var was = notCaptured;
            notCaptured = true;
            try { log(a, b, c); }
            finally { notCaptured = was; }
        }

        void OnLogMessageReceived(string message, string stackTrace, LogType type)
        {
            try
            {
                if (notCaptured)
                {
                    LeaveOut(message);
                    return;
                }

                // Strip rich text tags
                var cleanMessage = StripRichText(message);

                if (IsToolResponseEcho(cleanMessage))
                {
                    LeaveOut(cleanMessage);
                    return;
                }

                var logEntry = new LogEntry(
                    message: cleanMessage,
                    stackTrace: stackTrace,
                    logType: type);

                _logStorage.Append(logEntry);
            }
            catch
            {
                // Ignore logging errors to prevent recursive issues
            }
        }

        public void Dispose()
        {
            if (!_isDisposed.TrySetTrue())
                return; // already disposed

            Application.logMessageReceivedThreaded -= OnLogMessageReceived;
            _logStorage.Dispose();

            GC.SuppressFinalize(this);
        }

        // The storage closes itself from its own finalizer, without a flush; disposing it here would flush.
        ~UnityLogCollector() => Application.logMessageReceivedThreaded -= OnLogMessageReceived;
    }
}

