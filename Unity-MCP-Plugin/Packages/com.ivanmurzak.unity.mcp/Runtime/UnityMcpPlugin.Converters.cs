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
using com.IvanMurzak.ReflectorNet;
using Microsoft.Extensions.Logging;

namespace com.IvanMurzak.Unity.MCP
{
    public partial class UnityMcpPlugin
    {
        /// <summary>
        /// The Reflector McpPlugin runs the tool methods with (MethodWrapper: invocation, parameter plumbing) and serializes
        /// its own protocol data with. It has ReflectorNet's standard .NET converters only: values of Unity types reach the
        /// agent and come back through RQL (the tools' data layer, RqlToolBindingCore), never through ReflectorNet.
        /// </summary>
        public Reflector CreateDefaultReflector()
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            var reflector = new Reflector();
            reflector.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals;

            stopwatch.Stop();
            _logger.LogDebug("Created default reflector in {elapsedMilliseconds} ms.",
                stopwatch.ElapsedMilliseconds);

            return reflector;
        }
    }
}
