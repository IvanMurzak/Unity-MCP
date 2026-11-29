/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#if UNITY_7000_0_OR_NEWER
#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using com.IvanMurzak.CodeExec;

namespace com.IvanMurzak.Unity.MCP.Editor.API
{
    public static partial class Tool_Script
    {
        /// <summary>
        /// Loads each run of a snippet into a collectible <c>AssemblyLoadContext</c> of its own and unloads it after the run.
        /// Unity 7 redirects <c>Assembly.Load(byte[])</c> into its own load context, where a second load of the same image
        /// returns the assembly already there, so a repeated snippet kept the statics of the run before it.
        /// Code-Exec's own collectible host needs .NET 8 references; Unity compiles packages against .NET Standard 2.1, which
        /// has no AssemblyLoadContext, so the type is reached by reflection.
        /// </summary>
        sealed class SnippetAssemblyHost : IAssemblyHost
        {
            static readonly Type? Context = typeof(object).Assembly.GetType("System.Runtime.Loader.AssemblyLoadContext");
            static readonly ConstructorInfo? Create = Context?.GetConstructor(new[] { typeof(string), typeof(bool) });
            static readonly MethodInfo? LoadFromStream = Context?.GetMethod("LoadFromStream", new[] { typeof(Stream), typeof(Stream) });
            static readonly MethodInfo? Unload = Context?.GetMethod("Unload", Type.EmptyTypes);
            static readonly MethodInfo? GetLoadContext = Context?.GetMethod("GetLoadContext", new[] { typeof(Assembly) });
            static readonly EventInfo? Resolving = Context?.GetEvent("Resolving");
            // Bound to the event's Func<AssemblyLoadContext, AssemblyName, Assembly?> by parameter contravariance.
            static readonly Delegate? Resolver = Resolving == null ? null : Delegate.CreateDelegate(Resolving.EventHandlerType!,
                typeof(SnippetAssemblyHost).GetMethod(nameof(Resolve), BindingFlags.NonPublic | BindingFlags.Static)!);

            /// <summary>Null where the runtime has no collectible load contexts: Code-Exec's default host then.</summary>
            public static IAssemblyHost? TryCreate()
                => Create != null && LoadFromStream != null && Unload != null && GetLoadContext != null && Resolver != null ? new SnippetAssemblyHost() : null;

            public bool SupportsUnload => true;

            public ILoadedAssembly Load(byte[] image, byte[]? symbols, string name)
            {
                var context = Create!.Invoke(new object[] { "CodeExec:" + name, true });
                // The engine and user assemblies live in Unity's load contexts, which the default context does not see.
                Resolving!.AddEventHandler(context, Resolver);
                using var imageStream = new MemoryStream(image);
                using var symbolStream = symbols == null ? null : new MemoryStream(symbols);
                try
                {
                    var assembly = LoadFromStream!.Invoke(context, BindingFlags.DoNotWrapExceptions, null, new object?[] { imageStream, symbolStream }, null);
                    return new Loaded(context, (Assembly)assembly!);
                }
                catch
                {
                    Unload!.Invoke(context, null);
                    throw;
                }
            }

            /// <summary>
            /// The assembly Unity runs. After a code reload the previous copies stay listed until they are collected: the one
            /// in this plugin's own context is the live one. Unlike Code-Exec's host this is asked after the default context.
            /// </summary>
            static Assembly? Resolve(object context, AssemblyName name)
            {
                var own = GetLoadContext!.Invoke(null, new object[] { typeof(SnippetAssemblyHost).Assembly });
                var loaded = LoadedAssemblies.Host()
                    .Where(assembly => string.Equals(assembly.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase)).ToList();
                return loaded.FirstOrDefault(assembly => ReferenceEquals(GetLoadContext.Invoke(null, new object[] { assembly }), own))
                    ?? loaded.LastOrDefault();
            }

            sealed class Loaded : ILoadedAssembly
            {
                object? _context;

                public Loaded(object context, Assembly assembly)
                {
                    _context = context;
                    Assembly = assembly;
                }

                public Assembly Assembly { get; }

                public void Dispose()
                {
                    if (_context != null)
                        Unload!.Invoke(_context, null);
                    _context = null;
                }
            }
        }
    }
}
#endif
