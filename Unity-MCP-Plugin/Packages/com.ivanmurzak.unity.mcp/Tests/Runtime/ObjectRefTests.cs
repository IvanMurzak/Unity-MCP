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
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AIGD;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.ReflectorNet;
using com.IvanMurzak.Unity.MCP.Runtime.Extensions;
using com.IvanMurzak.Unity.MCP.Runtime.Rql;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>A game's own tools with references as arguments.</summary>
    public static class ObjectRefTestTools
    {
        static string Show(Object? o, string? error) => o != null ? o.GetType().Name + " " + o.name : "missing: " + error;

        static void Same(Object? expected, Object? actual)
        {
            if (!ReferenceEquals(expected, actual)) throw new System.InvalidOperationException($"{expected} and {actual}");
        }

        public static string Find(ObjectRef value)
        {
            var found = value.FindObject(out var error);
            if (found != null) Same(found, value.FindObject());
            return Show(found, error);
        }

        public static string FindOptional(ObjectRef? value) => value == null ? "none" : Find(value);

        public static string FindMany(ObjectRef[] value) => string.Join("; ", value.Select(Find));

        public static string FindAsset(AssetObjectRef value)
        {
            var found = value.FindAssetObject(out var error);
            if (found != null) Same(found, value.FindAssetObject());
            return Show(found, error);
        }

        public static string FindAssets(List<AssetObjectRef> value) => string.Join("; ", value.Select(FindAsset));

        public static string FindMaterial(AssetObjectRef value)
        {
            var found = value.FindAssetObject<Material>(out var error);
            if (found != null)
            {
                Same(found, value.FindAssetObject<Material>());
                Same(found, value.FindAssetObject(typeof(Material), out _));
                Same(found, value.FindAssetObject(typeof(Material)));
            }
            return Show(found, error);
        }

        public static string FindGameObject(GameObjectRef value) => Show(value.FindGameObject(out var error), error);
    }

    public class ObjectRefTestScriptable : ScriptableObject { }

    /// <summary>
    /// ObjectRef and AssetObjectRef arguments through the runtime plugin's binding, in Play Mode and in a built player
    /// (ObjectRefEditorBindingTests: through the Editor's binding).
    /// </summary>
    public class ObjectRefTests : IPrebuildSetup, IPostBuildCleanup
    {
        const string Prefix = "UnityMcpObjectRef";

        readonly List<Object> _created = new List<Object>();

        // Assets in the test player: one Resources folder of this project, removed after the build.
        public void Setup()
        {
#if UNITY_EDITOR
            System.IO.Directory.CreateDirectory(Folder);
            UnityEditor.AssetDatabase.Refresh();
            UnityEditor.AssetDatabase.CreateAsset(new Material(Shader.Find("Sprites/Default")), Folder + "/" + Prefix + "Material.mat");
            UnityEditor.AssetDatabase.CreateAsset(new Texture2D(2, 2), Folder + "/" + Prefix + "Texture2D.asset");
            UnityEditor.AssetDatabase.CreateAsset(new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right } }, Folder + "/" + Prefix + "Mesh.asset");
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            UnityEditor.AssetDatabase.DeleteAsset(Root);
#endif
        }

#if UNITY_EDITOR
        const string Root = "Assets/UnityMcpObjectRefTest";
        const string Folder = Root + "/Resources";
