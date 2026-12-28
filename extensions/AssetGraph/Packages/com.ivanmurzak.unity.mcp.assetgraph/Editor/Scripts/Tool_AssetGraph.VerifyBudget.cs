/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — measure the import, judge it, write it back.    │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                                 │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Utils;
using UnityEngine;
using com.IvanMurzak.Unity.MCP.AssetGraph.Runtime;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    public sealed partial class Tool_AssetGraph
    {
        [AiTool(VerifyBudgetToolId, Title = "Asset Graph / Verify Budget", ReadOnlyHint = false,
            DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false, Visible = true)]
        [Description("Measure an imported asset in the project and judge it against the budget: triangles, " +
            "largest texture, material and mesh counts. 'unmeasured' means the importer reported nothing — do not " +
            "read that as fitting. With assetId it also appends the measurement to " +
            "Library/AssetGraph/measurements.jsonl so it can be written back into the graph with " +
            "tools/record_measurements.py; a measurement with no triangle count is never recorded. " +
            "With catalogueAssetId it reports whether the catalogue face count is stale by more than 15%.")]
        public Task<AssetGraphVerifyReport> VerifyBudget
        (
            [Description("Project path of the imported asset, e.g. Assets/AssetGraph/vehicle-hero/bmw-e30-car-cd91cd75.")]
            string assetPath,
            [Description("Triangle budget to compare against.")]
            int? triBudget = null,
            [Description("Largest allowed texture edge in pixels, e.g. 2048.")]
            int? textureLimit = null,
            [Description("assetId of the catalogue entry. Given, the measurement is recorded for the graph.")]
            string? assetId = null,
            [Description("Also compare with the catalogue face count of this id and report staleness.")]
            string? catalogueAssetId = null,
            [Description("Prefix for the recorded measurement, e.g. the project or level name.")]
            string? project = null,
            [Description("Set false to measure without recording. Default: true.")]
            bool record = true
        )
        {
            if (string.IsNullOrWhiteSpace(assetPath))
                throw new ArgumentException("assetPath is empty: pass the path the import returned");

            var path = assetPath.Trim();
            var budget = triBudget;
            var texture = textureLimit;
            var entryId = string.IsNullOrWhiteSpace(assetId) ? null : assetId!.Trim();
            var driftId = string.IsNullOrWhiteSpace(catalogueAssetId) ? entryId : catalogueAssetId!.Trim();

            return MainThread.Instance.RunAsync(async () =>
            {
                await Task.Yield();
                var measured = Gateway.Measure(path);
                var report = new AssetGraphVerifyReport
                {
                    AssetPath = path,
                    Measured = measured,
                    Gate = AssetGraphGate.Verify(measured, budget, texture)
                };

                if (!string.IsNullOrWhiteSpace(driftId))
                {
                    var entry = AssetGraphCatalog.Find(driftId!);
                    if (entry.HasValue &&
                        AssetGraphGate.IsStale(entry.Value.TriCount, measured.Tris, out var ratio))
                    {
                        report.DriftRatio = Math.Round(ratio, 3);
                        report.DriftNote = $"catalogue says {entry.Value.TriCount} tris, the importer measured " +
                                           $"{measured.Tris}: write the measured value back";
                    }
                }

                if (record && entryId != null)
                {
                    var record2 = new AssetGraphMeasurementRecord
                    {
                        AssetId = entryId,
                        Engine = "unity",
                        Tris = measured.Tris,
                        MeasuredAt = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                        Materials = measured.Materials,
                        Meshes = measured.Meshes,
                        Textures = measured.Textures,
                        Project = project,
                        UnityVersion = Application.unityVersion,
                        AssetPath = path
                    };
                    if (!record2.IsRecordable)
                    {
                        report.RecordError = "no triangle count measured: nothing recorded " +
                                             "(a zero or an empty import is not a measurement)";
                    }
                    else
                    {
                        try
                        {
                            report.RecordPath = Gateway.Record(record2);
                            report.Recorded = true;
                        }
                        catch (Exception exception)
                        {
                            report.RecordError = "recording failed: " + exception.Message;
                        }
                    }
                }
                return report;
            });
        }
    }
}
