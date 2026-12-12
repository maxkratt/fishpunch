using System;
using FishNet.Managing;
using Steamworks;
using UnityEngine;

namespace FishPunch.Samples
{
    /// <summary>
    /// Owns Steam for a sample scene: it initializes the user's Steam, or a Steam game server, pumps its callbacks, and shuts it down after
    /// FishNet as the application exits. FishPunch never initializes Steam itself, so a game does this, with this component or its own code.
    /// </summary>
    /// <remarks>
    /// Its <c>Awake</c> runs before every ordinary component's, so Steam is up before any other sample component calls it. Steam outlives a
    /// scene load, so the next scene's bootstrap adopts the running Steam rather than initializing it again. Callbacks are pumped here, so
    /// every Steam callback arrives on the main thread. A game server needs no Steam client running, so a headless build can serve.
    /// </remarks>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public class SteamBootstrap : MonoBehaviour
    {
        #region Public.
        /// <summary>
        /// Raised as the application exits, just before Steam shuts down: the last moment Steam calls can be made.
        /// </summary>
        public event Action SteamShutdownStarted;

        /// <summary>
        /// Whether Steam is up for this scene, initialized here or adopted from an earlier scene.
        /// </summary>
        public bool IsSteamInitialized { get; private set; }

        /// <summary>
        /// The local user's SteamID, or the game server's once its logon completed, or 0 before.
        /// </summary>
        public ulong OwnSteamId { get; private set; }

        /// <summary>
        /// Whether this bootstrap runs a Steam game server rather than the user's Steam.
        /// </summary>
        public bool IsGameServer => _isGameServer;

        /// <summary>
        /// The game port the game server reports to Steam, which Steam's server list gives browsing clients beside the server's IP.
        /// </summary>
        public ushort GameServerPort => _gameServerPort;
        #endregion

        #region Serialized.
        [Tooltip("The game's Steam App ID. 480 is Spacewar, Steam's test app.")]
        [SerializeField]
        private uint _appId = 480;

        [Tooltip("Relaunch a build that was started outside Steam through Steam. Steam ignores it while steam_appid.txt sits beside the executable.")]
        [SerializeField]
        private bool _relaunchThroughSteam;

        [Tooltip("Initialize a Steam game server instead of the user's Steam, as a dedicated server does. Such a peer can only serve.")]
        [SerializeField]
        private bool _isGameServer;

        [Tooltip("Game port the game server reports to Steam.")]
        [SerializeField]
        private ushort _gameServerPort = 27015;

        [Tooltip("Port Steam's server browser queries the game server on.")]
        [SerializeField]
        private ushort _gameServerQueryPort = 27016;

        [Tooltip("The game's folder name, which Steam's server browser matches servers by. spacewar for App ID 480.")]
        [SerializeField]
        private string _gameServerModDirectory = "spacewar";

        [Tooltip("The game's description, shown in Steam's server browser.")]
        [SerializeField]
        private string _gameServerDescription = "FishPunch sample";

        [Tooltip("The game's version, as four numbers such as 1.0.0.0. Steam leaves a server with fewer out of its internet list.")]
        [SerializeField]
        private string _gameServerVersion = "1.0.0.0";
        #endregion

        private void Awake()
        {
            if (_isGameServer ? TryInitializeGameServer() : TryInitializeClient())
                IsSteamInitialized = true;
            else
                enabled = false;
        }

        private bool TryInitializeClient()
        {
            if (_relaunchThroughSteam && SteamClient.RestartAppIfNecessary(_appId))
            {
                Debug.Log($"[{nameof(SteamBootstrap)}] was started outside Steam, so it quits while Steam relaunches it.");
                Application.Quit();

                return false;
            }

            // Steam outlives a scene load, so only the first scene of the process initializes it.
            if (!SteamClient.IsValid)
            {
                try
                {
                    SteamClient.Init(_appId, asyncCallbacks: false);
                }
                catch (Exception exception)
                {
                    Debug.LogError($"[{nameof(SteamBootstrap)}] could not initialize Steam, which must be running: [{exception.Message}].");

                    return false;
                }
            }

            OwnSteamId = SteamClient.SteamId.Value;

            // Started now, so the first connection and ping estimates do not wait on relay discovery.
            SteamNetworkingUtils.InitRelayNetworkAccess();
            Debug.Log($"[{nameof(SteamBootstrap)}] Steam is up as [{SteamClient.Name}] with SteamID [{OwnSteamId}].");

            return true;
        }

        /// <remarks>
        /// The logon completes a moment later, in <see cref="OnGameServerConnected"/>. Facepunch.Steamworks offers only the anonymous logon,
        /// so the server gets a new SteamID each run rather than the persistent one a login token would give.
        /// </remarks>
        private bool TryInitializeGameServer()
        {
            SteamServer.OnSteamServersConnected += OnGameServerConnected;
            SteamServer.OnSteamServerConnectFailure += OnGameServerConnectFailure;

            if (SteamServer.IsValid)
            {
                if (SteamServer.LoggedOn)
                    OwnSteamId = SteamServer.SteamId.Value;

                return true;
            }

            SteamServerInit steamServerInit = new(_gameServerModDirectory, _gameServerDescription)
            {
                GamePort = _gameServerPort,
                QueryPort = _gameServerQueryPort,
                Secure = true,
                VersionString = _gameServerVersion
            };

            try
            {
                SteamServer.Init(_appId, steamServerInit, asyncCallbacks: false);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[{nameof(SteamBootstrap)}] could not initialize a Steam game server: [{exception.Message}].");

                return false;
            }

            SteamServer.DedicatedServer = true;
            SteamServer.LogOnAnonymous();
            SteamNetworkingUtils.InitRelayNetworkAccess();
            Debug.Log($"[{nameof(SteamBootstrap)}] Steam game server initialized on game port [{_gameServerPort}] and query port [{_gameServerQueryPort}], logging on anonymously.");

            return true;
        }

        private void Update()
        {
            // Something else may have shut Steam down, so each pump checks first.
            if (_isGameServer)
            {
                if (SteamServer.IsValid)
                    SteamServer.RunCallbacks();
            }
            else if (SteamClient.IsValid)
            {
                SteamClient.RunCallbacks();
            }
        }

        private void OnGameServerConnected()
        {
            OwnSteamId = SteamServer.SteamId.Value;
            Debug.Log($"[{nameof(SteamBootstrap)}] game server logged on with SteamID [{OwnSteamId}].");
        }

        private void OnGameServerConnectFailure(Result result, bool isStillRetrying) =>
            Debug.LogError($"[{nameof(SteamBootstrap)}] game server could not log on: [{result}], still retrying: [{isStillRetrying}].");

        /// <remarks>Facepunch's events are static, so a subscription left behind would outlive this scene and this play session.</remarks>
        private void OnDestroy()
        {
            SteamServer.OnSteamServersConnected -= OnGameServerConnected;
            SteamServer.OnSteamServerConnectFailure -= OnGameServerConnectFailure;
        }

        /// <summary>
        /// Stops FishNet, then shuts Steam down as the application exits.
        /// </summary>
        /// <remarks>FishNet goes first so its connections close while Steam can still send the close.</remarks>
        private void OnApplicationQuit()
        {
            if (!IsSteamInitialized)
                return;

            SteamShutdownStarted?.Invoke();

            foreach (NetworkManager networkManager in FindObjectsByType<NetworkManager>(FindObjectsSortMode.None))
            {
                networkManager.ClientManager.StopConnection();
                networkManager.ServerManager.StopConnection(true);
            }

            if (_isGameServer)
            {
                SteamServer.LogOff();
                SteamServer.Shutdown();
            }
            else
            {
                SteamClient.Shutdown();
            }

            IsSteamInitialized = false;
        }
    }
}
