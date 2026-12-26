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
using com.IvanMurzak.ReflectorNet.Utils;

namespace com.IvanMurzak.Unity.MCP.AssetLibrary.Editor
{
    public sealed partial class Tool_AssetLibrary
    {
        [AiTool(DetailsToolId, Title = "Asset Library / Details", ReadOnlyHint = true, DestructiveHint = false, IdempotentHint = true, OpenWorldHint = true, Visible = true)]
        [Description("One Asset Library asset in full: publisher, triangles, materials, rig and animation, the files and their size, " +
            "scripts among them, render pipeline, and whether it is already in the project.")]
        public Task<AssetLibraryDetails> Details
        (
            [Description("assetId of a '" + SearchToolId + "' result.")]
            string assetId
        )
        {
            var id = RequireAssetId(assetId);
            return MainThread.Instance.RunAsync(() => Gateway.GetDetails(id)).Unwrap();
        }
    }
}
