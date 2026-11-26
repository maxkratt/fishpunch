using System;
using UnityEditor;
using UnityEngine;

namespace FishNet.Transporting.FishPunch.Editing
{
    /// <summary>
    /// The FishPunch Transport inspector. A status box tinted by state heads it, then Facepunch.Steamworks' install state with an import
    /// button, and while a server runs, how clients reach it with a Copy button. Settings follow under Connection and Session, with the
    /// optional ticket authenticator beside them and Steam's process-wide settings in a collapsed Advanced section.
    /// </summary>
    [CustomEditor(typeof(FishPunchTransport))]
    [CanEditMultipleObjects]
    internal sealed class FishPunchTransportEditor : UnityEditor.Editor
    {
        #region Constants.
        private const double RefreshSeconds = 0.5;
        private const double CopiedFeedbackSeconds = 1.0;
        private const string FacepunchName = "Facepunch.Steamworks";
        /// <summary>
        /// The Facepunch.Steamworks releases page, for anyone who installs it themselves rather than from the sample.
        /// </summary>
        private const string FacepunchReleasesUrl = "https://github.com/Facepunch/Facepunch.Steamworks/releases";
        private const string SectionExpandedSessionKeyPrefix = "FishPunch.TransportSection.";
        private const string AuthenticatorTypeName = "FishNet.Transporting.FishPunch.SteamTicketAuthenticator, FishPunch.Steam";
        private const int SteamDefaultSendRateMinimumBytes = 128 * 1024;
        private const int SteamDefaultSendRateMaximumBytes = 256 * 1024;
        private const int SteamDefaultSendBufferBytes = 512 * 1024;
        private const int SteamDefaultTimeoutSeconds = 10;
        private const int KibibyteBytes = 1024;
        private const float UnitPadding = 4f;
        private const float FoldoutArrowWidth = 15f;
        private const float GroupSpacing = 6f;
        private const float StatusDotSize = 8f;
        private const float CopyButtonWidth = 64f;
        private const float StatusBoxHeight = 26f;
        private const float StatusPillHeight = 16f;
        private const float StatusCornerRadius = 4f;
        private const float StatusPadding = 8f;
        /// <summary>
        /// The inspector's side margins and scrollbar, taken from its full width to estimate the width the status detail wraps at.
        /// </summary>
        private const float InspectorMargins = 23f;
        private const float StatusFillAlpha = 0.12f;
        private const float StatusBorderAlpha = 0.35f;
        private static readonly Color StatusPillColor = new(0f, 0f, 0f, 0.25f);
        private static readonly Color RunningColor = new(0.35f, 0.75f, 0.4f);
        private static readonly Color ReadyColor = new(0.35f, 0.6f, 0.9f);
        private static readonly Color IdleColor = new(0.55f, 0.55f, 0.55f);
        private static readonly Color ProblemColor = new(0.9f, 0.65f, 0.25f);
        #endregion

        #region Private.
        private SteamStatus _steamStatus;
        private double _nextRefreshTime;
        private double _copiedUntilTime;
        private string _statusText = string.Empty;
        /// <summary>
        /// The explanation drawn under the status line when something needs the user's attention, or empty when nothing does.
        /// </summary>
        private string _statusDetailText = string.Empty;
        private Color _statusColor = IdleColor;
        private string _serverRowLabel = string.Empty;
        private string _serverRowText = string.Empty;
        private string _serverRowCopyText;
        #endregion

        public override bool RequiresConstantRepaint() => EditorApplication.isPlaying;

        private void OnEnable() => _nextRefreshTime = 0d;

        public override void OnInspectorGUI()
        {
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

            RefreshIfDue();
            DrawStatusBox();
            DrawImportButtons();
            DrawServerRow();

            serializedObject.Update();

            // The inspector shows one notice at a time, so the play mode note gives way to a problem the status box explains.
            if (Application.isPlaying && _statusDetailText.Length == 0)
                EditorGUILayout.HelpBox("Settings are read at each start, and Unity discards changes made while playing. Edit them in edit mode.", MessageType.None);

            DrawConnectionGroup();
            DrawSessionGroup();

            // Identity adds or removes a component and may end the pass, so the edits above are applied first.
            serializedObject.ApplyModifiedProperties();
            DrawIdentityGroup();

            serializedObject.Update();
            DrawAdvancedSection();
            serializedObject.ApplyModifiedProperties();
        }

