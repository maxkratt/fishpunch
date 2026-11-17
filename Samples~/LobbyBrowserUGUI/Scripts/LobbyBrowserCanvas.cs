using System.Collections.Generic;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
// Facepunch has a Steamworks.Data.Color too.
using Color = UnityEngine.Color;
#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace FishPunch.Samples.LobbyBrowserUGUI
{
    /// <summary>
    /// The Lobby Browser sample with its panel built in uGUI rather than IMGUI, for comparing the two: a public lobby list with distance
    /// filtering and an estimated ping per lobby.
    /// </summary>
    /// <remarks>
    /// The Steam and FishNet code matches the Lobby Browser sample's <c>LobbyBrowserPanel</c>. Only the drawing differs: the panel is a
    /// canvas in the scene, laid out by layout groups, and this script fills its texts, shows or hides its parts and listens to its
    /// buttons.
    /// </remarks>
    /// <remarks>
    /// The ping is estimated without contacting the host: the host publishes its Steam ping location as lobby data, and each searcher
    /// combines it with its own through <see cref="SteamNetworkingUtils.EstimatePingTo"/>.
    /// </remarks>
    public class LobbyBrowserCanvas : MonoBehaviour
    {
        #region Serialized.
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Tooltip("Most players a hosted lobby holds, the host included.")]
        [Range(2, 250)]
        [SerializeField]
        private int _maximumLobbyMembers = 8;

        [Tooltip("Most lobbies one search returns.")]
        [Range(1, 50)]
        [SerializeField]
        private int _maximumSearchResults = 20;

        [Header("Panel")]
        [Tooltip("The status line under the title.")]
        [SerializeField]
        private Text _statusLabel;

        [Tooltip("The part shown while browsing: name field, host button, distance tabs, search button and list.")]
        [SerializeField]
        private GameObject _browseGroup;

        [Tooltip("The part shown while hosting or in a lobby.")]
        [SerializeField]
        private GameObject _lobbyGroup;

        [Tooltip("The line naming the current lobby.")]
        [SerializeField]
        private Text _lobbyLabel;

        [SerializeField]
        private InputField _lobbyNameField;

        [SerializeField]
        private Button _hostButton;

        [SerializeField]
        private Button _searchButton;

        [SerializeField]
        private Button _leaveButton;

        [Tooltip("One toggle per distance, in the order Close, Default, Far, Worldwide.")]
        [SerializeField]
        private Toggle[] _distanceToggles = new Toggle[0];

        [Tooltip("The label of each distance toggle, recoloured when it is picked.")]
        [SerializeField]
        private Text[] _distanceLabels = new Text[0];

        [Header("List")]
        [Tooltip("The framed list, hidden until a search finds a lobby.")]
        [SerializeField]
        private GameObject _listGroup;

        [SerializeField]
        private Text _listHeaderLabel;

        [Tooltip("The list's scroll view, sized to the rows up to a limit.")]
        [SerializeField]
        private LayoutElement _listViewport;

        [Tooltip("Where rows are added.")]
        [SerializeField]
        private RectTransform _listContent;

        [Tooltip("An inactive row copied for each lobby.")]
        [SerializeField]
        private LobbyBrowserRow _rowTemplate;

        [Tooltip("Most rows shown before the list scrolls.")]
        [SerializeField]
        private int _visibleRowCount = 6;

        [SerializeField]
        private Color _tabTextColor = new(0.722f, 0.769f, 0.812f, 1f);

        [SerializeField]
        private Color _selectedTabTextColor = Color.white;
        #endregion

        #region Private.
        private FishPunchTransport _transport;
        private Lobby? _lobby;
        private LobbyDistance _lobbyDistance = LobbyDistance.Default;
        private bool _isReady;
        private bool _isLobbyOwner;
        private bool _hasStarted;
        private bool _hasConnected;
        private bool _hasStartedClient;
        private uint _leaveCount;
        private uint _searchCount;
        private string _statusText = "Search for lobbies, or host one.";
        private string _listHeaderText = string.Empty;
        private ulong _shownLobbyId;
        private readonly List<LobbyBrowserRow> _rows = new();
        private readonly List<LobbyListing> _lobbyListings = new();

        /// <summary>
        /// Every developer testing on App ID 480 shares one lobby list, so this sample's lobbies carry a tag its searches filter to.
        /// </summary>
        private const string SampleKey = "fishpunch_sample";
        private const string SampleValue = "lobby_browser";
        private const string NameKey = "name";
        private const string PingLocationKey = "ping_location";
        private const int UnsetPingMilliseconds = -1;
        private const float ServerStartTimeoutSeconds = 10f;
        #endregion

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(LobbyBrowserCanvas)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            BindPanel();

            // The bootstrap wakes first, so Steam is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
                return;

            _isReady = true;
            _lobbyNameField.text = $"{SteamClient.Name}'s lobby";
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _steamBootstrap.SteamShutdownStarted += OnSteamShutdownStarted;

            SteamMatchmaking.OnLobbyCreated += OnLobbyCreated;
            SteamMatchmaking.OnLobbyGameCreated += OnLobbyGameCreated;
        }

        private void OnDestroy()
        {
            if (!_isReady)
                return;

            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            _steamBootstrap.SteamShutdownStarted -= OnSteamShutdownStarted;

            SteamMatchmaking.OnLobbyCreated -= OnLobbyCreated;
            SteamMatchmaking.OnLobbyGameCreated -= OnLobbyGameCreated;
        }

        #region Panel.
        /// <summary>
        /// Listens to the panel's controls, and gives the scene an input module for the input handling the project uses.
        /// </summary>
        private void BindPanel()
        {
            EnsureInputModule();

            _hostButton.onClick.AddListener(Host);
            _searchButton.onClick.AddListener(Search);
            _leaveButton.onClick.AddListener(() => Leave("Left the lobby."));

            for (int i = 0; i < _distanceToggles.Length; i++)
            {
                LobbyDistance lobbyDistance = (LobbyDistance)i;
                _distanceToggles[i].isOn = lobbyDistance == _lobbyDistance;
                _distanceToggles[i].onValueChanged.AddListener(isOn =>
                {
                    if (isOn)
                        _lobbyDistance = lobbyDistance;

                    RefreshTabLabels();
                });
            }

            RefreshTabLabels();
            _rowTemplate.gameObject.SetActive(false);
            _listGroup.SetActive(false);
        }

        /// <summary>
        /// Adds the input module that matches the project's input handling, unless the scene already has one.
        /// </summary>
        /// <remarks>
        /// The legacy module throws in a project set to the Input System only, so the scene ships without one and this picks.
        /// </remarks>
        private static void EnsureInputModule()
        {
            EventSystem eventSystem = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();

            if (eventSystem == null || eventSystem.GetComponent<BaseInputModule>() != null)
                return;

#if FISHPUNCH_SAMPLES_INPUT_SYSTEM
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
#else
            eventSystem.gameObject.AddComponent<StandaloneInputModule>();
#endif
        }

        /// <summary>
        /// Copies the state the Steam and FishNet code keeps onto the panel. Each setter skips a value it already holds.
        /// </summary>
        private void Update()
        {
            if (!_isReady)
            {
                _statusLabel.text = "Steam is not running, or the NetworkManager has no FishPunch transport, so this peer cannot host or join.";
                _browseGroup.SetActive(false);
                _lobbyGroup.SetActive(false);

                return;
            }

            _statusLabel.text = _statusText;
            _browseGroup.SetActive(!_hasStarted);
            _lobbyGroup.SetActive(_hasStarted);

            ulong lobbyId = _lobby is Lobby lobby ? lobby.Id.Value : 0;

            if (lobbyId != _shownLobbyId)
            {
                _shownLobbyId = lobbyId;
                _lobbyLabel.text = lobbyId == 0 ? string.Empty : _isLobbyOwner ? $"Hosting lobby {lobbyId}." : $"In lobby {lobbyId}.";
            }

            _lobbyLabel.gameObject.SetActive(lobbyId != 0);
        }

        private void RefreshTabLabels()
        {
            for (int i = 0; i < _distanceLabels.Length && i < _distanceToggles.Length; i++)
                _distanceLabels[i].color = _distanceToggles[i].isOn ? _selectedTabTextColor : _tabTextColor;
        }

        /// <summary>
        /// Rebuilds the list's rows from the last search.
        /// </summary>
        private void RefreshList()
        {
            foreach (LobbyBrowserRow row in _rows)
                Destroy(row.gameObject);

            _rows.Clear();
            _listGroup.SetActive(_lobbyListings.Count > 0);

            if (_lobbyListings.Count == 0)
                return;

            _listHeaderLabel.text = _listHeaderText;

            foreach (LobbyListing lobbyListing in _lobbyListings)
            {
                LobbyBrowserRow row = Instantiate(_rowTemplate, _listContent);
                Lobby lobby = lobbyListing.Lobby;
                row.gameObject.SetActive(true);
                row.Show(lobbyListing.Name, lobbyListing.MembersText, lobbyListing.PingText, () => JoinLobby(lobby));
                _rows.Add(row);
            }

            float rowHeight = ((RectTransform)_rowTemplate.transform).rect.height;
            _listViewport.preferredHeight = rowHeight * Mathf.Min(_lobbyListings.Count, _visibleRowCount);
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

            if (this == null || leaveCount != _leaveCount)
            {
                createdLobby?.Leave();

                return;
            }

            if (createdLobby is not Lobby lobby)
                return;

            _lobby = lobby;

            // Facepunch creates every lobby invisible.
            lobby.SetPublic();
            lobby.SetJoinable(true);
            lobby.SetData(SampleKey, SampleValue);
            lobby.SetData(NameKey, _lobbyNameField.text);
            PublishPingLocation(lobby);

            // The server is already listening, so players may dial it from here on.
            lobby.SetGameServer(SteamClient.SteamId);

            _statusText = "Hosting. Players can find this lobby with Search.";
        }

        private async void Search()
        {
            _statusText = "Searching.";

            uint searchCount = ++_searchCount;

            // An estimate needs this peer's own relay measurement too, which takes seconds after launch, so it is awaited beside the query.
            Task pingDataTask = SteamNetworkingUtils.WaitForPingDataAsync();
            Lobby[] lobbies = await CreateLobbyQuery().RequestAsync();
            await pingDataTask;

            // A newer search started, or the scene closed, while Steam was answering.
            if (this == null || searchCount != _searchCount)
                return;

            _lobbyListings.Clear();

            // Facepunch answers null both when nothing matched and when the request failed.
            if (lobbies is not null)
            {
                foreach (Lobby lobby in lobbies)
                    _lobbyListings.Add(new LobbyListing(lobby, lobby.GetData(NameKey), lobby.MemberCount, lobby.MaxMembers, EstimatePingMilliseconds(lobby)));
            }

            _lobbyListings.Sort(LobbyListing.CompareByPing);
            _listHeaderText = _lobbyListings.Count == 1 ? "1 LOBBY FOUND" : $"{_lobbyListings.Count} LOBBIES FOUND";
            _statusText = _lobbyListings.Count == 0 ? "No lobbies found at that distance, or the search failed." : "Pick a lobby to join.";
            RefreshList();
        }

        private async void JoinLobby(Lobby lobby)
        {
            _hasStarted = true;
            _statusText = $"Entering lobby [{lobby.Id.Value}].";

            uint leaveCount = _leaveCount;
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

            _networkManager.ClientManager.StopConnection();
            _networkManager.ServerManager.StopConnection(true);

            _statusText = statusText;
        }
        #endregion

        #region Ping and search.
        /// <summary>
        /// Publishes this host's ping location once Steam's relay network has measured it.
        /// </summary>
        private async void PublishPingLocation(Lobby lobby)
        {
            uint leaveCount = _leaveCount;
            await SteamNetworkingUtils.WaitForPingDataAsync();

            if (this == null || leaveCount != _leaveCount)
                return;

            if (SteamNetworkingUtils.LocalPingLocation is not NetPingLocation pingLocation)
            {
                Debug.LogWarning($"[{nameof(LobbyBrowserCanvas)}] has no ping location to publish, so players see this lobby's ping as unknown.");

                return;
            }

            lobby.SetData(PingLocationKey, pingLocation.ToString());
        }

        private LobbyQuery CreateLobbyQuery()
        {
            LobbyQuery lobbyQuery = SteamMatchmaking.LobbyList.WithKeyValue(SampleKey, SampleValue).WithMaxResults(_maximumSearchResults);

            // Steam's default distance applies when no distance filter is set, so Default adds none.
            return _lobbyDistance switch
            {
                LobbyDistance.Close => lobbyQuery.FilterDistanceClose(),
                LobbyDistance.Far => lobbyQuery.FilterDistanceFar(),
                LobbyDistance.Worldwide => lobbyQuery.FilterDistanceWorldwide(),
                _ => lobbyQuery
            };
        }

        private static int EstimatePingMilliseconds(Lobby lobby)
        {
            if (NetPingLocation.TryParseFromString(lobby.GetData(PingLocationKey)) is not NetPingLocation pingLocation)
                return UnsetPingMilliseconds;

            int pingMilliseconds = SteamNetworkingUtils.EstimatePingTo(pingLocation);

            return pingMilliseconds < 0 ? UnsetPingMilliseconds : pingMilliseconds;
        }
        #endregion

        #region Steam and FishNet events.
        private void OnLobbyCreated(Result result, Lobby lobby)
        {
            if (result == Result.OK || !_hasStarted)
                return;

            _statusText = $"Steam refused the lobby: [{result}]. The server is still up.";
            Debug.LogError($"[{nameof(LobbyBrowserCanvas)}] could not create a lobby: [{result}].");
        }

        private void OnLobbyGameCreated(Lobby lobby, uint serverIp, ushort serverPort, SteamId serverSteamId)
        {
            if (!_isLobbyOwner && _lobby is Lobby currentLobby && currentLobby.Id.Value == lobby.Id.Value)
                StartClient(serverSteamId.Value);
        }

        /// <summary>
        /// Leaves the lobby when a player's client stops: the server went with the host, even though Steam hands the lobby on.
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
        private enum LobbyDistance : byte
        {
            Close,
            Default,
            Far,
            Worldwide
        }

        private readonly struct LobbyListing
        {
            public readonly Lobby Lobby;
            public readonly string Name;
            public readonly int PingMilliseconds;
            /// <summary>
            /// The member count and ping written out once, so drawing the list each pass makes no strings.
            /// </summary>
            public readonly string MembersText;
            public readonly string PingText;

            public LobbyListing(Lobby lobby, string name, int memberCount, int memberLimit, int pingMilliseconds)
            {
                Lobby = lobby;
                Name = name;
                PingMilliseconds = pingMilliseconds;
                MembersText = $"{memberCount} / {memberLimit}";
                PingText = pingMilliseconds == UnsetPingMilliseconds ? "? ms" : $"{pingMilliseconds} ms";
            }

            /// <remarks>The unset ping wraps to the largest unsigned value, so it sorts last.</remarks>
            public static int CompareByPing(LobbyListing left, LobbyListing right) => ((uint)left.PingMilliseconds).CompareTo((uint)right.PingMilliseconds);
        }
        #endregion
    }
}
