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
using System.IO;
using System.Threading.Tasks;
using com.IvanMurzak.ReflectorNet.Utils;
using com.IvanMurzak.Unity.MCP.Editor.Services;
using com.IvanMurzak.Unity.MCP.Editor.Utils;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using AgentConfig = com.IvanMurzak.McpPlugin.AgentConfig;
using static com.IvanMurzak.McpPlugin.Common.Consts.MCP.Server;

namespace com.IvanMurzak.Unity.MCP.Editor.UI
{
    /// <summary>
    /// Thin UIToolkit adapter over a shared <see cref="AgentConfig.AiAgentConfigurator"/>.
    /// The shared library owns ALL configurator logic (config-file building, detection, the
    /// three-state status, and the per-transport UI content as an engine-agnostic
    /// <see cref="AgentConfig.AgentConfiguratorDescription"/> DTO). This view maps that DTO onto
    /// Unity's existing <c>Template*</c> UIToolkit elements and wires the Configure / Remove /
    /// Reconfigure actions back to the shared config's <c>Configure()</c> / <c>Unconfigure()</c>.
    /// No per-agent logic lives here — every agent renders through the same DTO walk.
    /// </summary>
    /// <remarks>
    /// Replaces the former Unity-local <c>AiAgentConfigurator</c> base + <c>ConfigurationElements</c>
    /// (both retired). The element vocabularies match 1:1 with the shared DTO's
    /// <see cref="AgentConfig.ConfigurationItemKind"/>; this view adds the Link element (open-URL)
    /// and the reconfigure-needed alert rendering required for parity with the DTO.
    /// </remarks>
    public sealed class AiAgentConfiguratorView
    {
        private readonly AgentConfig.AiAgentConfigurator _configurator;

        private VisualElement? Root { get; set; }
        private VisualElement? ContainerUnderHeader { get; set; }
        private VisualElement? ContainerAlert { get; set; }
        private VisualElement? ContainerHttp { get; set; }
        private VisualElement? ContainerStdio { get; set; }
        private VisualElement? ContainerSkills { get; set; }

        private AlertPanel? _alertPanel;
        private AlertPanel? _reconfigureAlertPanel;

        public AiAgentConfiguratorView(AgentConfig.AiAgentConfigurator configurator)
        {
            _configurator = configurator ?? throw new ArgumentNullException(nameof(configurator));
        }

        #region Public surface consumed by the window

        public string AgentId => _configurator.AgentId;
        public string AgentName => _configurator.AgentName;
        public bool SupportsSkills => _configurator.SupportsSkills;
        public string? SkillsPath => _configurator.SkillsPath;

        /// <summary>
        /// Whether this agent can complete native MCP OAuth (design 06 Flow A). Informational only: in
        /// Cloud mode every agent gets the project key (project-keys contract §7), whether or not it can
        /// sign in itself.
        /// </summary>
        public bool SupportsOAuth => _configurator.SupportsOAuth;

        /// <summary>
        /// Invalidates cached state. The shared configurator is stateless (settings are passed
        /// per call), so there is nothing to clear here — kept for call-site parity with the
        /// former Unity configurator and as a future hook.
        /// </summary>
        public void Invalidate() { }

        #endregion

        #region Settings snapshot

        /// <summary>
        /// The settings every status check and write uses: the editor connection snapshot plus, in Cloud mode,
        /// the project key the configs are expected to carry (<see cref="ProjectKeyService.KnownKey"/> — never
        /// the network). Status and Configure MUST share this snapshot, or a written key reads back as
        /// "reconfigure needed".
        /// </summary>
        private static AgentConfig.AgentConfiguratorSettings CurrentSettings()
            => WithKnownProjectKey(AgentConfiguratorSettingsFactory.Create());

        private static AgentConfig.AgentConfiguratorSettings WithKnownProjectKey(AgentConfig.AgentConfiguratorSettings settings)
            => IsCloud(settings)
                ? settings.WithProjectKey(ProjectKeyService.KnownKey(settings.ProjectPin))
                : settings;

        private static bool IsCloud(AgentConfig.AgentConfiguratorSettings settings)
            => settings.ConnectionMode == AgentConfig.ConnectionMode.Cloud;

        private TransportMethod ActiveTransport => UnityMcpPluginEditor.TransportMethod;

        #endregion

        #region UI Templates (mirror the former AiAgentConfigurator template helpers)

        private static Label TemplateLabelDescription(string? text = null)
        {
            var result = new UITemplate<Label>("Editor/UI/uxml/agents/elements/TemplateLabelDescription.uxml").Value;
            if (text != null) result.text = text;
            return result;
        }
        private static Label TemplateWarningLabel(string? text = null)
        {
            var result = new UITemplate<Label>("Editor/UI/uxml/agents/elements/TemplateWarningLabel.uxml").Value;
            if (text != null) result.text = text;
            return result;
        }
        private static Label TemplateAlertLabel(string? text = null)
        {
            var result = new UITemplate<Label>("Editor/UI/uxml/agents/elements/TemplateAlertLabel.uxml").Value;
            if (text != null) result.text = text;
            return result;
        }
        private static TextField TemplateTextFieldReadOnly(string? value = null)
        {
            var result = new UITemplate<TextField>("Editor/UI/uxml/agents/elements/TemplateTextFieldReadOnly.uxml").Value;
            if (value != null) result.value = value;
            return result;
        }
        private static Foldout TemplateFoldoutFirst(string? text = null)
        {
            var result = new UITemplate<Foldout>("Editor/UI/uxml/agents/elements/TemplateFoldoutFirst.uxml").Value;
            if (text != null) result.text = text;
            return result;
        }
        private static Foldout TemplateFoldout(string? text = null)
        {
            var result = new UITemplate<Foldout>("Editor/UI/uxml/agents/elements/TemplateFoldout.uxml").Value;
            if (text != null) result.text = text;
            return result;
        }
        private static VisualElement TemplateSkillsSection() =>
            new UITemplate<VisualElement>("Editor/UI/uxml/agents/elements/TemplateSkillsSection.uxml").Value;