#endif

        /// <summary>Install the binding under test on <paramref name="tools"/>.</summary>
        protected virtual void Install(McpToolManager tools)
        {
            RqlRuntime.Reset();
            RqlRuntime.Binding.Install(tools, ToolTextEscaping.Minimal);
        }

        McpToolManager _tools = null!;

        [SetUp]
        public void CreateTools()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs a refused call
            var reflector = new Reflector();
            var runners = new ToolRunnerCollection(reflector, null);
            foreach (var method in typeof(ObjectRefTestTools).GetMethods().Where(m => m.DeclaringType == typeof(ObjectRefTestTools)))
                runners[method.Name] = RunTool.CreateFromStaticMethod(reflector, null, method.Name, method);
            _tools = new McpToolManager(NullLogger<McpToolManager>.Instance, reflector, runners);
            Install(_tools);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created)
                if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        T New<T>(T o, string name) where T : Object
        {
            _created.Add(o);
            o.name = name;
            return o;
        }

        Material NewMaterial() => New(new Material(Resources.Load<Material>(Prefix + "Material")), "RefMaterial");

        static string Ref(Object o)
        {
            var id = RqlRuntime.IdOf(o);
#if UNITY_6000_5_OR_NEWER
            id = "\"" + id + "\"";
#endif
            return "{instanceID: " + id + "}";
        }

        IEnumerator Check(string tool, string value, string expected)
        {
            var call = _tools.RunCallTool(new RequestCallTool(tool, new Dictionary<string, JsonElement> { ["value"] = JsonSerializer.SerializeToElement(value) }));
            while (!call.IsCompleted) yield return null;
            var text = string.Join("\n", call.Result.Value!.Content.Select(c => c.Text));
            StringAssert.StartsWith(expected, text, tool + " " + value);
        }

        List<Object> Objects()
        {
            var go = New(new GameObject(), "RefGo");
            var off = New(new GameObject(), "RefOff");
            off.SetActive(false);
            var all = new List<Object>
            {
                go, go.transform, go.AddComponent<Light>(), off,
                NewMaterial(), New(new Texture2D(2, 2), "RefTexture"), New(new Mesh(), "RefMesh"),
                New(ScriptableObject.CreateInstance<ObjectRefTestScriptable>(), "RefScriptable"),
            };
            foreach (var type in new[] { typeof(Material), typeof(Texture2D), typeof(Mesh) })
            {
                var asset = Resources.Load(Prefix + type.Name, type);
                Assert.IsTrue(asset != null, type.Name);
                all.Add(asset);
            }
            return all;
        }

        [UnityTest]
        public IEnumerator EveryObjectIsFoundByItsId()
        {
            var all = Objects();
            foreach (var o in all)
                foreach (var tool in new[] { nameof(ObjectRefTestTools.Find), nameof(ObjectRefTestTools.FindOptional), nameof(ObjectRefTestTools.FindAsset) })
                    yield return Check(tool, Ref(o), o.GetType().Name + " " + o.name);
            var list = "[" + string.Join(", ", all.Select(Ref)) + "]";
            var expected = string.Join("; ", all.Select(o => o.GetType().Name + " " + o.name));
            yield return Check(nameof(ObjectRefTestTools.FindMany), list, expected);
            yield return Check(nameof(ObjectRefTestTools.FindAssets), list, expected);
            yield return Check(nameof(ObjectRefTestTools.FindOptional), "null", "none");
        }

        [UnityTest]
        public IEnumerator AMissingOrDestroyedObjectIsAnError()
        {
            var gone = New(new GameObject(), "RefGone");
            var goneAsset = New(new Mesh(), "RefGoneMesh");
            var refs = new[] { Ref(gone), Ref(goneAsset), "{instanceID: 123456789}" };
            Object.DestroyImmediate(gone);
            Object.DestroyImmediate(goneAsset);
            foreach (var value in refs)
            {
                yield return Check(nameof(ObjectRefTestTools.Find), value, "missing: Not found Object with ObjectRef instanceID='");
                yield return Check(nameof(ObjectRefTestTools.FindAsset), value, "missing: Not found Object with instanceID=");
                yield return Check(nameof(ObjectRefTestTools.FindMaterial), value, "missing: Not found Material with instanceID=");
            }
            yield return Check(nameof(ObjectRefTestTools.Find), "{instanceID: 0}", "missing: 'InstanceID' is ");
            yield return Check(nameof(ObjectRefTestTools.FindAsset), "{}", "missing: Neither ");
        }

        [UnityTest]
        public IEnumerator AnObjectOfAnotherTypeIsRefused()
        {
            var go = New(new GameObject(), "RefGo");
            var mesh = New(new Mesh(), "RefMesh");
            yield return Check(nameof(ObjectRefTestTools.FindMaterial), Ref(NewMaterial()), "Material RefMaterial");
            foreach (var other in new Object[] { mesh, go, go.transform })
                yield return Check(nameof(ObjectRefTestTools.FindMaterial), Ref(other), "missing: The object of instanceID=");
            yield return Check(nameof(ObjectRefTestTools.FindGameObject), Ref(go), "GameObject RefGo");
            foreach (var other in new Object[] { go.transform, mesh })
                yield return Check(nameof(ObjectRefTestTools.FindGameObject), Ref(other), "missing: Not found GameObject with instanceID '");
        }

        [Test]
        public void NoReferenceIsNoError()
        {
            Assert.IsNull(((ObjectRef?)null).FindObject(out var error));
            Assert.IsNull(error);
            Assert.IsNull(((AssetObjectRef?)null).FindAssetObject<Material>(out error));
            Assert.IsNull(error);
        }

        [Test]
        public void AReferenceThisLookupDoesNotTakeSaysSo()
        {
            Assert.IsNull(new GameObjectRef { Path = "Root/Child" }.FindObject(out var error));
            StringAssert.Contains("GameObject path='Root/Child' has no instanceID", error);
            Assert.IsNull(new GameObjectRef { Name = "Child", AssetPath = "Assets/None.prefab" }.FindObject(out error));
            StringAssert.Contains("has no instanceID", error);
            Assert.IsNull(new ComponentRef { Index = 0 }.FindObject(out error));
            StringAssert.Contains("has no instanceID", error);
            Assert.IsNull(new AssetObjectRef { AssetPath = "Textures/Hero.png" }.FindAssetObject(out error));
            StringAssert.Contains("Textures/Hero.png", error);
        }

        [UnityTest]
        public IEnumerator AnAssetPathOrGuid()
        {
#if UNITY_EDITOR
            const string path = Folder + "/" + Prefix + "Material.mat";
            foreach (var tool in new[] { nameof(ObjectRefTestTools.FindAsset), nameof(ObjectRefTestTools.FindMaterial) })
            {
                yield return Check(tool, "{assetPath: \"" + path + "\"}", "Material " + Prefix + "Material");
                yield return Check(tool, "{assetGuid: \"" + UnityEditor.AssetDatabase.AssetPathToGUID(path) + "\"}", "Material " + Prefix + "Material");
                yield return Check(tool, "{assetPath: \"Assets/None.mat\"}", "missing: Not found ");
            }
#else
            foreach (var name in new[] { "assetPath", "assetGuid" })
            {
                var value = "{" + name + ": \"Assets/UnityMcpObjectRefTest/Resources/" + Prefix + "Material.mat\"}";
                yield return Check(nameof(ObjectRefTestTools.FindAsset), value, "missing: " + name + "=");
                yield return Check(nameof(ObjectRefTestTools.FindMaterial), value, "missing: " + name + "=");
                yield return Check(nameof(ObjectRefTestTools.FindGameObject), value, "missing: GameObject " + name + "=");
            }
            Assert.IsNull(new AssetObjectRef("Assets/None.mat").FindAssetObject(out var error));
            StringAssert.Contains("no asset paths and GUIDs: give the instanceID", error);
#endif
        }
    }
}
