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
using com.IvanMurzak.Unity.MCP.Editor.Services;
using com.IvanMurzak.Unity.MCP.Runtime.Utils;
using Microsoft.AspNetCore.SignalR.Client;
using R3;
using UnityEngine;
using UnityEngine.UIElements;

namespace com.IvanMurzak.Unity.MCP.Editor.UI
{
    public partial class MainWindowEditor : McpWindowBase
    {
        readonly CompositeDisposable _disposables = new();

        Button? _btnConnect;
        Button? _btnAuthorize;
        Action? _startAuthorizeAction;
        Action? _assistedReauthChangedHandler;
        Action? _signInChangedHandler;
        VisualElement? _timelinePointUnity;
        AlertPanel? _connectionAuthAlert;
        AlertPanel? _connectionConnectAlert;

        protected override string WindowTitle => "AI Game Dev";
        protected override string[] WindowUxmlPaths => _windowUxmlPaths;
        protected override string[] WindowUssPaths => _windowUssPaths;

        public static MainWindowEditor ShowWindow()
        {
            var window = GetWindow<MainWindowEditor>("AI Game Dev");
            window.SetupWindowWithIcon();
            window.Focus();

            return window;
        }
        public static void ShowWindowVoid() => ShowWindow();

        public void Invalidate()
        {
            InvalidateAndReloadAgentUI();
            CreateGUI();
        }
        void OnValidate()
        {
            if (!com.IvanMurzak.Unity.MCP.Runtime.Utils.McpDisable.IsDisabled)
                UnityMcpPluginEditor.Instance.Validate();
        }

        private void SaveChanges(string message)
        {
            if (UnityMcpPlugin.IsLogEnabled(LogLevel.Info))
                Debug.Log(message);

            saveChangesMessage = message;

            base.SaveChanges();
            UnityMcpPluginEditor.Instance.Save();
        }

        private void OnChanged(UnityMcpPlugin.UnityConnectionConfig data) => Repaint();

        protected override void OnEnable()
        {
            base.OnEnable();
            // A window restored from a saved layout skips ShowWindow(); set the title + icon here too,
            // so a renamed title or a new icon reaches already-docked windows.
            SetupWindowWithIcon();
            if (com.IvanMurzak.Unity.MCP.Runtime.Utils.McpDisable.IsDisabled)
                return;
            _disposables.Add(UnityMcpPluginEditor.SubscribeOnChanged(OnChanged));
        }
        private void OnDisable()
        {
            _disposables.Clear();
            _authRejectedSubscription.Dispose();
            if (_assistedReauthChangedHandler != null)
            {
                AssistedReauthService.Changed -= _assistedReauthChangedHandler;
                _assistedReauthChangedHandler = null;
            }
            if (_signInChangedHandler != null)
            {
                AccountCredentialService.SignInChanged -= _signInChangedHandler;
                _signInChangedHandler = null;
            }
        }

        internal static (bool needsAuth, bool hasToken, bool isCloud) ComputeCloudAuthState(ConnectionMode mode, bool hasCredential)
        {
            var isCloud = mode == ConnectionMode.Cloud;
            var needsAuth = isCloud && !hasCredential;
            return (needsAuth, hasCredential, isCloud);
        }

        private void UpdateCloudAuthState()
        {
            // Cloud sign-in state comes from the shared machine store (T9 — the cloudToken UserSettings
            // mirror was removed); the machine store is the single Cloud-mode credential source.
            var (needsAuth, hasToken, isCloud) = ComputeCloudAuthState(
                UnityMcpPluginEditor.ConnectionMode, AccountCredentialService.IsSignedIn);

            if (_timelinePointUnity != null)
            {
                _timelinePointUnity.SetEnabled(!needsAuth);
                _timelinePointUnity.tooltip = needsAuth
                    ? "Cloud token is required. Press the Authorize button to authenticate."
                    : "";
            }
            if (_btnConnect != null)
            {
                if (needsAuth)
                {
                    _btnConnect.text = ServerButtonText_Connect;
                    _btnConnect.EnableInClassList("btn-primary", false);
                    _btnConnect.EnableInClassList("btn-secondary", true);
                }
                else if (isCloud && hasToken
                    && _btnConnect.text == ServerButtonText_Connect)
                {
                    _btnConnect.EnableInClassList("btn-primary", true);
                    _btnConnect.EnableInClassList("btn-secondary", false);
                }
            }
            if (_btnAuthorize != null)
            {
                _btnAuthorize.EnableInClassList("btn-primary", !hasToken);
            }
            _connectionAuthAlert?.SetVisible(needsAuth);

            // Show connect alert when authorized in Cloud mode but not connected and not trying
            if (_connectionConnectAlert != null)
            {
                var connectionState = UnityMcpPluginEditor.ConnectionState.CurrentValue;
                var keepConnected = UnityMcpPluginEditor.KeepConnected;
                var isDisconnected = connectionState == HubConnectionState.Disconnected;
                var needsConnect = isCloud && hasToken && isDisconnected && !keepConnected;
                _connectionConnectAlert.SetVisible(needsConnect);
            }
        }

        private static void UnityBuildAndConnect()
        {
            UnityMcpPluginEditor.Instance.BuildMcpPluginIfNeeded();
            UnityMcpPluginEditor.Instance.AddUnityLogCollectorIfNeeded(() => new BufferedFileLogStorage());
            UnityMcpPluginEditor.ConnectIfNeeded();
        }

        /// <summary>
        /// Disconnects, disposes the current MCP plugin, rebuilds it (picking up the new Host/Token
        /// from the changed ConnectionMode), and reconnects if KeepConnected is enabled.
        /// Called when switching between Local and Cloud modes.
        /// </summary>
        private static void ReconnectAfterModeSwitch()
        {
            if (UnityMcpPluginEditor.Instance.HasMcpPluginInstance)
            {
                UnityMcpPluginEditor.Instance.DisposeMcpPluginInstance();
            }
            UnityBuildAndConnect();
        }
    }
}