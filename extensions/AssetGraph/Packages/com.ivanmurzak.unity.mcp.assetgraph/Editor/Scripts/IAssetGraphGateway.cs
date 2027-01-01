/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — the boundary the tools talk to.                │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    /// <summary>
    /// Everything behind the tools, in one seam: tests replace it with a fake, the
    /// editor implementation is the only code that touches AssetDatabase.
    /// </summary>
    public interface IAssetGraphGateway
    {
        AssetGraphCandidate[] Candidates(AssetGraphQuery query);
        AssetGraphImportPlan Plan(string assetId, string? targetFolder, int? triBudget, string shipping);
        AssetGraphImportOutcome Import(AssetGraphImportPlan plan, string sourceFile);
        AssetGraphMeasured Measure(string assetPath);
        string Record(AssetGraphMeasurementRecord record);
    }
}
