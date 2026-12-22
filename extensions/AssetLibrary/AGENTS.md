# AGENTS.md — AI Asset Library

Unity package `com.ivanmurzak.unity.mcp.assetlibrary`: MCP tools for Unity's **Asset Library**
(`com.unity.asset-library`), single ready-made assets. The user-facing tool list is in `README.md`.

- `Packages/com.ivanmurzak.unity.mcp.assetlibrary/` — shipped UPM sources, asmdefs and tests.
- `Installer/` — installer assets and tests; shared projects materialize them.
- Shared commands/workflow: `../../commands/extensions.py`, `../../docs/dev/extensions.md`.

## Critical invariants

- **Tools, not RQL**, unlike the other modules: every call waits for a web service, and a preview is an image. What RQL
  can do (placing the prefab) stays with RQL.
- **Unity's package is experimental.** `UnityAssetLibraryGateway.cs` is the only shipped file that names its types, and it
  compiles them only for the exact version of the `versionDefines` entry (`UNITY_MCP_ASSET_LIBRARY_SUPPORTED`). To adopt
  another version, check that file against its sources and change together: `package.json`, both asmdefs (Editor and its
  tests), the `#else` constant `Supported`, the READMEs, `Unity-Tests/*/Packages/manifest.json`.
- **Release the script lock.** The library blocks script reloads after it imports a script until someone presses Resume in
  its window. `ResumeCompilation` does that for our imports; without it every later compilation waits forever.
- **`Install` hides its error**: it logs, returns null, and tells the reason only through `InstallEnded`.
- Scripts and DLLs are third-party code that runs in the Editor: imported only with `allowScripts`.
- Unity 6000.0+ only (`unity` in `package.json`, `minUnityVersion` in the catalogue): not part of the 2022.3 test project.
- Every C# file starts with the copyright box header and `#nullable enable`.
