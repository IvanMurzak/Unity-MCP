/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — the import plan, before anything touches disk.  │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.ComponentModel;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    public sealed partial class Tool_AssetGraph
    {
        [AiTool(PlanImportToolId, Title = "Asset Graph / Plan Import", ReadOnlyHint = true,
            DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false, Visible = true)]
        [Description("Everything an import needs, without touching the project: whether the gate allows it " +
            "(pass / warn / unmeasured / block / incomplete), the source format, the target folder, the exact " +
            "ModelImporter settings for that family, the ordered steps and the licence warnings. " +
            "Call this after '" + CandidatesToolId + "' and before '" + ImportToolId + "'.")]
        public Task<AssetGraphImportPlan> PlanImport
        (
            [Description("assetId of a '" + CandidatesToolId + "' result, e.g. asset:bmw-e30-car-cd91cd75.")]
            string assetId,
            [Description("Folder under Assets/, e.g. \"Assets/Art/Proto\". Default: Assets/AssetGraph.")]
            string? targetFolder = null,
            [Description("Triangle budget for the whole asset. Without it the poly check is skipped and the " +
                "verdict says so instead of pretending to pass.")]
            int? triBudget = null,
            [Description("'game' (default) or 'asset_pack'. An asset pack forbids Royalty Free assets.")]
            string? shipping = null
        )
        {
            var plan = Gateway.Plan(RequireAssetId(assetId), targetFolder, triBudget, NormalizeShipping(shipping));
            return Task.FromResult(plan);
        }
    }
}
