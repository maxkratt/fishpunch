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
    /// The client side of the transport: one Steam link to a server, or a pairing with this peer's own server in process.
    /// </summary>
    internal sealed class SteamClientSocket : IConnectionManager
    {
        private readonly FishPunchTransport _transport;
        private readonly FacepunchSteamCore _core;
        private ConnectionManager _connectionManager;
        private LocalConnectionState _state = LocalConnectionState.Stopped;
        private bool _isLoopback;
        private bool _isLoopbackKickDue;
        private bool _isDialHeld;
        private long _dialHoldDeadlineTimestamp;
        private bool _isLinkDropDue;
        private bool _isReceiving;

        private readonly ConcurrentQueue<SteamStatusChange> _statusChanges = new();
        private readonly SteamSendQueue _sendQueue = new();
        private readonly SteamReceiveBuffer _receiveBuffer = new();
        private readonly LoopbackQueue _fromServer = new();

        /// <summary>
        /// How long a client waits for Steam's relay network before dialling anyway.
        /// </summary>
        private const long DialHoldTimeoutSeconds = 10;
        private static readonly SteamConnection NoSteamConnection = default;

        internal SteamClientSocket(FishPunchTransport transport, FacepunchSteamCore core)
        {
            _transport = transport;
            _core = core;
        }

        /// <summary>
        /// The client's local state.
        /// </summary>
        internal LocalConnectionState State => _state;

        /// <summary>
        /// True while this client is the host's own client, paired with its server in process.
        /// </summary>
        internal bool IsLoopback => _isLoopback;

        /// <summary>
        /// The unreliable messages Steam refused on this client's link.
        /// </summary>
        internal long RefusedUnreliableSendCount => _sendQueue.RefusedUnreliableSendCount;

        /// <summary>
        /// How often <see cref="GetPacketLoss"/> reads Steam's status again, since each read allocates.
        /// </summary>
        private static readonly long PacketLossRefreshTicks = Stopwatch.Frequency / 2;
        private long _nextPacketLossReadTimestamp;
        private float _packetLoss;

        /// <summary>
        /// Reads Steam's status of this client's link to its server. The host's own client has none.
        /// </summary>
        internal bool TryGetLinkStatus(out SteamLinkStatus linkStatus)
        {
            linkStatus = default;

            if (_isLoopback || _connectionManager is null || _state != LocalConnectionState.Started)
                return false;

            SteamConnection steamConnection = _connectionManager.Connection;

            return SteamSettings.TryReadLinkStatus(steamConnection, _sendQueue.GetQueuedReliableBytes(steamConnection), out linkStatus);
        }

        /// <summary>
        /// Gets the identity of the server this client is linked to, which a Steam auth ticket is bound to.
        /// </summary>
        /// <returns>False for the host's own client, or while no Steam link is up.</returns>
        internal bool TryGetServerIdentity(out NetIdentity serverIdentity)
        {
            serverIdentity = default;

            if (_isLoopback || _connectionManager is null || _state != LocalConnectionState.Started)
                return false;

            serverIdentity = _connectionManager.ConnectionInfo.Identity;

            return true;
        }

        /// <summary>
        /// The share of packets lost on the way from the server, from Steam's status read at most twice a second.
        /// </summary>
        internal float GetPacketLoss()
        {
            long now = Stopwatch.GetTimestamp();

            if (now < _nextPacketLossReadTimestamp)
                return _packetLoss;

            _nextPacketLossReadTimestamp = now + PacketLossRefreshTicks;
            _packetLoss = TryGetLinkStatus(out SteamLinkStatus linkStatus) ? linkStatus.LocalPacketLoss : 0f;

            return _packetLoss;
        }

        /// <summary>
        /// The number of reliable messages Steam refused, each of which closed the link.
        /// </summary>
        internal long RefusedReliableSendCount { get; private set; }

        private NetworkManager NetworkManager => _transport.NetworkManager;

        #region Starting and stopping.
        /// <summary>
        /// Joins this peer's own server in process when it runs one or the target is this peer, else dials the target.
        /// </summary>
        internal bool Start()
        {
            if (_state != LocalConnectionState.Stopped)
                return false;

            if (!SteamSettings.TryPrepareSteam(_transport))
                return false;

            _isLinkDropDue = false;
            _receiveBuffer.Clear();
            _fromServer.Clear();
            while (_statusChanges.TryDequeue(out _)) { }

            SteamServerSocket serverSocket = _core.Server;

            // A peer running its own server only ever joins that server, so a target left over from an earlier join is ignored rather than dialled.
            if (serverSocket.State == LocalConnectionState.Started)
            {
                if (!IsTargetingSelf())
                    NetworkManager.LogWarning($"Ignoring the target [{DescribeTarget()}] because this peer is running a server, whose client joins it. Stop the server first to join another.");

                return StartLoopback();
            }

            if (IsTargetingSelf())
            {
                NetworkManager.LogError($"No server to join. Set the transport's Remote Steam ID or Remote Address to the server, or start this peer's server first.");

                return false;
            }

            SetState(LocalConnectionState.Starting);

            if (IsRelayStatusSettled(SteamNetworkingUtils.Status))
                return Dial();

            // Dialling before the relay network is ready fails, so the dial waits for it, polled each incoming pass.
            _isDialHeld = true;
            _dialHoldDeadlineTimestamp = Stopwatch.GetTimestamp() + DialHoldTimeoutSeconds * Stopwatch.Frequency;
            NetworkManager.Log($"Waiting for Steam's relay network before connecting to [{DescribeTarget()}].");

            return true;
        }

        /// <summary>
        /// Leaves the server, or unpairs from this peer's own server, and walks the state down.
        /// </summary>
        internal bool Stop()
        {
            if (_state is LocalConnectionState.Stopped or LocalConnectionState.Stopping)
                return false;

            SetState(LocalConnectionState.Stopping);

            _isDialHeld = false;
            _isLoopbackKickDue = false;

            if (_isLoopback)
                ReleaseLoopback();
            else
                CloseSteamConnection();

            _receiveBuffer.Clear();
            SetState(LocalConnectionState.Stopped);

            return true;
        }

        /// <summary>
        /// Called by the server as it stops while this client is paired with it: the host's own client loses its server too.
        /// </summary>
        internal void OnLoopbackServerStopped()
        {
            if (!_isLoopback)
                return;

            // The server has already unpaired this client, so only this side is left to stop.
            _isLoopback = false;
            _isLoopbackKickDue = false;
            _fromServer.Clear();

            if (_state is LocalConnectionState.Starting or LocalConnectionState.Started)
            {
                SetState(LocalConnectionState.Stopping);
                SetState(LocalConnectionState.Stopped);
            }
        }

        /// <summary>
        /// Called by the server as it kicks this host client without <c>immediately</c>: the client hands FishNet what the server sent it
        /// first, then stops on its next incoming pass. The server has already unpaired it.
        /// </summary>
        internal void OnLoopbackKicked()
        {
            if (_isLoopback)
                _isLoopbackKickDue = true;
        }

        private bool StartLoopback()
        {
            _isLoopback = true;
            _isLoopbackKickDue = false;

            // Started on the next incoming pass, as a socket would be, and only then paired, so FishNet sees the client start before the server admits it.
            SetState(LocalConnectionState.Starting);

            return true;
        }

        private void ReleaseLoopback()
        {
            _isLoopback = false;
            _fromServer.Clear();
            _core.Server.UnpairLoopbackClient();
        }

        private bool Dial()
        {
            _sendQueue.SendBufferBytes = SteamSettings.GetSendBufferBytes(_transport);
            _connectionManager = Connect();

            if (_connectionManager is not null)
            {
                SteamSettings.ConfigureLanes(_transport, _connectionManager.Connection);

                return true;
            }

            NetworkManager.LogError($"Steam refused to connect to [{DescribeTarget()}].");
            SetState(LocalConnectionState.Stopped);

            return false;
        }

        private ConnectionManager Connect()
        {
            try
            {
                if (_transport.Addressing == FishPunchAddressing.SteamId)
                    return SteamNetworkingSockets.ConnectRelay(_transport.RemoteSteamId, _transport.GetPort(), this);

                string remoteAddress = _transport.RemoteAddress;

                if (SteamAddress.TryParse(remoteAddress, _transport.GetPort(), out NetAddress netAddress, isPortForced: false))
                    return SteamNetworkingSockets.ConnectNormal(netAddress, this);

                NetworkManager.LogError($"[{remoteAddress}] is not an IP address, such as 203.0.113.7:27015 or [2001:db8::7]:27015. Host names are not looked up.");

                return null;
            }
            // Facepunch throws when Steam hands back an invalid connection.
            catch (ArgumentException)
            {
                return null;
            }
        }

        private void CloseSteamConnection()
        {
            SteamConnection steamConnection = GetSteamConnection();

            if (_connectionManager is not null)
            {
                _connectionManager.Interface = null;

                if (!FacepunchSteamCore.IsSteamShutDown())
                {
                    _sendQueue.ReleaseAllQueuedReliableSends(steamConnection);
                    _connectionManager.Close(false, SteamMessages.ApplicationCloseReason, "Disconnected by the client.");
                }
            }

            _sendQueue.Discard(steamConnection);
            _sendQueue.RefusedReliableSends.Clear();
            _connectionManager = null;
            _isLinkDropDue = false;

            while (_statusChanges.TryDequeue(out _)) { }
        }

        /// <summary>
        /// True when the client has no target, or targets this peer, so it joins this peer's own server.
        /// </summary>
        private bool IsTargetingSelf()
        {
            if (_transport.Addressing == FishPunchAddressing.SteamId)
                return _transport.RemoteSteamId == FishPunchTransport.UnsetSteamId || _transport.RemoteSteamId == FacepunchSteamCore.GetOwnSteamId();

            return string.IsNullOrWhiteSpace(_transport.RemoteAddress);
        }

        private string DescribeTarget() => _transport.Addressing == FishPunchAddressing.SteamId
            ? $"SteamID {_transport.RemoteSteamId} on virtual port {_transport.GetPort()}"
            : $"{_transport.Addressing} {_transport.RemoteAddress}";

        private static bool IsRelayStatusSettled(SteamNetworkingAvailability availability) =>
            availability is SteamNetworkingAvailability.Current or SteamNetworkingAvailability.Failed or SteamNetworkingAvailability.CannotTry or SteamNetworkingAvailability.Previously;

        private SteamConnection GetSteamConnection() => _connectionManager?.Connection ?? NoSteamConnection;

        private void SetState(LocalConnectionState state)
        {
            if (_state == state)
                return;

            _state = state;
            _transport.HandleClientConnectionState(new ClientConnectionStateArgs(state, _transport.Index));
        }

        private void ApplyStatusChange(SteamStatusChange statusChange)
        {
            // A change for a link this client has since closed or replaced.
            if (statusChange.SteamConnection != GetSteamConnection())
                return;

            switch (statusChange.State)
            {
                case ConnectionState.Connected:
                    if (_state == LocalConnectionState.Starting)
                        SetState(LocalConnectionState.Started);

                    break;
                case ConnectionState.ClosedByPeer:
                case ConnectionState.ProblemDetectedLocally:
                    NetworkManager.Log($"The link to the server closed: [{statusChange.EndReason}].");
                    _isLinkDropDue = true;

                    break;
            }
        }
        #endregion

        #region Sending and receiving.
        /// <summary>
        /// Sends a packet to the server, or hands it to this peer's own server in process.
        /// </summary>
        internal void Send(byte channelId, ArraySegment<byte> segment)
        {
            Channel channel = SteamMessages.ToChannel(channelId);

            if (_isLoopback)
            {
                if (_state == LocalConnectionState.Started)
                    _core.Server.EnqueueFromHostClient(segment, channel);

                return;
            }

            if (_connectionManager is null || _isLinkDropDue || _state != LocalConnectionState.Started || FacepunchSteamCore.IsSteamShutDown())
                return;

            _sendQueue.Send(_connectionManager.Connection, channel, segment);
        }

        /// <summary>
        /// Queues a packet this peer's own server sent its host client, for the next incoming pass.
        /// </summary>
        internal void EnqueueFromServer(ArraySegment<byte> segment, Channel channel)
        {
            if (_isLoopback && _state == LocalConnectionState.Started)
                _fromServer.Enqueue(segment, channel);
        }

        /// <summary>
        /// Applies Steam's status changes and hands FishNet every packet received.
        /// </summary>
        internal void IterateIncoming()
        {
            if (_state is LocalConnectionState.Stopped or LocalConnectionState.Stopping)
                return;

            if (_isLoopback)
            {
                IterateLoopbackIncoming();

                return;
            }

            if (_isLinkDropDue)
            {
                Stop();

                return;
            }

            // Facepunch publishes no event for the relay status, so a held dial reads it each pass until it settles or the hold runs out.
            if (_isDialHeld)
            {
                if (!IsRelayStatusSettled(SteamNetworkingUtils.Status) && Stopwatch.GetTimestamp() < _dialHoldDeadlineTimestamp)
                    return;

                _isDialHeld = false;

                if (!Dial())
                    return;
            }

            while (_state != LocalConnectionState.Stopped && _statusChanges.TryDequeue(out SteamStatusChange statusChange))
                ApplyStatusChange(statusChange);

            if (_connectionManager is null)
                return;

            // As on the server, a Steam shut down under a live link has dropped it.
            if (FacepunchSteamCore.IsSteamShutDown())
            {
                NetworkManager.LogWarning("Steam was shut down while the FishPunch client was connected, so the client stopped.");
                Stop();

                return;
            }

            _isReceiving = true;
            _connectionManager.Receive(SteamMessages.MaximumMessagesPerReceive, receiveToEnd: true);
            _isReceiving = false;

            // A message proves the link is up even when Steam's Connected report has yet to be pumped.
            if (_receiveBuffer.Count > 0 && _state == LocalConnectionState.Starting)
                SetState(LocalConnectionState.Started);

            for (int i = 0; i < _receiveBuffer.Count && _state == LocalConnectionState.Started; i++)
            {
                _receiveBuffer.Get(i, out _, out Channel channel, out ArraySegment<byte> payload);
                _transport.HandleClientReceivedDataArgs(new ClientReceivedDataArgs(payload, channel, _transport.Index));
            }

            _receiveBuffer.Clear();
        }

        private void IterateLoopbackIncoming()
        {
            if (_state == LocalConnectionState.Starting)
            {
                SteamServerSocket serverSocket = _core.Server;

                if (serverSocket.State != LocalConnectionState.Started)
                {
                    NetworkManager.LogError("This peer's server stopped before its own client joined it.");
                    _isLoopback = false;
                    SetState(LocalConnectionState.Stopped);

                    return;
                }

                SetState(LocalConnectionState.Started);

                if (!serverSocket.TryPairLoopbackClient(FacepunchSteamCore.GetOwnSteamId()))
                {
                    NetworkManager.LogError("This peer's server could not admit its own client.");
                    _isLoopback = false;
                    SetState(LocalConnectionState.Stopping);
                    SetState(LocalConnectionState.Stopped);
                }

                return;
            }

            while (_isLoopback && _state == LocalConnectionState.Started && _fromServer.TryDequeue(out ArraySegment<byte> segment, out Channel channel))
            {
                _transport.HandleClientReceivedDataArgs(new ClientReceivedDataArgs(segment, channel, _transport.Index));
                LoopbackQueue.Release(segment);
            }

            if (_isLoopbackKickDue)
                Stop();
        }

        /// <summary>
        /// Releases queued reliable messages, closing the link if Steam refused one.
        /// </summary>
        internal void IterateOutgoing()
        {
            if (_connectionManager is null || _state != LocalConnectionState.Started)
                return;

            _sendQueue.Flush();

            List<SteamSendQueue.RefusedSend> refusedSends = _sendQueue.RefusedReliableSends;

            if (refusedSends.Count == 0)
                return;

            bool isLinkRefused = false;

            foreach (SteamSendQueue.RefusedSend refusedSend in refusedSends)
            {
                if (isLinkRefused || refusedSend.SteamConnection != GetSteamConnection() || _isLinkDropDue)
                    continue;

                isLinkRefused = true;
                RefusedReliableSendCount++;

                NetworkManager.LogError($"Steam refused a reliable message of [{refusedSend.MessageBytes}] bytes: [{refusedSend.Result}]. The link is closed, because the peers can no longer agree. A larger send buffer avoids this.");
            }

            refusedSends.Clear();

            if (isLinkRefused)
                Stop();
        }
        #endregion

        #region IConnectionManager.
        void IConnectionManager.OnConnecting(ConnectionInfo info) { }

        void IConnectionManager.OnConnected(ConnectionInfo info) => _statusChanges.Enqueue(new SteamStatusChange(GetSteamConnection(), info));

        void IConnectionManager.OnDisconnected(ConnectionInfo info) => _statusChanges.Enqueue(new SteamStatusChange(GetSteamConnection(), info));

        void IConnectionManager.OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            if (_isReceiving)
                _receiveBuffer.Add(data, size, SteamServerSocket.UnsetId);
        }
        #endregion
    }
}
