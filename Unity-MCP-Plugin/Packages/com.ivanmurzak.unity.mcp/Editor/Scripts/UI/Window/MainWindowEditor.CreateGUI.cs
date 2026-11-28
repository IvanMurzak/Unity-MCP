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
using System.Threading;
using com.IvanMurzak.McpPlugin;
using com.IvanMurzak.Unity.MCP.Editor.DependencyResolver;
using com.IvanMurzak.Unity.MCP.Editor.Services;
using com.IvanMurzak.Unity.MCP.Editor.Utils;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using R3;
using UnityEngine;
using UnityEngine.UIElements;
using static com.IvanMurzak.McpPlugin.Common.Consts.MCP.Server;
using LogLevel = com.IvanMurzak.Unity.MCP.Runtime.Utils.LogLevel;

namespace com.IvanMurzak.Unity.MCP.Editor.UI
{
    public partial class MainWindowEditor
    {
        private static readonly string[] _windowUxmlPaths = EditorAssetLoader.GetEditorAssetPaths("Editor/UI/uxml/MainWindow.uxml");
        private static readonly string[] _windowUssPaths = EditorAssetLoader.GetEditorAssetPaths("Editor/UI/uss/MainWindow.uss");

        private static readonly string[] _discordIconPaths = EditorAssetLoader.GetEditorAssetPaths("Editor/Gizmos/discord_icon.png");
        private static readonly string[] _githubIconPaths = EditorAssetLoader.GetEditorAssetPaths("Editor/Gizmos/github_icon.png");
        private static readonly string[] _starIconPaths = EditorAssetLoader.GetEditorAssetPaths("Editor/Gizmos/star_icon.png");

        public const string USS_Connected = "status-indicator-circle-online";
        public const string USS_Connecting = "status-indicator-circle-connecting";
        public const string USS_Disconnected = "status-indicator-circle-disconnected";
        public const string USS_External = "status-indicator-circle-external";

        private static readonly string[] AllStatusClasses =
        {
            USS_Connected,
            USS_Connecting,
            USS_Disconnected,
            USS_External
        };

        private const string ServerButtonText_Connect = "Connect";
        private const string ServerButtonText_Disconnect = "Disconnect";
        private const string ServerButtonText_Stop = "Stop";

        private const string URL_GitHub = "https://github.com/IvanMurzak/Unity-MCP";
        private const string URL_GitHubIssues = "https://github.com/IvanMurzak/Unity-MCP/issues";
        private const string URL_Discord = "https://discord.gg/cfbdMZX99G";

        // ── Shared tooltip building blocks ──────────────────────────────────────────
        //
        // These blocks are embedded verbatim inside the per-element tooltips below so
        // that each tooltip is self-contained yet the authoritative text lives in one place.

        private const string Tooltip_TransportMethods =
            "• stdio  —  The AI agent launches the MCP server as its own child process and " +
            "exchanges messages over stdin/stdout. Only one agent at a time; not recommended " +
            "unless the AI client has no HTTP support.\n\n" +
            "• http  —  The AI agent connects over HTTP to a running MCP server. Supports " +
            "multiple simultaneous agents and remote deployments. Recommended.";

        private const string Tooltip_AuthorizationTokenConcept =
            "The authorization token is a shared secret key. When required, every AI agent " +
            "must include this token in its MCP server configuration. The server rejects any " +
            "connection that does not supply the correct token.\n\n" +
            "Treat this token like a password — do not share it publicly.";

        // ── Per-element tooltips ─────────────────────────────────────────────────────

        private const string Tooltip_LabelTransport =
            "Transport method defines the communication channel between the AI agent and the " +
            "MCP server. It determines how the agent discovers, launches, and sends messages " +
            "to the server.\n\n" +
            "Available methods:\n" +
            Tooltip_TransportMethods;

        private const string Tooltip_ToggleStdio =
            "Use STDIO transport.\n\n" +
            "The AI agent launches the MCP server as its own subprocess and exchanges messages " +
            "via standard input/output (stdin/stdout) streams.\n\n" +
            "Limitations:\n" +
            "  • Only one AI agent instance can connect at a time.\n" +
            "  • The local MCP server Start / Stop controls are disabled — the AI agent manages " +
            "the server lifecycle itself.\n" +
            "  • Some features requiring a persistent long-running server may not function.\n\n" +
            "Prefer HTTP unless your AI client has no HTTP support.\n\n" +
            "Transport method overview:\n" +
            Tooltip_TransportMethods;

