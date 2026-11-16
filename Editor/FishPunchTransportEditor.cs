using UnityEditor;
using UnityEngine;

namespace FishNet.Transporting.FishPunch.Editing
{
    /// <summary>
    /// The FishPunch Transport inspector: Facepunch.Steamworks' install state with an import button, Steam's status, then the settings.
    /// </summary>
    [CustomEditor(typeof(FishPunchTransport))]
    internal sealed class FishPunchTransportEditor : UnityEditor.Editor
    {
        private const double StatusRefreshSeconds = 0.5;
        private const double CopiedFeedbackSeconds = 1.0;

        private SteamStatus _steamStatus;
        private double _nextStatusReadTime;
        private double _copiedUntilTime;

        public override bool RequiresConstantRepaint() => EditorApplication.isPlaying;

        public override void OnInspectorGUI()
        {
            DrawFacepunchBox();
            DrawSteamStatusBox();

            EditorGUILayout.Space();
            DrawSettings();
        }

        /// <summary>
        /// Draws the serialized settings as the default inspector would, spelling acronyms the way Steam does where Unity's own labels
        /// would not, such as Remote Steam ID rather than Remote Steam Id.
        /// </summary>
        private void DrawSettings()
        {
            serializedObject.Update();

            SerializedProperty property = serializedObject.GetIterator();
            bool isFirst = true;

            while (property.NextVisible(isFirst))
            {
                isFirst = false;

                if (property.propertyPath == "m_Script")
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.PropertyField(property);

                    continue;
                }

                EditorGUILayout.PropertyField(property, new GUIContent(FixAcronyms(property.displayName), property.tooltip), true);
            }

            serializedObject.ApplyModifiedProperties();
        }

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

        /// <summary>
        /// Explains what is missing or wrong with Facepunch.Steamworks, with a button to import it when it is absent.
        /// </summary>
        private static void DrawFacepunchBox()
        {
            FacepunchInstall install = FacepunchDetector.Current;

            if (install.HasSteamworksNet)
            {
                EditorGUILayout.HelpBox("Steamworks.NET is in this project. It declares the same Steamworks namespace as Facepunch.Steamworks, so FishPunch is turned off until one of them is removed.", MessageType.Error);

                return;
            }

            if (!install.IsInstalled)
            {
                EditorGUILayout.HelpBox("Facepunch.Steamworks is not in this project. FishPunch needs it to reach Steam.", MessageType.Warning);

                if (GUILayout.Button($"Import {FacepunchInstaller.SampleDisplayName}", GUILayout.Height(28)))
                    FacepunchInstaller.Import();

                return;
            }

            if (install.IsOutdated)
                EditorGUILayout.HelpBox($"The Facepunch.Steamworks at {install.Location} is older than 2.5.2, which FishPunch is built on. Replace it with 2.5.2 or later.", MessageType.Warning);

            // Facepunch is loaded, but FishPunch.Steam has not compiled with the define yet.
            if (!FishPunchTransport.IsFacepunchInstalled)
                EditorGUILayout.HelpBox($"Found Facepunch.Steamworks at {install.Location}. Waiting for scripts to recompile with {FacepunchDetector.Define}.", MessageType.Info);
        }

        /// <summary>
        /// Shows whether the game has initialized Steam, and this process's SteamID with a Copy button.
        /// </summary>
        private void DrawSteamStatusBox()
        {
            if (!FishPunchTransport.IsFacepunchInstalled)
                return;

            // Reading the status allocates the player's name, so it is read twice a second rather than every repaint.
            double now = EditorApplication.timeSinceStartup;

            if (now >= _nextStatusReadTime)
            {
                _steamStatus = FishPunchTransport.GetSteamStatus();
                _nextStatusReadTime = now + StatusRefreshSeconds;
            }

            if (!_steamStatus.IsInitialized)
            {
                EditorGUILayout.HelpBox("Steam is not initialized. The game calls SteamClient.Init, or SteamServer.Init on a dedicated server, before starting FishPunch. The transport never does.", MessageType.Info);

                return;
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                string summary = _steamStatus.IsClientInitialized
                    ? $"Steam is running: App ID {_steamStatus.AppId}, signed in as {_steamStatus.PersonaName}."
                    : "Steam game server is running.";

                EditorGUILayout.LabelField(summary, EditorStyles.wordWrappedLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    string steamId = _steamStatus.SteamId.ToString();
                    EditorGUILayout.SelectableLabel($"SteamID64: {steamId}", GUILayout.Height(EditorGUIUtility.singleLineHeight));

                    bool isCopiedShown = now < _copiedUntilTime;
                    // IconContent returns a shared, cached GUIContent, so its image goes into a new one rather than being renamed.
                    Texture icon = EditorGUIUtility.IconContent(isCopiedShown ? "P4_CheckOutRemote" : "Clipboard").image;
                    GUIContent copyContent = new(isCopiedShown ? " Copied" : " Copy", icon);

                    if (GUILayout.Button(copyContent, GUILayout.Width(80)))
                    {
                        EditorGUIUtility.systemCopyBuffer = steamId;
                        _copiedUntilTime = now + CopiedFeedbackSeconds;
                    }
                }

                string fakeAddress = ((FishPunchTransport)target).FakeAddress;

                if (!string.IsNullOrEmpty(fakeAddress))
                    EditorGUILayout.SelectableLabel($"Fake IP: {fakeAddress}", GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
        }
    }
}
