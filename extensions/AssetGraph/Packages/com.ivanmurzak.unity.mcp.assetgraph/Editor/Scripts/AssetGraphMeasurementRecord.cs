/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — write a measurement back to the graph.          │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                                 │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Editor
{
    /// <summary>
    /// One measurement, in the exact shape `tools/record_measurements.py` reads
    /// (lowercase keys, JSON Lines). A measurement with no triangle count is not
    /// written: zero and null are not measurements, they are missing data.
    /// </summary>
    public sealed class AssetGraphMeasurementRecord
    {
        public string AssetId = "";
        public string Engine = "unity";
        public int? Tris;
        public string MeasuredAt = "";
        public int? Materials;
        public int? Meshes;
        public int[][] Textures = new int[0][];
        public string? Project;
        public string? UnityVersion;
        public string? AssetPath;

        public bool IsRecordable => Tris.HasValue && Tris.Value > 0 && !string.IsNullOrEmpty(AssetId);

        public string ToJsonLine()
        {
            var parts = new List<string>
            {
                "\"asset_id\":" + Quote(AssetId),
                "\"engine\":" + Quote(Engine),
                "\"measured_at\":" + Quote(MeasuredAt),
                "\"source\":\"assetgraph-verify-budget\""
            };
            if (Tris.HasValue) parts.Add("\"tris\":" + Tris.Value.ToString(CultureInfo.InvariantCulture));
            if (Materials.HasValue) parts.Add("\"materials\":" + Materials.Value.ToString(CultureInfo.InvariantCulture));
            if (Meshes.HasValue) parts.Add("\"meshes\":" + Meshes.Value.ToString(CultureInfo.InvariantCulture));
            if (Textures != null && Textures.Length > 0) parts.Add("\"textures\":" + Pairs(Textures));
            if (!string.IsNullOrEmpty(Project)) parts.Add("\"project\":" + Quote(Project!));
            if (!string.IsNullOrEmpty(UnityVersion)) parts.Add("\"unity_version\":" + Quote(UnityVersion!));
            if (!string.IsNullOrEmpty(AssetPath)) parts.Add("\"asset_path\":" + Quote(AssetPath!));
            return "{" + string.Join(",", parts.ToArray()) + "}";
        }

        static string Pairs(int[][] values)
        {
            var sb = new StringBuilder("[");
            for (var i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(",");
                var pair = values[i] ?? new int[0];
                sb.Append("[");
                for (var j = 0; j < pair.Length; j++)
                {
                    if (j > 0) sb.Append(",");
                    sb.Append(pair[j].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append("]");
            }
            return sb.Append("]").ToString();
        }

        static string Quote(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.Append("\"").ToString();
        }
    }
}