        private const string Tooltip_ToggleHttp =
            "Use HTTP transport (recommended).\n\n" +
            "The AI agent connects over HTTP to the MCP server already running on this machine " +
            "(or a remote host if configured).\n\n" +
            "Advantages:\n" +
            "  • Multiple AI agents can connect to the same server simultaneously.\n" +
            "  • Supports remote deployments — the server can run on a different machine.\n" +
            "  • Full lifecycle control via the Start / Stop button.\n\n" +
            "Ensure the local MCP server is running before the AI agent attempts to connect.\n\n" +
            "Transport method overview:\n" +
            Tooltip_TransportMethods;

        private const string Tooltip_LabelAuthorizationToken =
            "Controls whether the MCP server requires a secret token to accept connections " +
            "from AI agents.\n\n" +
            Tooltip_AuthorizationTokenConcept;

        private const string Tooltip_ToggleAuthNone =
            "Local deployment — no authorization token required.\n\n" +
            "The MCP server accepts any connection without checking a token. This is safe when " +
            "both Unity and the AI agent run on the same machine and the server port is not " +
            "reachable from the network.\n\n" +
            "Use this when:\n" +
            "  • Unity, the MCP server, and the AI agent are all on the same computer.\n" +
            "  • No other machines need to reach the server.\n\n" +
            "⚠ Do not use this if the server port is exposed to other machines or the internet.\n\n" +
            "About authorization tokens:\n" +
            Tooltip_AuthorizationTokenConcept;

        private const string Tooltip_ToggleAuthOauth =
            "Account sign-in — authorize through your ai-game.dev account (OAuth).\n\n" +
            "The local MCP server validates access tokens issued by ai-game.dev, and each AI agent " +
            "authorizes natively against the server URL — no token to copy by hand.\n\n" +
            "Use this when:\n" +
            "  • You are signed in to your ai-game.dev account.\n" +
            "  • You want account-gated access without managing a shared secret.\n\n" +
            "Requires network access to ai-game.dev (the server verifies tokens online).";

        private const string Tooltip_ToggleAuthToken =
            "Offline shared secret — authorization token required.\n\n" +
            "The local MCP server accepts only connections that supply the correct secret token, " +
            "validated with a constant-time compare. Fully offline — no account or network needed.\n\n" +
            "Use this when:\n" +
            "  • The MCP server endpoint is reachable over a network and must be gated.\n" +
            "  • You want a static secret instead of account sign-in.\n\n" +
            "After enabling, generate a secure token with the 'New' button, then copy it into " +
            "your AI agent's MCP server configuration.\n\n" +
            "About authorization tokens:\n" +
            Tooltip_AuthorizationTokenConcept;

        private const string Tooltip_ToolsCountLabel =
            "In MCP, a Tool is an executable function the AI agent can invoke to perform an action — " +
            "creating GameObjects, modifying assets, running scripts, reading scene data, and more. " +
            "Tools are the primary instrument through which the AI interacts with your Unity project.\n\n" +
            "Every active tool contributes tokens to the AI's context window. A smaller context means " +
            "the AI has more room to reason, producing better and more accurate results. " +
            "Disable tools you don't use to keep context consumption low.";

        private const string Tooltip_PromptsCountLabel =
            "In MCP, a Prompt is a slash-command the user can invoke directly from the AI client " +
            "(e.g. /setup-basic-scene). Each prompt can accept arguments, and when triggered it " +
            "injects a pre-written instruction into the AI context, guiding the AI on what to do next.\n\n" +
            "Prompts do not passively consume context tokens — they only use context at the moment " +
            "a user explicitly invokes them.";

        private const string Tooltip_ResourcesCountLabel =
            "In MCP, a Resource is a named, read-only data provider the AI agent can query to " +
            "understand your Unity project. Resources expose structured information such as scene " +
            "hierarchy, asset metadata, and project settings without performing any actions or " +
            "modifications.\n\n" +
            "Resources are fetched on-demand when the AI needs specific project information. " +
            "Unlike tools, they never modify any state.";

        private const string Tooltip_UnityTimelineLabel =
            "Unity Editor connection status. This indicates whether the Unity Editor is connected " +
            "to the MCP server.\n\n" +
            "Unity must stay connected for any AI interaction to work. When connected, the AI agent " +
            "can invoke tools, read resources, and execute operations inside your Unity project.\n\n" +
            "If Unity is disconnected, no AI client will be able to reach the Editor — tools will " +
            "fail and the AI agent will have no way to interact with your project.\n\n" +
            "Use the Connect / Disconnect button to control the connection manually.";

