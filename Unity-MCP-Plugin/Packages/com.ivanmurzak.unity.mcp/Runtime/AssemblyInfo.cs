/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

using System.Runtime.CompilerServices;

// The Editor layers its RQL adapters and tools on the shared value layer in Runtime/Rql (e.g. the Mesh adapter's primitives).
[assembly: InternalsVisibleTo("com.IvanMurzak.Unity.MCP.Editor")]
[assembly: InternalsVisibleTo("com.IvanMurzak.Unity.MCP.Editor.Tests")]
