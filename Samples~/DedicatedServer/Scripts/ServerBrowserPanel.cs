using System;
using System.Collections.Generic;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.UI;
using ServerList = Steamworks.ServerList;

namespace FishPunch.Samples.DedicatedServer
{
    /// <summary>
    /// Lists this sample's dedicated servers from Steam's internet or LAN server list, with name, map, players and ping, and joins one
    /// by the fake address it published, or by the IP and port Steam lists for a server without one. An address of either kind can also
    /// be pasted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scene's FishPunch transport is on Fake IP with ticket authentication. A client on Fake IP or IP Address dials an address the
    /// same way, so it joins a real IP server without changing its Addressing.
    /// </para>
    /// <para>
    /// The panel is a canvas in the scene; this script fills its texts, shows or hides its parts and listens to its buttons.
    /// </para>
    /// </remarks>
    public class ServerBrowserPanel : MonoBehaviour
    {
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager, whose FishPunch transport is on Fake IP or IP Address.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Tooltip("How long one search waits for servers to answer, in seconds.")]
        [SerializeField]
        private float _searchTimeoutSeconds = 10f;

        [Header("Panel")]
        [Tooltip("The status line under the title.")]
        [SerializeField]
        private Text _statusLabel;

        [Tooltip("The part shown while browsing: refresh buttons, server list and the address field.")]
        [SerializeField]
        private GameObject _browseGroup;

        [Tooltip("The part shown while joined to a server.")]
        [SerializeField]
        private GameObject _sessionGroup;

        [SerializeField]
        private Button _refreshInternetButton;

        [SerializeField]
        private Button _refreshLanButton;

        [Tooltip("The servers found, hidden until a search finds one.")]
        [SerializeField]
        private SampleList _serverList;

        [SerializeField]
        private InputField _serverAddressField;

        [SerializeField]
        private Button _joinAddressButton;

        [SerializeField]
        private Button _leaveButton;

        private FishPunchTransport _transport;
        private bool _isReady;
        private bool _hasStarted;
        private bool _hasConnected;
        private string _statusText = "Refresh to list dedicated servers, or paste a fake address.";
        private ServerList.Base _serverQuery;
        private readonly List<ServerListing> _serverListings = new();

