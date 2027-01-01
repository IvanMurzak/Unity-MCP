# Asset graph extension

The `AssetGraph` extension puts a free-asset knowledge graph in front of an agent: 114 verified free assets with their licences, families, use cases and triangle counts, compiled into a UPM package, plus four tools that turn a choice into an imported, measured asset.

It is a proof of concept and it is deliberately small: no network, no database, no new dependency.

## Shape

| Layer | File | What it owns |
| --- | --- | --- |
| Data | `Runtime/Generated/AssetGraphCatalog.g.cs` | the catalogue snapshot: 114 entries, 11 use cases |
| Data | `Runtime/Generated/AssetGraphSettings.g.cs` | `ModelImporter` settings per family |
| Decision | `Editor/Scripts/AssetGraphGate.cs` | `Evaluate` (gate), `Plan` (import plan), `Verify` (post-import budget) — pure, no editor types |
| Boundary | `Editor/Scripts/IAssetGraphGateway.cs` | the seam: tests replace it, `UnityAssetGraphGateway` is the only code that touches `AssetDatabase` |
| Tools | `Editor/Scripts/Tool_AssetGraph.*.cs` | `assetgraph-candidates`, `-plan-import`, `-import`, `-verify-budget` |
| Tests | `Tests/Editor/` | EditMode suite: the same verdicts as the Python specification |

The generated files are produced from a SQLite catalogue by `tools/export_unity_catalog.py` in the companion repository (`rotprods/gamedev-assetgraph`). Nothing in `Runtime/Generated` is edited by hand: the export script has a `--check` mode and the contract check fails when the committed copy is stale.

## The gate contract

Four verdicts plus one honesty word, in this precedence: `block > unmeasured > warn > pass`.

| Verdict | Meaning |
| --- | --- |
| `pass` | every evaluated constraint passed |
| `warn` | usable, with the caveats listed in the constraint notes |
| `unmeasured` | a number the decision needs is missing: measure it, do not assume |
| `block` | do not ship or import as requested |
| `incomplete` | no triangle budget was supplied, so there was nothing to gate |

Availability and licence are always evaluated. The triangle budget and the format are evaluated only when the caller supplies what they need. A blocker never hides behind an absent check, and an asset whose source publishes no face count is `unmeasured` rather than `pass` — the catalogue stores `null`, never `0`, because six Geometry-Nodes models report `0` upstream and a zero would pass every budget.

`shipping` matters: a Royalty Free asset is importable for a game and blocked for an `asset_pack`. The licence resource in the companion server carries the same rule, so the two surfaces cannot disagree about which assets may be redistributed.

## Why tools and not an RQL module

Most extensions contribute an RQL module because they extend the scene graph. This one answers catalogue questions and writes to `Assets/`, so there is no scene graph to adapt: the Asset Library extension makes the same call for the same reason.

The ids are prefixed `assetgraph-` but not `assetgraph-search`: the companion stdio server already answers `assetgraph-search` for the same catalogue, and two tools with one name in an agent's merged list is a trap.

## Refreshing the catalogue

```bash
# in the companion repository
python3 tools/refresh_catalog.py     # re-verify every asset_base_id, rewrite the CSV
python3 tools/build_catalog.py       # CSV + schema -> catalog.sqlite
python3 tools/export_unity_catalog.py # sqlite -> Runtime/Generated/*.g.cs
python3 tools/unity_contract_check.py # C# surface vs the Python specification
```

The generated snapshot is committed so the package works offline. A stale snapshot is a failing check, not a silent drift.

## Adding a family or changing a setting

1. `assetgraph/engine/unity.py` — the tested specification: `BASE_SETTINGS` and `FAMILY_SETTINGS`.
2. Regenerate; the C# switch is generated from that table, so the two cannot disagree.
3. `AssetGraphGate.cs` only changes when a *rule* changes, not when a value does.

## Measurements and the way back

`assetgraph-verify-budget` measures through `IAssetGraphGateway.Measure` and, when given an
`assetId`, appends a JSON line to `Library/AssetGraph/measurements.jsonl` (via
`IAssetGraphGateway.Record`). `Library/` is neither versioned nor imported, so recording cannot
re-trigger an import. The line carries the keys `tools/record_measurements.py` expects;
`AssetGraphMeasurementRecord.IsRecordable` refuses anything without a positive triangle count,
because a zero is missing data, not a measurement. The static contract check asserts that the
C# keys and the Python ingest still agree.

## What is intentionally missing

- **No download.** Import takes the path of a file the user already fetched; `needs-download` explains it. Transferring someone else's asset is a licensed act, not a tool call.
- **No glTF dependency.** A `.glb`/`.gltf` without a glTF importer package answers `unsupported-format`; the PoC does not force a dependency on every project.
- **No automatic ingest.** The package writes the measurement file; ingesting it into the graph is a command in the companion repository, not something the editor does behind your back.
