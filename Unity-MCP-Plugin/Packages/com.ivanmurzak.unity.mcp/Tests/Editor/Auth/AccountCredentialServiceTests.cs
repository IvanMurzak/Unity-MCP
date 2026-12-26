/*
┌──────────────────────────────────────────────────────────────────┐
│  Author: Ivan Murzak (https://github.com/IvanMurzak)             │
│  Repository: GitHub (https://github.com/IvanMurzak/Unity-MCP)    │
│  Copyright (c) 2025 Ivan Murzak                                  │
│  Licensed under the Apache License, Version 2.0.                 │
└──────────────────────────────────────────────────────────────────┘
*/

#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.McpPlugin.AgentConfig;
using com.IvanMurzak.Unity.MCP.Editor.Services;
using NUnit.Framework;

namespace com.IvanMurzak.Unity.MCP.Editor.Tests
{
    /// <summary>
    /// The service follows a sign-in or an account change made while the editor is open (DEV-850): the on-401
    /// coordinator, the presented token and <see cref="AccountCredentialService.SignInChanged"/>. Runs over a
    /// temporary store, a fake connection and a fake token endpoint.
    /// </summary>
    public class AccountCredentialServiceTests
    {
        const string OtherServer = "https://other-server.example";

        static string ThisServer => UnityMcpPlugin.UnityConnectionConfig.CloudServerBaseUrl;

        string _dir = null!;
        CredentialWiringTestKit.CapturingHandler _tokenEndpoint = null!;
        CredentialWiringTestKit.FakeConnection _connection = null!;
        int _changes;
        Func<Task<string?>> _credentialProvider = null!;
        ConnectionMode _connectionMode;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "agd-account-service-tests-" + Guid.NewGuid().ToString("N"));
            _tokenEndpoint = new CredentialWiringTestKit.CapturingHandler(CredentialWiringTestKit.TokenJson("refreshed", "rt-refreshed"));
            _connection = new CredentialWiringTestKit.FakeConnection();
            _changes = 0;

            // A live connection of this editor must not take the test account for a switch: while its credential
            // callback fails, it stays as it is.
            AccountCredentialService.Initialize();
            _credentialProvider = UnityMcpPlugin.UnityConnectionConfig.CloudCredentialProvider!;
            UnityMcpPlugin.UnityConnectionConfig.CloudCredentialProvider = () => throw new InvalidOperationException("a test runs");
            _connectionMode = UnityMcpPluginEditor.ConnectionMode;
            UnityMcpPluginEditor.ConnectionMode = ConnectionMode.Cloud;

