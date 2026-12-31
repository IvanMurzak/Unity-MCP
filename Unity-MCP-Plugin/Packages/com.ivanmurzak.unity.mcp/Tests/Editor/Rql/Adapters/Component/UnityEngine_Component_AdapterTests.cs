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
using com.IvanMurzak.Unity.MCP.TestFiles;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.Rql.Adapters
{
    public class UnityEngine_Component_AdapterTests : AdapterTestBase
    {
        [Test]
        public void BackPointersAreReadable()
        {
            new GameObject("Owner", typeof(Light));
            Assert.AreEqual("Owner", Cell(Q("objects | get components | where $ is Light | select gameObject.name")));
            Assert.AreEqual("Owner", Cell(Q("objects | get components | where $ is Light | select transform.gameObject.name")));
        }

        [Test]
        public void DestroyRemovesTheComponentUndoably()
        {
            var go = new GameObject("Owner", typeof(Light));
            AssertOk(M("objects | get components | where $ is Light | call Destroy()"));
            Assert.IsNull(go.GetComponent<Light>());
            Undo.PerformUndo();
            Assert.IsNotNull(go.GetComponent<Light>());
        }

        [Test]
        public void AGameObjectStandsForItsComponentInComponentFields()
        {
            var holder = new GameObject("Holder").AddComponent<RqlTestBehaviour>();
            var lamp = new GameObject("Lamp", typeof(Light));
            var lampRef = Cell(Q("objects | where name == \"Lamp\" | select $ref"));
            AssertOk(M($"objects | get components | where $ is RqlTestBehaviour | set lamp = ref(\"{lampRef}\"), anchor = ref(\"{lampRef}\")"));
            Assert.AreSame(lamp.GetComponent<Light>(), holder.lamp);
            Assert.AreSame(lamp.transform, holder.anchor);
        }

        [Test]
        public void AGameObjectWithoutTheComponentIsRejected()
        {
            var holder = new GameObject("Holder").AddComponent<RqlTestBehaviour>();
            new GameObject("Empty");
            var emptyRef = Cell(Q("objects | where name == \"Empty\" | select $ref"));
            AssertFails(M($"objects | get components | where $ is RqlTestBehaviour | set lamp = ref(\"{emptyRef}\")"), "coercion-failed", "has no Light");
            Assert.IsNull(holder.lamp);
        }

        [Test]
        public void DestroyFailsWhenUnityKeepsTheComponent()
        {
            LogAssert.ignoreFailingMessages = true; // Unity logs why it refused
            var go = new GameObject("Owner", typeof(Rigidbody), typeof(FixedJoint));
            AssertFails(M("objects | get components | where $ is Transform | call Destroy()"), "invalid-value", "cannot be removed");
            // FixedJoint requires the Rigidbody: Unity keeps it and only logs.
            AssertFails(M("objects | get components | where $ is Rigidbody | call Destroy()"), "invalid-value", "FixedJoint on 'Owner' requires Rigidbody");
            Assert.IsNotNull(go.GetComponent<Rigidbody>());
            AssertOk(M("objects | get components | where $ is FixedJoint | call Destroy()"));
            AssertOk(M("objects | get components | where $ is Rigidbody | call Destroy()"));
            Assert.IsNull(go.GetComponent<Rigidbody>());
        }

        // The batch check (RqlUnity.ValidateBatch, every engine query) decides a required component's removal for the whole call: removing it together with
        // the components that require it works in either target order, on dry runs and real runs alike.
        [Test]
        public void ARequiredComponentGoesTogetherWithItsDependentsInOneCall()
        {
            LogAssert.ignoreFailingMessages = true;
            var go = new GameObject("Door", typeof(Rigidbody), typeof(HingeJoint));
            const string Both = "objects | get components | where $ is Rigidbody or $ is HingeJoint";

            AssertFails(RqlUnity.Mutate("objects | get components | where $ is Rigidbody | call Destroy()"), "invalid-value", "HingeJoint on 'Door' requires Rigidbody");
            AssertFails(RqlUnity.Mutate("objects | get components | where $ is Rigidbody | call Destroy()", dryRun: true), "invalid-value", "requires Rigidbody");
            Assert.IsNotNull(go.GetComponent<Rigidbody>());

            var dry = RqlUnity.Mutate(Both + " | call Destroy()", dryRun: true);
            AssertOk(dry);
            Assert.IsNotNull(go.GetComponent<HingeJoint>());

            // The Rigidbody comes first in the component list: its call removes the HingeJoint before itself.
            AssertOk(RqlUnity.Mutate(Both + " | call Destroy()"));
            Assert.IsNull(go.GetComponent<HingeJoint>());
            Assert.IsNull(go.GetComponent<Rigidbody>());
            Undo.PerformUndo(); // one step restores both
            Assert.IsNotNull(go.GetComponent<HingeJoint>());
            Assert.IsNotNull(go.GetComponent<Rigidbody>());
        }

        [Test]
        public void ADependentLeftOutOfTheCallStillBlocksTheRemoval()
        {
            LogAssert.ignoreFailingMessages = true;
            var door = new GameObject("Door", typeof(Rigidbody), typeof(HingeJoint));
            var gate = new GameObject("Gate", typeof(Rigidbody), typeof(HingeJoint));
            // Door's pair is complete, Gate's Rigidbody is targeted without its HingeJoint: nothing is removed.
            var r = RqlUnity.Mutate("objects | get components | where ($ is Rigidbody) or ($ is HingeJoint and gameObject.name == \"Door\") | call Destroy()");
            AssertFails(r, "invalid-value", "HingeJoint on 'Gate' requires Rigidbody");
            StringAssert.Contains("nothing was changed", Table(r));
            Assert.IsNotNull(door.GetComponent<Rigidbody>());
            Assert.IsNotNull(door.GetComponent<HingeJoint>());
            Assert.IsNotNull(gate.GetComponent<Rigidbody>());
        }

        // name and tag written through a component are its GameObject's: the GameObject's checks apply.
        [Test]
        public void NameAndTagThroughAComponentAreChecked()
        {
            var go = new GameObject("Lamp", typeof(Light));
            AssertFails(M("objects | get components | where $ is Light | set tag = \"NoSuchTag\""), "invalid-value", "not defined");
            AssertFails(M("objects | get components | where $ is Light | set name = \"\""), "invalid-value", "cannot be empty");
            Assert.AreEqual("Untagged", go.tag);
            Assert.AreEqual("Lamp", go.name);
            AssertOk(M("objects | get components | where $ is Light | set name = \"Bulb\""));
            Assert.AreEqual("Bulb", go.name);
        }

        // The engine returns a copy of the array: the element write is assigned back.
        [Test]
        public void AnElementOfAnEngineArrayIsAssignedBack()
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            AssertOk(M("objects | get components | where $ is Camera | set layerCullDistances[3] = 25"));
            Assert.AreEqual(25f, camera.layerCullDistances[3]);
        }

        [Test]
        public void AWriteThroughAnEngineArrayIsUndoneOnTheObjectItChanges()
        {
            var sphere = new GameObject("Sphere").AddComponent<SphereCollider>();
            new GameObject("Cloth").AddComponent<Cloth>().sphereColliders = new[] { new ClothSphereColliderPair(sphere) };
            Undo.IncrementCurrentGroup();
            AssertOk(M("objects | get components | where $ is Cloth | set sphereColliders[0].first.radius = 2"));
            Assert.AreEqual(2f, sphere.radius);
            Undo.PerformUndo();
            Assert.AreEqual(0.5f, sphere.radius);
        }

        private static string Ref(string name, string component) =>
            Cell(Q($"objects | where name == \"{name}\" | get components | where $ is {component} | select $ref"));

        [Test]
        public void ABoneIsSetInTheArray()
        {
            var bones = new[] { "A", "B", "C", "D" }.Select(n => new GameObject(n).transform).ToArray();
            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            skin.bones = bones.Take(3).ToArray();
            Undo.IncrementCurrentGroup();
            AssertOk(RqlUnity.Mutate($"objects | get components | where $ is SkinnedMeshRenderer | set bones[2] = ref(\"{Ref("D", "Transform")}\")"));
            CollectionAssert.AreEqual(new[] { bones[0], bones[1], bones[3] }, skin.bones);
            Undo.PerformUndo();
            CollectionAssert.AreEqual(bones.Take(3), skin.bones);
        }

        // The bone owns the change: Undo restores it, and the renderer is not written.
        [Test]
        public void AChangeInsideABoneIsTheBonesOwn()
        {
            var bone = new GameObject("Bone").transform;
            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            skin.bones = new[] { bone };
            EditorUtility.ClearDirty(skin);
            Undo.IncrementCurrentGroup();
            AssertOk(RqlUnity.Mutate("objects | get components | where $ is SkinnedMeshRenderer | set bones[0].localPosition.x = 4"));
            Assert.AreEqual(4f, bone.localPosition.x);
            Assert.IsFalse(EditorUtility.IsDirty(skin), "the array was assigned");
            Undo.PerformUndo();
            Assert.AreEqual(0f, bone.localPosition.x);
        }

        [Test]
        public void AColliderOfAClothIsSetInTheArray()
        {
            var first = new GameObject("First").AddComponent<CapsuleCollider>();
            var second = new GameObject("Second").AddComponent<CapsuleCollider>();
            var ball = new GameObject("Ball").AddComponent<SphereCollider>();
            var cloth = new GameObject("Cloth").AddComponent<Cloth>();
            cloth.capsuleColliders = new[] { first };
            cloth.sphereColliders = new[] { new ClothSphereColliderPair() };
            AssertOk(M($"objects | get components | where $ is Cloth | set capsuleColliders[0] = ref(\"{Ref("Second", "CapsuleCollider")}\"), "
                + $"sphereColliders[0].second = ref(\"{Ref("Ball", "SphereCollider")}\")"));
            CollectionAssert.AreEqual(new[] { second }, cloth.capsuleColliders);
            Assert.AreSame(ball, cloth.sphereColliders[0].second);
        }

        private static void AssertRefused(string set, string member, string? hint)
        {
            foreach (var dryRun in new[] { true, false })
            {
                var r = M("objects | get components | " + set, dryRun);
                AssertFails(r, "readonly-member", $"'{member}' returns a new object each time it is read");
                if (hint == null) Assert.IsNull(r.Diagnostics[0].Hint);
                else StringAssert.StartsWith(hint, r.Diagnostics[0].Hint);
            }
        }

        [Test]
        public void AnElementOfAGetOnlyArrayIsRefused()
        {
            var texture = new Texture2D(4, 4);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
            new GameObject("Sprite").AddComponent<SpriteRenderer>().sprite = sprite;
            var before = sprite.vertices;
            AssertRefused("where $ is SpriteRenderer | set sprite.vertices[0].x = 5", "vertices", hint: null);
            CollectionAssert.AreEqual(before, sprite.vertices);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }

        // Assigning Mesh.triangles merges the submeshes, PolygonCollider2D.points removes all paths but the first.
        [Test]
        public void AWriteOfAnElementNeverDropsOtherData()
        {
            var mesh = new Mesh { vertices = new Vector3[4], subMeshCount = 2 };
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            mesh.SetTriangles(new[] { 1, 2, 3 }, 1);
            new GameObject("Mesh").AddComponent<MeshFilter>().sharedMesh = mesh;
            AssertRefused("where $ is MeshFilter | set sharedMesh.triangles[0] = 2", "triangles", "set the whole value: set sharedMesh.triangles = …");
            Assert.AreEqual(2, mesh.subMeshCount);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 1, 2, 3 }, mesh.triangles);
            Object.DestroyImmediate(mesh);

            var polygon = new GameObject("Polygon").AddComponent<PolygonCollider2D>();
            polygon.pathCount = 2;
            polygon.SetPath(0, new[] { Vector2.zero, Vector2.up, Vector2.right });
            polygon.SetPath(1, new[] { Vector2.zero, Vector2.down, Vector2.left });
            AssertRefused("where $ is PolygonCollider2D | set points[0].x = 0.5", "points", "set the whole value: set points = …");
            Assert.AreEqual(2, polygon.pathCount);
            Assert.AreEqual(Vector2.zero, polygon.points[0]);
        }

        // What the advice to set such an array whole costs.
        [Test]
        public void TheSchemaSaysWhatSettingAnArrayWholeDrops()
        {
            StringAssert.Contains("merges the submeshes", Schema("Mesh"));
            StringAssert.Contains("removes the other paths", Schema("PolygonCollider2D"));
        }
    }
}
