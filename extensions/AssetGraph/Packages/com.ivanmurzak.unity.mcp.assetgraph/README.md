# AI Asset Graph

MCP tools for a **free-asset knowledge graph** inside the Unity editor: pick a free model, scene, material or HDRI by use case and triangle budget, get the exact import settings for it, import it into the project, and measure the result against the budget.

The catalogue — 114 assets from Blendkit (formerly BlenderKit), verified on 2026-12-28 — is **compiled into the package**. The tools answer offline: no network, no database, no extra dependency.

> This is a proof of concept. The C# has been reviewed and its surface is checked against the tested Python implementation (`assetgraph/engine/unity.py`), but it has not been compiled or run inside Unity by its author — treat the first `Test Runner` run as the real acceptance gate.

## Tools

| Tool | Kind | What it does |
| --- | --- | --- |
| `assetgraph-candidates` | read-only | search the compiled catalogue by text, family, use case or triangle budget; returns ids, licences and a `why` |
| `assetgraph-plan-import` | read-only | the gate verdict (pass / warn / unmeasured / block / incomplete), source format, target folder, the `ModelImporter` settings of the family, four ordered steps and the licence warnings |
| `assetgraph-import` | writes to `Assets/` | copies the file the user downloaded, applies those settings, imports and measures. It never downloads: `needs-download` tells you what to fetch first |
| `assetgraph-verify-budget` | writes `Library/` | measures an imported asset (triangles, largest texture, materials, meshes), judges it against the budget, says whether the catalogue face count is stale, and appends the measurement to `Library/AssetGraph/measurements.jsonl` for the graph to ingest |

The ids are prefixed `assetgraph-` but not `assetgraph-search`: the companion stdio server (`assetgraph-mcp`) already answers `assetgraph-search` for the same catalogue, and two tools with one name in an agent's merged list is a trap.

## The gate decides, and it says when it cannot

`pass` every evaluated constraint passed · `warn` usable with the listed caveats · `unmeasured` a number is missing, so do not assume · `block` do not ship or import as requested · `incomplete` no triangle budget was supplied, so there was nothing to gate.

Precedence is `block > unmeasured > warn > pass`. A Royalty Free asset is importable for a game and blocked for an `asset_pack`; a licence that is not commercial blocks either way; a node group is planned but never imported as geometry.

## Closing the loop

The measurement does not stay in the editor. With `assetId`, `assetgraph-verify-budget`
appends one JSON line to `Library/AssetGraph/measurements.jsonl` (never to `Assets/`, so it
cannot dirty the project or trigger an import). Ingest it in the companion repository:

```bash
python3 tools/record_measurements.py --file <Project>/Library/AssetGraph/measurements.jsonl
```

The graph then answers with the measured triangle count instead of the published claim.

## Install

Add the package from disk (`Window > Package Manager > + > Add package from disk…` → this `package.json`) with `com.ivanmurzak.unity.mcp` already installed. The tools appear in the MCP tool list of the editor plugin.

## Data

`Runtime/Generated/` is generated, not written by hand:

```bash
python3 tools/export_unity_catalog.py          # from data/catalog.sqlite
python3 tools/export_unity_catalog.py --check   # fails when stale
python3 tools/unity_contract_check.py           # C# surface vs the Python specification
```

`TriCount = null` means the source publishes no face count (materials, HDRIs, node groups, and six Geometry-Nodes models that report `0`). A zero is never stored: it would pass every budget.

## Tests

`Tests/Editor/` is an EditMode suite (Unity Test Runner). It asserts the same verdicts as `assetgraph/tests/test_unity_plan.py`, which runs in CI without Unity.

## Licence

Apache-2.0. The catalogue data is not ours: every entry keeps its Blendkit licence (Royalty Free or CC0) and a link to its page. Royalty Free allows shipping inside a game and forbids reselling the asset in the same form; the Blendkit licensing FAQ adds that shipped assets should not be directly extractable. See `NOTICE` in the repository that generated this package.
