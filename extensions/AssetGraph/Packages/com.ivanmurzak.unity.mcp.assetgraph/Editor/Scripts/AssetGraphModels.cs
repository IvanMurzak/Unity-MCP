/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — MCP tools for a free-asset knowledge graph     │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Collections.Generic;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    /// <summary>What the agent asked for when it searched the catalogue.</summary>
    public sealed class AssetGraphQuery
    {
        public string? Query;
        public string? Family;
        public string? UseCase;
        public int? MaxTris;
        public bool RedistributableOnly;
        public int Limit = 10;
    }

    /// <summary>One candidate, with the reason it is in the list.</summary>
    public sealed class AssetGraphCandidate
    {
        public string Id = "";
        public string Name = "";
        public string Family = "";
        public string Type = "";
        public int? Tris;
        public string LicenseId = "";
        public bool Redistributable;
        public string[] UseCases = new string[0];
        public string Why = "";
        public string PageUrl = "";
    }

    /// <summary>One line of the gate: pass, warn, unmeasured or block.</summary>
    public sealed class AssetGraphConstraint
    {
        public string Constraint = "";
        public string Status = "";
        public string Note = "";
        public int? Measured;
        public int? Limit;
    }

    public sealed class AssetGraphGateResult
    {
        public string Verdict = "incomplete";
        public string VerdictNote = "";
        public List<AssetGraphConstraint> Constraints = new List<AssetGraphConstraint>();
        public int Evaluated;
    }

    public sealed class AssetGraphImportStep
    {
        public int Order;
        public string Action = "";
        public string Detail = "";
    }

    /// <summary>The full import plan: what, where, with which settings, and whether it is allowed.</summary>
    public sealed class AssetGraphImportPlan
    {
        public string AssetId = "";
        public string Name = "";
        public string Family = "";
        public string Slug = "";
        public int? Tris;
        public string Engine = "unity";
        public bool Importable;
        public string SourceFormat = "";
        public string TargetPath = "";
        public AssetGraphGateResult? Gate;
        public List<AssetGraphImportStep> Steps = new List<AssetGraphImportStep>();
        public List<string> Warnings = new List<string>();
        public string? Collision;
        public string[] ExportSteps = new string[0];
    }

    /// <summary>Outcome of an import attempt. Status is 'imported', 'needs-download' or 'unsupported-format'.</summary>
    public sealed class AssetGraphImportOutcome
    {
        public string Status = "";
        public string AssetId = "";
        public string? AssetPath;
        public string? Folder;
        public string Message = "";
        public List<string> Notes = new List<string>();
        public AssetGraphMeasured? Measured;
    }

    /// <summary>Verify report: the gate result plus what was measured and whether the catalogue is stale.</summary>
    public sealed class AssetGraphVerifyReport
    {
        public string? AssetPath;
        public AssetGraphGateResult? Gate;
        public AssetGraphMeasured? Measured;
        public double? DriftRatio;
        public string? DriftNote;
        public bool Recorded;
        public string? RecordPath;
        public string? RecordError;
    }

    /// <summary>What the editor reports after import. A missing number stays null: never invented.</summary>
    public sealed class AssetGraphMeasured
    {
        public int? Tris;
        public int? Materials;
        public int Meshes;
        public int[][] Textures = new int[0][];
    }
}
