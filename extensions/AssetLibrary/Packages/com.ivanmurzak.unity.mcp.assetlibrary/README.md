<h1 align="center"><a href="https://github.com/IvanMurzak/Unity-MCP/blob/main/extensions/AssetLibrary/README.md">Unity AI Asset Library</a></h1>

<div align="center" width="100%">

[![MCP](https://badge.mcpx.dev 'MCP Server')](https://modelcontextprotocol.io/introduction)
[![OpenUPM](https://img.shields.io/npm/v/com.ivanmurzak.unity.mcp.assetlibrary?label=OpenUPM&registry_uri=https://package.openupm.com&labelColor=333A41 'OpenUPM package')](https://openupm.com/packages/com.ivanmurzak.unity.mcp.assetlibrary/)
[![Unity Editor](https://img.shields.io/badge/Editor-X?style=flat&logo=unity&labelColor=333A41&color=2A2A2A 'Unity Editor supported')](https://unity.com/releases/editor/archive)
[![r](https://github.com/IvanMurzak/Unity-MCP/actions/workflows/release_extensions.yml/badge.svg 'Tests Passed')](https://github.com/IvanMurzak/Unity-MCP/actions/workflows/release_extensions.yml)</br>
[![Discord](https://img.shields.io/badge/Discord-Join-7289da?logo=discord&logoColor=white&labelColor=333A41 'Join')](https://discord.gg/cfbdMZX99G)
[![Stars](https://img.shields.io/github/stars/IvanMurzak/Unity-MCP 'Stars')](https://github.com/IvanMurzak/Unity-MCP/stargazers)
[![License](https://img.shields.io/badge/License-MIT-green?labelColor=333A41)](https://github.com/IvanMurzak/Unity-MCP/blob/main/extensions/AssetLibrary/LICENSE)
[![Stand With Ukraine](https://raw.githubusercontent.com/vshymanskyy/StandWithUkraine/main/badges/StandWithUkraine.svg)](https://stand-with-ukraine.pp.ua)

</div>

<img width="100%" alt="AI Asset Library" src="https://github.com/IvanMurzak/Unity-MCP/raw/main/extensions/AssetLibrary/docs/promo/promo-assetlibrary.png"/>

**AI Asset Library** is an extension for [AI Game Developer (Unity-MCP)](https://github.com/IvanMurzak/Unity-MCP) that gives AI assistants [Unity's Asset Library](https://docs.unity.com/en-us/asset-store/asset-library/plugin-introduction) through the [Model Context Protocol](https://modelcontextprotocol.io/introduction). Ask for a prop, and the assistant finds it among the assets you own and the free Asset Store assets, looks at its picture, and imports that one asset instead of a whole package.

> "Find a low poly wooden barrel under 2000 triangles, show me the options and import the best one to Assets/Props."

## Requirements

- Unity **6000.0** or newer. Unity's Asset Library package does not exist for older editors.
- `com.unity.asset-library` **0.1.0-exp.1** (installed with the extension). Unity marks it *experimental*: it can change, and Unity does not recommend it for production yet. Each version of this extension works with the release it names; with another one the tools say so, and the project keeps compiling.
- The Editor signed in to a Unity account, and the project linked to a Unity Cloud organization (*Edit > Project Settings > Services*).

## Installation

1. Install [Unity-MCP](https://github.com/IvanMurzak/Unity-MCP) in your Unity project.
2. Install this package:

```bash
unity-mcp-cli install-extension AssetLibrary ./MyUnityProject
```

or via OpenUPM:

```bash
openupm add com.ivanmurzak.unity.mcp.assetlibrary
```

Or add it through the Unity-MCP plugin window's **Extensions** list.

## Tools

| Tool | What it does |
| --- | --- |
| `assetlibrary-search` | Finds 3D models, sprites, textures and sounds by text, or by likeness to a scene object, prefab or texture (`similarTo`). Filters: type, source (owned / free Asset Store), styles, themes, triangle count. Results fit the project's render pipeline. |
| `assetlibrary-details` | Publisher, triangles, materials, rig, files, size, scripts, and whether the asset is already in the project. |
| `assetlibrary-preview` | The picture of an asset, before anything is imported. |
| `assetlibrary-import` | Downloads the asset, imports it (default folder: `Assets/AssetStore`) and returns the path of its prefab or file. |

Good to know:

- **Scripts need your agreement.** An asset with scripts or DLLs is not imported until the assistant asked you and passes `allowScripts`.
- **The scene stays untouched.** The assistant places an imported prefab with `rql-mutate`, like any other prefab.
- **Large downloads** answer `importing` after 45 seconds and go on in the Editor; the same call again returns the result.
- **Licenses.** Assets stay under their Asset Store license, whoever imports them.
- Whole Asset Store packages from *My Assets* are the job of the plugin's own `assetstore-library` and `assetstore-add` tools.

## License

MIT © [Ivan Murzak](https://github.com/IvanMurzak). Unity's Asset Library package and the assets have their own licenses.

## Development and releases

This module lives in the Unity-MCP monorepo and has its own UPM package and version. See [the shared test and release guide](https://github.com/IvanMurzak/Unity-MCP/blob/main/docs/dev/extensions.md).
