using System;
using System.Collections.Generic;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks.Data;
using UnityEngine;
using ServerList = Steamworks.ServerList;

namespace FishPunch.Samples.DedicatedServer
{
    /// <summary>
    /// Lists this sample's dedicated servers from Steam's internet or LAN server list, with name, map, players and ping, and joins one
    /// by the fake address it published. A fake address can also be pasted.
    /// </summary>
    /// <remarks>The scene's FishPunch transport is on Fake IP with ticket authentication, to match the server.</remarks>
    public class ServerBrowserPanel : MonoBehaviour
    {
        [Tooltip("Starts Steam for the scene.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager, whose FishPunch transport is on Fake IP.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Tooltip("How long one search waits for servers to answer, in seconds.")]
        [SerializeField]
        private float _searchTimeoutSeconds = 10f;

        [Tooltip("The skin the panel draws with. Empty uses Unity's own.")]
        [SerializeField]
        private GUISkin _guiSkin;

        private FishPunchTransport _transport;
        private bool _isReady;
        private bool _hasStarted;
        private bool _hasConnected;
        private string _statusText = "Refresh to list dedicated servers, or paste a fake address.";
        private string _serverAddressText = string.Empty;
        private Vector2 _listScrollPosition;
        private ServerList.Base _serverList;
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

        private void OnGUI()
        {
            SampleGUI.BeginPanel(_guiSkin, 564f, "FishPunch Server Browser");

            if (!_isReady)
            {
                GUILayout.Label("Steam is not running, or the NetworkManager has no FishPunch transport, so this peer cannot browse or join.");
                SampleGUI.EndPanel();

                return;
            }

            GUILayout.Label(_statusText);

            if (_hasStarted)
            {
                if (GUILayout.Button("Leave"))
                    Leave("Left the server.");

                SampleGUI.EndPanel();

                return;
            }

            GUILayout.BeginHorizontal();

            if (GUILayout.Button("Refresh internet"))
                RefreshInternet();

            if (GUILayout.Button("Refresh LAN"))
                RefreshLan();

            GUILayout.EndHorizontal();

            _listScrollPosition = GUILayout.BeginScrollView(_listScrollPosition);

            foreach (ServerListing serverListing in _serverListings)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(serverListing.Name, GUILayout.Width(200f));
                GUILayout.Label(serverListing.MapName, GUILayout.Width(90f));
                GUILayout.Label($"{serverListing.PlayerCount}/{serverListing.MaximumPlayers}", GUILayout.Width(50f));
                GUILayout.Label($"{serverListing.PingMilliseconds} ms", GUILayout.Width(60f));

                if (GUILayout.Button("Join"))
                    Join(serverListing.Address);

                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();

            SampleGUI.Section("Join by address");
            _serverAddressText = SampleGUI.Field("Fake address", _serverAddressText);

            if (GUILayout.Button("Join address"))
                Join(_serverAddressText.Trim());

            SampleGUI.EndPanel();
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
            _serverList = serverList;

            bool isAnswered = await serverList.RunQueryAsync(_searchTimeoutSeconds);

            // A newer search, a join or this panel's destruction cancelled and disposed this one, so its answer is stale.
            if (serverList != _serverList)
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
                if (TryGetSampleAddress(serverInfo.Tags, out string address))
                    _serverListings.Add(new ServerListing(serverInfo.Name, serverInfo.Map, serverInfo.Players, serverInfo.MaxPlayers, serverInfo.Ping, address));
            }

            CancelSearch();
            _statusText = _serverListings.Count == 0 ? "No servers found." : $"Servers found: {_serverListings.Count}.";
        }

        private void CancelSearch()
        {
            if (_serverList is null)
                return;

            // The application's exit shuts Steam down before this object is destroyed, and that shutdown already freed the search.
            if (_steamBootstrap.IsSteamInitialized)
                _serverList.Dispose();

            _serverList = null;
        }

        private void Join(string serverAddress)
        {
            if (string.IsNullOrEmpty(serverAddress))
            {
                _statusText = "That server published no address.";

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

        private static bool TryGetSampleAddress(string[] gameTags, out string address)
        {
            address = null;

            if (gameTags is null || Array.IndexOf(gameTags, DedicatedServerListing.SampleTag) < 0)
                return false;

            foreach (string gameTag in gameTags)
            {
                if (gameTag.StartsWith(DedicatedServerListing.FakeAddressTagPrefix, StringComparison.Ordinal))
                    address = gameTag.Substring(DedicatedServerListing.FakeAddressTagPrefix.Length);
            }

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