        #endregion

        #region Path helpers

        private static string ProjectRootPath => UnityMcpPluginEditor.ProjectRootPath;

        /// <summary>Shortens an absolute path to a project-relative display string.</summary>
        public static string ToDisplayPath(string fullPath)
        {
            var root = ProjectRootPath.Replace('\\', '/').TrimEnd('/') + '/';
            var normalized = fullPath.Replace('\\', '/');
            return normalized.StartsWith(root) ? normalized[root.Length..] : normalized;
        }

        private static string ResolveAbsoluteSkillsPath(string folder)
        {
            if (string.IsNullOrEmpty(folder))
                return folder;
            return Path.IsPathRooted(folder)
                ? folder
                : Path.GetFullPath(Path.Combine(ProjectRootPath, folder));
        }

        #endregion

        #region UI Creation

        /// <summary>
        /// Creates and returns the visual element containing the configuration UI for this agent.
        /// </summary>
        public VisualElement? CreateUI(VisualElement container)
        {
            var root = new UITemplate<VisualElement>("Editor/UI/uxml/agents/AiAgentTemplateConfig.uxml").Value;

            Root = root;
            ContainerUnderHeader = root.Q<VisualElement>("containerUnderHeader") ?? throw new NullReferenceException("VisualElement 'containerUnderHeader' not found in UI.");
            ContainerAlert = root.Q<VisualElement>("containerAlert") ?? throw new NullReferenceException("VisualElement 'containerAlert' not found in UI.");
            ContainerHttp = root.Q<VisualElement>("containerHttp") ?? throw new NullReferenceException("VisualElement 'containerHttp' not found in UI.");
            ContainerStdio = root.Q<VisualElement>("containerStdio") ?? throw new NullReferenceException("VisualElement 'containerStdio' not found in UI.");
            ContainerSkills = root.Q<VisualElement>("containerSkills") ?? throw new NullReferenceException("VisualElement 'containerSkills' not found in UI.");

            SetAgentName(_configurator.AgentName);
            SetAgentIcon();
            SetupOpenButton();
            SetupHeaderLinks();
            SetupSignInChip();
            BuildTransportSections();
            SetupSkillsUI();
            SetupAlertPanel();
            SetTransportMethod(UnityMcpPluginEditor.TransportMethod);

            McpWindowBase.EnableSmoothFoldoutTransitions(root);
            return root;
        }

        private void SetAgentName(string name)
        {
            var nameLabel = Root!.Q<Label>("agentName") ?? throw new NullReferenceException("Label 'agentName' not found in UI.");
            nameLabel.text = name;
        }