        #region Status.
        /// <summary>
        /// Reads Steam's status and the transport's state twice a second, since reading the status allocates the player's name.
        /// </summary>
        private void RefreshIfDue()
        {
            double now = EditorApplication.timeSinceStartup;

            if (now < _nextRefreshTime)
                return;

            _nextRefreshTime = now + RefreshSeconds;
            _steamStatus = FishPunchTransport.GetSteamStatus();
            RefreshStatus();
            RefreshServerRow();
        }

        private void RefreshStatus()
        {
            FishPunchTransport transport = (FishPunchTransport)target;
            FacepunchInstall install = FacepunchDetector.Current;

            _statusDetailText = string.Empty;

            if (install.HasSteamworksNet)
            {
                _statusText = "Steamworks.NET conflicts with FishPunch";
                _statusDetailText = "Remove Steamworks.NET or Facepunch.Steamworks. Both declare the Steamworks namespace, so FishPunch stays off while both are present.";
                _statusColor = ProblemColor;

                return;
            }

            if (!install.IsInstalled)
            {
                _statusText = "Facepunch.Steamworks is not installed";
                _statusColor = ProblemColor;

                return;
            }

            if (install.IsOutdated)
            {
                _statusText = "Facepunch.Steamworks is outdated";
                _statusDetailText = $"Replace the copy at {install.Location} with 2.5.2 or later.";
                _statusColor = ProblemColor;

                return;
            }

            // Facepunch is loaded, but FishPunch.Steam has not compiled with the define yet.
            if (!FishPunchTransport.IsFacepunchInstalled)
            {
                _statusText = "Waiting for scripts to recompile";
                _statusDetailText = string.Empty;
                _statusColor = IdleColor;

                return;
            }

            if (!_steamStatus.IsInitialized)
            {
                _statusText = Application.isPlaying ? "Steam is not initialized" : "Ready · initialize Steam before starting";
                _statusDetailText = Application.isPlaying ? "Call SteamClient.Init, or SteamServer.Init on a dedicated server, before starting the transport." : string.Empty;
                _statusColor = Application.isPlaying ? ProblemColor : IdleColor;

                return;
            }

            bool isServerStarted = Application.isPlaying && transport.GetConnectionState(true) == LocalConnectionState.Started;
            bool isClientStarted = Application.isPlaying && transport.GetConnectionState(false) == LocalConnectionState.Started;
            string steamText = _steamStatus.IsClientInitialized ? $"App {_steamStatus.AppId} · {_steamStatus.PersonaName}" : "Game server";

            if (!isServerStarted && !isClientStarted)
            {
                _statusText = $"Steam running · {steamText} · idle";
                _statusColor = ReadyColor;

                return;
            }

            string roleText = isServerStarted && isClientStarted ? "hosting" : isServerStarted ? "server" : "client";
            _statusText = $"Steam running · {steamText} · {roleText}";
            _statusColor = RunningColor;
        }

        /// <summary>
        /// Reads how clients reach this peer's server: its SteamID, its fake address, or its port.
        /// </summary>
        private void RefreshServerRow()
        {
            _serverRowLabel = string.Empty;
            _serverRowText = string.Empty;
            _serverRowCopyText = null;

            FishPunchTransport transport = (FishPunchTransport)target;

            if (!Application.isPlaying || !_steamStatus.IsInitialized || transport.GetConnectionState(true) != LocalConnectionState.Started)
                return;

            switch (transport.Addressing)
            {
                case FishPunchAddressing.IpAddress:
                    // Clients need this machine's public address, which only the network knows, so only the port is shown.
                    _serverRowLabel = "Server's Port";
                    _serverRowText = $"UDP {transport.GetPort()}";

                    break;
                case FishPunchAddressing.FakeIp:
                    _serverRowLabel = "Server's Fake IP";
                    _serverRowText = string.IsNullOrEmpty(transport.FakeAddress) ? "Waiting for Steam to grant one" : transport.FakeAddress;
                    _serverRowCopyText = string.IsNullOrEmpty(transport.FakeAddress) ? null : transport.FakeAddress;

                    break;
                default:
                    _serverRowLabel = "Server's Steam ID";
                    _serverRowText = _steamStatus.SteamId.ToString();
                    _serverRowCopyText = _serverRowText;

                    break;
            }
        }

