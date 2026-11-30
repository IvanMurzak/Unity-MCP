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
using com.IvanMurzak.Unity.MCP.Runtime.Rql.ToolFormat;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Runtime.Tests
{
    /// <summary>A game's own tool with a GameObjectRef inside a class argument, and one with a plain GameObject.</summary>
    public static class GameObjectRefTestTools
    {
        public class Request
        {
            public GameObjectRef? target;
        }

        public static string Locate(Request request)
        {
            var go = request.target.FindGameObject(out var error);
            return go != null ? "found " + go.GetPath() : "missing: " + error;
        }

        public static string Take(GameObject target) => "took " + target.GetPath();

        public static string TakeLight(Light target) => "took light " + target.name;
    }

    /// <summary>
    /// GameObjectRef by id, path and name, and ref("GameObject#id"), in Play Mode and in a built player. What only a player
    /// does (every loaded scene is searched, its own id lookup) is under !UNITY_EDITOR.
    /// </summary>
    public class GameObjectRefTests : IPrebuildSetup, IPostBuildCleanup
    {
        const string PrefabName = "UnityMcpRefTestPrefab";

        readonly List<GameObject> _created = new List<GameObject>();
        Scene _extra;

        // Assets in the test player: one Resources folder of this project, removed after the build.
        public void Setup()
        {
#if UNITY_EDITOR
            System.IO.Directory.CreateDirectory(Folder);
            UnityEditor.AssetDatabase.Refresh();
            var go = new GameObject(PrefabName);
            UnityEditor.PrefabUtility.SaveAsPrefabAsset(go, Folder + "/" + PrefabName + ".prefab");
            Object.DestroyImmediate(go);
#endif
        }

        public void Cleanup()
        {
#if UNITY_EDITOR
            UnityEditor.AssetDatabase.DeleteAsset(Root);
#endif
        }

#if UNITY_EDITOR
        const string Root = "Assets/UnityMcpRefTest";
        const string Folder = Root + "/Resources";
#endif

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _created)
                if (go != null) Object.DestroyImmediate(go); // at once: the next test may run in this frame
            _created.Clear();
        }

        [UnityTearDown]
        public IEnumerator UnloadExtraScene()
        {
            if (_extra.IsValid() && _extra.isLoaded) yield return SceneManager.UnloadSceneAsync(_extra);
            _extra = default;
        }

        GameObject New(string name, GameObject? parent = null)
        {
            var go = new GameObject(name);
            _created.Add(go);
            if (parent != null) go.transform.SetParent(parent.transform, false);
            return go;
        }

        static GameObject? ById(Object o) => ById(new ObjectRef(o));
        static GameObject? ById(ObjectRef id) => new GameObjectRef { InstanceID = id.InstanceID }.FindGameObject();
        static GameObject? ByPath(string path) => new GameObjectRef { Path = path }.FindGameObject();
        static GameObject? ByName(string name) => new GameObjectRef { Name = name }.FindGameObject();

        [Test]
        public void IdPathAndNameFindActiveAndInactiveObjects()
        {
            var root = New("RefRoot");
            var child = New("RefChild", root);
            var off = New("RefOff", child);
            off.SetActive(false);
            foreach (var go in new[] { root, child, off })
            {
                Assert.AreSame(go, ById(go), go.name);
                Assert.AreSame(go, ByPath(go.GetPath()!), go.name);
                Assert.AreSame(go, ByName(go.name), go.name);
            }
        }

        [Test]
        public void TheFirstObjectInHierarchyOrderWins()
        {
            var root = New("RefRoot");
            var nested = New("RefSame", New("RefBranch", root));
            New("RefSame", root);
            Assert.AreSame(nested, ByName("RefSame"), "preorder: a branch before the next sibling");
        }

        [UnityTest]
        public IEnumerator ADestroyedOrUnknownObjectIsAnError()
        {
            var gone = New("RefGone");
            var id = new ObjectRef(gone);
            Object.Destroy(gone);
            yield return null;
            Assert.IsNull(ById(id));
            Assert.IsNull(GameObjectUtils.FindByInstanceID(default));
            foreach (var unknown in new[] { "0", "1", "123456789", "2147483647", "no number" })
                Assert.IsNull(RqlRuntime.Engine.ResolveStableRef!("GameObject", unknown), unknown);
            Assert.IsNull(ByPath("RefGone"));
            Assert.IsNull(new GameObjectRef { Name = "RefGone" }.FindGameObject(out var error));
            StringAssert.Contains("RefGone", error);
        }

        [Test]
        public void TheIdOfAComponentIsNotAGameObject() => Assert.IsNull(ById(New("RefRoot").transform));

        [Test]
        public void AnObjectKeptAcrossSceneLoadsIsFoundById()
        {
            var kept = New("RefKept");
            Object.DontDestroyOnLoad(kept);
            Assert.AreSame(kept, ById(kept));
#if !UNITY_EDITOR
            Assert.AreSame(kept, ByName("RefKept"));
            Assert.AreSame(kept, ByPath("RefKept"));
#endif
        }

        [UnityTest]
        public IEnumerator ToolsTakeEveryForm()
        {
            var tools = Tools();
            var gate = New("RefGate", New("RefLevel"));
            gate.SetActive(false);
            foreach (var form in new[] { "unity.find(\"RefGate\")", "\"RefGate\"", "\"RefLevel/RefGate\"", $"ref(\"{Ref(gate)}\")" })
            {
                var call = Call(tools, "locate", "request", "{target: " + form + "}");
                yield return RqlRuntimeToolTests.Wait(call);
                Assert.AreEqual("found RefLevel/RefGate", Text(call), form);
            }
        }

        [UnityTest]
        public IEnumerator RefTakesALiveObjectAndRefusesADestroyedOne()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs the failed call
            var tools = Tools();
            var hidden = New("RefHidden");
            hidden.hideFlags = HideFlags.HideAndDontSave;
            var kept = New("RefKept");
            Object.DontDestroyOnLoad(kept);
            foreach (var go in new[] { hidden, kept })
            {
                var call = Call(tools, "take", "target", $"ref(\"{Ref(go)}\")");
                yield return RqlRuntimeToolTests.Wait(call);
                Assert.AreEqual("took " + go.name, Text(call));
            }
            var reference = Ref(kept);
            Object.Destroy(kept);
            yield return null;
            var stale = Call(tools, "take", "target", $"ref(\"{reference}\")");
            yield return RqlRuntimeToolTests.Wait(stale);
            StringAssert.Contains("does not resolve to a live object", Text(stale));
        }

        [UnityTest]
        public IEnumerator RefTakesAComponentAndTheEngineChecksItsType()
        {
            LogAssert.ignoreFailingMessages = true; // McpPlugin logs the failed call
            var tools = Tools();
            var lamp = New("RefLamp");
            var light = lamp.AddComponent<Light>();
            light.enabled = false;
            lamp.SetActive(false);
            var reference = Ref(light);
            var call = Call(tools, "light", "target", $"ref(\"{reference}\")");
            yield return RqlRuntimeToolTests.Wait(call);
            Assert.AreEqual("took light RefLamp", Text(call));

            var wrong = Call(tools, "light", "target", $"ref(\"Light#{RqlRuntime.IdOf(lamp)}\")");
            yield return RqlRuntimeToolTests.Wait(wrong);
            StringAssert.Contains("does not resolve to a live object", Text(wrong), "the id of a GameObject given as a Light");
            var right = Call(tools, "take", "target", $"ref(\"{Ref(lamp)}\")");
            yield return RqlRuntimeToolTests.Wait(right);
            Assert.AreEqual("took RefLamp", Text(right), "the same id with its own type");

            Object.DestroyImmediate(light);
            var stale = Call(tools, "light", "target", $"ref(\"{reference}\")");
            yield return RqlRuntimeToolTests.Wait(stale);
            StringAssert.Contains("does not resolve to a live object", Text(stale));
        }

        [Test]
        public void APrefabAssetIsFoundByItsId()
        {
            var prefab = Resources.Load<GameObject>(PrefabName);
            // Not Assert.IsNotNull: in a 6000.6 player the first asset has EntityId index 0, which it takes for null.
            Assert.IsTrue(prefab != null);
            Assert.AreSame(prefab, ById(prefab));
        }