        private const string Tooltip_McpServerTimelineLabel =
            "The MCP server is the gateway between AI and Unity. Every AI operation that interacts " +
            "with Unity — tools, prompts, resources, and skills — goes through this server.\n\n" +
            "It translates AI requests into Unity API calls, enabling the AI agent to create " +
            "GameObjects, modify assets, run scripts, read scene data, execute tests, and more.\n\n" +
            "The server runs as a local process managed by the plugin. It starts automatically " +
            "when Unity opens and can be controlled manually with the Start / Stop button.\n\n" +
            "Without a running MCP server, no AI client can interact with your Unity project.";

        private const string Tooltip_AiAgentTimelineLabel =
            "The AI agent connection indicator shows whether an external AI client (Claude, Cursor, " +
            "Copilot, etc.) is currently connected to the MCP server.\n\n" +
            "It is completely normal for the AI agent to appear disconnected:\n" +
            "  • With 'Cloud' connection mode the AI agent connects on-demand and may disconnect " +
            "between interactions.\n" +
            "  • With 'HTTP' transport the AI agent connects only when it needs to invoke a tool " +
            "or read a resource, then may drop the session.\n\n" +
            "The AI agent will always reconnect automatically whenever it needs to perform an " +
            "action in Unity — no manual intervention is required.\n\n" +
            "If you use AI Skills (slash-commands like /setup-basic-scene), the AI agent connection " +
            "is not needed at all — skills are injected directly into the AI context without an " +
            "active MCP session.\n\n" +
            "Important: Unity itself should always remain connected to the MCP server (the top " +
            "'Unity' indicator). The AI agent indicator is informational only.";

        private const string Tooltip_BtnGenerateToken =
            "Generate a new cryptographically secure random token.\n\n" +
            "Uses a cryptographic RNG to produce 32 bytes (256 bits) of randomness encoded as " +
            "URL-safe Base64 — suitable for production-level authentication.\n\n" +
            "Steps after generating:\n" +
            "  1. The new token is saved automatically to your project configuration.\n" +
            "  2. The MCP server is restarted to apply the new token.\n" +
            "  3. Copy the token from the input field next to this button.\n" +
            "  4. Open your AI agent's MCP server configuration and paste the token into the " +
            "authorization field.\n\n" +
            "⚠ Generating a new token immediately invalidates the previous one. Every AI agent " +
            "must be updated with the new token before it can connect again.";

        private VisualElement? _aiAgentLabelsContainer;
        private VisualElement? _aiAgentStatusCircle;

        private long _mcpServerDataVersion;
        private long _aiAgentDataVersion;

        protected override void OnGUICreated(VisualElement root)
        {
            _disposables.Clear();

            SetupSettingsSection(root);
            SetupConnectionSection(root);
            SetupConnectionModeToggle(root);
            SetupCloudAuthSection(root);
            SetupConnectionAlerts(root);
            SetupMcpServerSection(root);
            SetupAiAgentSection(root);
            SetupToolsSection(root);
            SetupPromptsSection(root);
            SetupResourcesSection(root);
            SetupExtensionsSection(root);
            ConfigureAgents(root);
            SetupSocialButtons(root);
            SetupDebugButtons(root);
            EnableSmoothFoldoutTransitions(root);
        }

        #region Status Indicator Helpers

        private static void SetStatusIndicator(VisualElement element, string statusClass)
        {
            foreach (var cls in AllStatusClasses)
                element.RemoveFromClassList(cls);
            element.AddToClassList(statusClass);
        }

        internal static string GetConnectionStatusClass(HubConnectionState state, bool keepConnected) => state switch
        {
            HubConnectionState.Connected when keepConnected => USS_Connected,
            _ when keepConnected => USS_Connecting,
            _ => USS_Disconnected
        };

        internal static string GetConnectionStatusText(HubConnectionState state, bool keepConnected) => state switch
        {
            HubConnectionState.Connected when keepConnected => "Connected",
            _ when keepConnected => "Connecting...",
            _ => "Disconnected"
        };

        internal static string GetButtonText(HubConnectionState state, bool keepConnected) => state switch
        {
            HubConnectionState.Connected when keepConnected => ServerButtonText_Disconnect,
            _ when keepConnected => ServerButtonText_Stop,
            _ => ServerButtonText_Connect
        };

