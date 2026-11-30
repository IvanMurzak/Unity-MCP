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
using System.Linq;
using com.IvanMurzak.Unity.MCP.Editor.Rql;
using com.IvanMurzak.Unity.MCP.Editor.Rql.ToolFormat;
using com.IvanMurzak.Unity.MCP.Runtime.Tests;
using NUnit.Framework;
using Rql.Execution;
using UnityEngine;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql
{
    /// <summary>The cases of <see cref="RqlMemberSafetyTests"/> with the Editor engine.</summary>
    public class RqlMemberSafetyEditorTests : RqlMemberSafetyTests
    {
        protected override RqlEngine Engine => RqlUnity.Engine;
        protected override com.IvanMurzak.McpPlugin.Rql.RqlToolBinding Binding => RqlToolBinding.Instance;

        protected override int Changes(object value)
        {
            var scene = value is Component c ? c.gameObject.scene : value is GameObject go ? go.scene : default;
            return (value is Object o ? UnityEditor.EditorUtility.GetDirtyCount(o) : 0) * 2 + (scene.isDirty ? 1 : 0);
        }

        public override void ForgetTheSource() => RqlUnity.Reset();

        [Test]
        public void AMutationReportsTheErrorUnityLogged()
        {
            var texture = new RenderTexture(4, 4, 0);
            texture.Create();
            try
            {
                var query = $"ref(\"{RqlUnity.Engine.RefOf(texture)}\") | set width = 8";
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("width"));
                var refused = RqlUnity.Mutate(query);
                var warning = refused.Diagnostics.Single(d => d.Code == "engine-error");
                StringAssert.Contains("width", warning.Message);
                StringAssert.DoesNotContain("\n", warning.Message);
                Assert.AreEqual(4, texture.width, "Unity kept the old value");
                var accepted = RqlUnity.Mutate($"ref(\"{RqlUnity.Engine.RefOf(texture)}\") | set name = \"safe\"");
                Assert.IsEmpty(accepted.Diagnostics.Where(d => d.Code == "engine-error"), "a later mutation has none of it");
            }
            finally { Object.DestroyImmediate(texture); }
        }
    }
}
