/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System.Collections;
using System.Linq;
using com.IvanMurzak.Unity.MCP.Editor.API;
using com.IvanMurzak.Unity.MCP.Editor.API.TestRunner;
using NUnit.Framework;
using UnityEditor.TestTools.TestRunner.Api;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.FilterMatchData
{
    // Fixtures the filter tests count in Unity's real test tree (they also run, and pass, as ordinary tests).
    public class FilterParamFixture
    {
        [TestCase(1)] [TestCase(2)] public void Method(int x) { }
        [Test] public void Plain() { }
    }
    public class FilterOtherFixture { [Test] public void Plain() { } }
}

namespace com.IvanMurzak.Unity.MCP.Editor.Tests.FilterMatchData.FilterWidget
{
    public class Thing { [Test] public void T() { } }
}

// A fixture in the global namespace: its tests are named "FilterGlobalFixture.Plain", no dot before the class name.
public class FilterGlobalFixture { [Test] public void Plain() { } }

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    /// <summary>
    /// The tests-run filter check counts what Unity runs: each expectation is what com.unity.test-framework executes for
    /// that filter (checked against real runs on 1.1.33, 1.6.0 and Unity 6000.6).
    /// </summary>
    public class TestFilterMatchTests
    {
        const string Ns = "com.IvanMurzak.Unity.MCP.Editor.Tests.FilterMatchData";
        const string Asm = "com.IvanMurzak.Unity.MCP.Editor.Tests";
        const string Param = Ns + ".FilterParamFixture.Method";
        const string Other = Ns + ".FilterOtherFixture.Plain";

        static int Count(ITestAdaptor root, string? asm = null, string? ns = null, string? cls = null, string? method = null, string[]? query = null)
        {
            var filterParams = new TestFilterParameters(asm, ns, cls, method)
            {
                Groups = query == null ? null : new[] { Tool_Tests.CreateTestsRegexPattern(query) }
            };
            return TestFilterMatch.Count(root, Tool_Tests.CreateTestFilter(TestMode.EditMode, filterParams));
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator CountsWhatUnityRuns() => UnityTestTree.EditMode(root =>
        {
            Assert.AreEqual(5, Count(root, ns: Ns), "namespace");
            Assert.AreEqual(5, Count(root, Asm, Ns), "assembly + namespace");
            Assert.AreEqual(1, Count(root, Asm.ToUpperInvariant(), cls: "FilterOtherFixture"), "the assembly name ignores case");
            Assert.AreEqual(0, Count(root, Asm, cls: "Missing"), "fields are ANDed");
            Assert.AreEqual(0, Count(root, cls: "FilterParamFixture", method: Other), "fields are ANDed");
            Assert.AreEqual(5, Count(root, ns: Ns, cls: "Missing"), "namespace and class share groupNames: ORed");
            Assert.AreEqual(2, Count(root, method: Param), "a parameterized method selects its cases");
            Assert.AreEqual(2, Count(root, ns: Ns, method: Param), "a parameterized method selects its cases");
            Assert.AreEqual(0, Count(root, method: Param.ToLowerInvariant()), "test names are case-sensitive");
            Assert.AreEqual(1, Count(root, cls: "FilterWidget"), "the class pattern also matches a namespace segment");
            Assert.AreEqual(1, Count(root, cls: "FilterGlobalFixture"), "a class in the global namespace");
            Assert.AreEqual(1, Count(root, Asm, cls: "FilterGlobalFixture"), "a class in the global namespace, with its assembly");
            Assert.AreEqual(4, Count(root, ns: Ns, method: "!" + Other), "'!' excludes");
            Assert.AreEqual(3, Count(root, query: new[] { Param, Other }), "RQL selection");
            // Unity names the assembly's node after its file; test-framework 1.9 (Unity 7) drops the ".dll", and the pattern
            // "<namespace>." then leaves out the fixture in the global namespace.
            var namedByFile = root.Children.Any(node => node.Name == Asm + ".dll");
            Assert.AreEqual(Count(root, Asm) - (namedByFile ? 0 : 1), Count(root, Asm, Asm), "a namespace pattern also matches the assembly's file name");
        });

        [Test]
        public void EmptyRun_IsAnError()
        {
            static TestSummaryData Summary(int passed, int failed, int skipped)
                => new TestSummaryData { PassedTests = passed, FailedTests = failed, SkippedTests = skipped, TotalTests = passed + failed + skipped };
            var none = new TestResultData[0];
            const string selection = "EditMode tests, class 'Nope'";

            var empty = TestResultCollector.EmptyRunError(Summary(0, 0, 0), TestStatus.Passed, selection, none);
            StringAssert.StartsWith(Tool_Tests.NoTestsRanPrefix, empty);
            StringAssert.Contains(selection, empty, "the answer echoes the filter");
            Assert.IsNotNull(TestResultCollector.EmptyRunError(Summary(0, 0, 0), TestStatus.Skipped, selection, none));
            Assert.IsNull(TestResultCollector.EmptyRunError(Summary(0, 0, 0), TestStatus.Failed, selection, none), "a failed run keeps its own answer");
            Assert.IsNull(TestResultCollector.EmptyRunError(Summary(1, 0, 3), TestStatus.Passed, selection, none));
            Assert.IsNull(TestResultCollector.EmptyRunError(Summary(0, 1, 0), TestStatus.Failed, selection, none));

            var skipped = new[] { new TestResultData { Name = "Ns.Fixture.Ignored", Status = TestResultStatus.Skipped, Message = "not ready" } };
            var allSkipped = TestResultCollector.EmptyRunError(Summary(0, 0, 1), TestStatus.Skipped, selection, skipped);
            StringAssert.StartsWith(Tool_Tests.NoTestsRanPrefix, allSkipped, "a run whose every test was skipped verified nothing");
            StringAssert.Contains("Ns.Fixture.Ignored: not ready", allSkipped);
        }

        [Test]
        public void DescribeSelection_EchoesTheFilters()
        {
            Assert.AreEqual("all PlayMode tests", Tool_Tests.DescribeSelection(TestMode.PlayMode, new TestFilterParameters()));
            Assert.AreEqual("EditMode tests, assembly 'A', method 'Ns.F.T'",
                Tool_Tests.DescribeSelection(TestMode.EditMode, new TestFilterParameters(testAssembly: "A", testMethod: "Ns.F.T")));
        }
    }
}