        private void SetAiAgentStatus(bool isConnected, IEnumerable<string>? labels = null)
        {
            Interlocked.Increment(ref _aiAgentDataVersion);

            if (_aiAgentStatusCircle == null)
            {
                Logger.LogError("{field} is not initialized, cannot update AI agent status", nameof(_aiAgentStatusCircle));
                return;
            }
            if (_aiAgentLabelsContainer == null)
            {
                Logger.LogError("{field} is not initialized, cannot update AI agent status", nameof(_aiAgentLabelsContainer));
                return;
            }

            SetStatusIndicator(_aiAgentStatusCircle, isConnected ? USS_Connected : USS_Disconnected);
            _aiAgentStatusCircle.tooltip = Tooltip_AiAgentTimelineLabel;

            _aiAgentLabelsContainer.tooltip = Tooltip_AiAgentTimelineLabel;
            _aiAgentLabelsContainer.Clear();
            var labelList = labels?.ToList();
            if (labelList == null || labelList.Count == 0)
            {
                var lbl = new Label("AI agent");
                lbl.AddToClassList("timeline-label");
                lbl.tooltip = Tooltip_AiAgentTimelineLabel;
                _aiAgentLabelsContainer.Add(lbl);
            }
            else
            {
                foreach (var text in labelList)
                {
                    var lbl = new Label(text);
                    lbl.AddToClassList("timeline-label");
                    lbl.tooltip = Tooltip_AiAgentTimelineLabel;
                    _aiAgentLabelsContainer.Add(lbl);
                }
            }
        }

        #endregion

        #region Header

        private void SetupSettingsSection(VisualElement root)
        {
            // Populate in code rather than via UXML type="..." so the UXML importer
            // doesn't need to resolve com.IvanMurzak.Unity.MCP.Runtime at asset-import
            // time (the Runtime asmdef is gated by UNITY_MCP_READY, which is set later
            // by the NuGet resolver — resolving it during UXML import produces a
            // TypeLoadException on the very first package import).
            var dropdownLogLevel = root.Q<DropdownField>("dropdownLogLevel");
            dropdownLogLevel.choices = Enum.GetNames(typeof(LogLevel)).ToList();
            dropdownLogLevel.value = UnityMcpPluginEditor.LogLevel.ToString();
            dropdownLogLevel.tooltip = "The minimum level of messages to log. Debug includes all messages, while Critical includes only the most severe.";
            dropdownLogLevel.RegisterValueChangedCallback(evt =>
            {
                UnityMcpPluginEditor.LogLevel = Enum.TryParse<LogLevel>(evt.newValue, out var parsed)
                    ? parsed
                    : LogLevel.Warning;
                SaveChanges($"[AI Game Developer] LogLevel Changed: {evt.newValue}");
            });

            var inputTimeoutMs = root.Q<IntegerField>("inputTimeoutMs");
            inputTimeoutMs.value = UnityMcpPluginEditor.TimeoutMs;
            inputTimeoutMs.tooltip = $"Connection timeout in milliseconds: the MCP server's '{Args.PluginTimeout}'.\n\nThe server waits this long for the plugin to list tools, prompts and resources. Tool calls use 'Tool timeout' instead (servers built on McpPlugin 8.11.0 or later; an older server also waits this long per tool-call attempt).";
            BindTimeoutField(inputTimeoutMs, () => UnityMcpPluginEditor.TimeoutMs, newValue =>
            {
                UnityMcpPluginEditor.TimeoutMs = newValue;
                SaveChanges($"[AI Game Developer] Timeout Changed: {newValue} ms");
                UnityBuildAndConnect();
            });

            var inputToolTimeoutMs = root.Q<IntegerField>("inputToolTimeoutMs");
            inputToolTimeoutMs.value = UnityMcpPluginEditor.ToolTimeoutMs;
            inputToolTimeoutMs.tooltip = $"How long the MCP server waits for one tool call, in milliseconds: the server's '{Args.ToolTimeout}' (default {McpPlugin.Common.Consts.Hub.DefaultToolTimeoutMs}).\n\nSet it higher than your longest tool run, e.g. a long test run. A value below 'Timeout' is raised to it.\n\nThe local server picks up a change when it restarts. AI agent configs that start the server themselves (stdio) use the server's default unless you add '{Args.ToolTimeout}=<ms>' to their arguments.";
            BindTimeoutField(inputToolTimeoutMs, () => UnityMcpPluginEditor.ToolTimeoutMs, newValue =>
            {
                UnityMcpPluginEditor.ToolTimeoutMs = newValue;
                SaveChanges($"[AI Game Developer] Tool Timeout Changed: {newValue} ms");
            });

            SetupIncludeInBuildsToggle(root.Q<Toggle>("toggleIncludeInBuilds"));

            root.Q<TextField>("currentVersion").value = UnityMcpPlugin.Version;
        }

