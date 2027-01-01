/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — pick, gate, import and measure free 3D assets.  │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using com.IvanMurzak.McpPlugin;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    /// <summary>
    /// The free-asset knowledge graph, inside the editor: find a candidate by use case and
    /// triangle budget, get the import plan, import it, measure the result.
    /// Tools and not an RQL module: what they answer is catalogue data and disk work,
    /// not scene graph editing.
    ///
    /// The ids are prefixed 'assetgraph-' but deliberately not 'assetgraph-search':
    /// the companion stdio server (assetgraph-mcp) already answers 'assetgraph-search'
    /// against the same catalogue, and two tools with one name in an agent's merged list
    /// is a trap.
    /// </summary>
    [AiToolType]
    public sealed partial class Tool_AssetGraph
    {
        public const string CandidatesToolId = "assetgraph-candidates";
        public const string PlanImportToolId = "assetgraph-plan-import";
        public const string ImportToolId = "assetgraph-import";
        public const string VerifyBudgetToolId = "assetgraph-verify-budget";

        static IAssetGraphGateway? _gateway;

        /// <summary>Replaced by tests; null falls back to the catalogue and the AssetDatabase.</summary>
        internal static IAssetGraphGateway Gateway
        {
            get => _gateway ??= new UnityAssetGraphGateway();
            set => _gateway = value;
        }

        static string RequireAssetId(string assetId)
        {
            if (string.IsNullOrWhiteSpace(assetId))
                throw new ArgumentException($"assetId is empty: pass the id of a '{CandidatesToolId}' result");
            return assetId.Trim();
        }

        static string NormalizeShipping(string? shipping)
        {
            if (string.IsNullOrWhiteSpace(shipping)) return "game";
            var value = shipping!.Trim().ToLowerInvariant();
            if (value != "game" && value != "asset_pack")
                throw new ArgumentException("shipping must be 'game' or 'asset_pack'");
            return value;
        }
    }
}