        /// <summary>
        /// Draws the status box: a rounded box tinted by state, holding a dot, the state, and the Facepunch version in a pill at the right,
        /// with the explanation of any problem wrapped beneath them.
        /// </summary>
        private void DrawStatusBox()
        {
            EditorGUILayout.Space(2f);

            float textIndent = StatusPadding * 2f + StatusDotSize;
            GUIContent detailContent = new(_statusDetailText);
            float detailWidth = EditorGUIUtility.currentViewWidth - InspectorMargins - textIndent - StatusPadding;
            float detailHeight = _statusDetailText.Length == 0 ? 0f : EditorStyles.wordWrappedMiniLabel.CalcHeight(detailContent, detailWidth) + StatusPadding;
            Rect fullRect = EditorGUILayout.GetControlRect(false, StatusBoxHeight + detailHeight);
            Rect boxRect = new(fullRect.x, fullRect.y, fullRect.width, StatusBoxHeight);

            if (Event.current.type == EventType.Repaint)
            {
                Color fillColor = new(_statusColor.r, _statusColor.g, _statusColor.b, StatusFillAlpha);
                Color borderColor = new(_statusColor.r, _statusColor.g, _statusColor.b, StatusBorderAlpha);

                GUI.DrawTexture(fullRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, fillColor, 0f, StatusCornerRadius);
                GUI.DrawTexture(fullRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, borderColor, 1f, StatusCornerRadius);
            }

            if (detailHeight > 0f)
                GUI.Label(new Rect(fullRect.x + textIndent, boxRect.yMax - 2f, fullRect.width - textIndent - StatusPadding, detailHeight), detailContent, EditorStyles.wordWrappedMiniLabel);

            Rect dotRect = new(boxRect.x + StatusPadding, boxRect.y + (boxRect.height - StatusDotSize) / 2f, StatusDotSize, StatusDotSize);
            GUI.DrawTexture(dotRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, _statusColor, 0f, StatusDotSize / 2f);

            FacepunchInstall install = FacepunchDetector.Current;
            string versionText = !install.IsInstalled ? $"No {FacepunchName}" : install.Version is null ? FacepunchName : $"{FacepunchName} {install.Version}";
            GUIContent versionContent = new(versionText);
            Vector2 versionSize = EditorStyles.miniLabel.CalcSize(versionContent);
            float pillWidth = versionSize.x + StatusPadding * 2f;
            Rect pillRect = new(boxRect.xMax - pillWidth - StatusPadding / 2f, boxRect.y + (boxRect.height - StatusPillHeight) / 2f, pillWidth, StatusPillHeight);

            GUI.DrawTexture(pillRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, StatusPillColor, 0f, StatusPillHeight / 2f);
            GUI.Label(new Rect(pillRect.x + StatusPadding, pillRect.y, versionSize.x, pillRect.height), versionContent, EditorStyles.miniLabel);

            float textX = dotRect.xMax + StatusPadding;
            EditorGUI.LabelField(new Rect(textX, boxRect.y, pillRect.x - textX - StatusPadding, boxRect.height), _statusText);
            EditorGUILayout.Space(2f);
        }

        /// <summary>
        /// Draws, while Facepunch.Steamworks is absent, a button that imports it and a link to its releases.
        /// </summary>
        private static void DrawImportButtons()
        {
            FacepunchInstall install = FacepunchDetector.Current;

            if (install.HasSteamworksNet || install.IsInstalled)
                return;

            if (GUILayout.Button($"Import {FacepunchInstaller.SampleDisplayName}", GUILayout.Height(28)))
                FacepunchInstaller.Import();

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();

                if (EditorGUILayout.LinkButton($"Or install {FacepunchName} yourself from GitHub"))
                    Application.OpenURL(FacepunchReleasesUrl);

                GUILayout.FlexibleSpace();
            }
        }