#if !UNITY_EDITOR
        [UnityTest]
        public IEnumerator ADirectLookupFindsWhatASearchFinds()
        {
            var kept = New("RefKept");
            Object.DontDestroyOnLoad(kept);
            _extra = SceneManager.CreateScene("RefExtra");
            var far = New("RefFar");
            SceneManager.MoveGameObjectToScene(far, _extra);
            var hidden = New("RefHidden");
            hidden.hideFlags = HideFlags.HideAndDontSave;
            foreach (var go in new[] { kept, far, hidden, Object.Instantiate(far) })
            {
                _created.Add(go);
                go.AddComponent<Camera>().enabled = false;
                go.AddComponent<Light>();
                go.SetActive(go != hidden);
            }
            yield return null;
            var resolve = RqlRuntime.Engine.ResolveStableRef!;
            var checkedCount = 0;
            foreach (var o in Resources.FindObjectsOfTypeAll<Object>())
            {
                if (o == null) continue;
                Assert.AreSame(o, resolve(o.GetType().Name, RqlRuntime.IdOf(o)), o.GetType().Name + " " + o.name);
                checkedCount++;
            }
            Assert.Greater(checkedCount, 20);
        }

        [Test]
        public void EveryLoadedSceneIsSearchedAndEveryPathBranch()
        {
            // The first root and the first child with the right name are the wrong ones.
            New("Other", New("Deep", New("RefDup")));
            var rightRoot = New("RefDup");
            New("Wrong", New("Deep", rightRoot));
            var leaf = New("Leaf", New("Deep", rightRoot));
            Assert.AreSame(leaf, ByPath("RefDup/Deep/Leaf"));

            _extra = SceneManager.CreateScene("RefExtra");
            var far = New("RefDup");
            SceneManager.MoveGameObjectToScene(far, _extra);
            var farLeaf = New("FarLeaf", far);
            Assert.AreSame(farLeaf, ByPath("RefDup/FarLeaf"));
            Assert.AreSame(farLeaf, ByName("FarLeaf"));
            Assert.AreSame(farLeaf, ById(farLeaf));
            Assert.IsNull(ByPath("RefDup/None"));
        }
