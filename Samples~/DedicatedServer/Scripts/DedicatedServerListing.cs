using FishNet.Managing;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;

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

        [Tooltip("The skin the panel draws with. Empty uses Unity's own.")]
        [SerializeField]
        private GUISkin _guiSkin;

        private FishPunchTransport _transport;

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
                enabled = false;

                return;
            }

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

        private void OnGUI()
        {
            if (!enabled)
                return;

            SampleGUI.BeginPanel(_guiSkin, 464f, "FishPunch Dedicated Server");
            GUILayout.Label($"{_serverName} on {_mapName}");
            GUILayout.Label($"Game server SteamID: {_steamBootstrap.OwnSteamId}");
            GUILayout.Label(string.IsNullOrEmpty(_transport.FakeAddress) ? "Waiting for Steam to grant a fake address." : $"Fake address: {_transport.FakeAddress}");
            GUILayout.Label($"Players: {_networkManager.ServerManager.Clients.Count}");
            SampleGUI.EndPanel();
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