        private void SetAgentIcon()
        {
            var agentIcon = Root!.Q<VisualElement>("agentIcon") ?? throw new NullReferenceException("VisualElement 'agentIcon' not found in UI.");

            var iconName = _configurator.IconName;
            if (string.IsNullOrEmpty(iconName))
            {
                agentIcon.style.display = DisplayStyle.None;
                return;
            }

            var iconPaths = EditorAssetLoader.GetEditorAssetPaths($"Editor/Gizmos/ai-agents/{iconName}");
            var icon = EditorAssetLoader.LoadAssetAtPath<Texture2D>(iconPaths);

            agentIcon.style.backgroundImage = icon == null ? null : new StyleBackground(icon);
            agentIcon.style.display = icon == null ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void SetupOpenButton()
        {
            var button = Root!.Q<Button>("btnOpenAgent");
            if (button == null) return;
            button.style.display = AgentLauncher.CanLaunch(AgentId) ? DisplayStyle.Flex : DisplayStyle.None;
            button.text = "Open " + AgentName;
            button.tooltip = "Open " + AgentName + " in this Unity project's folder.";
            button.clicked += async () =>
            {
                button.SetEnabled(false);
                var error = await AgentLauncher.LaunchAsync(AgentId, ProjectRootPath);
                MainThread.Instance.Run(() =>
                {
                    button.SetEnabled(true);
                    if (error != null) EditorUtility.DisplayDialog("Could not open " + AgentName, error, "OK");
                });
            };
        }

        /// <summary>
        /// Renders the header open-URL links from the shared DTO's <see cref="AgentConfig.AgentConfiguratorDescription.Links"/>
        /// onto the existing download / tutorial label slots. Each link is a
        /// <see cref="AgentConfig.ConfigurationItemKind.Link"/> carrying a display label + URL — this is the
        /// Link-element rendering added for DTO parity. When the configurator emits no links
        /// (e.g. the Custom agent) the whole links row is hidden, mirroring the old
        /// <c>DisableLinksContainer()</c> behaviour.
        /// </summary>
        private void SetupHeaderLinks()
        {
            var linksContainer = Root!.Q<VisualElement>("linksContainer");
            var downloadLink = Root!.Q<Label>("downloadLink");
            var tutorialSeparator = Root!.Q<Label>("tutorialSeparator");
            var tutorialLink = Root!.Q<Label>("tutorialLink");

            // Describe() carries the engine-agnostic link list; transport choice does not affect links.
            var links = _configurator.BuildLinks();

            if (links.Count == 0)
            {
                if (linksContainer != null)
                    linksContainer.style.display = DisplayStyle.None;
                return;
            }

            // Link[0] → download slot, Link[1] → tutorial slot (mirrors the original two-link header).
            var download = links.Count > 0 ? links[0] : null;
            var tutorial = links.Count > 1 ? links[1] : null;

            if (downloadLink != null)
            {
                if (download != null && !string.IsNullOrEmpty(download.Url))
                {
                    downloadLink.text = download.Text;
                    downloadLink.style.display = DisplayStyle.Flex;
                    var url = download.Url!;
                    downloadLink.RegisterCallback<ClickEvent>(_ => Application.OpenURL(url));
                }
                else
                {
                    downloadLink.style.display = DisplayStyle.None;
                }
            }

            if (tutorial != null && !string.IsNullOrEmpty(tutorial.Url))
            {
                if (tutorialLink != null)
                {
                    tutorialLink.text = tutorial.Text;
                    tutorialLink.style.display = DisplayStyle.Flex;
                    var url = tutorial.Url!;
                    tutorialLink.RegisterCallback<ClickEvent>(_ => Application.OpenURL(url));
                }
                if (tutorialSeparator != null)
                    tutorialSeparator.style.display = DisplayStyle.Flex;
            }
            else
            {
                if (tutorialLink != null) tutorialLink.style.display = DisplayStyle.None;
                if (tutorialSeparator != null) tutorialSeparator.style.display = DisplayStyle.None;
            }
        }

        /// <summary>
        /// Builds both transport containers (stdio + http) from the shared DTO. Each transport's
        /// <see cref="AgentConfig.AiAgentConfigurator.Describe"/> yields ordered sections; the
        /// configure/remove status row is prepended so the user can write/remove the MCP entry.
        /// </summary>
        private void BuildTransportSections()
        {
            BuildTransportContainer(ContainerStdio!, TransportMethod.stdio);
            BuildTransportContainer(ContainerHttp!, TransportMethod.streamableHttp);
        }

        private void BuildTransportContainer(VisualElement container, TransportMethod transport)
        {
            container.Clear();

            var settings = CurrentSettings();
            var description = _configurator.Describe(settings, transport);

            // Configure/Remove status row — only for agents that have a detectable config
            // (the Custom configurator's GetStatus is always NotConfigured and it has no
            // writable config file, so it gets no status row, matching the old behaviour).
            if (HasDetectableConfig)
                container.Add(BuildConfigureStatusRow(transport, settings, description.SetupKind));

            // Inline hint for agents that read their MCP config only at startup (stdio, Claude Desktop).
            if (description.RestartNotice != null)
                container.Add(TemplateLabelDescription(description.RestartNotice));

            foreach (var section in description.Sections)
                container.Add(BuildSection(section, transport));
        }

        /// <summary>
        /// True when the configurator exposes a real, writable config file. The Custom agent
        /// throws from its config builders (no detectable file), so it is excluded from the
        /// Configure/Remove status row and reconfigure detection.
        /// </summary>
        private bool HasDetectableConfig => IsDetectable(_configurator);

        private static bool IsDetectable(AgentConfig.AiAgentConfigurator configurator)
            => configurator is not AgentConfig.Impl.CustomConfigurator;

        private VisualElement BuildSection(AgentConfig.ConfigurationSection section, TransportMethod transport)
        {
            var foldout = section.ExpandedFirst ? TemplateFoldoutFirst(section.Heading) : TemplateFoldout(section.Heading);
            foreach (var item in section.Items)
            {
                // The Custom agent's editable skills path is owned by the dedicated skills section
                // (SetupCustomSkillsUI — it adds the auto-generate toggle + Generate button the DTO
                // EditableField can't), matching the old single-field behaviour. The shared
                // CustomConfigurator.BuildSections still emits the editable field (+ its "Skills
                // output path (editable):" label) for engines that have no separate skills UI, so
                // skip that pair here to avoid rendering the field twice.
                if (_configurator is AgentConfig.Impl.CustomConfigurator && IsCustomSkillsPathItem(item))
                    continue;

                var element = BuildItem(item);
                if (element != null)
                    foldout.Add(element);
            }
            return foldout;
        }

        /// <summary>
        /// True for the shared <see cref="AgentConfig.Impl.CustomConfigurator"/>'s editable
        /// skills-path items — the <see cref="AgentConfig.ConfigurationItemKind.EditableField"/>
        /// and its preceding "Skills output path (editable):" description. These are rendered by
        /// the dedicated <see cref="SetupCustomSkillsUI"/> instead, so the section walk skips them.
        /// </summary>
        private static bool IsCustomSkillsPathItem(AgentConfig.ConfigurationItem item)
            => item.Kind == AgentConfig.ConfigurationItemKind.EditableField
                || (item.Kind == AgentConfig.ConfigurationItemKind.Description
                    && item.Text == "Skills output path (editable):");

        /// <summary>
        /// Maps a single shared <see cref="AgentConfig.ConfigurationItem"/> onto a Unity element.
        /// The kind vocabulary matches the Unity Template* elements 1:1; Link and EditableField are
        /// the two additions made for DTO parity.
        /// </summary>
        private VisualElement? BuildItem(AgentConfig.ConfigurationItem item)
        {
            switch (item.Kind)
            {
                case AgentConfig.ConfigurationItemKind.Description:
                    return TemplateLabelDescription(item.Text);
                case AgentConfig.ConfigurationItemKind.Warning:
                    return TemplateWarningLabel(item.Text);
                case AgentConfig.ConfigurationItemKind.Alert:
                    return TemplateAlertLabel(item.Text);
                case AgentConfig.ConfigurationItemKind.ReadOnlyField:
                    return TemplateTextFieldReadOnly(item.Text);
                case AgentConfig.ConfigurationItemKind.EditableField:
                    return BuildEditableField(item.Text);
                case AgentConfig.ConfigurationItemKind.Link:
                    return BuildLinkElement(item);
                default:
                    return TemplateLabelDescription(item.Text);
            }
        }

        /// <summary>
        /// An editable value field. Used by the Custom agent's editable skills path: edits are
        /// normalised + persisted through the same <see cref="UnityMcpPluginEditor.SkillsPath"/>
        /// setter the dedicated skills section uses, which also mirrors it onto the shared
        /// configurator so a later <c>Describe()</c> renders the persisted value.
        /// </summary>
        private VisualElement BuildEditableField(string value)
        {
            var field = new TextField { value = value };
            field.style.flexGrow = 1;
            field.style.flexShrink = 1;
            field.style.minWidth = 0;
            field.RegisterValueChangedCallback(evt =>
            {
                UnityMcpPluginEditor.SkillsPath = evt.newValue;
                UnityMcpPluginEditor.Instance.Save();

                var normalized = UnityMcpPluginEditor.SkillsPath;
                if (normalized != evt.newValue)
                    field.SetValueWithoutNotify(normalized);
            });
            return field;
        }

        /// <summary>
        /// A clickable open-URL link rendered inside a section (the DTO Link kind). Reuses the
        /// same link-label styling as the header links.
        /// </summary>
        private VisualElement BuildLinkElement(AgentConfig.ConfigurationItem item)
        {
            var label = new Label(item.Text);
            label.AddToClassList("section-desc");
            label.AddToClassList("link-label");
            if (!string.IsNullOrEmpty(item.Url))
            {
                var url = item.Url!;
                label.RegisterCallback<ClickEvent>(_ => Application.OpenURL(url));
            }
            return label;
        }

        #endregion

        #region Sign-in chip (mcp-authorize design 06)

        internal const string USS_ChipSignedIn = "signin-chip--in";
        internal const string USS_ChipSignedOut = "signin-chip--out";

        /// <summary>
        /// Pure mapping of the machine-credential sign-in state (PR2's
        /// <see cref="AccountCredentialService.IsSignedIn"/>) to the header chip's label + USS
        /// modifier. Signed in → Cloud configs carry this project's key; signed out → the configs are
        /// URL-only until the user signs in (device flow).
        /// </summary>
        internal static (string Text, string UssClass) ComputeSignInChip(bool isSignedIn)
            => isSignedIn
                ? ("Signed in", USS_ChipSignedIn)
                : ("Not signed in", USS_ChipSignedOut);

        /// <summary>
        /// The status-row line saying which credential a Cloud HTTP config carries. Never renders key material.
        /// </summary>
        internal static string DescribeKeyState(bool isSignedIn, bool hasKey)
        {
            if (hasKey)
                return "Project key in use — agent configs carry this project's key.";
            return isSignedIn
                ? "No project key — configs are URL-only (the agent signs in itself)."
                : "No project key — configs are URL-only. Sign in to write a project key.";
        }

        /// <summary>
        /// Populates the header sign-in chip from the shared machine-credential store. The chip is
        /// meaningful only for agents that write a real (OAuth-capable) config, so the Custom agent
        /// (no writable config) shows none — mirroring the <see cref="HasDetectableConfig"/> gate.
        /// </summary>
        private void SetupSignInChip()
        {
            var chip = Root!.Q<Label>("signInChip");
            if (chip == null)
                return;

            if (!HasDetectableConfig)
            {
                chip.style.display = DisplayStyle.None;
                return;
            }

            var (text, ussClass) = ComputeSignInChip(AccountCredentialService.IsSignedIn);
            chip.text = text;
            chip.EnableInClassList(USS_ChipSignedIn, ussClass == USS_ChipSignedIn);
            chip.EnableInClassList(USS_ChipSignedOut, ussClass == USS_ChipSignedOut);
            chip.style.display = DisplayStyle.Flex;
        }

        #endregion

        #region Configure / Remove status row

        /// <summary>Non-null while a project-key get-or-mint / regenerate runs off the main thread (the status text shown).</summary>
        private string? _busyText;

        /// <summary>The outcome of the last project-key action, shown in the key row until the next action.</summary>
        private string? _keyMessage;

        /// <param name="settings">The container's snapshot (<see cref="CurrentSettings"/>), passed down so one refresh
        /// reads the project-key cache once per container instead of once per element.</param>
        /// <param name="setupKind">How the user sets the agent up for <paramref name="transport"/>
        /// (<see cref="AgentConfig.AgentConfiguratorDescription.SetupKind"/>): only <c>ConfigFile</c> offers Configure;
        /// <c>Unsupported</c> keeps Remove for a stale entry; <c>Manual</c> (steps in the agent's own UI) shows a neutral
        /// status and no buttons.</param>
        private VisualElement BuildConfigureStatusRow(TransportMethod transport, AgentConfig.AgentConfiguratorSettings settings, AgentConfig.AgentSetupKind setupKind)
        {
            var root = new UITemplate<VisualElement>("Editor/UI/uxml/agents/elements/TemplateConfigureStatus.uxml").Value;
            var statusText = root.Q<Label>("configureStatusText") ?? throw new NullReferenceException("Label 'configureStatusText' not found in UI.");
            var btnConfigure = root.Q<Button>("btnConfigure") ?? throw new NullReferenceException("Button 'btnConfigure' not found in UI.");
            var btnRemove = root.Q<Button>("btnRemoveConfig") ?? throw new NullReferenceException("Button 'btnRemoveConfig' not found in UI.");
            var keyRow = root.Q<VisualElement>("projectKeyRow") ?? throw new NullReferenceException("VisualElement 'projectKeyRow' not found in UI.");
            var keyStatusText = root.Q<Label>("projectKeyStatusText") ?? throw new NullReferenceException("Label 'projectKeyStatusText' not found in UI.");
            var btnRegenerate = root.Q<Button>("btnRegenerateKey") ?? throw new NullReferenceException("Button 'btnRegenerateKey' not found in UI.");

            btnRemove.tooltip = $"Remove the MCP entry from {AgentName}'s config file";
            btnRemove.RegisterCallback<ClickEvent>(_ =>
            {
                var freshConfig = GetConfig(CurrentSettings(), transport);
                // Removing a stale entry of an unsupported transport still changes the file the agent reads at startup.
                if (freshConfig.Unconfigure())
                    NotifyRestart(_configurator.SupportsTransport(transport) ? transport : TransportMethod.stdio);
                RefreshConfigurationUI();
            });

            // Manual setup (steps in the agent's own UI) writes no file: a neutral status, no path, Configure or key row.
            // Remove stays only for a stale entry an older version wrote there (e.g. the HTTP entry Claude Desktop skips).
            if (setupKind == AgentConfig.AgentSetupKind.Manual)
            {
                statusText.text = ComputeStatusText(_busyText, setupKind, isConfigured: false, transport);
                btnConfigure.style.display = DisplayStyle.None;
                btnRemove.style.display = HasStaleEntry(settings) ? DisplayStyle.Flex : DisplayStyle.None;
                return root;
            }

            var config = GetConfig(settings, transport);

            var pathLabel = root.Q<Label>("labelConfigPath");
            if (pathLabel != null)
            {
                pathLabel.text = ToDisplayPath(config.ConfigPath);
                pathLabel.tooltip = config.ConfigPath;
            }

            UpdateStatusRow(statusText, btnConfigure, btnRemove, transport, settings, setupKind);

            btnConfigure.tooltip = $"Write the MCP entry into {AgentName}'s config file";
            btnConfigure.RegisterCallback<ClickEvent>(_ => ConfigureTransport(transport));

            // Cloud HTTP only: which credential the config carries + "Regenerate key" (project-keys contract §7).
            // stdio and the local server are unchanged, so they keep the row hidden.
            if (transport == TransportMethod.streamableHttp && IsCloud(settings) && setupKind == AgentConfig.AgentSetupKind.ConfigFile)
                ShowProjectKeyRow(keyRow, keyStatusText, btnRegenerate, settings);

            return root;
        }

        /// <summary>
        /// Fills the project-key row declared in <c>TemplateConfigureStatus.uxml</c>. The row lives in the same column
        /// as the Configure row, with the same layout, so the Regenerate button's right edge matches Configure's.
        /// </summary>
        private void ShowProjectKeyRow(VisualElement keyRow, Label keyStatusText, Button btnRegenerate, AgentConfig.AgentConfiguratorSettings settings)
        {
            var isSignedIn = AccountCredentialService.IsSignedIn;
            keyStatusText.text = _keyMessage ?? DescribeKeyState(isSignedIn, settings.HasProjectKey);

            // Regenerating needs a login (it mints with the account's token); signed out there is nothing to press.
            if (isSignedIn)
            {
                btnRegenerate.clicked += RegenerateProjectKey;
                btnRegenerate.SetEnabled(_busyText == null);
                btnRegenerate.style.display = DisplayStyle.Flex;
            }
            keyRow.style.display = DisplayStyle.Flex;
        }

        private AgentConfig.AiAgentConfig GetConfig(AgentConfig.AgentConfiguratorSettings settings, TransportMethod transport)
            => transport == TransportMethod.stdio
                ? _configurator.GetStdioConfig(settings)
                // The shared resolver: local `token` mode and Cloud-with-project-key write the Bearer header, every
                // other case the credential-free URL-only config. Status checks pass the SAME settings, so what is
                // written always reads back as Configured.
                : _configurator.GetHttpConfig(settings, credentialMode: settings.ResolveHttpCredentialMode());

        /// <summary>
        /// Writes this agent's config for <paramref name="transport"/>. Cloud HTTP first obtains the project key
        /// OFF the main thread (the cache write can wait ~75 s on the cross-process lock), then writes on the main
        /// thread; a failed mint (signed out, feature off, network) writes the URL-only config — never an error.
        /// </summary>
        private void ConfigureTransport(TransportMethod transport)
        {
            // Never write an entry the agent rejects (Claude Desktop skips an HTTP entry in its config file).
            if (!_configurator.SupportsTransport(transport))
            {
                Debug.LogWarning($"[AI Game Developer] {AgentName} does not support the {transport} transport; its MCP config was not written.");
                RefreshConfigurationUI();
                return;
            }

            var settings = AgentConfiguratorSettingsFactory.Create();
            // No project key outside Cloud http, and none can be minted while signed out — write synchronously,
            // without the busy round-trip: the local config, or (signed out) the still-valid cached key / URL-only.
            if (transport == TransportMethod.stdio || !IsCloud(settings) || !AccountCredentialService.IsSignedIn)
            {
                if (GetConfig(WithKnownProjectKey(settings), transport).Configure())
                    NotifyRestart(transport);
                RefreshConfigurationUI();
                return;
            }

            RunProjectKeyAction(
                "Obtaining the project key...",
                () => ProjectKeyService.GetOrMintAsync(settings.ProjectPin, settings.ProjectRootPath),
                key =>
                {
                    if (GetConfig(settings.WithProjectKey(key), transport).Configure())
                        NotifyRestart(transport);
                    return null;
                });
        }

        /// <summary>
        /// "Regenerate key" (project-keys contract §7): mint a fresh key (the provider overwrites the cache entry and
        /// revokes the replaced key), then rewrite every agent's HTTP config that carried the previous credential.
        /// A failed regenerate changes nothing.
        /// </summary>
        private void RegenerateProjectKey()
        {
            var previous = CurrentSettings();
            RunProjectKeyAction(
                "Regenerating the project key...",
                () => ProjectKeyService.RegenerateAsync(previous.ProjectPin, previous.ProjectRootPath),
                key =>
                {
                    if (key == null)
                        return "Could not regenerate the project key (sign-in or server unavailable) — nothing was changed.";
                    var (rewritten, failed) = RewriteHttpConfigs(previous, previous.WithProjectKey(key));
                    // The provider has already revoked the previous key, so a config that could not be rewritten
                    // still carries a dead credential — say so instead of reporting only the successes.
                    return failed == 0
                        ? $"Project key regenerated — {rewritten} agent config(s) rewritten."
                        : $"Project key regenerated — {rewritten} agent config(s) rewritten, {failed} could not be rewritten and still carry the revoked key; press Configure on those agents (see the Console).";
                });
        }

        /// <summary>
        /// Rewrites, for every agent, the HTTP config that currently matches <paramref name="previous"/> (it carries
        /// the replaced key, or is the URL-only config) so it carries <paramref name="next"/>'s key. Agents configured
        /// for stdio, or not configured at all, are left untouched.
        /// </summary>
        private static (int Rewritten, int Failed) RewriteHttpConfigs(AgentConfig.AgentConfiguratorSettings previous, AgentConfig.AgentConfiguratorSettings next)
        {
            var rewritten = 0;
            var failed = 0;
            foreach (var configurator in AgentConfig.AiAgentConfiguratorRegistry.All)
            {
                // An agent without HTTP support keeps any stale HTTP entry as is: rewriting it would not make it work.
                if (!IsDetectable(configurator) || !configurator.SupportsTransport(TransportMethod.streamableHttp))
                    continue;
                try
                {
                    if (!configurator.GetHttpConfig(previous, credentialMode: previous.ResolveHttpCredentialMode()).IsConfigured())
                        continue;
                    if (configurator.GetHttpConfig(next, credentialMode: next.ResolveHttpCredentialMode()).Configure())
                        rewritten++;
                    else
                    {
                        failed++;
                        Debug.LogWarning($"[AI Game Developer] Could not rewrite {configurator.AgentName}'s MCP config with the regenerated project key.");
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    Debug.LogWarning($"[AI Game Developer] Could not rewrite {configurator.AgentName}'s MCP config with the regenerated project key: {ex.Message}");
                }
            }
            return (rewritten, failed);
        }

        /// <summary>
        /// Shows <paramref name="busyText"/> while <paramref name="resolve"/> (which runs on the thread pool)
        /// completes, then marshals back to the main thread via <c>MainThread.Instance.RunAsync</c>
        /// (<c>EditorApplication.update</c>-based, so it also lands while the editor is unfocused) to run
        /// <paramref name="apply"/>, whose return value (if any) becomes the key row's message.
        /// </summary>
        private async void RunProjectKeyAction(string busyText, Func<Task<string?>> resolve, Func<string?, string?> apply)
        {
            if (_busyText != null)
                return; // one project-key action at a time (the alert-panel buttons are not disabled while busy)
            _busyText = busyText;
            _keyMessage = null;
            RefreshConfigurationUI();

            var key = await resolve().ConfigureAwait(false); // ProjectKeyService never throws.
            await com.IvanMurzak.Unity.MCP.Runtime.Utils.UnityMainThread.RunAsyncThroughModalWindows(() =>
            {
                _busyText = null;
                try
                {
                    _keyMessage = apply(key);
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    _keyMessage = $"Failed to write the MCP config: {ex.Message}";
                }
                RefreshConfigurationUI();
            });
        }

        private void UpdateStatusRow(Label statusText, Button btnConfigure, Button btnRemove, TransportMethod transport, AgentConfig.AgentConfiguratorSettings settings, AgentConfig.AgentSetupKind setupKind)
        {
            var transportSupported = setupKind == AgentConfig.AgentSetupKind.ConfigFile;
            // Detect against the SAME config the Configure button writes (token/key-aware) so a Bearer config
            // reads back as Configured, not spuriously reconfigure-needed. An unsupported transport is never Configured.
            var isConfigured = transportSupported && GetConfig(settings, transport).IsConfigured();
            var anyConfigured = transportSupported ? _configurator.IsDetected(settings) : HasStaleEntry(settings);

            statusText.text = ComputeStatusText(_busyText, setupKind, isConfigured, transport);
            btnConfigure.text = isConfigured ? "Reconfigure" : "Configure";
            btnConfigure.EnableInClassList("btn-primary", !isConfigured);
            btnConfigure.SetEnabled(_busyText == null);
            btnConfigure.style.display = transportSupported ? DisplayStyle.Flex : DisplayStyle.None;
            btnRemove.SetEnabled(_busyText == null);
            btnRemove.style.display = anyConfigured ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// Whether the agent's config file holds an entry that is not the working stdio one. Unconfigure removes the
        /// agent's entry whatever transport wrote it, so a row that cannot Configure offers Remove only in this case.
        /// </summary>
        private bool HasStaleEntry(AgentConfig.AgentConfiguratorSettings settings)
            => _configurator.IsDetected(settings) && !_configurator.GetStdioConfig(settings).IsConfigured();

        /// <summary>The status-row text: the busy text, else whether the config for <paramref name="transport"/> is written.</summary>
        internal static string ComputeStatusText(string? busyText, AgentConfig.AgentSetupKind setupKind, bool isConfigured, TransportMethod transport)
        {
            if (busyText != null)
                return busyText;
            var transportText = transport switch
            {
                TransportMethod.stdio => "stdio",
                TransportMethod.streamableHttp => "http",
                _ => "unknown"
            };
            if (setupKind == AgentConfig.AgentSetupKind.Manual)
                return "Manual setup (follow the steps below)";
            if (setupKind == AgentConfig.AgentSetupKind.Unsupported)
                return $"Not supported ({transportText})";
            return isConfigured ? $"Configured ({transportText})" : "Not configured";
        }

        /// <summary>
        /// Tells the user to restart the agent after its config was written or removed, when the agent reads its MCP
        /// config only at startup (<see cref="AgentConfig.AiAgentConfigurator.GetRestartNotice"/>).
        /// </summary>
        private void NotifyRestart(TransportMethod transport)
            => ShowRestartNotice(AgentName, _configurator.GetRestartNotice(transport), Application.isBatchMode,
                (title, message) => EditorUtility.DisplayDialog(title, message, "OK"));

        /// <summary>
        /// Shows <paramref name="notice"/> in a dialog, or logs it in batch mode (no dialog may block a headless editor
        /// or a test run). Returns whether the dialog was shown; a <c>null</c> notice shows nothing.
        /// </summary>
        internal static bool ShowRestartNotice(string agentName, string? notice, bool isBatchMode, Action<string, string> showDialog)
        {
            if (notice == null)
                return false;
            if (isBatchMode)
            {
                Debug.Log($"[AI Game Developer] {notice}");
                return false;
            }
            showDialog($"Restart {agentName}", notice);
            return true;
        }

        #endregion

        #region Alert panel

        private void SetupAlertPanel()
        {
            if (ContainerAlert == null)
                return;

            ContainerAlert.Clear();

            if (!HasDetectableConfig)
            {
                // Custom configurator: skills-only alert (mirrors the old CustomConfigurator override).
                _alertPanel = new AlertPanel(
                    "Setup Required",
                    "Skills should be configured for AI agents to work properly:"
                );
                _alertPanel.AddItem("• Enable Auto-generate Skills below", "alert-frame-item-recommended");
                _alertPanel.SetButton("Enable Skills", EnableAutoGenerateSkills);
                ContainerAlert.Add(_alertPanel.Root);
                UpdateAlertPanel();
                return;
            }

            _alertPanel = new AlertPanel(
                "Setup Required",
                "At least one of the following must be configured:"
            );

            if (SupportsSkills)
            {
                _alertPanel.AddItem("• Skills (Recommended)", "alert-frame-item-recommended");
                _alertPanel.AddItem("• MCP Configuration");
                _alertPanel.SetButton("Enable Skills", EnableAutoGenerateSkills);
            }
            else
            {
                _alertPanel.AddItem("• MCP Configuration");
                _alertPanel.SetButton("Configure", ConfigureActiveTransport);
            }

            ContainerAlert.Add(_alertPanel.Root);

            _reconfigureAlertPanel = new AlertPanel(
                "Reconfiguration Required",
                "Connection settings have changed. The existing MCP configuration is outdated and needs to be updated."
            );
            _reconfigureAlertPanel.SetButton("Reconfigure", ReconfigureActiveTransport);
            ContainerAlert.Add(_reconfigureAlertPanel.Root);

            // No setup works for the active transport (e.g. Claude Desktop over local HTTP). The transport section below
            // holds the shared Describe() alert with the setup that does. A Manual setup (Claude Desktop in Cloud mode:
            // add a Claude connector) is a normal setup, so it gets no alert. A transport or mode switch rebuilds the
            // whole view, so the panel is added only for the setup kind active now.
            if (IsActiveTransportUnsupported(CurrentSettings()))
            {
                var unsupportedPanel = new AlertPanel("Transport Not Supported",
                    $"{AgentName} cannot use the selected transport. See the transport section below for the setup that works.");
                unsupportedPanel.Show(); // the template starts hidden
                ContainerAlert.Add(unsupportedPanel.Root);
            }

            UpdateAlertPanel();
        }

        private void UpdateAlertPanel()
        {
            if (_alertPanel == null)
                return;

            if (!HasDetectableConfig)
            {
                var hasCustomSkills = SupportsSkills && UnityMcpPluginEditor.IsAutoGenerateSkills(AgentId);
                _alertPanel.SetVisible(!hasCustomSkills);
                if (ContainerAlert != null)
                    ContainerAlert.style.display = !hasCustomSkills ? DisplayStyle.Flex : DisplayStyle.None;
                return;
            }

            var settings = CurrentSettings();
            var isMcpConfigured = _configurator.IsDetected(settings);
            var hasSkills = SupportsSkills && UnityMcpPluginEditor.IsAutoGenerateSkills(AgentId);
            var isSetupComplete = isMcpConfigured || hasSkills;
            var needsReconfigure = _configurator.GetStatus(settings, ActiveTransport) == AgentConfig.ConfiguratorStatus.ReconfigureNeeded;
            var setupKind = _configurator.GetSetupKind(settings, ActiveTransport);

            // "Setup Required" offers Configure, which only a config-file setup can do: Manual steps live in the transport
            // section and the Unsupported alert replaces it.
            var showSetupRequired = !isSetupComplete && setupKind == AgentConfig.AgentSetupKind.ConfigFile;
            _alertPanel.SetVisible(showSetupRequired);
            var unsupported = IsActiveTransportUnsupported(settings);
            _reconfigureAlertPanel?.SetVisible(needsReconfigure);

            if (ContainerAlert != null)
                ContainerAlert.style.display = (showSetupRequired || needsReconfigure || unsupported)
                    ? DisplayStyle.Flex
                    : DisplayStyle.None;
        }

        /// <summary>No setup works for the active transport; SupportsTransport first, so a supported one costs nothing.</summary>
        private bool IsActiveTransportUnsupported(AgentConfig.AgentConfiguratorSettings settings)
            => !_configurator.SupportsTransport(ActiveTransport)
                && _configurator.GetSetupKind(settings, ActiveTransport) == AgentConfig.AgentSetupKind.Unsupported;

        private void ConfigureActiveTransport() => ConfigureTransport(ActiveTransport);

        private void ReconfigureActiveTransport()
        {
            if (GetConfig(CurrentSettings(), ActiveTransport).IsDetected())
                ConfigureTransport(ActiveTransport);
            else
                RefreshConfigurationUI();
        }

        /// <summary>
        /// Rebuilds the transport containers (so the Configure/Remove status rows and any
        /// reconfigure-alert section re-evaluate against current on-disk state) and refreshes
        /// the alert panel. Called after any configure/remove/reconfigure action.
        /// </summary>
        private void RefreshConfigurationUI()
        {
            if (ContainerStdio != null) BuildTransportContainer(ContainerStdio, TransportMethod.stdio);
            if (ContainerHttp != null) BuildTransportContainer(ContainerHttp, TransportMethod.streamableHttp);
            SetTransportMethod(UnityMcpPluginEditor.TransportMethod);
            UpdateAlertPanel();
        }

        #endregion

        #region Skills UI

        private void SetupSkillsUI()
        {
            if (ContainerSkills == null)
                return;

            // The Custom configurator keeps its editable-path skills layout (parity with the
            // former CustomConfigurator.SetupSkillsUI override).
            if (!HasDetectableConfig)
            {
                SetupCustomSkillsUI();
                return;
            }

            var section = TemplateSkillsSection();
            var pathLabel = section.Q<Label>("labelSkillsPath");
            var toggleAutoGenerate = section.Q<Toggle>("toggleAutoGenerateSkills");
            var btnGenerate = section.Q<Button>("btnGenerateSkills");
            var unsupportedLabel = section.Q<Label>("labelSkillsUnsupported");

            if (!SupportsSkills)
            {
                pathLabel.parent.style.display = DisplayStyle.None;
                toggleAutoGenerate.parent.parent.style.display = DisplayStyle.None;
                unsupportedLabel.style.display = DisplayStyle.Flex;
                unsupportedLabel.SetEnabled(false);
                ContainerSkills.Add(section);
                return;
            }

            unsupportedLabel.style.display = DisplayStyle.None;

            var absoluteSkillsPath = ResolveAbsoluteSkillsPath(SkillsPath!);
            pathLabel.text = ToDisplayPath(absoluteSkillsPath);
            pathLabel.tooltip = absoluteSkillsPath;

            toggleAutoGenerate.SetValueWithoutNotify(UnityMcpPluginEditor.IsAutoGenerateSkills(AgentId));
            toggleAutoGenerate.RegisterValueChangedCallback(evt =>
            {
                UnityMcpPluginEditor.SetAutoGenerateSkills(AgentId, evt.newValue);
                UnityMcpPluginEditor.SkillsPath = SkillsPath!;
                UnityMcpPluginEditor.Instance.Save();

                if (evt.newValue)
                    UnityMcpPluginEditor.Instance.McpPluginInstance!.GenerateSkillFiles(UnityMcpPluginEditor.ProjectRootPath);

                UpdateAlertPanel();
            });

            btnGenerate.RegisterCallback<ClickEvent>(_ =>
            {
                UnityMcpPluginEditor.SkillsPath = SkillsPath!;
                UnityMcpPluginEditor.Instance.Save();
                UnityMcpPluginEditor.Instance.McpPluginInstance!.GenerateSkillFiles(UnityMcpPluginEditor.ProjectRootPath);
            });

            ContainerSkills.Add(section);
        }

        private void SetupCustomSkillsUI()
        {
            ContainerUnderHeader!.style.marginBottom = 4;

            var section = TemplateSkillsSection();
            var pathLabel = section.Q<Label>("labelSkillsPath");
            var toggleAutoGenerate = section.Q<Toggle>("toggleAutoGenerateSkills");
            var btnGenerate = section.Q<Button>("btnGenerateSkills");
            var unsupportedLabel = section.Q<Label>("labelSkillsUnsupported");

            unsupportedLabel.style.display = DisplayStyle.None;

            // Editable path field (custom agent's editable skills path), persisted through the
            // SkillsPath setter so the on-disk config stays portable, mirroring the shared
            // CustomConfigurator's EditableSkillsPath.
            var headerRow = pathLabel.parent;
            var inputPath = new TextField { value = UnityMcpPluginEditor.SkillsPath };
            inputPath.style.flexGrow = 1;
            inputPath.style.flexShrink = 1;
            inputPath.style.minWidth = 0;
            inputPath.RegisterValueChangedCallback(evt =>
            {
                UnityMcpPluginEditor.SkillsPath = evt.newValue;
                UnityMcpPluginEditor.Instance.Save();

                var normalized = UnityMcpPluginEditor.SkillsPath;
                if (normalized != evt.newValue)
                    inputPath.SetValueWithoutNotify(normalized);
            });
            headerRow.Remove(pathLabel);
            headerRow.Add(inputPath);

            toggleAutoGenerate.SetValueWithoutNotify(UnityMcpPluginEditor.IsAutoGenerateSkills(AgentId));
            toggleAutoGenerate.RegisterValueChangedCallback(evt =>
            {
                UnityMcpPluginEditor.SetAutoGenerateSkills(AgentId, evt.newValue);
                UnityMcpPluginEditor.Instance.Save();

                if (evt.newValue)
                    UnityMcpPluginEditor.Instance.McpPluginInstance!.GenerateSkillFiles(UnityMcpPluginEditor.ProjectRootPath);

                UpdateAlertPanel();
            });

            btnGenerate.RegisterCallback<ClickEvent>(_ =>
            {
                UnityMcpPluginEditor.Instance.McpPluginInstance!.GenerateSkillFiles(UnityMcpPluginEditor.ProjectRootPath);
            });

            ContainerSkills!.Add(section);
        }

        private void EnableAutoGenerateSkills()
        {
            UnityMcpPluginEditor.SetAutoGenerateSkills(AgentId, true);
            UnityMcpPluginEditor.SkillsPath = SkillsPath!;
            UnityMcpPluginEditor.Instance.Save();

            var mcpPluginInstance = UnityMcpPluginEditor.Instance.McpPluginInstance;
            if (mcpPluginInstance != null)
                mcpPluginInstance.GenerateSkillFiles(UnityMcpPluginEditor.ProjectRootPath);

            var toggleAutoGenerate = Root?.Q<Toggle>("toggleAutoGenerateSkills");
            toggleAutoGenerate?.SetValueWithoutNotify(true);

            RefreshConfigurationUI();
        }

        #endregion

        #region Transport switching

        /// <summary>
        /// Shows the container matching the active transport and hides the other, mirroring the
        /// former configurator's <c>SetTransportMethod</c>.
        /// </summary>
        public void SetTransportMethod(TransportMethod transportMethod)
        {
            if (ContainerStdio == null || ContainerHttp == null)
                return;

            ContainerStdio.style.display = transportMethod == TransportMethod.stdio
                ? DisplayStyle.Flex
                : DisplayStyle.None;

            ContainerHttp.style.display = transportMethod != TransportMethod.stdio
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }

        #endregion
    }
}
