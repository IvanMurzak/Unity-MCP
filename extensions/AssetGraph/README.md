# AI Asset Graph (extension)

A Unity-MCP extension that puts a **free-asset knowledge graph** in front of the agent: pick a model, scene, material or HDRI by use case and triangle budget, get the import settings the family needs, import it, and measure the result against the budget.

Proof of concept: four tools over a catalogue of 114 verified free assets, compiled into the package so the tools answer offline.

| Tool | What it does |
| --- | --- |
| `assetgraph-candidates` | search by text, family, use case or triangle budget; returns ids, licences and a `why` |
| `assetgraph-plan-import` | gate verdict, source format, target folder, `ModelImporter` settings, ordered steps, licence warnings |
| `assetgraph-import` | copy the file the user downloaded, apply the settings, import, measure; never downloads |
| `assetgraph-verify-budget` | measure an imported asset and judge it against the budget, including catalogue drift |

## Layout

```
Packages/com.ivanmurzak.unity.mcp.assetgraph/
├── Runtime/Generated/            catalogue + settings, generated from catalog.sqlite
├── Editor/Scripts/               the four tools, the pure gate, the gateway
└── Tests/Editor/                 EditMode suite: the same verdicts as the Python tests
```

## Why tools and not an RQL module

The other extensions mostly contribute an RQL module, because they extend the scene graph. This one answers catalogue questions and touches `Assets/`, so a module would have nothing to adapt: `Tools and not an RQL module` is the same call the Asset Library extension makes, for the same reason.

## Status

The C# surface is checked against the tested Python implementation (`assetgraph/engine/unity.py`) by a static contract check in the companion repository, but it has **not been compiled or run inside Unity** yet: the first EditMode run is the real acceptance gate. Reviewed findings and open questions are listed in the pull request.