#endif

        static string Ref(Object o) => o.GetType().Name + "#" + RqlRuntime.IdOf(o);

        static McpToolManager Tools()
        {
            RqlRuntime.Reset();
            var reflector = new Reflector();
            RunTool Tool(string name, string method) =>
                (RunTool)RunTool.CreateFromStaticMethod(reflector, null, name, typeof(GameObjectRefTestTools).GetMethod(method)!);
            var runners = new ToolRunnerCollection(reflector, null)
            {
                ["locate"] = Tool("locate", nameof(GameObjectRefTestTools.Locate)),
                ["take"] = Tool("take", nameof(GameObjectRefTestTools.Take)),
                ["light"] = Tool("light", nameof(GameObjectRefTestTools.TakeLight)),
            };
            var tools = new McpToolManager(NullLogger<McpToolManager>.Instance, reflector, runners);
            RqlRuntime.Binding.Install(tools, ToolTextEscaping.Minimal);
            return tools;
        }

        static System.Threading.Tasks.Task<ResponseData<ResponseCallTool>> Call(McpToolManager tools, string tool, string name, string value) =>
            tools.RunCallTool(new RequestCallTool(tool, new Dictionary<string, JsonElement> { [name] = JsonSerializer.SerializeToElement(value) }));

        static string Text(System.Threading.Tasks.Task<ResponseData<ResponseCallTool>> call)
        {
            var response = call.Result.Value;
            var text = response == null ? "" : string.Join("\n", response.Content.Select(c => c.Text));
            return text.Length > 0 ? text : response?.GetMessage() ?? call.Result.Message ?? "";
        }
    }
}
