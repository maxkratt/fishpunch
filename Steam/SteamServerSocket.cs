using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using FishNet.Managing;
using Steamworks;
using Steamworks.Data;
using SteamConnection = Steamworks.Data.Connection;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// The server side of the transport: a Steam listen socket and the clients it admitted, plus the host's own client paired in process.
    /// </summary>
    /// <remarks>
    /// Facepunch reports status changes from inside <c>RunCallbacks</c>, possibly on its own thread, so they are queued and applied on
    /// FishNet's incoming pass. A client Steam closed is dropped one pass later, so messages it sent just before closing are still read.
    /// </remarks>
    internal sealed class SteamServerSocket : ISocketManager
    {
        private readonly FishPunchTransport _transport;
        private readonly FacepunchSteamCore _core;
        private SocketManager _socketManager;
        private LocalConnectionState _state = LocalConnectionState.Stopped;
        private bool _isReceiving;
        private bool _isPerConnectionReceive;
        private int _loopbackId = UnsetId;
        private long _fakeIpDeadlineTimestamp = UnsetTimestamp;
        private bool _isFakeIpSubscribed;

        private readonly Dictionary<SteamConnection, int> _idsBySteamConnection = new();
        private readonly Dictionary<int, SteamConnection> _steamConnectionsById = new();
        private readonly Dictionary<int, ulong> _steamIdsById = new();
        private readonly List<SteamConnection> _departedSteamConnections = new();
        /// <summary>
        /// Clients accepted but not yet connected, which already hold a place against the maximum.
        /// </summary>
        private readonly HashSet<SteamConnection> _joiningSteamConnections = new();
        private readonly List<SteamConnection> _refusedSteamConnections = new();
        private readonly ConcurrentQueue<SteamStatusChange> _statusChanges = new();
        private readonly SteamSendQueue _sendQueue = new();
        private readonly SteamReceiveBuffer _receiveBuffer = new();
        private readonly LoopbackQueue _fromHostClient = new();
        private readonly ConnectionIdPool _idPool = new();
        /// <summary>
        /// The receive wrapper of each admitted client while Per-Connection Receive is on.
        /// </summary>
        private readonly Dictionary<SteamConnection, SteamServerLink> _serverLinks = new();
        private readonly ConcurrentQueue<NetAddress> _fakeIpResults = new();

        /// <summary>
        /// The id that marks "no connection".
        /// </summary>
        internal const int UnsetId = -1;
        /// <summary>
        /// The fake port a Fake IP server listens on: the first and only one it asks for.
        /// </summary>
        private const int FakePortIndex = 0;
        /// <summary>
        /// How long Steam gets to answer a fake address request before the server reads it back, in seconds.
        /// </summary>
        /// <remarks>Facepunch raises nothing when a request fails, so an unanswered request is read back after this long.</remarks>
        private const long FakeIpTimeoutSeconds = 5;
        /// <summary>
        /// The value of <see cref="_fakeIpDeadlineTimestamp"/> while no request is outstanding.
        /// </summary>
        private const long UnsetTimestamp = 0;

        internal SteamServerSocket(FishPunchTransport transport, FacepunchSteamCore core)
        {
            _transport = transport;
            _core = core;
        }

        /// <summary>
        /// The server's local state.
        /// </summary>
        internal LocalConnectionState State => _state;

        /// <summary>
        /// True while a listen socket is open.
        /// </summary>
        internal bool IsListening => _socketManager is not null;

        /// <summary>
        /// The connection id of the host's own client, or <see cref="UnsetId"/> when none is paired.
        /// </summary>
        internal int LoopbackId => _loopbackId;

        /// <summary>
        /// The number of reliable messages Steam refused, each of which closed its link.
        /// </summary>
        internal long RefusedReliableSendCount { get; private set; }

        private NetworkManager NetworkManager => _transport.NetworkManager;

        #region Starting and stopping.
        /// <summary>
        /// Opens the listen socket for the transport's addressing.
        /// </summary>
        internal bool Start()
        {
            if (_state != LocalConnectionState.Stopped)
                return false;

            if (!SteamSettings.TryPrepareSteam(_transport))
                return false;

            SetState(LocalConnectionState.Starting);

            _sendQueue.SendBufferBytes = SteamSettings.GetSendBufferBytes(_transport);
            _isPerConnectionReceive = _transport.PerConnectionReceive;
            _idPool.Reset();
            _socketManager = CreateListenSocket();

            if (!IsListening)
            {
                NetworkManager.LogError($"Steam could not open a [{_transport.Addressing}] listen socket.");
                SetState(LocalConnectionState.Stopped);

                return false;
            }

            SetState(LocalConnectionState.Started);
            NetworkManager.Log(_transport.Addressing == FishPunchAddressing.FakeIp
                ? "FishPunch server listening by [FakeIp]. Its address is logged once Steam grants it."
                : $"FishPunch server listening by [{_transport.Addressing}] on port [{_transport.GetPort()}].");

            return true;
        }

        /// <summary>
        /// Drops every client, the host's own included, closes the listen socket and walks the state down.
        /// </summary>
        internal bool Stop()
        {
            if (_state is LocalConnectionState.Stopped or LocalConnectionState.Stopping)
                return false;

            SetState(LocalConnectionState.Stopping);

            // The host's own client loses its server with it, as it would over a socket.
            if (_loopbackId != UnsetId)
            {
                UnpairLoopbackClient();
                _core.Client.OnLoopbackServerStopped();
            }

            List<int> connectionIds = new(_steamConnectionsById.Keys);

            foreach (int connectionId in connectionIds)
                DisconnectRemoteClient(connectionId, isLingering: false, isQueueReleased: false);

            ReleaseListenSocket();
            SetState(LocalConnectionState.Stopped);

            return true;
        }

        /// <summary>
        /// Disconnects one client.
        /// </summary>
        /// <param name="connectionId">The client.</param>
        /// <param name="immediately">False also hands Steam this transport's own queued reliable messages before the close, so a kick's reason arrives.</param>
        /// <remarks>
        /// Every close lingers, so what Steam already holds still reaches the client: FishNet itself only ever disconnects with
        /// <paramref name="immediately"/> true, a moment after sending a kick's reason.
        /// </remarks>
        internal bool StopConnection(int connectionId, bool immediately)
        {
            if (connectionId != UnsetId && connectionId == _loopbackId)
            {
                if (immediately)
                    return _core.Client.Stop();

                // As a remote kick lingers, the host's own client still gets what was sent to it before it stops.
                UnpairLoopbackClient();
                _core.Client.OnLoopbackKicked();

                return true;
            }

            return DisconnectRemoteClient(connectionId, isLingering: true, isQueueReleased: !immediately);
        }

        private SocketManager CreateListenSocket()
        {
            try
            {
                switch (_transport.Addressing)
                {
                    case FishPunchAddressing.IpAddress:
                        if (SteamAddress.TryParse(_transport.BindAddress, _transport.GetPort(), out NetAddress bindAddress, isPortForced: true))
                            return SteamNetworkingSockets.CreateNormalSocket(bindAddress, this);

                        NetworkManager.LogError($"[{_transport.BindAddress}] is not an IP address or [{SteamAddress.LocalhostText}], so the server cannot listen on it.");

                        return null;
                    case FishPunchAddressing.FakeIp:
                        RequestFakeIp();

                        return SteamNetworkingSockets.CreateRelaySocketFakeIP(FakePortIndex, this);
                    case FishPunchAddressing.SteamId:
                    default:
                        return SteamNetworkingSockets.CreateRelaySocket(_transport.GetPort(), this);
                }
            }
            // Facepunch throws when Steam hands back an invalid socket.
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Asks Steam for a fake address, or adopts the one this process was already granted.
        /// </summary>
        private void RequestFakeIp()
        {
            if (!_isFakeIpSubscribed)
            {
                SteamNetworkingSockets.OnFakeIPResult += OnFakeIpResult;
                _isFakeIpSubscribed = true;
            }

            if (SteamNetworkingSockets.RequestFakeIP(numFakePorts: 1))
                _fakeIpDeadlineTimestamp = Stopwatch.GetTimestamp() + FakeIpTimeoutSeconds * Stopwatch.Frequency;
            else
                ReadFakeIp();
        }

        /// <summary>
        /// Reads back the fake address Steam holds for this process, for a request that raised nothing.
        /// </summary>
        private void ReadFakeIp()
        {
            _fakeIpDeadlineTimestamp = UnsetTimestamp;

            Result result = SteamNetworkingSockets.GetFakeIP(FakePortIndex, out NetAddress netAddress);

            // A game server's grant waits for its logon, which can take longer than the timeout; the grant still raises the event.
            if (result == Result.OK)
                ApplyFakeIp(netAddress);
            else if (result == Result.Busy)
                NetworkManager.LogWarning($"Steam has not answered the fake address request after [{FakeIpTimeoutSeconds}] seconds. The address is applied when Steam grants it.");
            else
                NetworkManager.LogError($"Steam did not grant a fake address: [{result}]. Clients cannot reach this server by one.");
        }

        /// <summary>
        /// Records the fake address Steam granted this server and tells the game.
        /// </summary>
        /// <remarks>Formatting an address is a native call, so this runs only while Steam is up.</remarks>
        private void ApplyFakeIp(NetAddress netAddress)
        {
            _fakeIpDeadlineTimestamp = UnsetTimestamp;
            string fakeAddress = netAddress.ToString();

            NetworkManager.Log($"Steam granted this server the fake address [{fakeAddress}].");
            _transport.SetFakeAddress(fakeAddress);
        }

        private void OnFakeIpResult(NetAddress netAddress) => _fakeIpResults.Enqueue(netAddress);

        private void ReleaseListenSocket()
        {
            if (_isFakeIpSubscribed)
            {
                SteamNetworkingSockets.OnFakeIPResult -= OnFakeIpResult;
                _isFakeIpSubscribed = false;
            }

            _fakeIpDeadlineTimestamp = UnsetTimestamp;

            while (_fakeIpResults.TryDequeue(out _)) { }

            _transport.SetFakeAddress(string.Empty);

            if (_socketManager is not null)
            {
                _socketManager.Interface = null;

                if (!FacepunchSteamCore.IsSteamShutDown())
                    _socketManager.Close();
            }

            _socketManager = null;
            _idsBySteamConnection.Clear();
            _steamConnectionsById.Clear();
            _steamIdsById.Clear();
            _departedSteamConnections.Clear();
            _joiningSteamConnections.Clear();
            _refusedSteamConnections.Clear();
            _serverLinks.Clear();
            _sendQueue.Clear();
            _receiveBuffer.Clear();
            _fromHostClient.Clear();

            while (_statusChanges.TryDequeue(out _)) { }
        }

        private void SetState(LocalConnectionState state)
        {
            if (_state == state)
                return;

            _state = state;
            _transport.HandleServerConnectionState(new ServerConnectionStateArgs(state, _transport.Index));
        }
        #endregion

        #region Connections.
        /// <summary>
        /// Gets whether a client is connected.
        /// </summary>
        internal RemoteConnectionState GetConnectionState(int connectionId) =>
            _steamIdsById.ContainsKey(connectionId) ? RemoteConnectionState.Started : RemoteConnectionState.Stopped;

        /// <summary>
        /// Gets a client's Steam-authenticated SteamID64, or an empty string when it is unknown.
        /// </summary>
        internal string GetConnectionAddress(int connectionId) =>
            _steamIdsById.TryGetValue(connectionId, out ulong steamId) ? steamId.ToString() : string.Empty;

        /// <summary>
        /// Gets a client's Steam-authenticated SteamID64.
        /// </summary>
        internal bool TryGetSteamId(int connectionId, out ulong steamId) => _steamIdsById.TryGetValue(connectionId, out steamId);

        /// <summary>
        /// Finds the client playing as a SteamID. A short scan, since a server holds few clients and this is not called per message.
        /// </summary>
        internal bool TryGetConnectionId(ulong steamId, out int connectionId)
        {
            foreach (KeyValuePair<int, ulong> steamIdById in _steamIdsById)
            {
                if (steamIdById.Value != steamId)
                    continue;

                connectionId = steamIdById.Key;

                return true;
            }

            connectionId = UnsetId;

            return false;
        }

        /// <summary>
        /// Reads Steam's status of a remote client's link. The host's own client has none.
        /// </summary>
        internal bool TryGetLinkStatus(int connectionId, out SteamLinkStatus linkStatus)
        {
            linkStatus = default;

            return _steamConnectionsById.TryGetValue(connectionId, out SteamConnection steamConnection)
                && SteamSettings.TryReadLinkStatus(steamConnection, _sendQueue.GetQueuedReliableBytes(steamConnection), out linkStatus);
        }

        /// <summary>
        /// The unreliable messages Steam refused on this server's links.
        /// </summary>
        internal long RefusedUnreliableSendCount => _sendQueue.RefusedUnreliableSendCount;

        /// <summary>
        /// Registers the host's own client as a remote client of this server.
        /// </summary>
        internal bool TryPairLoopbackClient(ulong steamId)
        {
            if (_state != LocalConnectionState.Started || _loopbackId != UnsetId)
                return false;

            int connectionId = _idPool.Rent();

            if (connectionId == UnsetId)
                return false;

            _loopbackId = connectionId;
            _steamIdsById[connectionId] = steamId;
            _transport.HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Started, connectionId, _transport.Index));

            return true;
        }

        /// <summary>
        /// Forgets the host's own client and tells FishNet it left.
        /// </summary>
        internal void UnpairLoopbackClient()
        {
            if (_loopbackId == UnsetId)
                return;

            int connectionId = _loopbackId;
            _loopbackId = UnsetId;
            _fromHostClient.Clear();
            _steamIdsById.Remove(connectionId);

            _transport.HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, connectionId, _transport.Index));
            _idPool.Return(connectionId);
        }

        /// <summary>
        /// Accepts a client asking to connect, unless the server is full or the transport's ConnectingClientFilter refuses it.
        /// </summary>
        private void AcceptOrRefuse(SteamConnection steamConnection, ulong steamId)
        {
            // The host's own client takes one place, and so does each client accepted but still connecting.
            int connectedCount = _steamConnectionsById.Count + _joiningSteamConnections.Count + (_loopbackId != UnsetId ? 1 : 0);

            if (connectedCount >= _transport.GetMaximumClients())
            {
                steamConnection.Close(false, SteamMessages.ApplicationCloseReason, "The server is full.");

                return;
            }

            if (!IsAcceptedByFilter(steamId))
            {
                steamConnection.Close(false, SteamMessages.ApplicationCloseReason, "Refused by the server.");

                return;
            }

            Result result = steamConnection.Accept();

            if (result == Result.OK)
            {
                _joiningSteamConnections.Add(steamConnection);
                SteamSettings.ConfigureLanes(_transport, steamConnection);
            }
            else
                NetworkManager.LogError($"Steam could not accept a client: [{result}].");
        }

        /// <summary>
        /// Asks the transport's ConnectingClientFilter, if any, about a client; one that throws refuses it.
        /// </summary>
        private bool IsAcceptedByFilter(ulong steamId)
        {
            FishPunchTransport.ConnectingClientFilterHandler connectingClientFilter = _transport.ConnectingClientFilter;

            if (connectingClientFilter is null)
                return true;

            try
            {
                return connectingClientFilter(steamId);
            }
            catch (Exception exception)
            {
                NetworkManager.LogError($"The ConnectingClientFilter threw for Steam client [{steamId}], so it was refused: [{exception}].");

                return false;
            }
        }

        /// <summary>
        /// Registers a connected client with FishNet.
        /// </summary>
        private bool TryAdmitClient(SteamConnection steamConnection, ulong steamId)
        {
            if (_idsBySteamConnection.ContainsKey(steamConnection))
                return true;

            int connectionId = _idPool.Rent();

            if (connectionId == UnsetId)
            {
                NetworkManager.LogWarning($"Steam client [{steamId}] was refused: the server has no connection id to give it.");

                return false;
            }

            _idsBySteamConnection[steamConnection] = connectionId;
            _steamConnectionsById[connectionId] = steamConnection;
            _steamIdsById[connectionId] = steamId;

            if (_isPerConnectionReceive)
                _serverLinks[steamConnection] = new SteamServerLink(this, steamConnection);

            _transport.HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Started, connectionId, _transport.Index));

            return true;
        }

        private bool DisconnectRemoteClient(int connectionId, bool isLingering, bool isQueueReleased)
        {
            if (!_steamConnectionsById.Remove(connectionId, out SteamConnection steamConnection))
                return false;

            _idsBySteamConnection.Remove(steamConnection);
            _steamIdsById.Remove(connectionId);
            _departedSteamConnections.Remove(steamConnection);
            _serverLinks.Remove(steamConnection);

            if (!FacepunchSteamCore.IsSteamShutDown())
            {
                // A kick's reason has to reach Steam before the close, or the linger has nothing to deliver.
                if (isQueueReleased)
                    _sendQueue.ReleaseAllQueuedReliableSends(steamConnection);

                steamConnection.Close(isLingering, SteamMessages.ApplicationCloseReason, "Disconnected by the server.");
            }

            _sendQueue.Discard(steamConnection);
            _transport.HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, connectionId, _transport.Index));
            _idPool.Return(connectionId);

            return true;
        }

        /// <summary>
        /// Drops a client Steam closed during an earlier pass.
        /// </summary>
        private void DropDepartedClient(SteamConnection steamConnection)
        {
            // Steam keeps a closed connection's handle until it is closed locally too.
            if (!FacepunchSteamCore.IsSteamShutDown())
                steamConnection.Close(false, SteamMessages.ApplicationCloseReason, null);

            _sendQueue.Discard(steamConnection);
            _serverLinks.Remove(steamConnection);

            if (!_idsBySteamConnection.Remove(steamConnection, out int connectionId))
                return;

            _steamConnectionsById.Remove(connectionId);
            _steamIdsById.Remove(connectionId);

            _transport.HandleRemoteConnectionState(new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, connectionId, _transport.Index));
            _idPool.Return(connectionId);
        }

        private void ApplyStatusChange(SteamStatusChange statusChange)
        {
            SteamConnection steamConnection = statusChange.SteamConnection;

            switch (statusChange.State)
            {
                case ConnectionState.Connecting:
                    AcceptOrRefuse(steamConnection, statusChange.SteamId);
                    break;
                case ConnectionState.Connected:
                    _joiningSteamConnections.Remove(steamConnection);

                    if (!TryAdmitClient(steamConnection, statusChange.SteamId))
                        steamConnection.Close(false, SteamMessages.ApplicationCloseReason, "Refused by the server.");

                    break;
                case ConnectionState.ClosedByPeer:
                case ConnectionState.ProblemDetectedLocally:
                    _joiningSteamConnections.Remove(steamConnection);

                    if (!_idsBySteamConnection.ContainsKey(steamConnection))
                    {
                        steamConnection.Close(false, SteamMessages.ApplicationCloseReason, null);
                    }
                    else
                    {
                        NetworkManager.Log($"Steam client [{statusChange.SteamId}] closed: [{statusChange.EndReason}].");

                        if (!_departedSteamConnections.Contains(steamConnection))
                            _departedSteamConnections.Add(steamConnection);
                    }

                    break;
            }
        }
        #endregion

        #region Sending and receiving.
        /// <summary>
        /// Sends a packet to one client, or hands it to the host's own client in process.
        /// </summary>
        internal void Send(byte channelId, ArraySegment<byte> segment, int connectionId)
        {
            if (_state != LocalConnectionState.Started)
                return;

            Channel channel = SteamMessages.ToChannel(channelId);

            if (connectionId != UnsetId && connectionId == _loopbackId)
            {
                _core.Client.EnqueueFromServer(segment, channel);

                return;
            }

            if (!_steamConnectionsById.TryGetValue(connectionId, out SteamConnection steamConnection) || _departedSteamConnections.Contains(steamConnection))
                return;

            if (FacepunchSteamCore.IsSteamShutDown())
                return;

            _sendQueue.Send(steamConnection, channel, segment);
        }

        /// <summary>
        /// Queues a packet the host's own client sent, for the next incoming pass.
        /// </summary>
        internal void EnqueueFromHostClient(ArraySegment<byte> segment, Channel channel)
        {
            if (_state == LocalConnectionState.Started && _loopbackId != UnsetId)
                _fromHostClient.Enqueue(segment, channel);
        }

        /// <summary>
        /// Drops departed clients, applies Steam's status changes, then hands FishNet every packet received.
        /// </summary>
        internal void IterateIncoming()
        {
            if (_state != LocalConnectionState.Started)
                return;

            // Taken off the end, so a departure handler that drops another entry leaves the drain intact.
            while (_departedSteamConnections.Count > 0)
            {
                int lastIndex = _departedSteamConnections.Count - 1;
                SteamConnection departedSteamConnection = _departedSteamConnections[lastIndex];
                _departedSteamConnections.RemoveAt(lastIndex);

                DropDepartedClient(departedSteamConnection);
            }

            // A game that shut Steam down while the server ran has taken every link with it, so the server stops rather than calling into it.
            if (FacepunchSteamCore.IsSteamShutDown())
            {
                NetworkManager.LogWarning("Steam was shut down while the FishPunch server was running, so the server stopped.");
                Stop();

                return;
            }

            while (_fakeIpResults.TryDequeue(out NetAddress fakeAddress))
                ApplyFakeIp(fakeAddress);

            // Facepunch raises nothing when a request fails, so this only compares two numbers until the deadline passes.
            if (_fakeIpDeadlineTimestamp != UnsetTimestamp && Stopwatch.GetTimestamp() >= _fakeIpDeadlineTimestamp)
                ReadFakeIp();

            while (_state == LocalConnectionState.Started && _statusChanges.TryDequeue(out SteamStatusChange statusChange))
                ApplyStatusChange(statusChange);

            while (_state == LocalConnectionState.Started && _loopbackId != UnsetId && _fromHostClient.TryDequeue(out ArraySegment<byte> segment, out Channel channel))
            {
                _transport.HandleServerReceivedDataArgs(new ServerReceivedDataArgs(segment, channel, _loopbackId, _transport.Index));
                LoopbackQueue.Release(segment);
            }

            if (!IsListening)
                return;

            _isReceiving = true;

            if (_isPerConnectionReceive)
            {
                // Nothing in a receive changes the links: messages are only buffered, and handed over below.
                foreach (SteamServerLink serverLink in _serverLinks.Values)
                    serverLink.Receive(SteamMessages.MaximumMessagesPerReceive, receiveToEnd: true);
            }
            else
            {
                _socketManager.Receive(SteamMessages.MaximumMessagesPerReceive, receiveToEnd: true);
            }

            _isReceiving = false;

            // Handed over only now: FishNet may kick a client from its handler, which must not happen while Facepunch walks the messages.
            for (int i = 0; i < _receiveBuffer.Count && _state == LocalConnectionState.Started; i++)
            {
                _receiveBuffer.Get(i, out int connectionId, out Channel channel, out ArraySegment<byte> payload);

                // A client dropped by an earlier packet's handler in this pass is nobody's now.
                if (_steamConnectionsById.ContainsKey(connectionId))
                    _transport.HandleServerReceivedDataArgs(new ServerReceivedDataArgs(payload, channel, connectionId, _transport.Index));
            }

            _receiveBuffer.Clear();
        }

        /// <summary>
        /// Releases queued reliable messages, closing any link Steam refused one on.
        /// </summary>
        internal void IterateOutgoing()
        {
            if (_state != LocalConnectionState.Started)
                return;

            _sendQueue.Flush();

            List<SteamSendQueue.RefusedSend> refusedSends = _sendQueue.RefusedReliableSends;

            if (refusedSends.Count == 0)
                return;

            foreach (SteamSendQueue.RefusedSend refusedSend in refusedSends)
            {
                SteamConnection steamConnection = refusedSend.SteamConnection;

                // A link this socket closed, or Steam closed and is due to drop, refuses its leftovers; that is not news.
                bool isLinkOpen = _idsBySteamConnection.ContainsKey(steamConnection) && !_departedSteamConnections.Contains(steamConnection);

                if (!isLinkOpen || _refusedSteamConnections.Contains(steamConnection))
                    continue;

                RefusedReliableSendCount++;
                _refusedSteamConnections.Add(steamConnection);

                NetworkManager.LogError($"Steam refused a reliable message of [{refusedSend.MessageBytes}] bytes: [{refusedSend.Result}]. The link is closed, because the peers can no longer agree. A larger send buffer avoids this.");
            }

            refusedSends.Clear();

            while (_refusedSteamConnections.Count > 0)
            {
                int lastIndex = _refusedSteamConnections.Count - 1;
                SteamConnection refusedSteamConnection = _refusedSteamConnections[lastIndex];
                _refusedSteamConnections.RemoveAt(lastIndex);

                if (_idsBySteamConnection.TryGetValue(refusedSteamConnection, out int connectionId))
                    DisconnectRemoteClient(connectionId, isLingering: false, isQueueReleased: false);
            }
        }
        #endregion

        #region ISocketManager.
        void ISocketManager.OnConnecting(SteamConnection connection, ConnectionInfo info) => _statusChanges.Enqueue(new SteamStatusChange(connection, info));

        void ISocketManager.OnConnected(SteamConnection connection, ConnectionInfo info) => _statusChanges.Enqueue(new SteamStatusChange(connection, info));

        void ISocketManager.OnDisconnected(SteamConnection connection, ConnectionInfo info) => _statusChanges.Enqueue(new SteamStatusChange(connection, info));

        void ISocketManager.OnMessage(SteamConnection connection, NetIdentity identity, IntPtr data, int size, long messageNum, long recvTime, int channel) => OnClientMessage(connection, data, size);

        /// <summary>
        /// Buffers one message from a client, from the socket-wide receive or a client's own <see cref="SteamServerLink"/>.
        /// </summary>
        internal void OnClientMessage(SteamConnection connection, IntPtr data, int size)
        {
            // Messages arrive only inside this socket's own Receive call, and a client dropped earlier this pass has nobody to deliver to.
            if (_isReceiving && _idsBySteamConnection.TryGetValue(connection, out int connectionId))
                _receiveBuffer.Add(data, size, connectionId);
        }
        #endregion
    }
}
