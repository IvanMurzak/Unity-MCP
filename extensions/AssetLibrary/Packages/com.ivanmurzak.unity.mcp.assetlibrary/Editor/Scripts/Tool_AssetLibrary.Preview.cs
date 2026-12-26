/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the MIT License.                                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.ComponentModel;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet.Utils;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    public sealed partial class Tool_AssetLibrary
    {
        [AiTool(PreviewToolId, Title = "Asset Library / Preview", ReadOnlyHint = true, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = true, Visible = true)]
        [Description("The picture of an Asset Library asset, to judge how it looks before importing it. Nothing is added to the project.")]
        public Task<ResponseCallTool> Preview
        (
            [Description("assetId of a '" + SearchToolId + "' result.")]
            string assetId,
            [Description("One of the asset's previews ('" + DetailsToolId + "'), e.g. northeast, south. Default: its main picture.")]
            string? view = null
        )
        {
            var id = RequireAssetId(assetId);
            return MainThread.Instance.RunAsync(async () =>
            {
                var preview = await Gateway.GetPreview(id, string.IsNullOrWhiteSpace(view) ? null : view!.Trim());
                return ResponseCallTool.Image(preview.Image, preview.MimeType, $"{preview.AssetName} ({preview.View})");
            }).Unwrap();
        }
    }
}