        /// <summary>
        /// The player opt-in: adds or removes <see cref="PlayerBuildOptIn.Define"/> in the Scripting Define Symbols of
        /// every build target. A mixed value means only some targets have it.
        /// </summary>
        static void SetupIncludeInBuildsToggle(Toggle toggle)
        {
            var state = PlayerBuildOptIn.PlayerSettingsState;
            toggle.SetValueWithoutNotify(state == PlayerBuildOptIn.State.All);
            toggle.showMixedValue = state == PlayerBuildOptIn.State.Some;
            toggle.tooltip = $"Ship Unity-MCP (its runtime, the extensions' runtime and their DLLs) in player builds: adds " +
                             $"{PlayerBuildOptIn.Define} to the Scripting Define Symbols of every build target.\n\nOff (default): player " +
                             $"builds contain none of it; the Editor always has it. Game code that uses Unity-MCP types belongs in " +
                             $"#if UNITY_EDITOR || {PlayerBuildOptIn.Define} ... #endif. A Build Profile or BuildPlayerOptions.extraScriptingDefines " +
                             $"can add the define to one build instead.";
            toggle.RegisterValueChangedCallback(evt =>
            {
                toggle.showMixedValue = false;
                PlayerBuildOptIn.SetInPlayerSettings(evt.newValue);
            });
        }

        /// <summary>
        /// Commits a millisecond field on focus-out: clamps it to at least 1000 ms and calls
        /// <paramref name="apply"/> only when the clamped value differs from <paramref name="current"/>.
        /// </summary>
        static void BindTimeoutField(IntegerField field, Func<int> current, Action<int> apply)
        {
            field.RegisterCallback<FocusOutEvent>(evt =>
            {
                var newValue = Mathf.Max(1000, field.value);
                if (newValue == current())
                    return;

                if (newValue != field.value)
                    field.SetValueWithoutNotify(newValue);

                apply(newValue);
            });
        }

        #endregion

        #region Shared Helpers

        /// <summary>
        /// Subscribes to the combined connection state (HubConnectionState + KeepConnected) with
        /// throttling and synchronization context marshaling.
        /// </summary>
        private void SubscribeToConnectionState(Action<HubConnectionState, bool> onStateChanged)
        {
            UnityMcpPluginEditor.PluginProperty
                .WhereNotNull()
                .Subscribe(plugin =>
            {
                Observable.CombineLatest(
                    UnityMcpPluginEditor.ConnectionState, plugin.KeepConnected,
                    (state, keepConnected) => (state, keepConnected))
                .ThrottleLast(TimeSpan.FromMilliseconds(10))
                .ObserveOnCurrentSynchronizationContext()
                .SubscribeOnCurrentSynchronizationContext()
                .Subscribe(tuple =>
                {
                    var (state, keepConnected) = tuple;
                    onStateChanged(state, keepConnected);
                })
                .AddTo(_disposables);
            }).AddTo(_disposables);
        }

        /// <summary>
        /// Subscribes to a feature manager's stats (tools/prompts/resources) and updates
        /// the label with enabled/total counts and tooltip.
        /// </summary>
        private void SubscribeToFeatureStats(
            Label label, string featureName, string tooltip,
            Func<(int total, int enabled, int totalTokens)> computeStats,
            Func<IMcpPlugin, Observable<Unit>?> getOnUpdated,
            Label? tokenLabel = null)
        {
            UnityMcpPluginEditor.PluginProperty
                .WhereNotNull()
                .Subscribe(plugin =>
            {
                void UpdateStats()
                {
                    var (total, enabled, totalTokens) = computeStats();
                    var disabled = total - enabled;
                    label.text = $"{enabled} / {total} {featureName}";
                    label.tooltip = $"{tooltip}\n\n{enabled} enabled / {disabled} disabled / {total} total";

                    if (tokenLabel != null && totalTokens > 0)
                        tokenLabel.text = $"~{UIMcpUtils.FormatTokenCount(totalTokens)} tokens total";
                    else if (tokenLabel != null)
                        tokenLabel.text = "~0 tokens total";
                }
                UpdateStats();

                var onUpdated = getOnUpdated(plugin);
                onUpdated?
                    .ObserveOnCurrentSynchronizationContext()
                    .Subscribe(_ => UpdateStats())
                    .AddTo(_disposables);
            }).AddTo(_disposables);
        }

        #endregion
    }
}
