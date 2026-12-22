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
using System.Linq;
using Rql.Execution;
using UnityEngine.SceneManagement;

namespace com.IvanMurzak.Unity.MCP.Runtime.Rql.Adapters
{
    /// <summary>
    /// Scene (struct): a whitelist of safe members — reading every Scene member can crash a player natively
    /// (<c>Scene.loadableSceneId</c>) — its root GameObjects and SetActive. The Editor adds Save / SaveAs / Close.
    /// </summary>
    public sealed class UnityEngine_Scene_Adapter : RqlTypeAdapter<Scene>
    {
        /// <summary>How a tool argument names a scene (a Scene has no $ref).</summary>
        internal const string HowToGive = "give the scene of an object in it: unity.find(\"Name\").scene";

        public override string Description => "a loaded scene; " + HowToGive;

        /// <summary>A literal would be an invalid scene: only the engine's own is one.</summary>
        public override LiteralKind? LiteralKindOf(Type type) => LiteralKind.Engine;

        protected override void Members(MemberTable<Scene> m)
        {
            // A Scene is a handle: a copy refers to the same loaded scene, so calls on items are real (writes-through).
            m.Untyped.Only("name", "path", "buildIndex", "isLoaded", "isDirty", "rootCount").WritesThrough();
            m.Add("roots", s => s.GetRootGameObjects().ToList(), description: "root GameObjects", owning: true)
             .Function("SetActive", s => s == SceneManager.GetActiveScene() || SceneManager.SetActiveScene(s), "make it the active scene (new GameObjects go there); true when it is the active scene");
        }
    }
}
