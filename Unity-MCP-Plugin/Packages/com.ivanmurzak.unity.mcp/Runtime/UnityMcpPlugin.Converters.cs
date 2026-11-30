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
using com.IvanMurzak.McpPlugin.Rql;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;

namespace com.IvanMurzak.Unity.MCP
{
    public partial class UnityMcpPlugin
    {
        /// <summary>
        /// The Reflector McpPlugin runs the tool methods with (MethodWrapper: invocation, parameter plumbing) and serializes
        /// its own protocol data with. It has the standard .NET converters only: values of Unity types reach the
        /// agent and come back through RQL: the tools' data layer (<see cref="RqlToolBinding"/>) or, where no tool binding
        /// converts (a prompt, a tool run without one), <see cref="RqlJsonConverter"/>.
        /// </summary>
        public Reflector CreateDefaultReflector()
        {
            var reflector = new Reflector();
            reflector.JsonSerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals;
            // First: the first converter that claims a type has it.
            reflector.JsonSerializerOptions.Converters.Insert(0, new ExactSingleJsonConverter());
            reflector.JsonSerializerOptions.Converters.Insert(0, new ExactDoubleJsonConverter());
            reflector.JsonSerializer.AddConverter(new RqlJsonConverter(ValueHost));
            ValueHost.UseOptionsOf(reflector);
            return reflector;
        }

        /// <summary>Converts values of Unity types for the default Reflector.</summary>
        protected virtual UnityRqlHost ValueHost => RqlRuntime.Host;
    }
}
