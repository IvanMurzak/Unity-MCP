/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — find a candidate.                              │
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
        [AiTool(CandidatesToolId, Title = "Asset Graph / Candidates", ReadOnlyHint = true,
            DestructiveHint = false, IdempotentHint = true, OpenWorldHint = false, Visible = true)]
        [Description("Search the free-asset catalogue compiled into this package (114 verified assets with their " +
            "licences). Filter by family, use case or triangle budget and get ids to pass to '" + PlanImportToolId +
            "'. Answers offline: no network, no Asset Store, no project access. 'tris' null means the source " +
            "publishes no face count — treat it as unmeasured, not as small.")]
        public Task<AssetGraphCandidate[]> Candidates
        (
            [Description("Free text over name, family and use cases, e.g. \"car\", \"hangar\", \"hdri\".")]
            string? query = null,
            [Description("Family filter, e.g. vehicle-hero, weapon-firearm, hdri-sky, environment-scene.")]
            string? family = null,
            [Description("Use case filter, e.g. racing-level-kitbash, fps-prop-pass, lighting-pass-hdri.")]
            string? useCase = null,
            [Description("Drop measured assets above this triangle count; unmeasured assets stay.")]
            int? maxTris = null,
            [Description("Only assets whose licence allows redistributing the asset itself (CC0). Default: false.")]
            bool redistributableOnly = false,
            [Description("Maximum results, 1-50. Default: 10.")]
            int limit = 10
        )
        {
            var request = new AssetGraphQuery
            {
                Query = query, Family = family, UseCase = useCase, MaxTris = maxTris,
                RedistributableOnly = redistributableOnly, Limit = limit
            };
            return Task.FromResult(Gateway.Candidates(request));
        }
    }
}