        private const string GameTagsFilterKey = "gametagsand";

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null)
            {
                Debug.LogError($"[{nameof(ServerBrowserPanel)}] needs its SteamBootstrap and NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();
            _refreshInternetButton.onClick.AddListener(RefreshInternet);
            _refreshLanButton.onClick.AddListener(RefreshLan);
            _joinAddressButton.onClick.AddListener(() => Join(_serverAddressField.text.Trim()));
            _leaveButton.onClick.AddListener(() => Leave("Left the server."));
            _serverList.SetCount(0);

            // The bootstrap wakes first, so Steam is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
                return;

            _isReady = true;
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
        }

        private void OnDestroy()
        {
            if (!_isReady)
                return;

            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            CancelSearch();
        }

        private void Update()
        {
            if (!_isReady)
            {
                _statusLabel.text = "Steam is not running, or the NetworkManager has no FishPunch transport, so this peer cannot browse or join.";
                SetActive(_browseGroup, false);
                SetActive(_sessionGroup, false);

                return;
            }

            _statusLabel.text = _statusText;
            SetActive(_browseGroup, !_hasStarted);
            SetActive(_sessionGroup, _hasStarted);
        }

        /// <summary>
        /// Fills the list from the last search.
        /// </summary>
        private void RefreshList()
        {
            _serverList.SetHeader(_serverListings.Count == 1 ? "1 SERVER FOUND" : $"{_serverListings.Count} SERVERS FOUND");
            _serverList.SetCount(_serverListings.Count);

            for (int i = 0; i < _serverListings.Count; i++)
            {
                ServerListing serverListing = _serverListings[i];
                string address = serverListing.Address;
                SampleListRow row = _serverList.GetRow(i);
                row.SetLabel(0, serverListing.Name);
                row.SetLabel(1, serverListing.MapName);
                row.SetLabel(2, $"{serverListing.PlayerCount} / {serverListing.MaximumPlayers}");
                row.SetLabel(3, $"{serverListing.PingMilliseconds} ms");
                row.SetButton("Join", () => Join(address));
            }
        }

        private static void SetActive(GameObject gameObject, bool isActive)
        {
            if (gameObject.activeSelf != isActive)
                gameObject.SetActive(isActive);
        }

        private void RefreshInternet()
        {
            ServerList.Internet internetServerList = new();
            internetServerList.AddFilter(GameTagsFilterKey, DedicatedServerListing.SampleTag);

            _statusText = "Searching the internet list. Steam can take a minute or two to list a new server.";
            Search(internetServerList);
        }

        private void RefreshLan()
        {
            _statusText = "Searching the local network.";
            Search(new ServerList.LocalNetwork());
        }

        private async void Search(ServerList.Base serverList)
        {
            CancelSearch();
            _serverListings.Clear();
            RefreshList();
            _serverQuery = serverList;

            bool isAnswered = await serverList.RunQueryAsync(_searchTimeoutSeconds);

            // A newer search, a join or this panel's destruction cancelled and disposed this one, so its answer is stale.
            if (serverList != _serverQuery)
                return;

            // Facepunch ends a query unanswered only when it was cancelled or Steam went away.
            if (!isAnswered)
            {
                CancelSearch();
                _statusText = "The search stopped because Steam is no longer running.";

                return;
            }

            foreach (ServerInfo serverInfo in serverList.Responsive)
            {
                if (TryGetSampleAddress(serverInfo, out string address))
                    _serverListings.Add(new ServerListing(serverInfo.Name, serverInfo.Map, serverInfo.Players, serverInfo.MaxPlayers, serverInfo.Ping, address));
            }

            CancelSearch();
            RefreshList();
            _statusText = _serverListings.Count == 0 ? "No servers found." : "Pick a server to join.";
        }

        private void CancelSearch()
        {
            if (_serverQuery is null)
                return;

            // The application's exit shuts Steam down before this object is destroyed, and that shutdown already freed the search.
            if (_steamBootstrap.IsSteamInitialized)
                _serverQuery.Dispose();

            _serverQuery = null;
        }

        private void Join(string serverAddress)
        {
            if (string.IsNullOrEmpty(serverAddress))
            {
                _statusText = "There is no address to join.";

                return;
            }

            CancelSearch();

            _transport.RemoteAddress = serverAddress;
            _hasStarted = true;
            _statusText = $"Connecting to [{serverAddress}].";
            _networkManager.ClientManager.StartConnection();
        }

        private void Leave(string statusText)
        {
            // Cleared before stopping, whose client stop would otherwise call this again.
            _hasStarted = false;
            _hasConnected = false;
            _networkManager.ClientManager.StopConnection();
            _statusText = statusText;
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (!_hasStarted)
                return;

            if (args.ConnectionState == LocalConnectionState.Started)
            {
                _hasConnected = true;
                _statusText = "Connected to the server.";
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                Leave(_hasConnected ? "The server closed the connection, or it dropped." : "Could not connect to the server.");
            }
        }

        /// <summary>
        /// Finds whether a listed server is one of this sample's, and the address to dial it at: the fake address in its game tags, or the
        /// IP and game port Steam lists for it when it published none.
        /// </summary>
        private static bool TryGetSampleAddress(ServerInfo serverInfo, out string address)
        {
            address = null;
            string[] gameTags = serverInfo.Tags;

            if (gameTags is null || Array.IndexOf(gameTags, DedicatedServerListing.SampleTag) < 0)
                return false;

            foreach (string gameTag in gameTags)
            {
                if (gameTag.StartsWith(DedicatedServerListing.FakeAddressTagPrefix, StringComparison.Ordinal))
                    address = gameTag.Substring(DedicatedServerListing.FakeAddressTagPrefix.Length);
            }

            // A real IP server publishes no fake address; Steam's own entry holds where it listens.
            if (address is null && serverInfo.Address is not null)
                address = $"{serverInfo.Address}:{serverInfo.ConnectionPort}";

            return true;
        }

        private readonly struct ServerListing
        {
            public readonly string Name;
            public readonly string MapName;
            public readonly int PlayerCount;
            public readonly int MaximumPlayers;
            public readonly int PingMilliseconds;
            public readonly string Address;

            public ServerListing(string name, string mapName, int playerCount, int maximumPlayers, int pingMilliseconds, string address)
            {
                Name = name;
                MapName = mapName;
                PlayerCount = playerCount;
                MaximumPlayers = maximumPlayers;
                PingMilliseconds = pingMilliseconds;
                Address = address;
            }
        }
    }
}
