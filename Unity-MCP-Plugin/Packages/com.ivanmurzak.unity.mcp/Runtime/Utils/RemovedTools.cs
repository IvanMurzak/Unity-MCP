/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2026 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace com.IvanMurzak.Unity.MCP.Runtime.Utils
{
    /// <summary>
    /// The tools of versions before 1.0.0, removed when RQL replaced them (#1017), each with what to use instead. Registered
    /// on McpPlugin (<c>WithRemovedTools</c>), so a call of an old id answers "Tool 'x' was removed; use … instead." on MCP and
    /// HTTP (DEV-372). The same table as docs/default-mcp-tools.md ("Tools removed in 1.0.0"), the "Now" cell as the replacement:
    /// <c>RemovedToolsTests</c> keeps the two equal.
    /// </summary>
    public static class RemovedTools
    {
        /// <summary>The table's rows: the removed ids of one row and what to use instead.</summary>
        static readonly (string[] Ids, string Replacement)[] Rows =
        {
            (new[] { "scene-list-opened", "scene-get-data" },
                "`rql-query`: `scenes`, `roots`, `objects`"),
            (new[] { "scene-create", "scene-open", "scene-save" },
                "`rql-mutate`: `editor | call NewScene(…)`, `OpenScene(…)`, `SaveScenes()`; an untitled scene: `scenes | where … | call SaveAs(\"Assets/….unity\")`"),
            (new[] { "scene-set-active", "scene-unload" },
                "`rql-mutate`: `scenes | where … | call SetActive()`, `Close()`"),
            (new[] { "gameobject-create" },
                "`rql-mutate`: `editor | call CreateGameObject({name, primitive, position, rotation, scale})`"),
            (new[] { "gameobject-duplicate" },
                "`rql-mutate`: `objects | where name == \"…\" | call Duplicate()`"),
            (new[] { "gameobject-destroy" },
                "`rql-mutate`: `objects | where name == \"…\" | call Destroy()`"),
            (new[] { "gameobject-find" },
                "`rql-query`: `objects | where name == \"…\" | select path name active`, or `unity.find(\"Level/Player\")`"),
            (new[] { "gameobject-set-parent" },
                "`rql-mutate`: `… | set transform.parent = ref(…)`"),
            (new[] { "gameobject-modify", "object-modify" },
                "`rql-mutate`: `… | set <member> = <value>`"),
            (new[] { "gameobject-component-add" },
                "`rql-mutate`: `… | call AddComponent(\"Rigidbody\")`"),
            (new[] { "gameobject-component-get", "gameobject-component-modify", "gameobject-component-destroy" },
                "`… | get components | where $ is Rigidbody | select …` / `set …` / `call Destroy()`"),
            (new[] { "gameobject-component-list-all" },
                "`rql-query`: `componentTypes`"),
            (new[] { "assets-find", "assets-get-data", "assets-modify" },
                "`unity.assets(\"t:Material\")`; `unity.asset(\"Assets/…\") | select …` / `set …`"),
            (new[] { "assets-material-create" },
                "`rql-mutate`: `editor | call CreateMaterial(\"Assets/….mat\")`"),
            (new[] { "assets-create-folder", "assets-copy", "assets-move", "assets-delete", "assets-refresh" },
                "`rql-mutate`: `editor | call CreateFolder(…)`, `CopyAsset(…)`, `MoveAsset(…)`, `DeleteAsset(…)`, `RefreshAssets()`; save with `SaveAssets()`"),
            (new[] { "assets-prefab-create" },
                "`rql-mutate`: `… | call SaveAsPrefab(\"Assets/….prefab\")`"),
            (new[] { "assets-prefab-open", "assets-prefab-save", "assets-prefab-close", "assets-prefab-instantiate" },
                "`rql-mutate`: `editor | call OpenPrefab(…)`, `SavePrefab()`, `ClosePrefab()`, `InstantiatePrefab(…)`; source `prefab`"),
            (new[] { "assets-shader-list-all" },
                "`rql-query`: `shaders`"),
            (new[] { "console-get-logs", "console-clear-logs" },
                "`rql-query`: `console`; `rql-mutate`: `editor | call ClearConsole()`"),
            (new[] { "editor-application-get-state", "editor-application-set-state" },
                "`editor | select isPlaying isPaused isCompiling`; `editor | set isPlaying = true`"),
            (new[] { "editor-selection-get", "editor-selection-set" },
                "`rql-query`: `selection`; `rql-mutate`: `editor | set selection = [ref(…)]`"),
        };

        /// <summary>Removed tool id -> what to use instead.</summary>
        public static readonly IReadOnlyDictionary<string, string> Replacements = Rows
            .SelectMany(row => row.Ids, (row, id) => (id, row.Replacement))
            .ToDictionary(pair => pair.id, pair => pair.Replacement, StringComparer.Ordinal);
    }
}
