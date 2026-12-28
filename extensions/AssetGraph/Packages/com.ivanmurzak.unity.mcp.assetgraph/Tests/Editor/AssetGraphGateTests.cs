/*
┌──────────────────────────────────────────────────────────────────┐
│  AI Asset Graph — EditMode tests.                                │
│  Repository: GitHub (https://github.com/rotprods/gamedev-assetgraph)
│  Licensed under the MIT License.                          │
│  Run: Unity > Window > General > Test Runner > EditMode.         │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using com.IvanMurzak.Unity.MCP.AssetGraph.Editor;
using com.IvanMurzak.Unity.MCP.AssetGraph.Runtime;

namespace com.IvanMurzak.Unity.MCP.AssetGraph.Tests
{
    /// <summary>
    /// The Python suite (assetgraph/tests/test_unity_plan.py) is the specification;
    /// these tests hold the C# mirror to the same verdicts and the same plan.
    /// </summary>
    public sealed class AssetGraphGateTests
    {
        static AssetGraphCatalog.Entry MeasuredCar()
        {
            foreach (var entry in AssetGraphCatalog.All)
            {
                if (entry.Family == "vehicle-hero" && entry.TriCount.HasValue &&
                    entry.TriCount.Value >= 50000 && entry.TriCount.Value <= 290000)
                    return entry;
            }
            Assert.Ignore("no measured vehicle-hero entry in the catalogue");
            return default;
        }

        static AssetGraphCatalog.Entry UnmeasuredModel()
        {
            foreach (var entry in AssetGraphCatalog.All)
                if (!entry.TriCount.HasValue && entry.Type == "model") return entry;
            Assert.Ignore("no unmeasured model in the catalogue");
            return default;
        }

        static AssetGraphCatalog.Entry Hdri()
        {
            foreach (var entry in AssetGraphCatalog.All)
                if (entry.Type == "hdr") return entry;
            Assert.Ignore("no hdri in the catalogue");
            return default;
        }

        [SetUp]
        public void BeforeEach() => Tool_AssetGraph.Gateway = new UnityAssetGraphGateway();

        [Test]
        public void Catalogue_Ships_114_Verified_Entries()
        {
            Assert.AreEqual(114, AssetGraphCatalog.All.Length);
            CollectionAssert.AllItemsAreUnique(AssetGraphCatalog.All.Select(e => e.Id).ToArray());
            Assert.That(AssetGraphCatalog.All.All(e => e.Access == "free"));
        }

        [Test]
        public void Gate_Passes_A_Measured_Car_Under_Budget()
        {
            var result = AssetGraphGate.Evaluate(MeasuredCar(), 300000, "game");
            Assert.AreEqual(AssetGraphGate.Pass, result.Verdict);
            Assert.That(result.Constraints.Any(c => c.Constraint == "format" && c.Status == AssetGraphGate.Pass));
        }

        [Test]
        public void Gate_Is_Incomplete_Without_A_Budget()
        {
            var result = AssetGraphGate.Evaluate(MeasuredCar(), null, "game");
            Assert.AreEqual(AssetGraphGate.Incomplete, result.Verdict);
            Assert.AreEqual(0, result.Evaluated);
        }

        [Test]
        public void Gate_Marks_Unmeasured_Instead_Of_Passing()
        {
            var result = AssetGraphGate.Evaluate(UnmeasuredModel(), 50000, "game");
            var poly = result.Constraints.First(c => c.Constraint == "poly_budget");
            Assert.AreEqual(AssetGraphGate.Unmeasured, poly.Status);
            Assert.IsNull(poly.Measured);
            Assert.AreEqual(AssetGraphGate.Unmeasured, result.Verdict);
        }

        [Test]
        public void Gate_Blocks_A_Royalty_Free_Asset_Pack()
        {
            var entry = MeasuredCar();
            if (entry.Redistributable) Assert.Ignore("this car is CC0");
            var result = AssetGraphGate.Evaluate(entry, 300000, "asset_pack");
            Assert.AreEqual(AssetGraphGate.Block, result.Verdict);
        }

        [Test]
        public void Gate_Passes_An_Hdri_Format()
        {
            var result = AssetGraphGate.Evaluate(Hdri(), null, "game");
            var format = result.Constraints.First(c => c.Constraint == "format");
            Assert.AreEqual(AssetGraphGate.Pass, format.Status);
            Assert.That(format.Note, Does.Not.Contain("Blender"));
        }

        [Test]
        public void Gate_Reports_Block_Before_Incomplete()
        {
            // a blocker must not hide behind an absent budget
            var entry = MeasuredCar();
            if (entry.Redistributable) Assert.Ignore("this car is CC0");
            var result = AssetGraphGate.Evaluate(entry, null, "asset_pack");
            Assert.AreEqual(AssetGraphGate.Block, result.Verdict);
        }

        [Test]
        public void Plan_Targets_The_Family_Folder_With_Four_Steps()
        {
            var entry = MeasuredCar();
            var plan = AssetGraphGate.Plan(entry, "Assets/Art/Proto", 300000, "game");
            Assert.That(plan.TargetPath, Does.StartWith("Assets/Art/Proto/vehicle-hero/"));
            Assert.AreEqual(4, plan.Steps.Count);
            Assert.AreEqual(1, plan.Steps[0].Order);
            Assert.IsTrue(plan.Importable);
        }

        [Test]
        public void Plan_Rejects_A_Folder_Outside_Assets()
        {
            var entry = MeasuredCar();
            Assert.Throws<ArgumentException>(() => AssetGraphGate.Plan(entry, "../Secrets", null, "game"));
            Assert.Throws<ArgumentException>(() => AssetGraphGate.Plan(entry, "Assets/../Secrets", null, "game"));
            Assert.Throws<ArgumentException>(() => AssetGraphGate.Plan(entry, "/etc", null, "game"));
        }

        [Test]
        public void Verify_Warns_Over_Budget_And_Is_Unmeasured_Without_Numbers()
        {
            var heavy = AssetGraphGate.Verify(new AssetGraphMeasured
            {
                Tris = 400000, Textures = new[] { new[] { 8192, 4096 } }
            }, 150000, 2048);
            Assert.AreEqual(AssetGraphGate.Warn, heavy.Verdict);

            var unknown = AssetGraphGate.Verify(new AssetGraphMeasured
            {
                Tris = null, Textures = new int[0][]
            }, 150000, 2048);
            Assert.AreEqual(AssetGraphGate.Unmeasured, unknown.Verdict);

            var nothing = AssetGraphGate.Verify(new AssetGraphMeasured { Tris = 10 }, null, null);
            Assert.AreEqual(AssetGraphGate.Incomplete, nothing.Verdict);
        }

        [Test]
        public void Candidates_Filter_By_Family_And_Limit()
        {
            var gateway = new UnityAssetGraphGateway();
            var found = gateway.Candidates(new AssetGraphQuery { Family = "weapon-firearm", Limit = 3 });
            Assert.LessOrEqual(found.Length, 3);
            Assert.IsTrue(found.All(c => c.Family == "weapon-firearm"));
            Assert.IsTrue(found.All(c => !string.IsNullOrEmpty(c.Why)));
        }

        [Test]
        public void Import_Without_A_Source_File_Asks_For_A_Download()
        {
            var gateway = new UnityAssetGraphGateway();
            var plan = gateway.Plan(MeasuredCar().Id, null, null, "game");
            var outcome = gateway.Import(plan, "/does/not/exist.glb");
            Assert.AreEqual("needs-download", outcome.Status);
            Assert.That(outcome.Message, Does.Contain("never transfers"));
        }

        [Test]
        public void Plan_Import_Tool_Refuses_An_Empty_Id()
        {
            var tool = new Tool_AssetGraph();
            Assert.Throws<ArgumentException>(() => tool.PlanImport("").GetAwaiter().GetResult());
            Assert.Throws<ArgumentException>(() => tool.PlanImport(MeasuredCar().Id, null, null,
                "ship-it").GetAwaiter().GetResult());
        }
    }
}
