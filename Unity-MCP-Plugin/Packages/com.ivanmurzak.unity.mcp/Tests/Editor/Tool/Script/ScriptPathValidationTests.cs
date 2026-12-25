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
using System.IO;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.Unity.MCP.Editor.API;
using NUnit.Framework;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Tools
{
    /// <summary>
    /// The script tools act on paths an agent supplies. Like Skills/Create and the RQL asset
    /// API, they must stay inside the project's Assets/ or Packages/ folders: an absolute or
    /// traversing path would otherwise read, overwrite or delete any .cs file the editor
    /// process can reach.
    /// </summary>
    public class ScriptPathValidationTests
    {
        [TestCase("Assets/Scripts/MyScript.cs")]
        [TestCase("Assets/MyScript.cs")]
        [TestCase("Packages/com.example.pkg/Runtime/MyScript.cs")]
        [TestCase("Assets\\Scripts\\MyScript.cs")]
        public void ProjectScriptPaths_AreAccepted(string path)
        {
            Assert.IsNull(Tool_Script.ValidateScriptPath(path));
        }

        [TestCase("/tmp/evil.cs")]
        [TestCase("C:/evil.cs")]
        [TestCase("../outside.cs")]
        [TestCase("Assets/../../outside.cs")]
        [TestCase("Assets/Scripts/../../../outside.cs")]
        [TestCase("ProjectSettings/evil.cs")]
        [TestCase("Library/evil.cs")]
        [TestCase("MyScript.cs")]
        [TestCase("Assets")]
        [TestCase("")]
        public void OutsideProjectPaths_AreRefused(string path)
        {
            Assert.IsNotNull(Tool_Script.ValidateScriptPath(path), path);
        }

        [Test]
        public void Delete_RefusesAnAbsolutePathOutsideTheProject()
        {
            var outside = Path.Combine(Path.GetTempPath(), "unity-mcp-script-delete-" + Guid.NewGuid().ToString("N") + ".cs");
            File.WriteAllText(outside, "// not a project script");
            try
            {
                var result = Tool_Script.Delete(new[] { outside }, requestId: "test-request");
                Assert.AreEqual(ResponseStatus.Error, result.Status);
                Assert.IsTrue(File.Exists(outside), "the file outside the project must not be deleted");
            }
            finally
            {
                File.Delete(outside);
            }
        }

        [Test]
        public void UpdateOrCreate_RefusesATraversingPath()
        {
            var result = Tool_Script.UpdateOrCreate("../outside.cs", "class Outside {}", requestId: "test-request");
            Assert.AreEqual(ResponseStatus.Error, result.Status);
        }

        [Test]
        public void Read_RefusesAnAbsolutePathOutsideTheProject()
        {
            Assert.Throws<ArgumentException>(() => Tool_Script.Read("/tmp/evil.cs"));
        }
    }
}
