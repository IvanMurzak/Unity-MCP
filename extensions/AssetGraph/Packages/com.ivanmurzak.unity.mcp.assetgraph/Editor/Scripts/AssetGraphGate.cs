/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — gate, plan and budget verification.            │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using com.IvanMurzak.Unity.MCP.AssetGraph.Runtime;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    /// <summary>
    /// Pure decisions: no asset database, no editor, no clock. The Python module
    /// assetgraph/engine/unity.py is the tested specification of this file; keep the
    /// verdict words and their precedence identical, because an agent reads them.
    /// </summary>
    public static class AssetGraphGate
    {
        public const string Pass = "pass";
        public const string Warn = "warn";
        public const string Unmeasured = "unmeasured";
        public const string Block = "block";
        public const string Incomplete = "incomplete";

        public const int MaxFolderDepth = 4;

        static readonly Dictionary<string, int> Rank = new Dictionary<string, int>
        {
            { Pass, 0 }, { Warn, 1 }, { Unmeasured, 2 }, { Block, 3 }
        };

        public static string Precedence(IEnumerable<string> statuses)
        {
            var worst = Pass;
            foreach (var status in statuses)
            {
                if (!Rank.ContainsKey(status)) continue;
                if (Rank[status] > Rank[worst]) worst = status;
            }
            return worst;
        }

        static void Add(List<AssetGraphConstraint> list, string constraint, string status,
                        int? measured, int? limit, string note)
        {
            list.Add(new AssetGraphConstraint
            {
                Constraint = constraint, Status = status, Measured = measured, Limit = limit, Note = note
            });
        }

        /// <summary>Availability, licence, triangle budget and Unity format for one entry.</summary>
        public static AssetGraphGateResult Evaluate(AssetGraphCatalog.Entry entry, int? triBudget,
                                                    string shipping)
        {
            var constraints = new List<AssetGraphConstraint>();

            if (!string.Equals(entry.Access, "free", StringComparison.OrdinalIgnoreCase))
                Add(constraints, "access", Block, null, null,
                    "not a free asset: the catalogue is free-only, so this row needs review");
            else
                Add(constraints, "access", Pass, null, null, "free to download");

            if (!entry.CommercialOk)
                Add(constraints, "license", Block, null, null,
                    "this licence does not allow commercial use");
            else if (string.Equals(shipping, "asset_pack", StringComparison.OrdinalIgnoreCase)
                     && !entry.Redistributable)
                Add(constraints, "license", Block, null, null,
                    "Royalty Free forbids reselling the asset or shipping it as an asset pack; " +
                    "a cooked game build is allowed");
            else if (entry.AttributionRequired)
                Add(constraints, "license", Warn, null, null, "attribution required in the credits");
            else
                Add(constraints, "license", Pass, null, null, "no attribution required");

            if (triBudget.HasValue)
            {
                if (!entry.TriCount.HasValue)
                    Add(constraints, "poly_budget", Unmeasured, null, triBudget.Value,
                        "no usable face count published; measure after import");
                else if (entry.TriCount.Value > triBudget.Value)
                    Add(constraints, "poly_budget", Warn, entry.TriCount.Value, triBudget.Value,
                        "decimate or pick a lower LOD before import");
                else
                    Add(constraints, "poly_budget", Pass, entry.TriCount.Value, triBudget.Value,
                        "fits the budget");
            }

            if (string.Equals(entry.Type, "nodegroup", StringComparison.OrdinalIgnoreCase))
                Add(constraints, "format", Warn, null, null,
                    "node groups do not port: rebuild the effect in the engine");
            else if (string.Equals(entry.Type, "hdr", StringComparison.OrdinalIgnoreCase))
                Add(constraints, "format", Pass, null, null,
                    "import as hdr/exr, never through FBX or glTF");
            else if (string.Equals(entry.Type, "material", StringComparison.OrdinalIgnoreCase))
                Add(constraints, "format",
                    entry.HasGltf || entry.HasBlend ? Pass : Warn, null, null,
                    "append as a material; procedural trees must be re-authored as engine shaders");
            else if (entry.HasBlend || entry.HasGltf)
                Add(constraints, "format", Pass, null, null,
                    entry.HasBlend ? "export FBX from the .blend" : "glTF via glTFast (Unity)");
            else
                Add(constraints, "format", Block, null, null, "no source file to convert");

            var optional = constraints.Count(c => c.Constraint != "access" && c.Constraint != "license");
            var ranked = Precedence(constraints.Select(c => c.Status));
            var verdict = ranked == Block ? Block : (optional == 0 ? Incomplete : ranked);

            return new AssetGraphGateResult
            {
                Verdict = verdict,
                VerdictNote = NoteFor(verdict),
                Constraints = constraints,
                Evaluated = optional
            };
        }

        static string NoteFor(string verdict)
        {
            switch (verdict)
            {
                case Block: return "do not ship or import as requested";
                case Unmeasured: return "at least one constraint cannot be evaluated: measure it, do not assume";
                case Warn: return "usable with the warnings listed";
                case Pass: return "every evaluated constraint passed";
                default: return "no tri budget was supplied: nothing to gate";
            }
        }

        /// <summary>Rejects anything that is not a plain folder under Assets/.</summary>
        public static string NormalizeFolder(string? folder)
        {
            var raw = string.IsNullOrWhiteSpace(folder) ? "Assets/AssetGraph" : folder!.Trim();
            raw = raw.Replace('\\', '/').Trim('/');
            var parts = raw.Split('/').Where(p => p.Length > 0 && p != ".").ToArray();
            if (parts.Any(p => p == ".."))
                throw new ArgumentException("targetFolder cannot contain '..'");
            if (parts.Length == 0 || parts[0] != "Assets")
                throw new ArgumentException("targetFolder must be under Assets/, e.g. Assets/Art/Proto");
            if (parts.Length > MaxFolderDepth)
                throw new ArgumentException($"targetFolder is deeper than {MaxFolderDepth} levels");
            if (parts.Any(p => p.StartsWith(".")))
                throw new ArgumentException("targetFolder cannot contain hidden segments");
            return string.Join("/", parts);
        }

        static string SourceFormat(AssetGraphCatalog.Entry entry)
        {
            switch (entry.Type)
            {
                case "model":
                case "scene":
                    if (entry.HasGltf) return "gltf";
                    return entry.HasBlend ? "fbx" : "none";
                case "material":
                    return entry.HasGltf ? "glb" : "blend";
                case "hdr":
                    return "hdr";
                case "nodegroup":
                    return "none";
                default:
                    return entry.HasGltf ? "gltf" : "fbx";
            }
        }

        /// <summary>Everything the editor needs before it touches the project.</summary>
        public static AssetGraphImportPlan Plan(AssetGraphCatalog.Entry entry, string? targetFolder,
                                                int? triBudget, string shipping)
        {
            var folder = NormalizeFolder(targetFolder);
            var gate = Evaluate(entry, triBudget, shipping);
            var slug = entry.Slug;
            var plan = new AssetGraphImportPlan
            {
                AssetId = entry.Id,
                Name = entry.Name,
                Family = entry.Family,
                Slug = slug,
                Tris = entry.TriCount,
                Importable = gate.Verdict != Block,
                SourceFormat = SourceFormat(entry),
                TargetPath = $"{folder}/{entry.Family}/{slug}",
                Gate = gate
            };

            if (!entry.TriCount.HasValue)
                plan.Warnings.Add("no published face count: measure after import, do not assume it fits");
            if (plan.SourceFormat == "blend")
                plan.Warnings.Add("no glTF in the catalogue: export FBX from the .blend first");
            if (plan.SourceFormat == "none")
                plan.Warnings.Add("node group: not importable, rebuild the effect in the engine");
            if (!entry.Redistributable)
                plan.Warnings.Add("Royalty Free: keep it out of a directly extractable build " +
                                  "(Blendkit licensing FAQ)");
            if (entry.AttributionRequired)
                plan.Warnings.Add("attribution required: add the credit to the project's credits file");

            plan.Steps.Add(new AssetGraphImportStep
            {
                Order = 1, Action = "download-or-cache",
                Detail = $"place the {plan.SourceFormat} file for {entry.Name} in a local cache; " +
                         "the editor never downloads"
            });
            plan.Steps.Add(new AssetGraphImportStep
            {
                Order = 2, Action = "copy-into-project",
                Detail = $"copy to {plan.TargetPath} and let AssetDatabase import"
            });
            var settings = AssetGraphSettings.ForFamily(entry.Family);
            plan.Steps.Add(new AssetGraphImportStep
            {
                Order = 3, Action = "apply-importer-settings",
                Detail = $"ModelImporter: ScaleFactor={settings.ScaleFactor}, " +
                         $"ConvertUnits={settings.ConvertUnits}, " +
                         $"BakeAxisConversion={settings.BakeAxisConversion}, " +
                         $"ImportCameras={settings.ImportCameras}, " +
                         $"MaterialImportMode={settings.MaterialImportMode}"
            });
            plan.Steps.Add(new AssetGraphImportStep
            {
                Order = 4, Action = "verify-budget",
                Detail = "measure triangles and textures, then compare with the budget"
            });
            return plan;
        }

        /// <summary>Judges the numbers the editor measured after import.</summary>
        public static AssetGraphGateResult Verify(AssetGraphMeasured measured, int? triBudget,
                                                  int? textureLimit)
        {
            var constraints = new List<AssetGraphConstraint>();

            if (triBudget.HasValue)
            {
                if (!measured.Tris.HasValue)
                    Add(constraints, "triangles", Unmeasured, null, triBudget.Value,
                        "the importer reported no triangle count");
                else if (measured.Tris.Value > triBudget.Value)
                    Add(constraints, "triangles", Warn, measured.Tris.Value, triBudget.Value,
                        "over budget: add a LOD or decimate");
                else
                    Add(constraints, "triangles", Pass, measured.Tris.Value, triBudget.Value, "fits");
            }

            if (textureLimit.HasValue)
            {
                int? biggest = null;
                foreach (var texture in measured.Textures ?? new int[0][])
                {
                    if (texture == null || texture.Length < 2) continue;
                    biggest = Math.Max(biggest ?? 0, Math.Max(texture[0], texture[1]));
                }
                if (!biggest.HasValue)
                    Add(constraints, "texture", Unmeasured, null, textureLimit.Value,
                        "no textures found on the imported asset");
                else if (biggest.Value > textureLimit.Value)
                    Add(constraints, "texture", Warn, biggest.Value, textureLimit.Value,
                        "downscale on import");
                else
                    Add(constraints, "texture", Pass, biggest.Value, textureLimit.Value,
                        "within budget");
            }

            var verdict = constraints.Count == 0
                ? Incomplete
                : Precedence(constraints.Select(c => c.Status));
            return new AssetGraphGateResult
            {
                Verdict = verdict, VerdictNote = NoteFor(verdict),
                Constraints = constraints, Evaluated = constraints.Count
            };
        }

        /// <summary>True when the measured value differs from the catalogue by more than 15%.</summary>
        public static bool IsStale(int? catalogueTris, int? measuredTris, out double ratio)
        {
            ratio = 1.0;
            if (!catalogueTris.HasValue || !measuredTris.HasValue || catalogueTris.Value <= 0) return false;
            ratio = (double)measuredTris.Value / catalogueTris.Value;
            return ratio < 0.85 || ratio > 1.15;
        }
    }
}
