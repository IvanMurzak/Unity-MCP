/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — measure the import against the budget.         │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Utils;
using com.IvanMurzak.Unity.MCP.AssetGraph.Runtime;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    public sealed partial class Tool_AssetGraph
    {
        [AiTool(VerifyBudgetToolId, Title = "Asset Graph / Verify Budget", ReadOnlyHint = true,
            DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false, Visible = true)]
        [Description("Measure an imported asset in the project and judge it against the budget: triangles, " +
            "largest texture, material and mesh counts. 'unmeasured' means the importer reported nothing — do not " +
            "read that as fitting. With catalogueAssetId it also says whether the catalogue face count is stale " +
            "by more than 15%.")]
        public Task<AssetGraphVerifyReport> VerifyBudget
        (
            [Description("Project path of the imported asset, e.g. Assets/AssetGraph/vehicle-hero/bmw-e30-car-cd91cd75.")]
            string assetPath,
            [Description("Triangle budget to compare against.")]
            int? triBudget = null,
            [Description("Largest allowed texture edge in pixels, e.g. 2048.")]
            int? textureLimit = null,
            [Description("Optional assetId whose catalogue face count should be compared with the measurement.")]
            string? catalogueAssetId = null
        )
        {
            if (string.IsNullOrWhiteSpace(assetPath))
                throw new ArgumentException("assetPath is empty: pass the path the import returned");

            var path = assetPath.Trim();
            var budget = triBudget;
            var texture = textureLimit;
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
                if (!string.IsNullOrWhiteSpace(catalogueAssetId))
                {
                    var entry = AssetGraphCatalog.Find(catalogueAssetId!);
                    if (entry.HasValue &&
                        AssetGraphGate.IsStale(entry.Value.TriCount, measured.Tris, out var ratio))
                    {
                        report.DriftRatio = Math.Round(ratio, 3);
                        report.DriftNote = $"catalogue says {entry.Value.TriCount} tris, the importer measured " +
                                           $"{measured.Tris}: write the measured value back";
                    }
                }
                return report;
            });
        }
    }
}
