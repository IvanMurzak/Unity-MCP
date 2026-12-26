# System Architecture

```
MCP Client (Claude/Cursor/etc.)
      ↕ stdio or streamableHttp
GameDev-MCP-Server  (shared repo: ASP.NET Core + MCP SDK)
      ↕ SignalR
Unity-MCP-Plugin  (Unity Editor/Runtime)
      ↕ Unity API (main thread)
Unity Engine
```

- The **MCP Server** is the shared [GameDev-MCP-Server](https://github.com/IvanMurzak/GameDev-MCP-Server) (binary `gamedev-mcp-server`) — it lives in its own repo and is downloaded automatically by the plugin to `Library/mcp-server/{platform}/`, pinned by the `ServerVersion` constant in `McpServerManager.cs` (decoupled from the plugin version). It is also published to Docker Hub as `aigamedeveloper/mcp-server`.
- The **MCP Plugin** auto-starts the server binary on Unity Editor load (`[InitializeOnLoad]`). Port is deterministic: SHA256 hash of project path, mapped to 20000–29999.
- Communication inside Unity always runs on the **main thread** via `MainThread.Instance.Run()`.
- **Tool data layer: RQL only.** McpPlugin invokes a tool method through its MethodWrapper (invocation and
  parameter plumbing, standard .NET JSON for its own protocol data); the tool's schema, its arguments and its result are
  RQL (`IToolBinding`): McpPlugin.Rql's `RqlToolBinding` over an RQL engine, told about Unity by `Runtime/Rql/UnityRqlHost`. The Editor plugin uses the Editor
  engine (`RqlUnity`: Undo group per mutation statement, SetDirty, saving, Editor sources and `*_EditorAdapter`s); the
  runtime plugin (`UnityMcpPluginRuntime`, also in players with `UNITY_MCP_RUNTIME`) uses `RqlRuntime` (reflection accessors for IL2CPP, refs
  resolved by a scene search). Both share `UnityRuntimeModule` and the adapters in `Runtime/Rql/Adapters` (the Scene
  member whitelist keeps players from crashing on native getters). Unity values in JSON (prompts, resources, structured content) go through McpPlugin.Rql's `RqlJsonConverter` with the same host.
- While a modal window (a Win32 dialog: `DisplayDialog`, the save prompt, "Enter Safe Mode?") holds the main thread, work posted from another thread that waits there over 2 s fails with a `ToolUnavailableException` naming the window and its buttons (`UnityMainThread` watchdog, `EditorModalWindow`), so an MCP call fails fast instead of hanging until the client times out. Windows only; elsewhere the call keeps waiting. Only a modal dialog counts: it has buttons and its owner (the editor window) is disabled, so Unity's progress bars (modeless, over a busy main thread) do not. The Editor's own non-MCP work that must wait through a modal window uses `UnityMainThread.RunThroughModalWindows` / `RunAsyncThroughModalWindows`, and `UnityMainThread.Post` queues work without waiting (state cleanup).
