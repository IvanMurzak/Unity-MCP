/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — the only code that touches the AssetDatabase.  │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using com.IvanMurzak.Unity.MCP.AssetGraph.Runtime;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    /// <summary>
    /// Catalogue answers come from the compiled snapshot (no network, no database);
    /// imports go through AssetDatabase and the ModelImporter; measurements come from
    /// the imported meshes and textures. It never downloads: a free asset file has to be
    /// fetched by the user first, because the download is a licensed transfer, not a tool call.
    /// </summary>
    public sealed class UnityAssetGraphGateway : IAssetGraphGateway
    {
        /// <summary>Where measurements accumulate for `tools/record_measurements.py` to ingest.</summary>
        public const string MeasurementsRelativePath = "Library/AssetGraph/measurements.jsonl";

        public AssetGraphCatalog.Entry? Find(string assetId) => AssetGraphCatalog.Find(assetId);

        public AssetGraphCandidate[] Candidates(AssetGraphQuery query)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            var limit = Math.Max(1, Math.Min(50, query.Limit));
            var needle = string.IsNullOrWhiteSpace(query.Query) ? null : query.Query!.Trim().ToLowerInvariant();

            var scored = new List<(AssetGraphCatalog.Entry entry, double score, string why)>();
            foreach (var entry in AssetGraphCatalog.All)
            {
                if (!string.IsNullOrEmpty(query.Family) &&
                    !string.Equals(entry.Family, query.Family, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (query.UseCase != null && entry.UseCases != null &&
                    !entry.UseCases.Any(u => string.Equals(u, query.UseCase, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (query.MaxTris.HasValue && entry.TriCount.HasValue &&
                    entry.TriCount.Value > query.MaxTris.Value)
                    continue;
                if (query.RedistributableOnly && !entry.Redistributable) continue;
                var matchesText = needle == null ||
                                  entry.Name.ToLowerInvariant().Contains(needle) ||
                                  entry.Family.ToLowerInvariant().Contains(needle) ||
                                  (entry.UseCases != null && entry.UseCases.Any(u => u.Contains(needle)));
                if (!matchesText) continue;

                var useCaseScore = 1.0;
                if (query.UseCase != null) useCaseScore = 1.0;   // already filtered on it
                var sizeScore = entry.TriCount.HasValue
                    ? 1.0 - Math.Min(1.0, (double)entry.TriCount.Value / 3500000.0)
                    : 0.5;
                var score = Math.Round(0.6 * useCaseScore + 0.4 * sizeScore, 3);
                var why = new List<string>();
                if (needle != null) why.Add("text match");
                if (entry.TriCount.HasValue) why.Add($"{entry.TriCount.Value} tris");
                else why.Add("tris unmeasured");
                if (!entry.Redistributable) why.Add("Royalty Free");
                scored.Add((entry, score, string.Join("; ", why.ToArray())));
            }

            return scored
                .OrderByDescending(s => s.score)
                .ThenBy(s => s.entry.TriCount ?? int.MaxValue)
                .Take(limit)
                .Select(s => new AssetGraphCandidate
                {
                    Id = s.entry.Id, Name = s.entry.Name, Family = s.entry.Family,
                    Type = s.entry.Type, Tris = s.entry.TriCount,
                    LicenseId = s.entry.LicenseId, Redistributable = s.entry.Redistributable,
                    UseCases = s.entry.UseCases ?? new string[0], Why = s.why,
                    PageUrl = s.entry.PageUrl
                })
                .ToArray();
        }

        public AssetGraphImportPlan Plan(string assetId, string? targetFolder, int? triBudget,
                                         string shipping)
        {
            var entry = Find(assetId);
            if (!entry.HasValue)
                throw new ArgumentException($"unknown asset: {assetId}. Search with " +
                                            $"'{Tool_AssetGraph.CandidatesToolId}' first.");
            return AssetGraphGate.Plan(entry.Value, targetFolder, triBudget, shipping);
        }

        public AssetGraphImportOutcome Import(AssetGraphImportPlan plan, string sourceFile)
        {
            var outcome = new AssetGraphImportOutcome { AssetId = plan.AssetId, Folder = plan.TargetPath };
            if (!plan.Importable)
            {
                outcome.Status = "blocked";
                outcome.Message = "the gate refuses this import: " +
                    string.Join(" | ", plan.Gate!.Constraints
                        .Where(c => c.Status == AssetGraphGate.Block).Select(c => c.Note).ToArray());
                return outcome;
            }
            if (string.IsNullOrWhiteSpace(sourceFile) || !File.Exists(sourceFile))
            {
                outcome.Status = "needs-download";
                outcome.Message = "place the asset file on disk first and pass its absolute path. " +
                                  "The catalogue entry is the licence record: download it from its page, " +
                                  "the editor never transfers assets on its own.";
                outcome.Notes.Add("entry: " + plan.AssetId);
                return outcome;
            }

            var extension = Path.GetExtension(sourceFile).ToLowerInvariant();
            var projectRoot = Directory.GetCurrentDirectory();
            var targetFolderAbsolute = Path.Combine(projectRoot, plan.TargetPath);
            Directory.CreateDirectory(targetFolderAbsolute);
            var targetAssetPath = plan.TargetPath + extension;
            var targetAbsolute = Path.Combine(projectRoot, targetAssetPath);
            File.Copy(sourceFile, targetAbsolute, true);
            AssetDatabase.ImportAsset(targetAssetPath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(targetAssetPath) as ModelImporter;
            if (importer == null)
            {
                outcome.Status = "unsupported-format";
                outcome.AssetPath = targetAssetPath;
                outcome.Message = $"Unity has no model importer for '{extension}'. glTF needs a " +
                                  "glTF importer package; this package deliberately has no dependency on one. " +
                                  "Export FBX from Blender instead.";
                return outcome;
            }

            ApplySettings(importer, AssetGraphSettings.ForFamily(plan.Family));
            importer.SaveAndReimport();
            AssetDatabase.Refresh();

            outcome.Status = "imported";
            outcome.AssetPath = targetAssetPath;
            outcome.Measured = Measure(targetAssetPath);
            outcome.Message = "imported and measured";
            if (outcome.Measured.Tris.HasValue && plan.Tris.HasValue &&
                AssetGraphGate.IsStale(plan.Tris, outcome.Measured.Tris, out var ratio))
                outcome.Notes.Add($"catalogue face count is stale ({plan.Tris} vs " +
                                  $"{outcome.Measured.Tris}, x{ratio:F2}): write it back");
            return outcome;
        }

        static void ApplySettings(ModelImporter importer, AssetGraphSettings.ImportSettings settings)
        {
            importer.globalScale = settings.ScaleFactor;
            importer.importUnits = settings.ConvertUnits;
            importer.bakeAxisConversion = settings.BakeAxisConversion;
            importer.importCameras = settings.ImportCameras;
            importer.importLights = settings.ImportLights;
            importer.importBlendShapes = settings.ImportBlendShapes;
            importer.addCollider = settings.AddCollider;
            importer.optimizeGameObjects = settings.OptimizeGameObjects;
            importer.isReadable = settings.IsReadable;
            if (Enum.TryParse<ModelImporterMaterialImportMode>(settings.MaterialImportMode, out var materialMode))
                importer.materialImportMode = materialMode;
            if (Enum.TryParse<ModelImporterMeshCompression>(settings.MeshCompression, out var compression))
                importer.meshCompression = compression;
            if (Enum.TryParse<ModelImporterAnimationType>(settings.AnimationType, out var animation))
                importer.animationType = animation;
        }

        /// <summary>
        /// Appends one JSON line. Library/ is neither versioned nor imported, so recording a
        /// measurement cannot re-trigger an asset import or dirty the project.
        /// </summary>
        public string Record(AssetGraphMeasurementRecord record)
        {
            if (!record.IsRecordable)
                throw new ArgumentException("not recordable: a measurement needs an asset id and " +
                                            "a positive triangle count");
            var root = Directory.GetCurrentDirectory();
            var directory = Path.Combine(root, "Library", "AssetGraph");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "measurements.jsonl");
            File.AppendAllText(path, record.ToJsonLine() + "\n");
            return path;
        }

        public AssetGraphMeasured Measure(string assetPath)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            var meshes = all.OfType<Mesh>().ToArray();
            var textures = all.OfType<Texture2D>().ToArray();
            long triangles = 0;
            foreach (var mesh in meshes)
            {
                for (var sub = 0; sub < mesh.subMeshCount; sub++)
                    triangles += (long)mesh.GetIndexCount(sub) / 3L;
            }
            return new AssetGraphMeasured
            {
                Tris = meshes.Length == 0 ? (int?)null : (int)Math.Min(int.MaxValue, triangles),
                Materials = all.OfType<Material>().Count(),
                Meshes = meshes.Length,
                Textures = textures.Select(t => new[] { t.width, t.height }).ToArray()
            };
        }
    }
}
