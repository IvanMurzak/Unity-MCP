/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — import one asset into the project.             │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.ComponentModel;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.ReflectorNet.Utils;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    public sealed partial class Tool_AssetGraph
    {
        [AiTool(ImportToolId, Title = "Asset Graph / Import", ReadOnlyHint = false,
            DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false, Visible = true)]
        [Description("Copy one catalogue asset into Assets/, apply the ModelImporter settings of its family and " +
            "measure the result. Status 'needs-download' means the file has to be fetched from the asset page first: " +
            "the editor never transfers someone else's asset on its own. Status 'blocked' means the gate refused it " +
            "(licence or format). Status 'unsupported-format' means Unity cannot import that extension without a " +
            "glTF importer package. It does not touch the scene: place the prefab with rql-mutate.")]
        public Task<AssetGraphImportOutcome> Import
        (
            [Description("assetId of a '" + CandidatesToolId + "' result.")]
            string assetId,
            [Description("Absolute path of the asset file already on disk (the file you downloaded). " +
                "Omit it to get 'needs-download' plus the instructions.")]
            string? sourceFile = null,
            [Description("Folder under Assets/. Default: Assets/AssetGraph.")]
            string? targetFolder = null,
            [Description("Triangle budget, passed to the gate before anything is copied.")]
            int? triBudget = null,
            [Description("'game' (default) or 'asset_pack'.")]
            string? shipping = null
        )
        {
            var id = RequireAssetId(assetId);
            var normalizedShipping = NormalizeShipping(shipping);
            return MainThread.Instance.RunAsync(async () =>
            {
                // stay on the editor's main thread but let the frame finish first
                await Task.Yield();
                var plan = Gateway.Plan(id, targetFolder, triBudget, normalizedShipping);
                return Gateway.Import(plan, sourceFile ?? string.Empty);
            });
        }
    }
}
