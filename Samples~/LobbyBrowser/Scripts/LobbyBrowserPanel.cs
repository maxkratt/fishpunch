using System.Collections.Generic;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

namespace FishPunch.Samples.LobbyBrowser
{
    /// <summary>
    /// A public lobby list with distance filtering and an estimated ping per lobby: hosts open public lobbies, and players search, pick
    /// one by its ping and join.
    /// </summary>
    /// <remarks>
    /// The ping is estimated without contacting the host: the host publishes its Steam ping location as lobby data, and each searcher
    /// combines it with its own through <see cref="SteamNetworkingUtils.EstimatePingTo"/>.
    /// </remarks>
    public class LobbyBrowserPanel : MonoBehaviour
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

        [Tooltip("The skin the panel draws with. Empty uses the FishPunch sample skin.")]
        [SerializeField]
        private GUISkin _guiSkin;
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
        private string _lobbyNameText = string.Empty;
        private string _listHeaderText = string.Empty;
        private Vector2 _listScrollPosition;
        private SampleSkin _sampleSkin;
        private readonly List<LobbyListing> _lobbyListings = new();

        private static readonly string[] LobbyDistanceNames = { "Close", "Default", "Far", "Worldwide" };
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
                Debug.LogError($"[{nameof(LobbyBrowserPanel)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();

            // The bootstrap wakes first, so Steam is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
                return;

            _isReady = true;
            _lobbyNameText = $"{SteamClient.Name}'s lobby";
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _steamBootstrap.SteamShutdownStarted += OnSteamShutdownStarted;

            SteamMatchmaking.OnLobbyCreated += OnLobbyCreated;
            SteamMatchmaking.OnLobbyGameCreated += OnLobbyGameCreated;
        }

        private void OnDestroy()
        {
            _sampleSkin?.Destroy();

            if (!_isReady)
                return;

            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            _steamBootstrap.SteamShutdownStarted -= OnSteamShutdownStarted;

            SteamMatchmaking.OnLobbyCreated -= OnLobbyCreated;
            SteamMatchmaking.OnLobbyGameCreated -= OnLobbyGameCreated;
        }

        #region Drawing.
        private void OnGUI()
        {
            // The sample skin reads the current skin as it is made, which only works inside OnGUI.
            if (_guiSkin == null)
                _sampleSkin ??= new SampleSkin();

            SampleGUI.BeginPanel(_guiSkin != null ? _guiSkin : _sampleSkin.Skin, 460f, "Lobby Browser");

            if (!_isReady)
            {
                SampleGUI.Subtitle("Steam is not running, or the NetworkManager has no FishPunch transport, so this peer cannot host or join.");
                SampleGUI.EndPanel();

                return;
            }

            SampleGUI.Subtitle(_statusText);

            if (_hasStarted)
            {
                if (_lobby is Lobby lobby)
                    SampleGUI.Subtitle(_isLobbyOwner ? $"Hosting lobby {lobby.Id.Value}." : $"In lobby {lobby.Id.Value}.");

                if (GUILayout.Button("Leave"))
                    Leave("Left the lobby.");
            }
            else
            {
                DrawBrowser();
            }

            SampleGUI.EndPanel();
        }

        private void DrawBrowser()
        {
            SampleGUI.Caption("LOBBY NAME");
            _lobbyNameText = GUILayout.TextField(_lobbyNameText);

            if (SampleGUI.PrimaryButton("Host public lobby"))
                Host();

            SampleGUI.Divider();
            _lobbyDistance = (LobbyDistance)SampleGUI.Tabs((int)_lobbyDistance, LobbyDistanceNames);

            if (GUILayout.Button("Search"))
                Search();

            if (_lobbyListings.Count == 0)
                return;

            _listScrollPosition = SampleGUI.BeginList(_listHeaderText, _lobbyListings.Count, _listScrollPosition);

            foreach (LobbyListing lobbyListing in _lobbyListings)
            {
                if (SampleGUI.ListRow(lobbyListing.Name, lobbyListing.MembersText, lobbyListing.PingText, "Join"))
                    JoinLobby(lobbyListing.Lobby);
            }

            SampleGUI.EndList();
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
            lobby.SetData(NameKey, _lobbyNameText);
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
                Debug.LogWarning($"[{nameof(LobbyBrowserPanel)}] has no ping location to publish, so players see this lobby's ping as unknown.");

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
            Debug.LogError($"[{nameof(LobbyBrowserPanel)}] could not create a lobby: [{result}].");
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
