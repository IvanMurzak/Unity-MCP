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
using Microsoft.Extensions.Logging;

namespace com.IvanMurzak.Unity.MCP.Utils
{
    using LogLevel = Runtime.Utils.LogLevel;
    using LogLevelMicrosoft = Microsoft.Extensions.Logging.LogLevel;

    public class UnityLogger : ILogger
    {
        readonly string _categoryName;
        readonly string _categoryColor;

        // Colors that look good on dark gray background
        private static readonly string[] CategoryColors = new[]
        {
            "#FF6B9D", // Pink
            "#4ECDC4", // Teal
            "#FFD93D", // Yellow
            "#95E1D3", // Mint
            "#F38181", // Coral
            "#AA96DA", // Purple
            "#6BCF7F", // Green
            "#5DADE2", // Blue
            "#F8B739", // Orange
            "#EC7063", // Red
            "#48C9B0", // Turquoise
            "#AF7AC5", // Violet
            "#58D68D", // Lime
            "#F5B041", // Amber
            "#85C1E2"  // Sky Blue
        };

        public UnityLogger(string categoryName)
        {
            _categoryName = categoryName.Contains('.')
                ? categoryName.Substring(categoryName.LastIndexOf('.') + 1)
                : categoryName;

            // Use hashcode to consistently select a color for this category
            var colorIndex = Math.Abs(categoryName.GetHashCode()) % CategoryColors.Length;
            _categoryColor = CategoryColors[colorIndex];
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null!;

        public bool IsEnabled(LogLevelMicrosoft logLevel)
        {
            // Prevent infinite loop during UnityMcpPlugin initialization by checking if any instance exists
            if (!UnityMcpPlugin.HasAnyInstance)
            {
                // During initialization, allow all log levels
                return true;
            }

            return UnityMcpPlugin.IsLogEnabled(logLevel switch
            {
                LogLevelMicrosoft.Critical => LogLevel.Exception,
                LogLevelMicrosoft.Error => LogLevel.Error,
                LogLevelMicrosoft.Warning => LogLevel.Warning,
                LogLevelMicrosoft.Information => LogLevel.Info,
                LogLevelMicrosoft.Debug => LogLevel.Debug,
                LogLevelMicrosoft.Trace => LogLevel.Trace,
                _ => LogLevel.None
            });
        }

        public void Log<TState>(LogLevelMicrosoft logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            if (formatter == null) throw new ArgumentNullException(nameof(formatter));
            if (state == null) throw new ArgumentNullException(nameof(state));

            var text = formatter(state, exception);

            // A failed tool (or prompt) call, an unknown tool included, is the agent's mistake: a warning, not an error, in the
            // Unity Console (owner decision, DEV-359), so a "no console errors" check does not fail on the agent's own retries.
            // A fault of the plugin itself stays an error. McpPlugin picks one level for both today: the follow-up is to choose
            // it there by ResponseErrorKind (Internal = error), then this text match goes.
            var toolFailure = UnityLogCollector.IsToolFailureEcho(text) && !IsPluginFault(exception);
            if (logLevel > LogLevelMicrosoft.Warning && (toolFailure || UnityLogCollector.IsErrorResponseEcho(text)))
            {
                logLevel = LogLevelMicrosoft.Warning;
                if (!IsEnabled(logLevel)) return;
            }

            // Map LogLevel to short names
#if UNITY_EDITOR
            string logLevelShort = logLevel switch
            {
                LogLevelMicrosoft.Critical => "<color=#ff0000>crit:</color>",
                LogLevelMicrosoft.Error => "<color=#ff6b6b>fail:</color>",
                LogLevelMicrosoft.Warning => "<color=#ffaa00>warn:</color>",
                LogLevelMicrosoft.Information => "<color=#00ff00>info:</color>",
                LogLevelMicrosoft.Debug => "<color=#00ffff>dbug:</color>",
                LogLevelMicrosoft.Trace => "<color=#aaaaaa>trce:</color>",
                _ => "<color=#ffffff>none</color>"
            };
            var message = $"{logLevelShort} [{DateTime.Now:HH:mm:ss:ffff}] <color=#B4FF32>[AI]</color> <color={_categoryColor}><b>{_categoryName}</b></color> {text}";
#else
            string logLevelShort = logLevel switch
            {
                LogLevelMicrosoft.Critical => "crit:",
                LogLevelMicrosoft.Error => "fail:",
                LogLevelMicrosoft.Warning => "warn:",
                LogLevelMicrosoft.Information => "info:",
                LogLevelMicrosoft.Debug => "dbug:",
                LogLevelMicrosoft.Trace => "trce:",
                _ => "none"
            };
            var message = $"{logLevelShort} [{DateTime.Now:HH:mm:ss:ffff}] [AI] {_categoryName} {text}";
#endif

            // A failed tool call (not a plugin fault): the agent has the answer already, the console source leaves it out. One
            // entry with the exception appended: a separate exception entry has no text that tells it apart in the Console window.
            if (toolFailure)
                UnityLogCollector.LogUncaptured(Write, logLevel, exception == null ? message : $"{message}\n{exception}", (Exception?)null);
            else
                Write(logLevel, message, exception);
        }

        /// <summary>
        /// A failed call's exception that is a fault of the plugin, not of what the agent sent: the same list as McpPlugin's
        /// <c>RunTool.IsFrameworkFault</c> (internal there), which answers these as <c>ResponseErrorKind.Internal</c>.
        /// </summary>
        internal static bool IsPluginFault(Exception? exception)
        {
            var ex = exception;
            while (ex is System.Reflection.TargetInvocationException { InnerException: not null }
                || ex is AggregateException { InnerExceptions: { Count: 1 } })
                ex = ex is AggregateException aggregate ? aggregate.InnerExceptions[0] : ex!.InnerException;
            return ex is NullReferenceException or IndexOutOfRangeException or InvalidCastException or NotImplementedException
                or ObjectDisposedException or OutOfMemoryException or TypeLoadException or MissingMemberException
                or TypeInitializationException or System.IO.FileLoadException or BadImageFormatException or InvalidProgramException
                or TimeoutException or OperationCanceledException;
        }

        static void Write(LogLevelMicrosoft logLevel, string message, Exception? exception)
        {
            switch (logLevel)
            {
                case LogLevelMicrosoft.Critical:
                case LogLevelMicrosoft.Error:
                    if (exception != null)
                        UnityEngine.Debug.LogException(exception);
                    UnityEngine.Debug.LogError(message);
                    break;

                case LogLevelMicrosoft.Warning:
                    if (exception != null)
                        UnityEngine.Debug.LogWarning(exception);
                    UnityEngine.Debug.LogWarning(message);
                    break;

                default:
                    if (exception != null)
                        UnityEngine.Debug.Log(exception);
                    UnityEngine.Debug.Log(message);
                    break;
            }
        }
    }
}
