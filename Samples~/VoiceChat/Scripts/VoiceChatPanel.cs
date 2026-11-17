using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;

namespace FishPunch.Samples.VoiceChat
{
    /// <summary>
    /// The Quick Start panel for the Voice Chat scene: host, or join a host by SteamID, and list the players. Each player holds the push to
    /// talk key that <see cref="VoiceChatPlayer"/> reads.
    /// </summary>
    /// <remarks>
    /// The scene's NetworkManager carries the FishPunch transport, a <see cref="SteamTicketAuthenticator"/> and a
    /// <see cref="SteamIdSharing"/>, and a PlayerSpawner that spawns a talking capsule for each player once it is authenticated.
    /// </remarks>
    public class VoiceChatPanel : MonoBehaviour
    {
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Tooltip("The skin the panel draws with. Empty uses Unity's own.")]
        [SerializeField]
        private GUISkin _guiSkin;

        private FishPunchTransport _transport;
        private SteamIdSharing _sharing;
        private SteamAvatars _avatars;
        private string _hostSteamIdText = string.Empty;
        private string _statusText = "Host, or paste a host's SteamID and join.";
        private bool _isConnecting;

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(VoiceChatPanel)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            _sharing = _networkManager.GetComponent<SteamIdSharing>();
            _avatars = new SteamAvatars();
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
        }

        private void OnDestroy()
        {
            _avatars?.Dispose();

            if (_networkManager != null)
                _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
        }

        private void OnGUI()
        {
            SampleGUI.BeginPanel(_guiSkin, 380f, "FishPunch Voice Chat");

            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
            {
                GUILayout.Label(_transport == null ? "The NetworkManager has no FishPunch transport." : "Steam is not running, so this peer cannot host or join.");
                SampleGUI.EndPanel();

                return;
            }

            GUILayout.Label(_statusText);

            if (_networkManager.IsServerStarted || _networkManager.ClientManager.Started)
                DrawSession();
            else
                DrawStart();

            SampleGUI.EndPanel();
        }

        private void DrawStart()
        {
            SampleGUI.Section("Host");

            if (GUILayout.Button("Host"))
            {
                _transport.RemoteSteamId = FishPunchTransport.UnsetSteamId;
                _networkManager.ServerManager.StartConnection();
                _networkManager.ClientManager.StartConnection();
                _statusText = "Hosting. Share your SteamID with the other player.";
            }

            SampleGUI.Section("Join");
            _hostSteamIdText = SampleGUI.Field("Host's SteamID", _hostSteamIdText);

            GUILayout.BeginHorizontal();

            if (GUILayout.Button("Paste"))
                _hostSteamIdText = GUIUtility.systemCopyBuffer.Trim();

            if (GUILayout.Button("Join"))
            {
                if (ulong.TryParse(_hostSteamIdText.Trim(), out ulong hostSteamId) && hostSteamId != FishPunchTransport.UnsetSteamId)
                {
                    _transport.RemoteSteamId = hostSteamId;
                    _isConnecting = true;
                    _networkManager.ClientManager.StartConnection();
                    _statusText = $"Connecting to [{hostSteamId}].";
                }
                else
                {
                    _statusText = "That is not a SteamID.";
                }
            }

            GUILayout.EndHorizontal();
        }

        private void DrawSession()
        {
            bool isServer = _networkManager.IsServerStarted;

            GUILayout.BeginHorizontal();

            if (isServer && GUILayout.Button("Copy my SteamID"))
                GUIUtility.systemCopyBuffer = SteamClient.SteamId.Value.ToString();

            if (GUILayout.Button(isServer ? "Stop hosting" : "Leave"))
            {
                _networkManager.ClientManager.StopConnection();
                _networkManager.ServerManager.StopConnection(true);
                _statusText = isServer ? "Stopped hosting." : "Left.";
            }

            GUILayout.EndHorizontal();

            if (_sharing == null)
                return;

            SampleGUI.Section($"Players {_sharing.SteamIds.Count}");

            foreach (KeyValuePair<int, ulong> steamIdByClientId in _sharing.SteamIds)
            {
                ulong steamId = steamIdByClientId.Value;
                bool isMe = steamId == SteamClient.SteamId.Value;
                bool isKickable = isServer && !isMe && _networkManager.ServerManager.Clients.TryGetValue(steamIdByClientId.Key, out _);
                string badge = isMe ? "YOU" : null;

                if (SampleGUI.PlayerRow(_avatars.Get(steamId), SteamAvatars.GetName(steamId), badge, isKickable ? "Kick" : null)
                    && _networkManager.ServerManager.Clients.TryGetValue(steamIdByClientId.Key, out NetworkConnection connection))
                {
                    connection.Disconnect(false);
                }
            }

            GUILayout.Label("Hold V to talk. Move with WASD or the arrow keys.");
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started && _isConnecting)
                _statusText = "Connected. Waiting for Steam to approve this player.";

            if (args.ConnectionState != LocalConnectionState.Stopped || !_isConnecting)
                return;

            _isConnecting = false;

            if (!_networkManager.IsServerStarted)
                _statusText = "Disconnected from the host.";
        }
    }
}