            AccountCredentialService.Detach();
            AccountCredentialService.ProviderFactoryForTests = () => new PluginCredentialProvider(
                NewStore(),
                AccountCredentialService.CreateRefresher(ThisServer, new HttpClient(_tokenEndpoint)),
                storeWatchPeriod: TimeSpan.FromMilliseconds(30));
            AccountCredentialService.Reload();
            AccountCredentialService.SignInChanged += OnSignInChanged;
        }

        [TearDown]
        public void TearDown()
        {
            AccountCredentialService.SignInChanged -= OnSignInChanged;
            AccountCredentialService.Detach();
            AccountCredentialService.ProviderFactoryForTests = null;
            UnityMcpPluginEditor.ConnectionMode = _connectionMode;
            AccountCredentialService.Reload();
            UnityMcpPlugin.UnityConnectionConfig.CloudCredentialProvider = _credentialProvider;
            AccountCredentialService.AttachTo(UnityMcpPluginEditor.PluginProperty.CurrentValue);
            _connection.Dispose();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }
            catch { /* best-effort cleanup */ }
        }

        void OnSignInChanged() => Interlocked.Increment(ref _changes);

        MachineCredentialStore NewStore() => new MachineCredentialStore(_dir);

        /// <summary>Another tool on this machine (the App, a CLI) signs in.</summary>
        void SignInElsewhere(string account, string? server = null) => NewStore().Write(new MachineCredentials
        {
            ServerTarget = server ?? ThisServer,
            Subject = account,
            Families = new MachineCredentialFamilies
            {
                Plugin = new MachineCredentialFamily
                {
                    AccessToken = "token-" + account,
                    RefreshToken = "rt-" + account,
                    ExpiresAt = DateTimeOffset.UtcNow.AddHours(1),
                    ClientId = "unity-editor",
                },
            },
        });

        string? PresentedToken() => _credentialProvider().GetAwaiter().GetResult();

        static void WaitUntil(Func<bool> condition, string what)
            => Assert.IsTrue(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), "not reached within 5 s: " + what);

        void AssertRejectionRefreshesAndReconnects()
        {
            _connection.RejectAuthorization();
            WaitUntil(() => _connection.ConnectCalls == 1, "reconnect after the rejected token was refreshed");
            Assert.AreEqual(1, _tokenEndpoint.Requests.Count);
            Assert.AreEqual("refreshed", PresentedToken());
        }

        [Test]
        public void OpenedSignedOut_ALaterSignIn_IsPresented_Announced_AndRecoversFromARejection()
        {
            AccountCredentialService.AttachToConnection(_connection);
            Assert.IsFalse(AccountCredentialService.IsSignedIn);
            Assert.IsNull(PresentedToken());

            SignInElsewhere("a");
            WaitUntil(() => _changes > 0, "SignInChanged after the sign-in");

            Assert.IsTrue(AccountCredentialService.IsSignedIn);
            Assert.AreEqual("token-a", PresentedToken());
            AssertRejectionRefreshesAndReconnects();
        }

        [Test]
        public void AccountSwitchedElsewhere_IsPresentedAndAnnounced()
        {
            SignInElsewhere("a");
            AccountCredentialService.Reload();
            AccountCredentialService.AttachToConnection(_connection);
            Assert.AreEqual("token-a", PresentedToken());
            _changes = 0;

            SignInElsewhere("b");
            WaitUntil(() => _changes > 0, "SignInChanged after the switch");

            Assert.AreEqual("b", AccountCredentialService.Subject);
            Assert.AreEqual("token-b", PresentedToken());
            AssertRejectionRefreshesAndReconnects();
        }

        [Test]
        public void Reload_KeepsTheAttachedConnectionRecovering()
        {
            SignInElsewhere("a");
            AccountCredentialService.Reload();
            AccountCredentialService.AttachToConnection(_connection);
            _changes = 0;

            AccountCredentialService.Reload();

            Assert.AreEqual(1, _changes);
            AssertRejectionRefreshesAndReconnects();
        }

        [Test]
        public void Detach_LeavesNothingThatReconnectsADisposedPlugin()
        {
            SignInElsewhere("a");
            AccountCredentialService.Reload();
            AccountCredentialService.AttachToConnection(_connection);
            Assert.IsNotNull(AccountCredentialService.CoordinatorForTests);

            AccountCredentialService.Detach();
            AccountCredentialService.Reload();

            Assert.IsNull(AccountCredentialService.CoordinatorForTests);
        }

        [Test]
        public void SignInForAnotherServer_IsNeitherPresentedNorRefreshed_UntilOneForThisServerComes()
        {
            AccountCredentialService.AttachToConnection(_connection);
            SignInElsewhere("a", OtherServer);
            WaitUntil(() => _changes > 0, "SignInChanged after the sign-in for another server");

            Assert.IsFalse(AccountCredentialService.IsSignedIn);
            Assert.IsNull(AccountCredentialService.Subject);
            Assert.IsNull(PresentedToken());
            Assert.IsNull(AccountCredentialService.CoordinatorForTests);

            _changes = 0;
            SignInElsewhere("b");
            WaitUntil(() => _changes > 0, "SignInChanged after the sign-in for this server");

            Assert.IsTrue(AccountCredentialService.IsSignedIn);
            Assert.AreEqual("token-b", PresentedToken());
            Assert.IsNotNull(AccountCredentialService.CoordinatorForTests);
            Assert.AreEqual(0, _tokenEndpoint.Requests.Count);
        }

        [Test]
        public void CustomMode_LeavesASignInForAnotherServerToTheLocalServerPolicy()
        {
            UnityMcpPluginEditor.ConnectionMode = ConnectionMode.Custom;
            SignInElsewhere("a", "http://localhost:5220");
            AccountCredentialService.Reload();
            AccountCredentialService.AttachToConnection(_connection);

            Assert.IsTrue(AccountCredentialService.IsSignedIn);
            Assert.AreEqual("token-a", PresentedToken());
            Assert.IsNotNull(AccountCredentialService.CoordinatorForTests);
        }

        [TestCase(null, true)]
        [TestCase("", true)]
        [TestCase("https://ai-game.dev", true)]
        [TestCase("https://AI-game.dev/", true)]
        [TestCase("https://ai-game.dev/mcp", true)]
        [TestCase("https://ai-game.dev:443/mcp/p/abcd1234", true)]
        [TestCase("http://ai-game.dev", false)]
        [TestCase("https://staging.ai-game.dev", false)]
        [TestCase("http://localhost:8080", false)]
        [TestCase("not a url", false)]
        public void IsSameServer_ComparesOrigins(string? credentialTarget, bool expected)
            => Assert.AreEqual(expected, AccountCredentialService.IsSameServer(credentialTarget, "https://ai-game.dev"));
    }
}
