using System;
using System.Collections.Generic;
using System.IO;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples.BanList
{
    /// <summary>
    /// Keeps players out by SteamID: the host kicks, bans or blacklists a connected player and lifts those entries, and a removed player
    /// reads why.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A ban lasts until the server stops. A blacklist entry is a SteamID on its own line of a text file, so an admin can edit it by hand,
    /// and the file is read again whenever hosting starts. Both are checked by <see cref="FishPunchTransport.ConnectingClientFilter"/>,
    /// which refuses a client before FishNet hears of it, so a refused player costs no FishNet connection and no ticket check.
    /// </para>
    /// <para>
    /// The panel is a canvas in the scene; this script fills its texts, shows or hides its parts and listens to its buttons.
    /// </para>
    /// </remarks>
    public class BanListPanel : MonoBehaviour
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

        [Tooltip("The connected players, each with Kick, Ban and Blacklist. Shown to the host.")]
        [SerializeField]
        private SampleList _playerList;

        [Tooltip("The SteamIDs banned until the server stops, each with Unban. Shown to the host.")]
        [SerializeField]
        private SampleList _bannedList;

        [Tooltip("The SteamIDs in the blacklist file, each with Remove. Shown to the host.")]
        [SerializeField]
        private SampleList _blacklist;

        [Tooltip("The line under the lists, which names the blacklist file.")]
        [SerializeField]
        private Text _hintLabel;
        #endregion

        #region Private.
        private FishPunchTransport _transport;
        private SteamAvatars _avatars;
        private bool _isReady;
        private bool _isJoining;
        private bool _hasConnected;
        private float _nextListRefreshTime;
        private string _statusText = "Host, or paste a host's SteamID and join.";
        /// <summary>
        /// The reason the host last gave this client, or null when it gave none.
        /// </summary>
        private string _receivedReason;
        private string _blacklistPath;
        /// <summary>
        /// The filter this panel set on the transport, kept so it is only cleared while it is still this one.
        /// </summary>
        private FishPunchTransport.ConnectingClientFilterHandler _connectingClientFilter;
        private readonly List<ConnectedPlayer> _connectedPlayers = new();
        private readonly HashSet<ulong> _bannedSteamIds = new();
        private readonly HashSet<ulong> _blacklistedSteamIds = new();
        /// <summary>
        /// Copies of the two sets, in the order they are listed, so a button can change a set while its rows are filled.
        /// </summary>
        private readonly List<ulong> _listedSteamIds = new();

        private const string BlacklistFileName = "FishPunchBanListBlacklist.txt";
        private const string KickedReason = "You were kicked by the host.";
        private const string BannedReason = "You are banned from this server until it restarts.";
        private const string BlacklistedReason = "You are blacklisted on this server.";
        /// <summary>
        /// How often the lists are read again, for names and avatars Steam sends after a player joins.
        /// </summary>
        private const float ListRefreshIntervalSeconds = 0.25f;
        #endregion

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(BanListPanel)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            _blacklistPath = Path.Combine(Application.persistentDataPath, BlacklistFileName);
            _hintLabel.text = $"Blacklist file: {_blacklistPath}";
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

            // Set before the server can listen, so no client is ever asked about without it.
            _connectingClientFilter = IsAdmitted;
            _transport.ConnectingClientFilter = _connectingClientFilter;
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _networkManager.ClientManager.OnAuthenticated += OnLocalClientAuthenticated;
            _networkManager.ClientManager.RegisterBroadcast<BanNotice>(OnBanNoticeReceived);
        }

        private void OnDestroy()
        {
            if (!_isReady)
                return;

            _avatars.Dispose();

            if (_transport != null && _transport.ConnectingClientFilter == _connectingClientFilter)
                _transport.ConnectingClientFilter = null;

            if (_networkManager == null)
                return;

            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            _networkManager.ClientManager.OnAuthenticated -= OnLocalClientAuthenticated;
            _networkManager.ClientManager.UnregisterBroadcast<BanNotice>(OnBanNoticeReceived);
        }

        #region Panel.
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
            bool isInSession = isServer || _networkManager.ClientManager.Started || _isJoining;

            _statusLabel.text = _statusText;
            SetActive(_startGroup, !isInSession);
            SetActive(_sessionGroup, isInSession);

            if (!isInSession)
                return;

            SetActive(_copySteamIdButton.gameObject, isServer);
            SetActive(_hintLabel.gameObject, isServer);
            _leaveButtonLabel.text = isServer ? "Stop hosting" : "Leave";

            if (!isServer)
            {
                // A list hides itself while empty, so a client sees none of the host's lists.
                _playerList.SetCount(0);
                _bannedList.SetCount(0);
                _blacklist.SetCount(0);

                return;
            }

            if (Time.unscaledTime >= _nextListRefreshTime)
                RefreshLists();
        }

        private void RefreshLists()
        {
            _nextListRefreshTime = Time.unscaledTime + ListRefreshIntervalSeconds;

            RefreshConnectedPlayers();
            _playerList.SetHeader($"PLAYERS {_connectedPlayers.Count}");
            _playerList.SetCount(_connectedPlayers.Count);

            for (int i = 0; i < _connectedPlayers.Count; i++)
            {
                ConnectedPlayer player = _connectedPlayers[i];
                SampleListRow row = _playerList.GetRow(i);
                row.SetAvatar(_avatars.Get(player.SteamId));
                row.SetLabel(0, SteamAvatars.GetName(player.SteamId));
                row.SetButton(0, "Kick", () => Kick(player.Connection));
                row.SetButton(1, "Ban", () => Ban(player));
                row.SetButton(2, "Blacklist", () => Blacklist(player));
            }

            FillSteamIdList(_bannedList, "BANNED UNTIL RESTART", _bannedSteamIds, "Unban", Unban);
            FillSteamIdList(_blacklist, "BLACKLIST", _blacklistedSteamIds, "Remove", RemoveFromBlacklist);
        }

        private void FillSteamIdList(SampleList list, string header, HashSet<ulong> steamIds, string buttonText, Action<ulong> onClick)
        {
            _listedSteamIds.Clear();
            _listedSteamIds.AddRange(steamIds);
            _listedSteamIds.Sort();

            list.SetHeader($"{header} {_listedSteamIds.Count}");
            list.SetCount(_listedSteamIds.Count);

            for (int i = 0; i < _listedSteamIds.Count; i++)
            {
                ulong steamId = _listedSteamIds[i];
                SampleListRow row = list.GetRow(i);
                string name = SteamAvatars.GetName(steamId);
                row.SetAvatar(_avatars.Get(steamId));
                row.SetLabel(0, name == steamId.ToString() ? name : $"{name} ({steamId})");
                row.SetButton(buttonText, () => onClick(steamId));
            }
        }

        /// <summary>
        /// Rereads the authenticated remote players from FishNet, leaving out the host's own client and any player already on its way out.
        /// </summary>
        private void RefreshConnectedPlayers()
        {
            _connectedPlayers.Clear();

            foreach (NetworkConnection connection in _networkManager.ServerManager.Clients.Values)
            {
                if (connection.IsLocalClient || !connection.IsAuthenticated || connection.Disconnecting)
                    continue;

                if (_transport.TryGetSteamId(connection.ClientId, out ulong steamId))
                    _connectedPlayers.Add(new ConnectedPlayer(connection, steamId));
            }
        }

        private static void SetActive(GameObject gameObject, bool isActive)
        {
            if (gameObject.activeSelf != isActive)
                gameObject.SetActive(isActive);
        }
        #endregion

        #region Hosting and joining.
        /// <summary>
        /// Hosts with an empty ban list and the blacklist as the file now holds it.
        /// </summary>
        private void Host()
        {
            _bannedSteamIds.Clear();
            ReadBlacklist();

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

            _isJoining = true;
            _hasConnected = false;
            _receivedReason = null;
            _transport.RemoteSteamId = hostSteamId;
            _networkManager.ClientManager.StartConnection();
            _statusText = $"Connecting to [{hostSteamId}].";
        }

        private void Leave()
        {
            bool isServer = _networkManager.IsServerStarted;

            // Cleared before stopping, whose client stop would otherwise report a dropped connection.
            _isJoining = false;
            _networkManager.ClientManager.StopConnection();
            _networkManager.ServerManager.StopConnection(true);
            _statusText = isServer ? "Stopped hosting." : "Left.";
        }
        #endregion

        #region Kicking, banning and the blacklist.
        /// <summary>
        /// Tells a player why, then disconnects it once that notice has gone out.
        /// </summary>
        /// <remarks>A disconnect that is not immediate sends what is pending first, and FishPunch lingers the link so it arrives.</remarks>
        private void Kick(NetworkConnection connection, string reason = KickedReason)
        {
            if (!connection.IsActive || connection.Disconnecting)
                return;

            _networkManager.ServerManager.Broadcast(connection, new BanNotice { Reason = reason }, requireAuthenticated: false);
            connection.Disconnect(false);
        }

        private void Ban(ConnectedPlayer player)
        {
            _bannedSteamIds.Add(player.SteamId);
            Kick(player.Connection, BannedReason);
        }

        private void Blacklist(ConnectedPlayer player)
        {
            if (_blacklistedSteamIds.Add(player.SteamId))
                WriteBlacklist();

            Kick(player.Connection, BlacklistedReason);
        }

        private void Unban(ulong steamId) => _bannedSteamIds.Remove(steamId);

        private void RemoveFromBlacklist(ulong steamId)
        {
            if (_blacklistedSteamIds.Remove(steamId))
                WriteBlacklist();
        }

        /// <summary>
        /// Refuses a banned or blacklisted SteamID. Asked by the transport for each remote client, before FishNet hears of it.
        /// </summary>
        /// <remarks>
        /// Steam lets the transport close a refused link only with a code, so the player is not told this reason; its client just never
        /// connects. Only a player already in, who is kicked, gets a <see cref="BanNotice"/>.
        /// </remarks>
        private bool IsAdmitted(ulong steamId)
        {
            if (_bannedSteamIds.Contains(steamId))
            {
                Debug.Log($"[{nameof(BanListPanel)}] refused [{steamId}]: banned until the server stops.");

                return false;
            }

            if (_blacklistedSteamIds.Contains(steamId))
            {
                Debug.Log($"[{nameof(BanListPanel)}] refused [{steamId}]: blacklisted.");

                return false;
            }

            return true;
        }

        /// <summary>
        /// Replaces the blacklist with the file's SteamIDs, skipping any line that is not one.
        /// </summary>
        private void ReadBlacklist()
        {
            _blacklistedSteamIds.Clear();

            if (!File.Exists(_blacklistPath))
                return;

            try
            {
                foreach (string line in File.ReadAllLines(_blacklistPath))
                {
                    if (ulong.TryParse(line.Trim(), out ulong steamId) && steamId != FishPunchTransport.UnsetSteamId)
                        _blacklistedSteamIds.Add(steamId);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"[{nameof(BanListPanel)}] could not read the blacklist at [{_blacklistPath}]: [{exception.Message}].");
            }
        }

        /// <summary>
        /// Writes the blacklist to its file, one SteamID per line.
        /// </summary>
        private void WriteBlacklist()
        {
            List<string> lines = new(_blacklistedSteamIds.Count);

            foreach (ulong steamId in _blacklistedSteamIds)
                lines.Add(steamId.ToString());

            try
            {
                File.WriteAllLines(_blacklistPath, lines);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.LogError($"[{nameof(BanListPanel)}] could not write the blacklist at [{_blacklistPath}]: [{exception.Message}].");
            }
        }
        #endregion

        #region FishNet events.
        /// <summary>
        /// Keeps the reason the host gave this client, to show once the client stops.
        /// </summary>
        private void OnBanNoticeReceived(BanNotice banNotice, Channel channel)
        {
            if (_isJoining)
                _receivedReason = banNotice.Reason;
        }

        /// <summary>
        /// Replaces the waiting line once Steam approved this player's ticket and the host let it in.
        /// </summary>
        private void OnLocalClientAuthenticated()
        {
            if (_isJoining && !_networkManager.IsServerStarted)
                _statusText = "Joined the host.";
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (!_isJoining)
                return;

            if (args.ConnectionState == LocalConnectionState.Started)
            {
                _hasConnected = true;
                _statusText = "Connected. Waiting for Steam's approval.";
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                _isJoining = false;
                _statusText = _receivedReason ?? (_hasConnected
                    ? "Disconnected from the host."
                    : "Could not connect. The host may have refused this player, as it does a banned or blacklisted one.");
            }
        }
        #endregion

        #region Types.
        private readonly struct ConnectedPlayer
        {
            public readonly NetworkConnection Connection;
            public readonly ulong SteamId;

            public ConnectedPlayer(NetworkConnection connection, ulong steamId)
            {
                Connection = connection;
                SteamId = steamId;
            }
        }
        #endregion
    }
}
