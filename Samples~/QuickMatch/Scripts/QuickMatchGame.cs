using System.Collections.Generic;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FishPunch.Samples.QuickMatch
{
    /// <summary>
    /// Starts the match in the game scene: the chosen host serves and names itself the lobby's game server, and every other member
    /// connects to that server, then leaves the lobby once it is in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lobby's <see cref="QuickMatchSession.HostKey"/> says who hosts, because the owner can change while members load. A lobby whose
    /// owner is no longer that host has lost its server, so a member that sees this returns to the menu. Only lobby members get in,
    /// through <see cref="FishPunchTransport.ConnectingClientFilter"/>, and the host leaves the lobby once every member is in, which
    /// closes it.
    /// </para>
    /// <para>
    /// The scene's NetworkManager has Dont Destroy On Load off, so it goes with this scene when the match ends and the menu loads, and the
    /// next match starts with a fresh one.
    /// </para>
    /// </remarks>
    public class QuickMatchGame : MonoBehaviour
    {
        #region Serialized.
        [Tooltip("Adopts the Steam the menu scene started.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager, with Dont Destroy On Load off.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Header("Panel")]
        [Tooltip("The status line under the title.")]
        [SerializeField]
        private Text _statusLabel;

        [SerializeField]
        private Button _leaveButton;

        [Tooltip("The players in the match, from the transport's shared SteamIDs.")]
        [SerializeField]
        private SampleList _playerList;
        #endregion

        #region Private.
        private FishPunchTransport _transport;
        private SteamAvatars _avatars;
        private bool _isReady;
        /// <summary>
        /// The lobby this match came from, or null once this peer has left it.
        /// </summary>
        private Lobby? _lobby;
        private ulong _hostSteamId;
        private bool _isHost;
        private bool _isGameServerNamed;
        private bool _hasStartedClient;
        /// <summary>
        /// Whether this peer is already on its way back to the menu, since stopping the client also reports it.
        /// </summary>
        private bool _isReturning;
        private float _nextListRefreshTime;
        /// <summary>
        /// The filter this script set on the transport, kept so it is only cleared while it is still this one.
        /// </summary>
        private FishPunchTransport.ConnectingClientFilterHandler _connectingClientFilter;
        private string _statusText = "Starting the match.";

        private const float ServerStartTimeoutSeconds = 10f;
        private const float ListRefreshIntervalSeconds = 0.25f;
        #endregion

        /// <summary>
        /// Sets the member check before the server can listen, then the subscriptions.
        /// </summary>
        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(QuickMatchGame)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            _leaveButton.onClick.AddListener(() => ReturnToMenu("Left the match."));

            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
                return;

            _isReady = true;
            _avatars = new SteamAvatars();

            if (QuickMatchSession.LobbyId != 0)
                _lobby = new Lobby(QuickMatchSession.LobbyId);

            _connectingClientFilter = IsLobbyMember;
            _transport.ConnectingClientFilter = _connectingClientFilter;
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _networkManager.ClientManager.OnAuthenticated += OnLocalClientAuthenticated;
            _steamBootstrap.SteamShutdownStarted += LeaveLobby;
            SteamMatchmaking.OnLobbyGameCreated += OnLobbyGameCreated;
            SteamMatchmaking.OnLobbyMemberLeave += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDisconnected += OnLobbyMemberChanged;
        }

        /// <summary>
        /// Hosts or joins, once every component in the scene has woken.
        /// </summary>
        private void Start()
        {
            if (!_isReady)
                return;

            if (_lobby is not Lobby lobby)
            {
                ReturnToMenu("The game scene was opened without a match. Open the menu scene and press Find Match.");

                return;
            }

            if (!ulong.TryParse(lobby.GetData(QuickMatchSession.HostKey), out _hostSteamId))
            {
                ReturnToMenu("The lobby names no host.");

                return;
            }

            _isHost = _hostSteamId == SteamClient.SteamId.Value;

            if (_isHost)
                StartHost(lobby);
            else
                TryStartClientFromLobby(lobby);
        }

        private void OnDestroy()
        {
            if (!_isReady)
                return;

            LeaveLobby();
            _avatars.Dispose();

            if (_transport != null && _transport.ConnectingClientFilter == _connectingClientFilter)
                _transport.ConnectingClientFilter = null;

            if (_networkManager != null)
            {
                _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
                _networkManager.ClientManager.OnAuthenticated -= OnLocalClientAuthenticated;
            }

            _steamBootstrap.SteamShutdownStarted -= LeaveLobby;
            SteamMatchmaking.OnLobbyGameCreated -= OnLobbyGameCreated;
            SteamMatchmaking.OnLobbyMemberLeave -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDisconnected -= OnLobbyMemberChanged;
        }

        #region Panel.
        private void Update()
        {
            if (!_isReady)
            {
                _statusLabel.text = _transport == null ? "The NetworkManager has no FishPunch transport." : "Steam is not running. Start from the menu scene.";

                return;
            }

            _statusLabel.text = _statusText;

            if (Time.unscaledTime < _nextListRefreshTime)
                return;

            _nextListRefreshTime = Time.unscaledTime + ListRefreshIntervalSeconds;

            IReadOnlyDictionary<int, ulong> steamIds = _transport.SharedSteamIds.SteamIds;
            _playerList.SetHeader($"PLAYERS {steamIds.Count}");
            _playerList.SetCount(steamIds.Count);

            int rowIndex = 0;

            foreach (ulong steamId in steamIds.Values)
            {
                SampleListRow row = _playerList.GetRow(rowIndex++);
                row.SetAvatar(_avatars.Get(steamId));
                row.SetLabel(0, SteamAvatars.GetName(steamId));
                row.SetBadge(steamId == SteamClient.SteamId.Value ? "YOU" : steamId == _hostSteamId ? "HOST" : null);
            }
        }
        #endregion

        #region Hosting and joining.
        /// <summary>
        /// Starts the server and this peer's own client, then names this peer the lobby's game server, so nobody dials a server that is not
        /// listening yet.
        /// </summary>
        private async void StartHost(Lobby lobby)
        {
            _statusText = "Starting the server.";
            _transport.RemoteSteamId = FishPunchTransport.UnsetSteamId;

            if (!_networkManager.ServerManager.StartConnection())
            {
                ReturnToMenu("The server would not start.");

                return;
            }

            float deadline = Time.realtimeSinceStartup + ServerStartTimeoutSeconds;

            while (!_networkManager.IsServerStarted && Time.realtimeSinceStartup < deadline)
            {
                await Task.Yield();

                if (this == null || _isReturning)
                    return;
            }

            if (!_networkManager.IsServerStarted)
            {
                ReturnToMenu("The server did not start in time.");

                return;
            }

            _networkManager.ClientManager.StartConnection();
            lobby.SetGameServer(SteamClient.SteamId);
            _isGameServerNamed = true;
            _statusText = "Hosting the match.";

            LeaveLobbyIfAlone();
        }

        /// <summary>
        /// Reads the lobby's game server and owner: connects when the server is named, and returns to the menu when the host has left.
        /// </summary>
        /// <remarks>A member that loads after the host named the server has already missed <see cref="OnLobbyGameCreated"/>, so this reads it.</remarks>
        private void TryStartClientFromLobby(Lobby lobby)
        {
            if (lobby.Owner.Id.Value != _hostSteamId)
            {
                ReturnToMenu("The host left before the match started.");

                return;
            }

            uint serverIp = 0;
            ushort serverPort = 0;
            SteamId serverSteamId = default;

            if (lobby.GetGameServer(ref serverIp, ref serverPort, ref serverSteamId) && serverSteamId.Value == _hostSteamId)
                StartClient(serverSteamId.Value);
            else
                _statusText = "Waiting for the host's server.";
        }

        private void StartClient(ulong serverSteamId)
        {
            if (_hasStartedClient)
                return;

            _hasStartedClient = true;
            _transport.RemoteSteamId = serverSteamId;
            _statusText = "Connecting to the host.";
            _networkManager.ClientManager.StartConnection();
        }

        private void LeaveLobby()
        {
            if (_lobby is Lobby lobby && SteamClient.IsValid)
                lobby.Leave();

            _lobby = null;
        }

        /// <summary>
        /// Leaves the lobby once this host is its last member, which closes it: a Steam lobby ends when its last member leaves.
        /// </summary>
        private void LeaveLobbyIfAlone()
        {
            if (_isGameServerNamed && _lobby is Lobby lobby && lobby.MemberCount == 1)
                LeaveLobby();
        }

        /// <summary>
        /// Leaves the lobby, stops every role and loads the menu.
        /// </summary>
        private void ReturnToMenu(string reason)
        {
            if (_isReturning)
                return;

            _isReturning = true;
            Debug.Log($"[{nameof(QuickMatchGame)}] is returning to the menu: {reason}");

            LeaveLobby();
            _networkManager.ClientManager.StopConnection();
            _networkManager.ServerManager.StopConnection(true);
            SceneManager.LoadScene(QuickMatchSession.MenuSceneName);
        }

        /// <summary>
        /// Admits only a member of the lobby. Asked by the transport for each remote client, before FishNet hears of it.
        /// </summary>
        /// <remarks>A member stays in the lobby until it is authenticated, so a real member is always found here.</remarks>
        private bool IsLobbyMember(ulong steamId)
        {
            if (_lobby is not Lobby lobby)
                return false;

            foreach (Friend member in lobby.Members)
            {
                if (member.Id.Value == steamId)
                    return true;
            }

            return false;
        }
        #endregion

        #region Steam and FishNet events.
        /// <summary>
        /// Connects a waiting member once the host names the lobby's game server.
        /// </summary>
        private void OnLobbyGameCreated(Lobby lobby, uint serverIp, ushort serverPort, SteamId serverSteamId)
        {
            if (!_isHost && _lobby is Lobby currentLobby && currentLobby.Id.Value == lobby.Id.Value && serverSteamId.Value == _hostSteamId)
                StartClient(serverSteamId.Value);
        }

        /// <summary>
        /// Lets the host close the lobby once it is alone, and sends a member still waiting back to the menu if the host left.
        /// </summary>
        private void OnLobbyMemberChanged(Lobby lobby, Friend friend)
        {
            if (_lobby is not Lobby currentLobby || currentLobby.Id.Value != lobby.Id.Value)
                return;

            if (_isHost)
                LeaveLobbyIfAlone();
            else if (!_hasStartedClient && friend.Id.Value == _hostSteamId)
                ReturnToMenu("The host left before the match started.");
        }

        /// <summary>
        /// Leaves the lobby once this member is in the match, so the host can close it.
        /// </summary>
        private void OnLocalClientAuthenticated()
        {
            if (_isHost)
                return;

            _statusText = "In the match.";
            LeaveLobby();
        }

        /// <summary>
        /// Returns a member to the menu once its client stops or fails to connect.
        /// </summary>
        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (_isHost || !_hasStartedClient || args.ConnectionState != LocalConnectionState.Stopped)
                return;

            ReturnToMenu("The connection to the host ended.");
        }
        #endregion
    }
}