        /// <summary>
        /// Draws, while a server runs, how clients reach it, with a button that copies just the SteamID or fake address.
        /// </summary>
        private void DrawServerRow()
        {
            if (_serverRowLabel.Length == 0)
                return;

            Rect rowRect = EditorGUILayout.GetControlRect();
            float buttonWidth = _serverRowCopyText is null ? 0f : CopyButtonWidth + 4f;

            EditorGUI.LabelField(new Rect(rowRect.x, rowRect.y, rowRect.width - buttonWidth, rowRect.height), _serverRowLabel, _serverRowText);

            if (_serverRowCopyText is null)
                return;

            bool isCopiedShown = EditorApplication.timeSinceStartup < _copiedUntilTime;

            if (GUI.Button(new Rect(rowRect.xMax - CopyButtonWidth, rowRect.y, CopyButtonWidth, rowRect.height), isCopiedShown ? "Copied" : "Copy", EditorStyles.miniButton))
            {
                EditorGUIUtility.systemCopyBuffer = _serverRowCopyText;
                _copiedUntilTime = EditorApplication.timeSinceStartup + CopiedFeedbackSeconds;
            }
        }
        #endregion

        #region Settings.
        /// <summary>
        /// Draws the Connection group: the addressing and the fields it decides.
        /// </summary>
        private void DrawConnectionGroup()
        {
            SerializedProperty addressingProperty = serializedObject.FindProperty("_addressing");

            DrawHeader("Connection");
            EditorGUILayout.PropertyField(addressingProperty);

            if (addressingProperty.hasMultipleDifferentValues)
                return;

            FishPunchAddressing addressing = (FishPunchAddressing)addressingProperty.enumValueIndex;

            using (new EditorGUI.IndentLevelScope())
            {
                if (addressing == FishPunchAddressing.SteamId)
                    DrawProperty("_remoteSteamId", "Remote Steam ID");
                else
                    DrawProperty("_remoteAddress", addressing == FishPunchAddressing.FakeIp ? "Remote Fake IP" : "Remote Address");

                // A fake address carries the port Steam granted, so only the other two have a port to agree on.
                if (addressing != FishPunchAddressing.FakeIp)
                    DrawProperty("_port", addressing == FishPunchAddressing.SteamId ? "Virtual Port" : "Port");

                if (addressing == FishPunchAddressing.IpAddress)
                    DrawProperty("_bindAddress", "Bind Address");
            }
        }

        /// <summary>
        /// Draws the Session group: who may join.
        /// </summary>
        private void DrawSessionGroup()
        {
            DrawHeader("Session");
            DrawProperty("_maximumClients", "Maximum Clients");
            DrawProperty("_shareSteamIds", "Share Steam IDs With Clients");
        }

        /// <summary>
        /// Draws the collapsed Advanced section with the receive mode and Steam's timeouts, send rates and buffer.
        /// </summary>
        private void DrawAdvancedSection()
        {
            SerializedProperty connectingTimeoutProperty = serializedObject.FindProperty("_connectingTimeoutSeconds");
            SerializedProperty idleTimeoutProperty = serializedObject.FindProperty("_idleTimeoutSeconds");
            SerializedProperty sendRateMinimumProperty = serializedObject.FindProperty("_sendRateMinimumBytesPerSecond");
            SerializedProperty sendRateMaximumProperty = serializedObject.FindProperty("_sendRateMaximumBytesPerSecond");
            SerializedProperty sendBufferProperty = serializedObject.FindProperty("_sendBufferBytes");
            SerializedProperty perConnectionReceiveProperty = serializedObject.FindProperty("_perConnectionReceive");

            string receiveSummary = perConnectionReceiveProperty.boolValue ? "Per-connection · " : string.Empty;
            string summary = $"{receiveSummary}{FormatSeconds(connectingTimeoutProperty.intValue)} / {FormatSeconds(idleTimeoutProperty.intValue)} · "
                + $"{FormatBytes(sendRateMinimumProperty.intValue, SteamDefaultSendRateMinimumBytes)} to {FormatBytes(sendRateMaximumProperty.intValue, SteamDefaultSendRateMaximumBytes)}/s · "
                + $"{FormatBytes(sendBufferProperty.intValue, SteamDefaultSendBufferBytes)} buffer";

            EditorGUILayout.Space(GroupSpacing);

            if (!DrawSection("Advanced", summary, isExpandedByDefault: false))
                return;

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.PropertyField(perConnectionReceiveProperty, new GUIContent("Per-Connection Receive", perConnectionReceiveProperty.tooltip));
                DrawPropertyWithUnit(connectingTimeoutProperty, "Connecting Timeout", "s");
                DrawPropertyWithUnit(idleTimeoutProperty, "Idle Timeout", "s");
                DrawKibibyteField(sendRateMinimumProperty, "Minimum Send Rate", "KiB/s");
                DrawKibibyteField(sendRateMaximumProperty, "Maximum Send Rate", "KiB/s");
                DrawKibibyteField(sendBufferProperty, "Send Buffer", "KiB");
            }

