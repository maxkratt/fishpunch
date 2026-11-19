using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples.VoiceChat
{
    /// <summary>
    /// The Quick Start panel for the Voice Chat scene: host, or join a host by SteamID, and list the players. Each player holds the push to
    /// talk key that <see cref="VoiceChatPlayer"/> reads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scene's NetworkManager carries the FishPunch transport with <see cref="FishPunchTransport.ShareSteamIds"/> on, a
    /// <see cref="SteamTicketAuthenticator"/>, and a PlayerSpawner that spawns a talking capsule for each player once it is authenticated.
    /// </para>
    /// <para>
    /// The panel is a canvas in the scene; this script fills its texts, shows or hides its parts and listens to its buttons.
    /// </para>
    /// </remarks>
    public class VoiceChatPanel : MonoBehaviour
    {
        #region Serialized.
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Header("Panel")]
        [Tooltip("The status line under the title.")]
        [SerializeField]
        private Text _statusLabel;

        [Tooltip("The part shown before hosting or joining.")]
        [SerializeField]
        private GameObject _startGroup;

        [Tooltip("The part shown while hosting or joined.")]
        [SerializeField]
        private GameObject _sessionGroup;

        [SerializeField]
        private Button _hostButton;

        [SerializeField]
        private InputField _hostSteamIdField;

        [SerializeField]
        private Button _pasteButton;

        [SerializeField]
        private Button _joinButton;

        [SerializeField]
        private Button _copySteamIdButton;

        [SerializeField]
        private Button _leaveButton;

        [SerializeField]
        private Text _leaveButtonLabel;

        [SerializeField]
        private SampleList _playerList;
        #endregion

        #region Private.
        private FishPunchTransport _transport;
        private SteamAvatars _avatars;
        private bool _isReady;
        private bool _isConnecting;
        private float _nextListRefreshTime;
        private string _statusText = "Host, or paste a host's SteamID and join.";

        /// <summary>
        /// How often the player list is read again, for names and avatars Steam sends after a player joins.
        /// </summary>
        private const float ListRefreshIntervalSeconds = 0.25f;
        #endregion

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(VoiceChatPanel)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            _hostButton.onClick.AddListener(Host);
            _pasteButton.onClick.AddListener(() => _hostSteamIdField.text = GUIUtility.systemCopyBuffer.Trim());
            _joinButton.onClick.AddListener(Join);
            _copySteamIdButton.onClick.AddListener(() => GUIUtility.systemCopyBuffer = SteamClient.SteamId.Value.ToString());
            _leaveButton.onClick.AddListener(Leave);

            // The bootstrap wakes first, so Steam is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
                return;

            _isReady = true;
            _avatars = new SteamAvatars();
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _networkManager.ClientManager.OnAuthenticated += OnLocalClientAuthenticated;
        }

        private void OnDestroy()
        {
            if (!_isReady)
                return;

            _avatars.Dispose();
            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            _networkManager.ClientManager.OnAuthenticated -= OnLocalClientAuthenticated;
        }

        /// <summary>
        /// Copies the session's state onto the panel. The texts skip a value they already hold.
        /// </summary>
        private void Update()
        {
            if (!_isReady)
            {
                _statusLabel.text = _transport == null ? "The NetworkManager has no FishPunch transport." : "Steam is not running, so this peer cannot host or join.";
                SetActive(_startGroup, false);
                SetActive(_sessionGroup, false);

                return;
            }

            bool isServer = _networkManager.IsServerStarted;
            bool isInSession = isServer || _networkManager.ClientManager.Started;

            _statusLabel.text = _statusText;
            SetActive(_startGroup, !isInSession);
            SetActive(_sessionGroup, isInSession);

            if (!isInSession)
                return;

            SetActive(_copySteamIdButton.gameObject, isServer);
            _leaveButtonLabel.text = isServer ? "Stop hosting" : "Leave";

            if (Time.unscaledTime >= _nextListRefreshTime)
                RefreshPlayerList(isServer);
        }

        private void RefreshPlayerList(bool isServer)
        {
            _nextListRefreshTime = Time.unscaledTime + ListRefreshIntervalSeconds;

            SharedSteamIds sharing = _transport.SharedSteamIds;
            _playerList.SetHeader($"PLAYERS {sharing.SteamIds.Count}");
            _playerList.SetCount(sharing.SteamIds.Count);

            int rowIndex = 0;

            foreach (KeyValuePair<int, ulong> steamIdByClientId in sharing.SteamIds)
            {
                ulong steamId = steamIdByClientId.Value;
                int clientId = steamIdByClientId.Key;
                bool isMe = steamId == SteamClient.SteamId.Value;
                bool isKickable = isServer && !isMe && _networkManager.ServerManager.Clients.ContainsKey(clientId);

                SampleListRow row = _playerList.GetRow(rowIndex++);
                row.SetAvatar(_avatars.Get(steamId));
                row.SetLabel(0, SteamAvatars.GetName(steamId));
                row.SetBadge(isMe ? "YOU" : null);
                row.SetButton("Kick", isKickable ? () => Kick(clientId) : null);
            }
        }

        private void Host()
        {
            _transport.RemoteSteamId = FishPunchTransport.UnsetSteamId;
            _networkManager.ServerManager.StartConnection();
            _networkManager.ClientManager.StartConnection();
            _statusText = "Hosting. Share your SteamID with the other player.";
            _nextListRefreshTime = 0f;
        }

        private void Join()
        {
            if (!ulong.TryParse(_hostSteamIdField.text.Trim(), out ulong hostSteamId) || hostSteamId == FishPunchTransport.UnsetSteamId)
            {
                _statusText = "That is not a SteamID.";

                return;
            }

            _transport.RemoteSteamId = hostSteamId;
            _isConnecting = true;
            _networkManager.ClientManager.StartConnection();
            _statusText = $"Connecting to [{hostSteamId}].";
            _nextListRefreshTime = 0f;
        }

        private void Leave()
        {
            bool isServer = _networkManager.IsServerStarted;
            _networkManager.ClientManager.StopConnection();
            _networkManager.ServerManager.StopConnection(true);
            _statusText = isServer ? "Stopped hosting." : "Left.";
        }

        private void Kick(int clientId)
        {
            if (_networkManager.ServerManager.Clients.TryGetValue(clientId, out NetworkConnection connection))
                connection.Disconnect(false);
        }

        /// <summary>
        /// Replaces the waiting line once Steam approved this player's ticket and the host let it in.
        /// </summary>
        private void OnLocalClientAuthenticated()
        {
            if (_isConnecting && !_networkManager.IsServerStarted)
                _statusText = "Joined the host.";
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started && _isConnecting)
                _statusText = "Connected. Waiting for Steam's approval.";

            if (args.ConnectionState != LocalConnectionState.Stopped || !_isConnecting)
                return;

            _isConnecting = false;

            if (!_networkManager.IsServerStarted)
                _statusText = "Disconnected from the host.";
        }

        private static void SetActive(GameObject gameObject, bool isActive)
        {
            if (gameObject.activeSelf != isActive)
                gameObject.SetActive(isActive);
        }
    }
}
