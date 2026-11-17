using FishNet.Managing;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples.DedicatedServer
{
    /// <summary>
    /// Starts a dedicated server on a Steam game server and lists it in Steam's server browser, with the fake address Steam granted in its
    /// game tags, so a browsing client reads the address from the server's entry.
    /// </summary>
    /// <remarks>
    /// The scene's <see cref="SteamBootstrap"/> runs a game server, and its FishPunch transport is on Fake IP with ticket authentication.
    /// </remarks>
    public class DedicatedServerListing : MonoBehaviour
    {
        /// <summary>
        /// The game tag this sample's servers carry, which the browser filters to.
        /// </summary>
        public const string SampleTag = "fishpunch_dedicated_server";
        /// <summary>
        /// The game tag prefix the server's fake address follows.
        /// </summary>
        public const string FakeAddressTagPrefix = "fake=";

        [Tooltip("Starts the Steam game server for the scene, with its game server option on.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager, whose FishPunch transport is on Fake IP.")]
        [SerializeField]
        private NetworkManager _networkManager;

        [Tooltip("The name the server is listed under.")]
        [SerializeField]
        private string _serverName = "FishPunch dedicated server";

        [Tooltip("The map the server lists.")]
        [SerializeField]
        private string _mapName = "Arena";

        [Tooltip("The most players the server lists.")]
        [SerializeField]
        private int _maximumPlayers = 16;

        [Header("Panel")]
        [Tooltip("The line under the title, naming the server and its map.")]
        [SerializeField]
        private Text _statusLabel;

        [Tooltip("The server's details: its SteamID, fake address and player count, one row each.")]
        [SerializeField]
        private SampleList _detailList;

        private FishPunchTransport _transport;
        private ulong _shownSteamId = ulong.MaxValue;
        private string _shownFakeAddress;
        private int _shownPlayerCount = -1;
        private bool _hasShownFakeAddress;

        private const int SteamIdRow = 0;
        private const int FakeAddressRow = 1;
        private const int PlayersRow = 2;

        private void Awake()
        {
            if (_steamBootstrap == null || _networkManager == null || !_steamBootstrap.IsGameServer)
            {
                Debug.LogError($"[{nameof(DedicatedServerListing)}] needs its SteamBootstrap, with its game server option on, and its NetworkManager set.");
                enabled = false;

                return;
            }

            _transport = _networkManager.TransportManager.GetTransport<FishPunchTransport>();

            // The bootstrap wakes first, so the game server is up here or never will be.
            if (!_steamBootstrap.IsSteamInitialized || _transport == null)
            {
                _statusLabel.text = "The Steam game server did not start, or the NetworkManager has no FishPunch transport.";
                _detailList.SetCount(0);
                enabled = false;

                return;
            }

            _statusLabel.text = $"{_serverName} on {_mapName}";
            _detailList.SetHeader("SERVER");
            _detailList.SetCount(3);
            _detailList.GetRow(SteamIdRow).SetLabel(0, "Game server SteamID");
            _detailList.GetRow(FakeAddressRow).SetLabel(0, "Fake address");
            _detailList.GetRow(PlayersRow).SetLabel(0, "Players");

            SteamServer.ServerName = _serverName;
            SteamServer.MapName = _mapName;
            SteamServer.MaxPlayers = _maximumPlayers;
            SteamServer.GameTags = SampleTag;
            SteamServer.AdvertiseServer = true;

            _transport.OnFakeAddressChanged += OnFakeAddressChanged;
        }

        private void Start()
        {
            if (enabled && !_networkManager.IsServerStarted)
                _networkManager.ServerManager.StartConnection();
        }

        private void OnDestroy()
        {
            if (_transport != null)
                _transport.OnFakeAddressChanged -= OnFakeAddressChanged;
        }

        /// <summary>
        /// Copies the server's state onto the panel when it changes.
        /// </summary>
        private void Update()
        {
            // The game server's SteamID arrives when it logs on, after the scene starts.
            if (_steamBootstrap.OwnSteamId != _shownSteamId)
            {
                _shownSteamId = _steamBootstrap.OwnSteamId;
                _detailList.GetRow(SteamIdRow).SetLabel(1, _shownSteamId == 0 ? "Logging on" : _shownSteamId.ToString());
            }

            if (!_hasShownFakeAddress || _transport.FakeAddress != _shownFakeAddress)
            {
                _hasShownFakeAddress = true;
                _shownFakeAddress = _transport.FakeAddress;
                _detailList.GetRow(FakeAddressRow).SetLabel(1, string.IsNullOrEmpty(_shownFakeAddress) ? "Waiting for Steam" : _shownFakeAddress);
            }

            int playerCount = _networkManager.ServerManager.Clients.Count;

            if (playerCount != _shownPlayerCount)
            {
                _shownPlayerCount = playerCount;
                _detailList.GetRow(PlayersRow).SetLabel(1, $"{playerCount} / {_maximumPlayers}");
            }
        }

        /// <summary>
        /// Lists the fake address in the game tags. Steam grants a new one each time the server starts, so it is published, not configured.
        /// </summary>
        private void OnFakeAddressChanged(string fakeAddress)
        {
            SteamServer.GameTags = string.IsNullOrEmpty(fakeAddress) ? SampleTag : $"{SampleTag},{FakeAddressTagPrefix}{fakeAddress}";

            if (!string.IsNullOrEmpty(fakeAddress))
                Debug.Log($"[{nameof(DedicatedServerListing)}] lists [{_serverName}] at the fake address [{fakeAddress}].");
        }
    }
}
