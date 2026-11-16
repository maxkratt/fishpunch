using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing;
using UnityEngine;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Tells every client the SteamID of every other client, so any peer can look up who a connection is playing as.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Add it beside the <see cref="NetworkManager"/> on every peer. The server records each client's SteamID as FishPunch authenticated
    /// its link once FishNet authenticates the client, tells the others, and sends the newcomer everyone already present. Clients of any
    /// other transport under Multipass have no SteamID and are left out.
    /// </para>
    /// <para>
    /// Only the server's records are authoritative: a client learns them from the server and cannot vouch for anyone itself.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("FishNet/Transport/FishPunch Steam ID Sharing")]
    public class SteamIdSharing : MonoBehaviour
    {
        #region Public.
        /// <summary>
        /// Raised on any peer when a client's SteamID becomes known, or when the client leaves.
        /// </summary>
        /// <remarks>Also raised, as a leave, for every entry dropped when this peer's server or client stops.</remarks>
        public event SteamIdChangedHandler SteamIdChanged;

        /// <summary>
        /// Handler for the <see cref="SteamIdChanged"/> event.
        /// </summary>
        /// <param name="clientId">The <c>NetworkConnection.ClientId</c> of the client.</param>
        /// <param name="steamId">The client's SteamID64, or <see cref="FishPunchTransport.UnsetSteamId"/> when the client has left.</param>
        public delegate void SteamIdChangedHandler(int clientId, ulong steamId);

        /// <summary>
        /// The clients whose SteamID this peer knows, by <c>NetworkConnection.ClientId</c>.
        /// </summary>
        public IReadOnlyDictionary<int, ulong> SteamIds => _steamIdsByClientId;
        #endregion

        #region Serialized.
        [Tooltip("The NetworkManager to share Steam IDs on. Found on this GameObject or its parents when left empty.")]
        [SerializeField]
        private NetworkManager _networkManager;
        #endregion

        #region Private.
        private readonly Dictionary<int, ulong> _steamIdsByClientId = new();
        private readonly Dictionary<ulong, int> _clientIdsBySteamId = new();
        private bool _isSubscribed;
        #endregion

        /// <summary>
        /// Gets the SteamID of a connected client.
        /// </summary>
        /// <param name="clientId">The client's <c>NetworkConnection.ClientId</c>, on any peer.</param>
        /// <param name="steamId">The client's SteamID64, as Steam authenticated its link.</param>
        /// <returns>True when this peer knows it.</returns>
        public bool TryGetSteamId(int clientId, out ulong steamId) => _steamIdsByClientId.TryGetValue(clientId, out steamId);

        /// <summary>
        /// Gets the SteamID of a connected client.
        /// </summary>
        /// <param name="connection">The client's connection, on any peer.</param>
        /// <param name="steamId">The client's SteamID64, as Steam authenticated its link.</param>
        /// <returns>True when this peer knows it.</returns>
        public bool TryGetSteamId(NetworkConnection connection, out ulong steamId)
        {
            steamId = FishPunchTransport.UnsetSteamId;

            return connection is not null && TryGetSteamId(connection.ClientId, out steamId);
        }

        /// <summary>
        /// Gets the client id of the client playing as a SteamID.
        /// </summary>
        /// <param name="steamId">The SteamID64 to find.</param>
        /// <param name="clientId">The client's <c>NetworkConnection.ClientId</c>.</param>
        /// <returns>True when this peer knows a client with that SteamID.</returns>
        public bool TryGetClientId(ulong steamId, out int clientId) => _clientIdsBySteamId.TryGetValue(steamId, out clientId);

        /// <summary>
        /// Gets this peer's connection for the client playing as a SteamID.
        /// </summary>
        /// <param name="steamId">The SteamID64 to find.</param>
        /// <param name="connection">The server's connection on the server, or the client's view of it on a client.</param>
        /// <returns>True when this peer knows the SteamID and holds a connection for its client.</returns>
        public bool TryGetConnection(ulong steamId, out NetworkConnection connection)
        {
            connection = null;

            if (_networkManager == null || !TryGetClientId(steamId, out int clientId))
                return false;

            Dictionary<int, NetworkConnection> clients = _networkManager.IsServerStarted ? _networkManager.ServerManager.Clients : _networkManager.ClientManager.Clients;

            return clients.TryGetValue(clientId, out connection);
        }

        private void Awake()
        {
            if (_networkManager == null)
                _networkManager = GetComponentInParent<NetworkManager>();

            if (_networkManager == null)
            {
                Debug.LogError($"{nameof(SteamIdSharing)} on [{name}] found no NetworkManager. Assign one, or add it beside the NetworkManager.", this);

                return;
            }

            // A NetworkManager on this same GameObject may not have built its managers yet; Start subscribes then.
            if (_networkManager.ServerManager != null)
                Subscribe();
        }

        private void Start()
        {
            if (_networkManager != null)
                Subscribe();
        }

        private void OnDestroy() => Unsubscribe();

        private void Subscribe()
        {
            if (_isSubscribed)
                return;

            _isSubscribed = true;
            _networkManager.ServerManager.OnAuthenticationResult += OnServerAuthenticationResult;
            _networkManager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
            _networkManager.ServerManager.OnServerConnectionState += OnServerConnectionState;
            _networkManager.ClientManager.RegisterBroadcast<SteamIdBroadcast>(OnSteamIdReceived);
            _networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
        }

        private void Unsubscribe()
        {
            if (!_isSubscribed)
                return;

            _isSubscribed = false;

            if (_networkManager == null)
                return;

            _networkManager.ServerManager.OnAuthenticationResult -= OnServerAuthenticationResult;
            _networkManager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            _networkManager.ServerManager.OnServerConnectionState -= OnServerConnectionState;
            _networkManager.ClientManager.UnregisterBroadcast<SteamIdBroadcast>(OnSteamIdReceived);
            _networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
        }

        #region Server.
        /// <summary>
        /// Records an authenticated client's SteamID, tells the other clients, and sends the newcomer everyone already present.
        /// </summary>
        private void OnServerAuthenticationResult(NetworkConnection connection, bool isAuthenticated)
        {
            if (!isAuthenticated || !TryReadSteamId(connection, out ulong steamId))
                return;

            int clientId = connection.ClientId;
            Record(clientId, steamId);

            SteamIdBroadcast steamIdBroadcast = new() { ClientId = clientId, SteamId = steamId };
            bool isNewcomerLocal = IsLocalClient(connection);

            foreach (NetworkConnection client in _networkManager.ServerManager.Clients.Values)
            {
                if (client == connection || !client.IsAuthenticated || IsLocalClient(client))
                    continue;

                _networkManager.ServerManager.Broadcast(client, steamIdBroadcast);
            }

            // The host's own client shares this component, and so these records, with its server.
            if (isNewcomerLocal)
                return;

            foreach (KeyValuePair<int, ulong> steamIdByClientId in _steamIdsByClientId)
                _networkManager.ServerManager.Broadcast(connection, new SteamIdBroadcast { ClientId = steamIdByClientId.Key, SteamId = steamIdByClientId.Value });
        }

        /// <summary>
        /// Forgets a departing client's SteamID and tells the remaining clients.
        /// </summary>
        private void OnRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped)
                return;

            int clientId = connection.ClientId;

            if (!Forget(clientId))
                return;

            SteamIdBroadcast steamIdBroadcast = new() { ClientId = clientId, SteamId = FishPunchTransport.UnsetSteamId };

            foreach (NetworkConnection client in _networkManager.ServerManager.Clients.Values)
            {
                if (client == connection || !client.IsAuthenticated || IsLocalClient(client))
                    continue;

                _networkManager.ServerManager.Broadcast(client, steamIdBroadcast);
            }
        }

        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped && !_networkManager.ServerManager.IsAnyServerStarted())
                ForgetAll();
        }

        /// <summary>
        /// Reads the SteamID FishPunch authenticated a client's link as. Through FishNet's address lookup, so Multipass maps the id.
        /// </summary>
        private static bool TryReadSteamId(NetworkConnection connection, out ulong steamId) =>
            ulong.TryParse(connection.GetAddress(), out steamId) && steamId != FishPunchTransport.UnsetSteamId;

        private bool IsLocalClient(NetworkConnection connection) =>
            _networkManager.TransportManager.IsLocalTransport(connection.TransportIndex, connection.ClientId);
        #endregion

        #region Client.
        /// <summary>
        /// Applies the server's word about a client, unless this peer is the host, whose records are the server's own.
        /// </summary>
        private void OnSteamIdReceived(SteamIdBroadcast steamIdBroadcast, Channel channel)
        {
            if (_networkManager.IsServerStarted)
                return;

            if (steamIdBroadcast.SteamId == FishPunchTransport.UnsetSteamId)
                Forget(steamIdBroadcast.ClientId);
            else
                Record(steamIdBroadcast.ClientId, steamIdBroadcast.SteamId);
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped && !_networkManager.IsServerStarted)
                ForgetAll();
        }
        #endregion

        #region Records.
        private void Record(int clientId, ulong steamId)
        {
            if (_steamIdsByClientId.TryGetValue(clientId, out ulong recordedSteamId))
            {
                if (recordedSteamId == steamId)
                    return;

                _clientIdsBySteamId.Remove(recordedSteamId);
            }

            _steamIdsByClientId[clientId] = steamId;
            _clientIdsBySteamId[steamId] = clientId;
            RaiseSteamIdChanged(clientId, steamId);
        }

        private bool Forget(int clientId)
        {
            if (!_steamIdsByClientId.Remove(clientId, out ulong steamId))
                return false;

            if (_clientIdsBySteamId.TryGetValue(steamId, out int recordedClientId) && recordedClientId == clientId)
                _clientIdsBySteamId.Remove(steamId);

            RaiseSteamIdChanged(clientId, FishPunchTransport.UnsetSteamId);

            return true;
        }

        /// <summary>
        /// Forgets every client, raising <see cref="SteamIdChanged"/> for each as a leave.
        /// </summary>
        private void ForgetAll()
        {
            if (_steamIdsByClientId.Count == 0)
                return;

            List<int> clientIds = new(_steamIdsByClientId.Keys);

            foreach (int clientId in clientIds)
                Forget(clientId);
        }

        private void RaiseSteamIdChanged(int clientId, ulong steamId)
        {
            try
            {
                SteamIdChanged?.Invoke(clientId, steamId);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }
        #endregion
    }
}
