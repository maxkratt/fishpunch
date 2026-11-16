#if FISHPUNCH_FACEPUNCH
using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.FishPunch;
using Steamworks;
using UnityEngine;

namespace FishPunch.Samples.IdentityCheck
{
    /// <summary>
    /// A bare test bench for <see cref="SteamTicketAuthenticator"/> and <see cref="SteamIdSharing"/>: host, join by SteamID, rejoin,
    /// kick and refuse, with what each peer knows shown on screen.
    /// </summary>
    public class IdentityCheck : MonoBehaviour
    {
        private const uint AppId = 480;
        private const int MaximumLogLines = 40;

        private NetworkManager _networkManager;
        private FishPunchTransport _transport;
        private SteamIdSharing _sharing;
        private string _remoteSteamIdText = string.Empty;
        private string _refusedSteamIdText = string.Empty;
        private ulong _refusedSteamId;
        private Vector2 _logScroll;
        private bool _isSteamOwned;
        private readonly List<string> _log = new();

        private void Awake()
        {
            _networkManager = GetComponentInParent<NetworkManager>();
            _transport = GetComponentInParent<FishPunchTransport>();
            _sharing = GetComponentInParent<SteamIdSharing>();

            Application.logMessageReceived += OnLogMessageReceived;

            if (!SteamClient.IsValid)
            {
                try
                {
                    SteamClient.Init(AppId, asyncCallbacks: false);
                    _isSteamOwned = true;
                }
                catch (Exception exception)
                {
                    AddLog($"Steam would not initialize: {exception.Message}");
                }
            }

            if (_transport != null)
                _transport.ConnectingClientFilter = steamId => _refusedSteamId == 0 || steamId != _refusedSteamId;
        }

        private void Start()
        {
            if (_networkManager == null)
                return;

            _networkManager.ServerManager.OnAuthenticationResult += (connection, isAuthenticated) =>
                AddLog($"Server: client {connection.ClientId} [{connection.GetAddress()}] {(isAuthenticated ? "approved" : "refused")}.");
            _networkManager.ServerManager.OnRemoteConnectionState += (connection, args) =>
                AddLog($"Server: client {connection.ClientId} {args.ConnectionState}.");
            _networkManager.ClientManager.OnClientConnectionState += args => AddLog($"Client: {args.ConnectionState}.");
            _networkManager.ClientManager.OnAuthenticated += () => AddLog($"Client: authenticated as client {_networkManager.ClientManager.Connection.ClientId}.");

            if (_sharing != null)
                _sharing.SteamIdChanged += (clientId, steamId) => AddLog($"Sharing: client {clientId} is {(steamId == 0 ? "gone" : steamId.ToString())}.");
        }

        private void Update()
        {
            if (_isSteamOwned && SteamClient.IsValid)
                SteamClient.RunCallbacks();
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLogMessageReceived;

            if (_isSteamOwned && SteamClient.IsValid)
                SteamClient.Shutdown();
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 560, Screen.height - 20), GUI.skin.box);

            if (_networkManager == null || _transport == null)
            {
                GUILayout.Label("Add this beside a NetworkManager and a FishPunchTransport.");
                GUILayout.EndArea();

                return;
            }

            GUILayout.Label(SteamClient.IsValid ? $"This peer: {SteamClient.Name} [{SteamClient.SteamId.Value}]" : "Steam is not running.");
            DrawConnectionControls();
            DrawClients();
            DrawLog();

            GUILayout.EndArea();
        }

        private void DrawConnectionControls()
        {
            bool isServerStarted = _networkManager.IsServerStarted;
            bool isClientStarted = _networkManager.ClientManager.Started;

            GUILayout.Label($"Server: {(isServerStarted ? "started" : "stopped")}   Client: {(isClientStarted ? (_networkManager.IsClientStarted ? "authenticated" : "connecting") : "stopped")}");

            GUILayout.BeginHorizontal();

            if (!isServerStarted && !isClientStarted && GUILayout.Button("Host"))
            {
                _transport.RemoteSteamId = FishPunchTransport.UnsetSteamId;
                _networkManager.ServerManager.StartConnection();
                _networkManager.ClientManager.StartConnection();
            }

            if ((isServerStarted || isClientStarted) && GUILayout.Button("Stop"))
            {
                _networkManager.ClientManager.StopConnection();
                _networkManager.ServerManager.StopConnection(true);
            }

            if (!isServerStarted && isClientStarted && GUILayout.Button("Leave and rejoin"))
            {
                _networkManager.ClientManager.StopConnection();
                _networkManager.ClientManager.StartConnection();
            }

            GUILayout.EndHorizontal();

            if (isServerStarted || isClientStarted)
                return;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Host SteamID", GUILayout.Width(90));
            _remoteSteamIdText = GUILayout.TextField(_remoteSteamIdText, GUILayout.Width(200));

            if (GUILayout.Button("Join") && ulong.TryParse(_remoteSteamIdText.Trim(), out ulong remoteSteamId))
            {
                _transport.RemoteSteamId = remoteSteamId;
                _networkManager.ClientManager.StartConnection();
            }

            if (GUILayout.Button("Paste"))
                _remoteSteamIdText = GUIUtility.systemCopyBuffer;

            GUILayout.EndHorizontal();
        }

        private void DrawClients()
        {
            GUILayout.Space(6);

            if (_networkManager.IsServerStarted)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Refuse SteamID", GUILayout.Width(90));
                _refusedSteamIdText = GUILayout.TextField(_refusedSteamIdText, GUILayout.Width(200));
                ulong.TryParse(_refusedSteamIdText.Trim(), out _refusedSteamId);
                GUILayout.EndHorizontal();
            }

            GUILayout.Label(_sharing == null ? "No SteamIdSharing on this object." : $"Known SteamIDs ({_sharing.SteamIds.Count}):");

            if (_sharing == null)
                return;

            foreach (KeyValuePair<int, ulong> steamIdByClientId in _sharing.SteamIds)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"  client {steamIdByClientId.Key}: {steamIdByClientId.Value}");

                if (_networkManager.IsServerStarted
                    && _networkManager.ServerManager.Clients.TryGetValue(steamIdByClientId.Key, out NetworkConnection connection)
                    && !connection.IsLocalClient
                    && GUILayout.Button("Kick", GUILayout.Width(60)))
                {
                    connection.Disconnect(false);
                }

                GUILayout.EndHorizontal();
            }
        }

        private void DrawLog()
        {
            GUILayout.Space(6);
            GUILayout.Label("Log:");
            _logScroll = GUILayout.BeginScrollView(_logScroll);

            foreach (string line in _log)
                GUILayout.Label(line);

            GUILayout.EndScrollView();
        }

        private void OnLogMessageReceived(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Log)
                AddLog($"{type}: {condition}");
        }

        private void AddLog(string line)
        {
            _log.Add($"{DateTime.Now:HH:mm:ss} {line}");

            if (_log.Count > MaximumLogLines)
                _log.RemoveAt(0);

            _logScroll.y = float.MaxValue;
        }
    }
}
#endif
