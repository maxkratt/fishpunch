using System.Net;
using FishNet.Managing;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

namespace FishPunch.Samples.DedicatedServer
{
    /// <summary>
    /// Starts a dedicated server on a Steam game server and lists it in Steam's server browser, reachable by a fake IP or by its real IP,
    /// whichever the scene's FishPunch transport is set to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// On Fake IP, the server listens behind Valve's relay and its real address stays hidden. Steam grants the fake address once the
    /// server starts, so it goes into the game tags, and a browsing client reads it from the server's entry.
    /// </para>
    /// <para>
    /// On IP Address, clients dial the server's UDP port directly, so the port must be open or forwarded, and the address is public. Steam's
    /// server list already gives the server's IP and game port, so the transport's port must match the bootstrap's game port.
    /// </para>
    /// <para>
    /// The scene's <see cref="SteamBootstrap"/> runs a game server, and its FishPunch transport uses ticket authentication.
    /// </para>
    /// </remarks>
    public class DedicatedServerListing : MonoBehaviour
    {
        /// <summary>
        /// The game tag this sample's servers carry, which the browser filters to.
        /// </summary>
        public const string SampleTag = "fishpunch_dedicated_server";
        /// <summary>
        /// The game tag prefix a Fake IP server's address follows. A listing without one is reached at the IP and port Steam lists.
        /// </summary>
        public const string FakeAddressTagPrefix = "fake=";

        #region Serialized.
        [Tooltip("Starts the Steam game server for the scene, with its game server option on.")]
        [SerializeField]
        private SteamBootstrap _steamBootstrap;

        [Tooltip("The scene's NetworkManager, whose FishPunch transport is on Fake IP or IP Address.")]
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

        [Tooltip("The server's details: its SteamID, address and player count, one row each. The address row's button copies the address.")]
        [SerializeField]
        private SampleList _detailList;
        #endregion

        #region Private.
        private FishPunchTransport _transport;
        private bool _isFakeIp;
        private ulong _shownSteamId = ulong.MaxValue;
        /// <summary>
        /// Null until the first Update fills the address row, so an empty address still shows its waiting text.
        /// </summary>
        private string _shownAddress;
        private string _publicAddress = string.Empty;
        private int _shownPlayerCount = -1;

        private const int SteamIdRow = 0;
        private const int AddressRow = 1;
        private const int PlayersRow = 2;
        #endregion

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
                ShowFailure("The Steam game server did not start, or the NetworkManager has no FishPunch transport.");

                return;
            }

            // A game server has no SteamID of its own until it logs on, and anonymous logons get a new one each run, so it cannot be dialled by one.
            if (_transport.Addressing == FishPunchAddressing.SteamId)
            {
                ShowFailure("Set the FishPunch transport's Addressing to Fake IP or IP Address. A dedicated server cannot be reached by Steam ID.");
                Debug.LogError($"[{nameof(DedicatedServerListing)}] needs the FishPunch transport on Fake IP or IP Address.");

                return;
            }

            _isFakeIp = _transport.Addressing == FishPunchAddressing.FakeIp;

            if (!_isFakeIp && _transport.GetPort() != _steamBootstrap.GameServerPort)
                Debug.LogWarning($"[{nameof(DedicatedServerListing)}] listens on port [{_transport.GetPort()}] but tells Steam its game port is [{_steamBootstrap.GameServerPort}], so browsers dial the wrong port. Set them the same.");

            _statusLabel.text = $"{_serverName} on {_mapName}, by {(_isFakeIp ? "fake IP" : "IP address")}";
            _detailList.SetHeader("SERVER");
            _detailList.SetCount(3);
            _detailList.GetRow(SteamIdRow).SetLabel(0, "Game server SteamID");
            _detailList.GetRow(AddressRow).SetLabel(0, _isFakeIp ? "Fake address" : "Public address");
            _detailList.GetRow(PlayersRow).SetLabel(0, "Players");

            // The rows share one template, whose copy button only the address row uses.
            _detailList.GetRow(SteamIdRow).SetButton(null, null);
            _detailList.GetRow(PlayersRow).SetButton(null, null);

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
            // The game server's SteamID, and the public IP Steam sees it at, arrive when it logs on, after the scene starts.
            if (_steamBootstrap.OwnSteamId != _shownSteamId)
            {
                _shownSteamId = _steamBootstrap.OwnSteamId;
                _detailList.GetRow(SteamIdRow).SetLabel(1, _shownSteamId == 0 ? "Logging on" : _shownSteamId.ToString());
            }

            string address = _isFakeIp ? _transport.FakeAddress : GetPublicAddress();

            if (address != _shownAddress)
            {
                _shownAddress = address;
                SampleListRow row = _detailList.GetRow(AddressRow);
                row.SetLabel(1, _shownAddress.Length == 0 ? "Waiting for Steam" : _shownAddress);
                row.SetButton(null, _shownAddress.Length == 0 ? null : CopyAddress);
            }

            int playerCount = _networkManager.ServerManager.Clients.Count;

            if (playerCount != _shownPlayerCount)
            {
                _shownPlayerCount = playerCount;
                _detailList.GetRow(PlayersRow).SetLabel(1, $"{playerCount} / {_maximumPlayers}");
            }
        }

        private void CopyAddress()
        {
            GUIUtility.systemCopyBuffer = _shownAddress;
            Debug.Log($"[{nameof(DedicatedServerListing)}] copied [{_shownAddress}].");
        }

        /// <summary>
        /// The IP Steam sees this server at, with the port it listens on, or empty before the game server has logged on.
        /// </summary>
        /// <remarks>Read until Steam knows it, then kept. Behind a router, players reach that IP only once the port is forwarded to this machine.</remarks>
        private string GetPublicAddress()
        {
            if (_publicAddress.Length > 0 || _shownSteamId is 0 or ulong.MaxValue || !SteamServer.IsValid)
                return _publicAddress;

            IPAddress publicIp = SteamServer.PublicIp;

            if (publicIp is not null && !publicIp.Equals(IPAddress.Any))
                _publicAddress = $"{publicIp}:{_transport.GetPort()}";

            return _publicAddress;
        }

        private void ShowFailure(string text)
        {
            _statusLabel.text = text;
            _detailList.SetCount(0);
            enabled = false;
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
