/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
│  See the LICENSE file in the project root for more information.  │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using com.IvanMurzak.McpPlugin.Common.Model;
using com.IvanMurzak.Unity.MCP.Editor.Utils;
using NUnit.Framework;
using UnityEditor;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    /// <summary>
    /// <c>package-add</c> and <c>package-remove</c> answer each call exactly once and truthfully (DEV-1078). A domain reload
    /// is a second <see cref="PackageOperations"/> over the same SessionState key.
    /// </summary>
    [TestFixture]
    public class PackageOperationsTests
    {
        const string StoreKey = "MCP_PackageOperations_Tests";
        const string Id = "com.test.package";

        /// <summary>What outlives a domain reload: Package Manager, the project and the MCP client.</summary>
        sealed class World
        {
            public readonly Dictionary<string, string> Installed = new();
            public readonly List<string> Started = new();
            /// <summary>By serialized request: null for success, else the error. No entry while it runs.</summary>
            public readonly Dictionary<string, string?> Results = new();
            public readonly List<(string id, ResponseCallTool response)> Answers = new();
            public bool Quiet = true, Connected = true, Playing;
            public string? StartException, CompilationErrors;

            public (string id, ResponseCallTool response) Single => Answers.Single();
        }

        sealed class Domain : PackageOperations
        {
            readonly World _world;

            public Domain(World world) : base(StoreKey) => _world = world;

            protected override string Start(Operation operation)
            {
                if (_world.StartException != null)
                    throw new InvalidOperationException(_world.StartException);
                _world.Started.Add($"{operation.type} {operation.package}");
                return $"{operation.type} {operation.package}";
            }

            protected override bool TryGetResult(Operation operation, out string name, out string version, out string? error)
            {
                name = operation.package;
                version = operation.type == Add ? "1.0.0" : string.Empty;
                return _world.Results.TryGetValue(operation.request, out error);
            }

            protected override InstalledPackage? FindInstalled(string name)
                => _world.Installed.TryGetValue(name, out var version) ? new InstalledPackage(name, "Test Package", version) : (InstalledPackage?)null;

            protected override bool IsQuiet() => _world.Quiet;
            protected override bool IsConnected => _world.Connected;
            protected override bool IsPlaying => _world.Playing;
            protected override string? CompilationErrors => _world.CompilationErrors;
            protected override void Answer(string requestId, ResponseCallTool response) => _world.Answers.Add((requestId, response));
        }

        World _world = new();

        [SetUp]
        public void SetUp()
        {
            SessionState.EraseString(StoreKey);
            _world = new World();
        }

        [TearDown]
        public void TearDown() => SessionState.EraseString(StoreKey);

        static PackageOperations.Operation Operation(string type, string requestId = "request", string package = Id)
            => new() { requestId = requestId, type = type, package = package };

        Domain Enqueue(params PackageOperations.Operation[] operations)
        {
            var domain = new Domain(_world);
            foreach (var operation in operations)
                domain.Enqueue(operation);
            return domain;
        }

        static void Updates(PackageOperations domain, int count = 5)
        {
            for (var i = 0; i < count; i++)
                domain.Update();
        }

        void AssertAnswer(ResponseStatus status, string text, string requestId = "request")
        {
            var answer = _world.Answers.Single(answer => answer.id == requestId).response;
            Assert.AreEqual(status, answer.Status, answer.GetMessage());
            Assert.AreEqual(requestId, answer.RequestID);
            StringAssert.Contains(text, answer.GetMessage());
        }

        void AssertNothingStored() => Assert.IsEmpty(SessionState.GetString(StoreKey, string.Empty));

        [Test]
        public void Add_WithoutReload_AnswersOnceWhenQuiet()
        {
            var domain = Enqueue(Operation(PackageOperations.Add));
            Updates(domain);
            Assert.AreEqual(new[] { "add " + Id }, _world.Started);
            Assert.IsEmpty(_world.Answers, "the request still runs");

            _world.Quiet = false;
            _world.Installed[Id] = "1.0.0";
            _world.Results["add " + Id] = null;
            Updates(domain);
            Assert.IsEmpty(_world.Answers, "a compilation or reload can still come");

            _world.Quiet = true;
            Updates(domain);
            AssertAnswer(ResponseStatus.Success, "[Success] Package add completed: Test Package v1.0.0.");
            AssertNothingStored();
        }

        [Test]
        public void ReloadAtAnyStep_AnswersOnceAndStartsOnce([Values(0, 1, 2)] int updatesBeforeReload)
        {
            _world.Quiet = false;
            var before = Enqueue(Operation(PackageOperations.Add));
            Updates(before, updatesBeforeReload);
            _world.Installed[Id] = "1.0.0";
            _world.Results["add " + Id] = null;
            if (updatesBeforeReload == 2)
                before.Update();

            _world.Quiet = true;
            Updates(new Domain(_world));

            Assert.AreEqual(1, _world.Started.Count);
            AssertAnswer(ResponseStatus.Success, "v1.0.0");
            AssertNothingStored();
        }

        [Test]
        public void Request_ThatFailsAfterReload_AnswersError()
        {
            Updates(Enqueue(Operation(PackageOperations.Add)));
            _world.Results["add " + Id] = "cannot be found";
            _world.Quiet = false;

            Updates(new Domain(_world));

            AssertAnswer(ResponseStatus.Error, "cannot be found");
            AssertNothingStored();
        }

        [Test]
        public void Add_ReportedAsDoneButNotInstalled_AnswersError()
        {
            _world.Results["add " + Id] = null;
            Updates(Enqueue(Operation(PackageOperations.Add)));
            AssertAnswer(ResponseStatus.Error, "not installed");
        }

        [Test]
        public void Add_AnotherVersionInstalled_AnswersError()
        {
            _world.Installed[Id] = "2.0.0";
            _world.Results["add " + Id] = null;
            Updates(Enqueue(Operation(PackageOperations.Add)));
            AssertAnswer(ResponseStatus.Error, "v2.0.0 is installed");
        }

        [Test]
        public void Remove_Gone_AnswersSuccess()
        {
            _world.Installed[Id] = "1.0.0";
            var domain = Enqueue(Operation(PackageOperations.Remove));
            Updates(domain);
            _world.Installed.Clear();
            _world.Results["remove " + Id] = null;
            Updates(domain);
            AssertAnswer(ResponseStatus.Success, "[Success] Package remove completed: " + Id);
        }

        [Test]
        public void Remove_StillInstalled_AnswersError()
        {
            _world.Installed[Id] = "1.0.0";
            _world.Results["remove " + Id] = null;
            Updates(Enqueue(Operation(PackageOperations.Remove)));
            AssertAnswer(ResponseStatus.Error, "still installed");
        }

        [TestCase(PackageOperations.Add, "0.9.0")]
        [TestCase(PackageOperations.Remove, "1.0.0")]
        public void InPlayMode_AnswersThatTheChangeIsAppliedLater(string type, string installed)
        {
            _world.Playing = true;
            _world.Installed[Id] = installed;
            _world.Results[$"{type} {Id}"] = null;
            Updates(Enqueue(Operation(type)));
            AssertAnswer(ResponseStatus.Success, "when play mode ends");
        }

        [Test]
        public void Remove_NotInstalled_AnswersErrorWithoutRequest()
        {
            Updates(Enqueue(Operation(PackageOperations.Remove)));
            Assert.IsEmpty(_world.Started);
            AssertAnswer(ResponseStatus.Error, "not found in the project");
            AssertNothingStored();
        }

        [Test]
        public void Start_Throws_AnswersErrorAndClears()
        {
            _world.StartException = "refused";
            Updates(Enqueue(Operation(PackageOperations.Add)));
            AssertAnswer(ResponseStatus.Error, "refused");
            AssertNothingStored();
        }

        [Test]
        public void TwoOperations_RunOneByOne_AndAreBothAnswered_AcrossReload()
        {
            const string other = "com.test.other";
            var domain = Enqueue(Operation(PackageOperations.Add, "first"), Operation(PackageOperations.Add, "second", other));
            Updates(domain);
            Assert.AreEqual(new[] { "add " + Id }, _world.Started, "one at a time");

            _world.Installed[Id] = "1.0.0";
            _world.Results["add " + Id] = null;
            Updates(domain);
            Assert.AreEqual(new[] { "add " + Id, "add " + other }, _world.Started);
            AssertAnswer(ResponseStatus.Success, "v1.0.0", "first");

            _world.Results["add " + other] = "refused";
            Updates(new Domain(_world));

            Assert.AreEqual(2, _world.Started.Count);
            Assert.AreEqual(2, _world.Answers.Count);
            AssertAnswer(ResponseStatus.Error, "refused", "second");
            AssertNothingStored();
        }

        [Test]
        public void AddThenRemove_OfOnePackage_AddIsAnsweredBeforeTheRemoveStarts()
        {
            var domain = Enqueue(Operation(PackageOperations.Add, "first"), Operation(PackageOperations.Remove, "second"));
            _world.Quiet = false;
            Updates(domain);
            _world.Installed[Id] = "1.0.0";
            _world.Results["add " + Id] = null;
            Updates(domain);
            Assert.AreEqual(new[] { "add " + Id }, _world.Started);

            _world.Quiet = true;
            Updates(domain);
            AssertAnswer(ResponseStatus.Success, "v1.0.0", "first");
            _world.Installed.Clear();
            _world.Results["remove " + Id] = null;
            Updates(domain);
            AssertAnswer(ResponseStatus.Success, "remove completed", "second");
        }

        [Test]
        public void Remove_InPlayMode_AsksPackageManagerAboutAnUnknownPackage()
        {
            _world.Playing = true;
            _world.Results["remove " + Id] = null;
            Updates(Enqueue(Operation(PackageOperations.Remove)));
            Assert.AreEqual(new[] { "remove " + Id }, _world.Started);
            AssertAnswer(ResponseStatus.Success, "remove completed");
        }

        [Test]
        public void Disconnected_KeepsTheAnswerAcrossReload()
        {
            _world.Installed[Id] = "1.0.0";
            _world.Results["add " + Id] = null;
            _world.Connected = false;
            Updates(Enqueue(Operation(PackageOperations.Add)));
            Assert.IsEmpty(_world.Answers);

            _world.Connected = true;
            Updates(new Domain(_world));
            AssertAnswer(ResponseStatus.Success, "v1.0.0");
        }

        [Test]
        public void CompilationErrors_AreReported()
        {
            _world.Installed[Id] = "1.0.0";
            _world.Results["add " + Id] = null;
            _world.CompilationErrors = "error CS0000";
            Updates(Enqueue(Operation(PackageOperations.Add)));
            AssertAnswer(ResponseStatus.Success, "error CS0000");
        }

        [Test]
        public void QuietTimer_CountsOnlyQuietTime()
        {
            var timer = new EditorQuietTimer();
            Assert.IsFalse(timer.Update(false, false, false, 0));
            Assert.IsFalse(timer.Update(false, false, false, 60), "a long update was busy");
            Assert.IsFalse(timer.Update(false, false, false, 60.25));
            Assert.IsFalse(timer.Update(false, false, false, 60.5));
            Assert.IsTrue(timer.Update(false, false, false, 60.75));

            Assert.IsFalse(timer.Update(true, false, false, 61), "compiling");
            Assert.IsFalse(timer.Update(false, false, false, 61.25), "starts over");
            Assert.IsFalse(timer.Update(false, true, false, 61.5), "refreshing assets");
        }

        [Test]
        public void QuietTimer_StartsOverWhenPlayModeEnds()
        {
            var timer = new EditorQuietTimer();
            var now = 0.0;
            while (!timer.Update(false, false, true, now))
                now += EditorQuietTimer.MaxUpdateSeconds;
            Assert.IsFalse(timer.Update(false, false, false, now + EditorQuietTimer.MaxUpdateSeconds));
        }

        [Test]
        public void QuietTimer_InPlayMode_DoesNotWaitForeverForACompilation()
        {
            var timer = new EditorQuietTimer();
            for (var now = 0.0; now < EditorQuietTimer.PlayModeCompilationSeconds; now += EditorQuietTimer.MaxUpdateSeconds)
                Assert.IsFalse(timer.Update(true, false, true, now));
            Assert.IsTrue(timer.Update(true, false, true, EditorQuietTimer.PlayModeCompilationSeconds));
        }
    }
}
