# tests/player-build/

- `Runtime/` — NUnit tests that run inside a built player and check what Unity-MCP put into it.
- `commands/extensions.py prepare` copies this folder into each version-specific project's `Assets/PlayerBuild`.
- The assembly must not reference Unity-MCP nor carry its define constraints: it is the only test assembly in a
  player built without `UNITY_MCP_RUNTIME` (the `standalone-without-mcp` CI leg).
