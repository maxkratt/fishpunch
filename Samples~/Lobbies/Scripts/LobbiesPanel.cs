using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples.Lobbies
{
    /// <summary>
    /// Finds the host through a Steam lobby: the host starts its server, creates a lobby and names itself the lobby's game server, and a
    /// player who enters the lobby connects to that SteamID. The lobby only finds the host; the session runs over FishPunch.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A player joins by an invite or "Join game" in Steam, by a friend's lobby, by a lobby ID, or by launching with
    /// <c>+connect_lobby &lt;lobby id&gt;</c>, which is how Steam starts a game that was not running when its player accepted an invite.
    /// </para>
    /// <para>
    /// The panel is a canvas in the scene; this script fills its texts, shows or hides its parts and listens to its buttons.
    /// </para>
    /// </remarks>
    public class LobbiesPanel : MonoBehaviour
    {
        #region Serialized.
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Tooltip("The most members a lobby this peer creates holds.")]
        [Range(2, 250)]
        [SerializeField]
        private int _maximumLobbyMembers = 8;

        [Header("Panel")]
        [Tooltip("The status line under the title.")]
        [SerializeField]
        private Text _statusLabel;

        [Tooltip("The part shown before hosting or joining.")]
        [SerializeField]
        private GameObject _startGroup;

        [Tooltip("The part shown while hosting or in a lobby.")]
        [SerializeField]
        private GameObject _lobbyGroup;

        [Tooltip("The lobby type tabs, in the order Public, Friends only, Private.")]
        [SerializeField]
        private SampleTabs _lobbyTypeTabs;

        [SerializeField]
        private Button _hostButton;

        [SerializeField]
        private Button _refreshFriendsButton;

        [Tooltip("Friends in a lobby of this game, hidden until a refresh finds one.")]
        [SerializeField]
        private SampleList _friendList;

        [SerializeField]
        private InputField _lobbyIdField;

        [SerializeField]
        private Button _joinLobbyButton;

        [Tooltip("The lobby's buttons, data and members, shown once the lobby is entered.")]
        [SerializeField]
        private GameObject _lobbyDetailsGroup;

        [SerializeField]
        private Button _copyLobbyIdButton;

        [SerializeField]
        private Button _inviteFriendsButton;

        [Tooltip("The lobby data fields, shown to the lobby's owner.")]
        [SerializeField]
        private GameObject _lobbyDataEditGroup;

        [SerializeField]
        private InputField _gameModeField;

        [SerializeField]
        private InputField _mapField;

        [SerializeField]
        private Button _applyLobbyDataButton;

        [Tooltip("The lobby data line, shown to members.")]
        [SerializeField]
        private Text _lobbyDataLabel;

        [SerializeField]
        private SampleList _memberList;

        [SerializeField]
        private Button _leaveButton;
        #endregion

        #region Private.
        private FishPunchTransport _transport;
        private SteamAvatars _avatars;
        private Lobby? _lobby;
        private LobbyType _lobbyType = LobbyType.FriendsOnly;
        private bool _isLobbyOwner;
        private bool _hasStarted;
        private bool _hasConnected;
        private bool _hasStartedClient;
        /// <summary>
        /// Counts leaves, so an async step that resumes after the player left, and perhaps started again, knows to stand down.
        /// </summary>
        private uint _leaveCount;
        private string _statusText = "Not in a lobby.";
        private bool _isReady;
        private float _nextListRefreshTime;
        private string _lobbyGameMode = string.Empty;
        private string _lobbyMap = string.Empty;
        private int _lobbyMemberLimit;
        private readonly List<LobbyMember> _lobbyMembers = new();
        private readonly List<LobbyMember> _friendsInLobbies = new();

        private static readonly string[] LobbyTypeNames = { "Public", "Friends only", "Private" };
        private const string GameModeKey = "game_mode";
        private const string MapKey = "map";
        /// <summary>
        /// The argument Steam launches a game with when its player accepted an invite, or joined a friend, while it was not running.
        /// </summary>
        private const string ConnectLobbyArgument = "+connect_lobby";
        /// <summary>
        /// How often the lists are read again, for avatars Steam sends some time after they are asked for.
        /// </summary>
        private const float ListRefreshIntervalSeconds = 0.25f;
        private const float ServerStartTimeoutSeconds = 10f;
        #endregion

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(LobbiesPanel)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            BindPanel();

            // The bootstrap wakes first, so Steam is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
                return;

            _isReady = true;
            _avatars = new SteamAvatars();
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _steamBootstrap.SteamShutdownStarted += OnSteamShutdownStarted;

            SteamMatchmaking.OnLobbyCreated += OnLobbyCreated;
            SteamMatchmaking.OnLobbyMemberJoined += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberLeave += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDisconnected += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDataChanged += OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyDataChanged += OnLobbyDataChanged;
            SteamMatchmaking.OnLobbyGameCreated += OnLobbyGameCreated;
            SteamFriends.OnGameLobbyJoinRequested += OnGameLobbyJoinRequested;
            SteamFriends.OnPersonaStateChange += OnPersonaStateChanged;

            if (TryGetLaunchLobby(Environment.GetCommandLineArgs(), out ulong launchLobbyId))
                JoinLobby(launchLobbyId);
        }

        private void OnDestroy()
        {
            if (!_isReady)
                return;

            _avatars.Dispose();
            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            _steamBootstrap.SteamShutdownStarted -= OnSteamShutdownStarted;

            SteamMatchmaking.OnLobbyCreated -= OnLobbyCreated;
            SteamMatchmaking.OnLobbyMemberJoined -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberLeave -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDisconnected -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyMemberDataChanged -= OnLobbyMemberChanged;
            SteamMatchmaking.OnLobbyDataChanged -= OnLobbyDataChanged;
            SteamMatchmaking.OnLobbyGameCreated -= OnLobbyGameCreated;
            SteamFriends.OnGameLobbyJoinRequested -= OnGameLobbyJoinRequested;
            SteamFriends.OnPersonaStateChange -= OnPersonaStateChanged;
        }

        #region Panel.
        private void BindPanel()
        {
            _lobbyTypeTabs.Selected = (int)_lobbyType;
            _lobbyTypeTabs.SelectedChanged += index => _lobbyType = (LobbyType)index;
            _hostButton.onClick.AddListener(Host);
            _refreshFriendsButton.onClick.AddListener(RefreshFriendsInLobbies);
            _joinLobbyButton.onClick.AddListener(JoinLobbyById);
            _leaveButton.onClick.AddListener(() => Leave("Left the lobby."));
            _applyLobbyDataButton.onClick.AddListener(() =>
            {
                if (_lobby is Lobby lobby && _isLobbyOwner)
                    SetLobbyData(lobby);
            });
            _copyLobbyIdButton.onClick.AddListener(() =>
            {
                if (_lobby is Lobby lobby)
                    GUIUtility.systemCopyBuffer = lobby.Id.Value.ToString();
            });
            _inviteFriendsButton.onClick.AddListener(() =>
            {
                if (_lobby is Lobby lobby)
                    SteamFriends.OpenGameInviteOverlay(lobby.Id);
            });
            _friendList.SetCount(0);
        }

        /// <summary>
        /// Copies the lobby's state onto the panel. The texts skip a value they already hold.
        /// </summary>
        private void Update()
        {
            if (!_isReady)
            {
                _statusLabel.text = "Steam is not running, or the NetworkManager has no FishPunch transport, so this peer cannot host or join.";
                SetActive(_startGroup, false);
                SetActive(_lobbyGroup, false);

                return;
            }

            _statusLabel.text = _statusText;
            SetActive(_startGroup, !_hasStarted);
            SetActive(_lobbyGroup, _hasStarted);
            SetActive(_lobbyDetailsGroup, _lobby is not null);
            SetActive(_lobbyDataEditGroup, _isLobbyOwner);
            SetActive(_lobbyDataLabel.gameObject, !_isLobbyOwner);

            if (Time.unscaledTime < _nextListRefreshTime)
                return;

            _nextListRefreshTime = Time.unscaledTime + ListRefreshIntervalSeconds;

            if (_hasStarted)
                RefreshMemberList();
            else
                RefreshFriendList();
        }

        private void RefreshMemberList()
        {
            _lobbyDataLabel.text = _lobbyGameMode.Length == 0 && _lobbyMap.Length == 0 ? "The host has set no lobby data." : $"{_lobbyGameMode} on {_lobbyMap}";
            _memberList.SetHeader($"MEMBERS {_lobbyMembers.Count} / {_lobbyMemberLimit}");
            _memberList.SetCount(_lobbyMembers.Count);

            for (int i = 0; i < _lobbyMembers.Count; i++)
            {
                LobbyMember lobbyMember = _lobbyMembers[i];
                SampleListRow row = _memberList.GetRow(i);
                row.SetAvatar(_avatars.Get(lobbyMember.SteamId));
                row.SetLabel(0, lobbyMember.Name);
                row.SetBadge(lobbyMember.IsOwner ? "HOST" : null);
            }
        }

        private void RefreshFriendList()
        {
            _friendList.SetHeader(_friendsInLobbies.Count == 1 ? "1 FRIEND IN A LOBBY" : $"{_friendsInLobbies.Count} FRIENDS IN A LOBBY");
            _friendList.SetCount(_friendsInLobbies.Count);

            for (int i = 0; i < _friendsInLobbies.Count; i++)
            {
                LobbyMember friend = _friendsInLobbies[i];
                ulong lobbyId = friend.LobbyId;
                SampleListRow row = _friendList.GetRow(i);
                row.SetAvatar(_avatars.Get(friend.SteamId));
                row.SetLabel(0, friend.Name);
                row.SetButton("Join", () => JoinLobby(lobbyId));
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
        /// Starts the server and its own client, then creates the lobby, so nobody can dial a server that is not yet listening.
        /// </summary>
        private async void Host()
        {
            _hasStarted = true;
            _isLobbyOwner = true;
            _statusText = "Starting the server.";

            uint leaveCount = _leaveCount;

            _transport.RemoteSteamId = FishPunchTransport.UnsetSteamId;

            if (!_networkManager.ServerManager.StartConnection())
            {
                Leave("The server would not start.");

                return;
            }

            float deadline = Time.realtimeSinceStartup + ServerStartTimeoutSeconds;

            while (!_networkManager.IsServerStarted && Time.realtimeSinceStartup < deadline)
            {
                await Task.Yield();

                // The player pressed Leave, or the scene closed, while the server was starting.
                if (this == null || leaveCount != _leaveCount)
                    return;
            }

            if (!_networkManager.IsServerStarted)
            {
                Leave("The server did not start in time.");

                return;
            }

            _networkManager.ClientManager.StartConnection();
            _statusText = "Creating the lobby.";

            // A refusal is reported in OnLobbyCreated, which carries Steam's reason; the task answers null for it.
            Lobby? createdLobby = await SteamMatchmaking.CreateLobbyAsync(_maximumLobbyMembers);

            // Steam's lobby event cannot tell one create from another, so a lobby created for a host that has since left is left here.
            if (this == null || leaveCount != _leaveCount)
            {
                createdLobby?.Leave();

                return;
            }

            if (createdLobby is not Lobby lobby)
                return;

            _lobby = lobby;
            _statusText = $"Hosting a {LobbyTypeNames[(int)_lobbyType].ToLowerInvariant()} lobby.";

            ApplyLobbyType(lobby);
            SetLobbyData(lobby);
            RefreshLobby(lobby);

            // The server is already listening, so members may dial it from here on.
            lobby.SetGameServer(SteamClient.SteamId);
        }

        private void JoinLobbyById()
        {
            if (ulong.TryParse(_lobbyIdField.text.Trim(), out ulong lobbyId))
                JoinLobby(lobbyId);
            else
                _statusText = "That is not a lobby ID.";
        }

        private async void JoinLobby(ulong lobbyId)
        {
            if (_hasStarted)
            {
                _statusText = "Leave this lobby before joining another.";

                return;
            }

            _hasStarted = true;
            _statusText = $"Entering lobby [{lobbyId}].";

            uint leaveCount = _leaveCount;
            Lobby lobby = new(lobbyId);
            RoomEnter roomEnter = await lobby.Join();

            if (this == null || leaveCount != _leaveCount)
            {
                if (roomEnter == RoomEnter.Success)
                    lobby.Leave();

                return;
            }

            if (roomEnter != RoomEnter.Success)
            {
                _hasStarted = false;
                _statusText = $"Could not enter the lobby: [{roomEnter}].";

                return;
            }

            _lobby = lobby;
            RefreshLobby(lobby);

            Friend owner = lobby.Owner;

            if (owner.IsMe)
                return;

            // A game server set before this peer entered raised no notice for it, so it is read here; otherwise OnLobbyGameCreated follows.
            uint serverIp = 0;
            ushort serverPort = 0;
            SteamId serverSteamId = default;

            if (!lobby.GetGameServer(ref serverIp, ref serverPort, ref serverSteamId))
            {
                _statusText = "Waiting for the host's server.";

                return;
            }

            // The host served this lobby, so a different owner means Steam handed the lobby on after the host left.
            if (serverSteamId.Value != owner.Id.Value)
            {
                Leave("The host of that lobby has left.");

                return;
            }

            StartClient(serverSteamId.Value);
        }

        private void StartClient(ulong serverSteamId)
        {
            if (_hasStartedClient)
                return;

            _hasStartedClient = true;
            _transport.RemoteSteamId = serverSteamId;
            _statusText = $"Connecting to the host [{serverSteamId}].";
            _networkManager.ClientManager.StartConnection();
        }

        private void Leave(string statusText)
        {
            _lobby?.Leave();

            // Cleared before stopping, whose client stop would otherwise call this again.
            _leaveCount++;
            _hasStarted = false;
            _hasConnected = false;
            _hasStartedClient = false;
            _isLobbyOwner = false;
            _lobby = null;
            _lobbyMembers.Clear();
            _lobbyGameMode = string.Empty;
            _lobbyMap = string.Empty;

            _networkManager.ClientManager.StopConnection();
            _networkManager.ServerManager.StopConnection(true);

            _statusText = statusText;
        }
        #endregion

        #region Lobby data.
        private void ApplyLobbyType(Lobby lobby)
        {
            switch (_lobbyType)
            {
                case LobbyType.Public:
                    lobby.SetPublic();
                    break;
                case LobbyType.FriendsOnly:
                    lobby.SetFriendsOnly();
                    break;
                case LobbyType.Private:
                    lobby.SetPrivate();
                    break;
            }

            lobby.SetJoinable(true);
        }

        private void SetLobbyData(Lobby lobby)
        {
            lobby.SetData(GameModeKey, _gameModeField.text);
            lobby.SetData(MapKey, _mapField.text);
        }

        private void RefreshLobby(Lobby lobby)
        {
            _lobbyMembers.Clear();

            ulong ownerSteamId = lobby.Owner.Id.Value;

            foreach (Friend member in lobby.Members)
                _lobbyMembers.Add(new LobbyMember(member.Id.Value, member.Name, lobby.Id.Value, member.Id.Value == ownerSteamId));

            _lobbyMemberLimit = lobby.MaxMembers;
            _lobbyGameMode = lobby.GetData(GameModeKey);
            _lobbyMap = lobby.GetData(MapKey);
        }

        private void RefreshFriendsInLobbies()
        {
            _friendsInLobbies.Clear();

            foreach (Friend friend in SteamFriends.GetFriends())
            {
                if (!friend.IsPlayingThisGame || friend.GameInfo?.Lobby is not Lobby friendLobby)
                    continue;

                _friendsInLobbies.Add(new LobbyMember(friend.Id.Value, friend.Name, friendLobby.Id.Value, isOwner: false));
            }

            _statusText = _friendsInLobbies.Count == 0 ? "No friends are in a lobby of this game." : $"Friends in a lobby of this game: {_friendsInLobbies.Count}.";
        }

        private bool IsCurrentLobby(Lobby lobby) => _lobby is Lobby currentLobby && currentLobby.Id.Value == lobby.Id.Value;

        /// <summary>
        /// Finds the lobby Steam launched this game to join, from <c>+connect_lobby &lt;lobby id&gt;</c>.
        /// </summary>
        /// <remarks>Steam passes it when its player accepts an invite, or joins a friend, while the game is not running.</remarks>
        internal static bool TryGetLaunchLobby(string[] arguments, out ulong lobbyId)
        {
            for (int i = 0; i < arguments.Length - 1; i++)
            {
                if (string.Equals(arguments[i], ConnectLobbyArgument, StringComparison.OrdinalIgnoreCase) && ulong.TryParse(arguments[i + 1], out lobbyId) && lobbyId != 0)
                    return true;
            }

            lobbyId = 0;

            return false;
        }
        #endregion

        #region Steam and FishNet events.
        private void OnLobbyCreated(Result result, Lobby lobby)
        {
            if (result == Result.OK || !_hasStarted)
                return;

            _statusText = $"Steam refused the lobby: [{result}]. The server is still up.";
            Debug.LogError($"[{nameof(LobbiesPanel)}] could not create a lobby: [{result}].");
        }

        private void OnLobbyMemberChanged(Lobby lobby, Friend friend)
        {
            if (IsCurrentLobby(lobby))
                RefreshLobby(lobby);
        }

        private void OnLobbyDataChanged(Lobby lobby)
        {
            if (IsCurrentLobby(lobby))
                RefreshLobby(lobby);
        }

        private void OnLobbyGameCreated(Lobby lobby, uint serverIp, ushort serverPort, SteamId serverSteamId)
        {
            if (!_isLobbyOwner && IsCurrentLobby(lobby))
                StartClient(serverSteamId.Value);
        }

        /// <summary>
        /// Joins the lobby of an invite, or of a friend, accepted in Steam while this game runs.
        /// </summary>
        private void OnGameLobbyJoinRequested(Lobby lobby, SteamId friendSteamId) => JoinLobby(lobby.Id.Value);

        private void OnPersonaStateChanged(Friend friend)
        {
            if (_lobby is Lobby lobby)
                RefreshLobby(lobby);
        }

        /// <summary>
        /// Leaves the lobby when a member's client stops: the server went with the host, even though Steam hands the lobby on.
        /// </summary>
        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (!_hasStarted || _isLobbyOwner)
                return;

            if (args.ConnectionState == LocalConnectionState.Started)
            {
                _hasConnected = true;
                _statusText = "Connected to the host.";
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped && _hasStartedClient)
            {
                Leave(_hasConnected ? "The host left, or the connection dropped." : "Could not connect to the host.");
            }
        }

        private void OnSteamShutdownStarted() => _lobby?.Leave();
        #endregion

        #region Types.
        private enum LobbyType : byte
        {
            Public,
            FriendsOnly,
            Private
        }

        private readonly struct LobbyMember
        {
            public readonly ulong SteamId;
            public readonly string Name;
            public readonly ulong LobbyId;
            public readonly bool IsOwner;

            public LobbyMember(ulong steamId, string name, ulong lobbyId, bool isOwner)
            {
                SteamId = steamId;
                Name = name;
                LobbyId = lobbyId;
                IsOwner = isOwner;
            }
        }
        #endregion
    }
}