            EditorGUILayout.HelpBox("Zero leaves Steam's value. Timeouts and send settings apply to every Steam connection in this process, because Steam keeps them process wide.", MessageType.None);

            int sendRateMinimum = sendRateMinimumProperty.intValue;
            int sendRateMaximum = sendRateMaximumProperty.intValue;
            int sendBuffer = sendBufferProperty.intValue;

            // One warning at a time: the send rate first, since it is the one more likely to be set on purpose.

            if (sendRateMinimum != 0 && sendRateMaximum != 0 && sendRateMinimum > sendRateMaximum)
                EditorGUILayout.HelpBox("The minimum send rate is above the maximum. Lower it, or raise the maximum to match.", MessageType.Warning);
            else if (!sendBufferProperty.hasMultipleDifferentValues && sendBuffer != 0 && sendBuffer < FishPunchTransport.ReliableMtu + FishPunchTransport.HeaderBytes)
                EditorGUILayout.HelpBox("The send buffer is smaller than one reliable message, so a full-size message could never be sent. Keep it at 16 KiB or more, or zero to leave Steam's value.", MessageType.Warning);
        }

        /// <summary>
        /// Draws the optional ticket authenticator on this GameObject, with a button that adds it, or removes it once added.
        /// </summary>
        private void DrawIdentityGroup()
        {
            if (!FishPunchTransport.IsFacepunchInstalled || targets.Length != 1)
                return;

            GameObject gameObject = ((UnityEngine.Component)target).gameObject;

            DrawHeader("Identity");
            DrawComponentRow(gameObject, AuthenticatorTypeName, "Ticket Authentication", "Admits a client only once Steam validates its auth ticket. Assign it as the ServerManager's Authenticator if FishNet does not find it here.");
        }

        private static void DrawComponentRow(GameObject gameObject, string typeName, string label, string tooltip)
        {
            Type componentType = Type.GetType(typeName);

            if (componentType is null)
                return;

            Rect rowRect = EditorGUILayout.GetControlRect();
            UnityEngine.Component component = gameObject.GetComponent(componentType);
            bool isPresent = component != null;

            EditorGUI.LabelField(new Rect(rowRect.x, rowRect.y, rowRect.width - CopyButtonWidth - 4f, rowRect.height), new GUIContent(label, tooltip), new GUIContent(isPresent ? "On" : "Off"));

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (!GUI.Button(new Rect(rowRect.xMax - CopyButtonWidth, rowRect.y, CopyButtonWidth, rowRect.height), isPresent ? "Remove" : "Add", EditorStyles.miniButton))
                    return;

                if (isPresent)
                    Undo.DestroyObjectImmediate(component);
                else
                    Undo.AddComponent(gameObject, componentType);

                // The click ends this inspector's pass, which no longer matches the components it was laid out for.
                GUIUtility.ExitGUI();
            }
        }
        #endregion

        #region Drawing helpers.
        private void DrawProperty(string propertyName, string label)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
        }

        private static void DrawHeader(string title)
        {
            EditorGUILayout.Space(GroupSpacing);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        /// <summary>
        /// Draws a section's title as a bold foldout, with its summary in the value column while it is collapsed.
        /// </summary>
        /// <returns>True when the section is expanded and its contents should be drawn.</returns>
        private static bool DrawSection(string title, string summary, bool isExpandedByDefault)
        {
            string sessionKey = SectionExpandedSessionKeyPrefix + title;
            bool isExpanded = SessionState.GetBool(sessionKey, isExpandedByDefault);
            Rect rowRect = EditorGUILayout.GetControlRect();
            bool isNowExpanded = EditorGUI.Foldout(rowRect, isExpanded, GUIContent.none, toggleOnLabelClick: true);
            Rect titleRect = new(rowRect.x + FoldoutArrowWidth, rowRect.y, EditorGUIUtility.labelWidth - FoldoutArrowWidth, rowRect.height);

            EditorGUI.LabelField(titleRect, title, EditorStyles.boldLabel);

            if (!isNowExpanded)
                EditorGUI.LabelField(new Rect(rowRect.x + EditorGUIUtility.labelWidth + 2f, rowRect.y, rowRect.width - EditorGUIUtility.labelWidth - 2f, rowRect.height), summary, EditorStyles.miniLabel);

            if (isNowExpanded != isExpanded)
                SessionState.SetBool(sessionKey, isNowExpanded);

            return isNowExpanded;
        }

        private static void DrawPropertyWithUnit(SerializedProperty property, string label, string unit)
        {
            Rect rowRect = EditorGUILayout.GetControlRect();

            EditorGUI.PropertyField(rowRect, property, new GUIContent(label, property.tooltip));
            DrawUnit(rowRect, unit);
        }

        /// <summary>
        /// Draws a byte count entered in kibibytes, with its unit at the right of the field.
        /// </summary>
        private static void DrawKibibyteField(SerializedProperty bytesProperty, string label, string unit)
        {
            Rect rowRect = EditorGUILayout.GetControlRect();

            using (EditorGUI.PropertyScope propertyScope = new(rowRect, new GUIContent(label, bytesProperty.tooltip), bytesProperty))
            {
                EditorGUI.BeginChangeCheck();
                EditorGUI.showMixedValue = bytesProperty.hasMultipleDifferentValues;

                long kibibytes = EditorGUI.LongField(rowRect, propertyScope.content, bytesProperty.intValue / KibibyteBytes);

                EditorGUI.showMixedValue = false;

                if (EditorGUI.EndChangeCheck())
                    bytesProperty.intValue = (int)Math.Min(Math.Max(kibibytes, 0L), int.MaxValue / KibibyteBytes) * KibibyteBytes;
            }

            DrawUnit(rowRect, unit);
        }

        private static void DrawUnit(Rect rowRect, string unit)
        {
            GUIContent unitContent = new(unit);
            float unitWidth = EditorStyles.miniLabel.CalcSize(unitContent).x;

            GUI.Label(new Rect(rowRect.xMax - unitWidth - UnitPadding, rowRect.y, unitWidth, rowRect.height), unitContent, EditorStyles.miniLabel);
        }

        /// <summary>
        /// Writes a byte count in the largest whole unit that reads cleanly, reading zero as Steam's default.
        /// </summary>
        internal static string FormatBytes(int bytes, int steamDefaultBytes)
        {
            if (bytes == 0)
                bytes = steamDefaultBytes;

            const int mebibyte = 1024 * 1024;

            if (bytes >= mebibyte && bytes % mebibyte == 0)
                return $"{bytes / mebibyte} MiB";

            return bytes >= KibibyteBytes ? $"{bytes / KibibyteBytes} KiB" : $"{bytes} B";
        }

        internal static string FormatSeconds(int seconds) => $"{(seconds == 0 ? SteamDefaultTimeoutSeconds : seconds)} s";
        #endregion

        /// <summary>
        /// Turns the words Unity splits an acronym into back into the acronym: "Steam Id" into "Steam ID", "Ip" into "IP", "Mtu" into "MTU".
        /// </summary>
        internal static string FixAcronyms(string label)
        {
            string[] words = label.Split(' ');

            for (int i = 0; i < words.Length; i++)
            {
                words[i] = words[i] switch
                {
                    "Id" => "ID",
                    "Ip" => "IP",
                    "Ipv4" => "IPv4",
                    "Ipv6" => "IPv6",
                    "Mtu" => "MTU",
                    _ => words[i],
                };
            }

            return string.Join(" ", words);
        }
    }
}
