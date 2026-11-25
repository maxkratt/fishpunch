using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using FishNet.Authenticating;
using FishNet.Connection;
using FishNet.Managing;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// A FishNet <see cref="Authenticator"/> that admits a client only once Steam has confirmed its auth session ticket belongs to the
    /// SteamID its FishPunch link was authenticated as, and that the account owns the game.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Add it beside the <see cref="NetworkManager"/>, or assign it to the ServerManager's Authenticator. Both sides run it. The client asks
    /// Steam for a ticket as soon as its link is up and sends it once Steam reports it ready; the server begins an auth session bound to the
    /// link's SteamID and approves the client once Steam answers. The host's own client, paired in process, is approved at once.
    /// </para>
    /// <para>
    /// Sessions open on the same interface Facepunch's networking uses: the user's when <c>SteamClient</c> is up, otherwise the game
    /// server's. Under Multipass, a client of any transport other than FishPunch has no SteamID and is refused.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("FishNet/Authenticator/FishPunch Steam Ticket Authenticator")]
    public class SteamTicketAuthenticator : Authenticator
    {
        #region Public.
        /// <inheritdoc/>
        public override event Action<NetworkConnection, bool> OnAuthenticationResult;

        /// <summary>
        /// How long a connecting client has to send its ticket and have Steam approve it before the server refuses it, in seconds.
        /// </summary>
        public float AuthenticationTimeoutSeconds
        {
            get => _authenticationTimeoutSeconds;
            set => _authenticationTimeoutSeconds = Math.Max(MinimumAuthenticationTimeoutSeconds, value);
        }

        /// <summary>
        /// The clients this server has approved, with their SteamIDs. The host's own client is not listed, since it has no session.
        /// </summary>
        public int SessionCount => _sessionSteamIdsByConnection.Count;
        #endregion

        #region Serialized.
        [Tooltip("How long a connecting client has to send its Steam ticket and have Steam approve it, in seconds.")]
        [Min(MinimumAuthenticationTimeoutSeconds)]
        [SerializeField]
        private float _authenticationTimeoutSeconds = DefaultAuthenticationTimeoutSeconds;
        #endregion

        #region Private.
        /// <summary>
        /// Connecting clients awaiting their ticket or Steam's verdict, with the SteamID their link was authenticated as and their deadline.
        /// </summary>
        private readonly Dictionary<NetworkConnection, PendingClient> _pendingClients = new();
        /// <summary>
        /// Clients with an open auth session, awaiting Steam's verdict or already approved, by connection.
        /// </summary>
        private readonly Dictionary<NetworkConnection, ulong> _sessionSteamIdsByConnection = new();
        /// <summary>
        /// Clients with an open auth session, by SteamID, which is all a verdict names.
        /// </summary>
        private readonly Dictionary<ulong, NetworkConnection> _sessionConnectionsBySteamId = new();
        /// <summary>
        /// Steam's verdicts, applied on the main thread.
        /// </summary>
        private readonly ConcurrentQueue<TicketVerdict> _ticketVerdicts = new();
        /// <summary>
        /// This peer's own tickets once Steam has answered for them, applied on the main thread.
        /// </summary>
        private readonly ConcurrentQueue<OwnTicketResult> _ownTicketResults = new();
        /// <summary>
        /// Guards <see cref="_ownTicketRequestNumber"/>, so an answer that arrives off the main thread is never queued after a cancel.
        /// </summary>
        private readonly object _ownTicketRequestLock = new();
        /// <summary>
        /// Reused for timeouts, so the check allocates nothing.
        /// </summary>
        private readonly List<NetworkConnection> _expiredConnections = new();
        /// <summary>
        /// The ticket this peer's client last sent, or null while it has none outstanding.
        /// </summary>
        private AuthTicket _ownTicket;
        /// <summary>
        /// Counts this peer's ticket requests and cancellations, so a ticket that readies after its request was cancelled or replaced is
        /// recognised and cancelled rather than sent.
        /// </summary>
        private uint _ownTicketRequestNumber;
        /// <summary>
        /// True while this authenticator is subscribed to FishNet and Steam, so a teardown never leaves it registered.
        /// </summary>
        private bool _isSubscribed;

        /// <summary>
        /// How long this peer waits for Steam to ready its own ticket, in seconds.
        /// </summary>
        private const double OwnTicketTimeoutSeconds = 10d;
        private const float DefaultAuthenticationTimeoutSeconds = 15f;
        private const float MinimumAuthenticationTimeoutSeconds = 1f;
        #endregion

        /// <inheritdoc/>
        public override void InitializeOnce(NetworkManager networkManager)
        {
            base.InitializeOnce(networkManager);
            Subscribe();
        }

        /// <inheritdoc/>
        public override void OnRemoteConnection(NetworkConnection connection)
        {
            if (NetworkManager.TransportManager.IsLocalTransport(connection.TransportIndex, connection.ClientId))
            {
                OnAuthenticationResult?.Invoke(connection, true);

                return;
            }

            string address = connection.GetAddress();

            if (!ulong.TryParse(address, out ulong steamId) || steamId == FishPunchTransport.UnsetSteamId)
            {
                NetworkManager.LogWarning($"A client with no SteamID [{address}] was refused. SteamTicketAuthenticator admits FishPunch clients only.");
                OnAuthenticationResult?.Invoke(connection, false);

                return;
            }

            long deadline = Stopwatch.GetTimestamp() + (long)(_authenticationTimeoutSeconds * Stopwatch.Frequency);
            _pendingClients[connection] = new PendingClient(steamId, deadline, isTicketReceived: false);
        }

        private void Update()
        {
            while (_ticketVerdicts.TryDequeue(out TicketVerdict ticketVerdict))
                ApplyTicketVerdict(ticketVerdict);

            while (_ownTicketResults.TryDequeue(out OwnTicketResult ownTicketResult))
                ApplyOwnTicketResult(ownTicketResult);

            RefuseExpiredClients();
        }

        private void OnDestroy() => Unsubscribe();

        #region Subscriptions.
        /// <summary>
        /// Registers the broadcasts and Steam callbacks. Called once per NetworkManager, and never twice, since a second Steam
        /// subscription would apply every verdict twice.
        /// </summary>
        private void Subscribe()
        {
            if (_isSubscribed)
                return;

            _isSubscribed = true;

            NetworkManager.ServerManager.RegisterBroadcast<SteamAuthTicketBroadcast>(OnTicketReceived, requireAuthentication: false);
            NetworkManager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
            NetworkManager.ServerManager.OnServerConnectionState += OnServerConnectionState;
            NetworkManager.ClientManager.RegisterBroadcast<SteamAuthRevokedBroadcast>(OnRevokedReceived);
            NetworkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;

            SteamUser.OnValidateAuthTicketResponse += OnTicketResponse;
            SteamServer.OnValidateAuthTicketResponse += OnTicketResponse;
        }

        /// <summary>
        /// Ends every auth session, cancels this peer's ticket, and unregisters everything, so a destroyed authenticator never lingers as
        /// a Steam callback that answers for the next one.
        /// </summary>
        private void Unsubscribe()
        {
            if (!_isSubscribed)
                return;

            _isSubscribed = false;

            EndAllSessions();
            CancelOwnTicket();

            while (_ownTicketResults.TryDequeue(out OwnTicketResult ownTicketResult))
                CancelTicket(ownTicketResult.AuthTicket);

            SteamUser.OnValidateAuthTicketResponse -= OnTicketResponse;
            SteamServer.OnValidateAuthTicketResponse -= OnTicketResponse;

            if (NetworkManager == null)
                return;

            NetworkManager.ServerManager.UnregisterBroadcast<SteamAuthTicketBroadcast>(OnTicketReceived);
            NetworkManager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            NetworkManager.ServerManager.OnServerConnectionState -= OnServerConnectionState;
            NetworkManager.ClientManager.UnregisterBroadcast<SteamAuthRevokedBroadcast>(OnRevokedReceived);
            NetworkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
        }
        #endregion

        #region Server.
        /// <summary>
        /// Begins an auth session for a connecting client's ticket, bound to the SteamID its link was authenticated as.
        /// </summary>
        /// <remarks>A ticket from a client already past this step, or from one this authenticator never saw connect, is ignored.</remarks>
        private void OnTicketReceived(NetworkConnection connection, SteamAuthTicketBroadcast ticketBroadcast, Channel channel)
        {
            if (!_pendingClients.TryGetValue(connection, out PendingClient pendingClient) || pendingClient.IsTicketReceived)
                return;

            ulong steamId = pendingClient.SteamId;
            byte[] ticket = ticketBroadcast.Ticket;

            if (ticket is null || ticket.Length == 0)
            {
                Deny(connection, steamId, "sent an empty ticket");

                return;
            }

            if (FacepunchSteamCore.IsSteamShutDown())
            {
                Deny(connection, steamId, "sent a ticket while Steam was down");

                return;
            }

            if (!TryBeginAuthSession(ticket, steamId, out string refusal, out bool isDuplicate))
            {
                // Steam opens one session per SteamID, so a player who rejoins before this server sees its old link die is refused until the
                // old connection, which Steam's networking authenticated as the same account, is put out.
                if (!isDuplicate || !_sessionConnectionsBySteamId.TryGetValue(steamId, out NetworkConnection staleConnection) || staleConnection == connection)
                {
                    Deny(connection, steamId, refusal);

                    return;
                }

                EvictStaleConnection(staleConnection, steamId);

                if (!TryBeginAuthSession(ticket, steamId, out refusal, out _))
                {
                    Deny(connection, steamId, refusal);

                    return;
                }
            }

            _pendingClients[connection] = new PendingClient(steamId, pendingClient.Deadline, isTicketReceived: true);
            _sessionSteamIdsByConnection[connection] = steamId;
            _sessionConnectionsBySteamId[steamId] = connection;
        }

        /// <summary>
        /// Begins an auth session for <paramref name="ticket"/> on the interface Facepunch's networking uses.
        /// </summary>
        /// <param name="ticket">The ticket the client sent.</param>
        /// <param name="steamId">The SteamID the client's link was authenticated as.</param>
        /// <param name="refusal">Why Steam refused the ticket, as the end of a sentence, or <see langword="null"/> when it began the session.</param>
        /// <param name="isDuplicate"><see langword="true"/> when Steam refused because <paramref name="steamId"/> already holds a session.</param>
        /// <returns><see langword="true"/> when Steam began the session.</returns>
        private bool TryBeginAuthSession(byte[] ticket, ulong steamId, out string refusal, out bool isDuplicate)
        {
            // FishNet reads the ticket into an array of its exact length, which is what Facepunch reads in full.
            if (SteamClient.IsValid)
            {
                BeginAuthResult beginAuthResult = SteamUser.BeginAuthSession(ticket, steamId);
                isDuplicate = beginAuthResult == BeginAuthResult.DuplicateRequest;
                refusal = beginAuthResult == BeginAuthResult.OK ? null : $"sent a ticket Steam refused: [{beginAuthResult}]";

                return refusal is null;
            }

            if (SteamServer.BeginAuthSession(ticket, steamId))
            {
                isDuplicate = false;
                refusal = null;

                return true;
            }

            // The game server's interface says only that it refused, so a refusal while this SteamID holds a session is taken as a duplicate.
            isDuplicate = _sessionConnectionsBySteamId.ContainsKey(steamId);
            refusal = "sent a ticket Steam refused";

            return false;
        }

        /// <summary>
        /// Ends the session an older connection holds for <paramref name="steamId"/> and puts that connection out, so the player's newer
        /// connection can open one.
        /// </summary>
        /// <param name="staleConnection">The older connection holding the session.</param>
        /// <param name="steamId">The SteamID both connections were authenticated as.</param>
        private void EvictStaleConnection(NetworkConnection staleConnection, ulong steamId)
        {
            bool isAuthenticated = staleConnection.IsAuthenticated;
            EndSession(staleConnection);

            if (!isAuthenticated)
            {
                Deny(staleConnection, steamId, "was replaced by a newer connection with the same SteamID");

                return;
            }

            NetworkManager.LogWarning($"Client [{steamId}] joined again on a new connection, so its old connection was kicked.");
            staleConnection.Disconnect(true);
        }

        /// <summary>
        /// Approves or refuses a client as Steam judged its ticket.
        /// </summary>
        private void ApplyTicketVerdict(TicketVerdict ticketVerdict)
        {
            ulong steamId = ticketVerdict.SteamId;

            if (!_sessionConnectionsBySteamId.TryGetValue(steamId, out NetworkConnection connection))
                return;

            AuthResponse authResponse = ticketVerdict.Response;

            if (authResponse == AuthResponse.OK)
            {
                if (_pendingClients.Remove(connection))
                    OnAuthenticationResult?.Invoke(connection, true);

                return;
            }

            // A verdict withdrawn after approval, such as a VAC ban mid-session, kicks the client and tells it why first.
            if (connection.IsAuthenticated)
            {
                NetworkManager.LogWarning($"Steam withdrew its approval of client [{steamId}]: [{authResponse}], so it was kicked.");
                NetworkManager.ServerManager.Broadcast(connection, new SteamAuthRevokedBroadcast { Response = authResponse.ToString() });
                EndSession(connection);
                connection.Disconnect(false);

                return;
            }

            EndSession(connection);
            Deny(connection, steamId, $"was refused by Steam: [{authResponse}]");
        }

        /// <summary>
        /// Refuses clients that did not send a ticket, or that Steam did not answer for, in time.
        /// </summary>
        private void RefuseExpiredClients()
        {
            if (_pendingClients.Count == 0)
                return;

            long now = Stopwatch.GetTimestamp();

            foreach (KeyValuePair<NetworkConnection, PendingClient> pendingClient in _pendingClients)
            {
                if (now >= pendingClient.Value.Deadline)
                    _expiredConnections.Add(pendingClient.Key);
            }

            foreach (NetworkConnection expiredConnection in _expiredConnections)
            {
                ulong steamId = _pendingClients[expiredConnection].SteamId;
                bool isTicketReceived = _pendingClients[expiredConnection].IsTicketReceived;

                EndSession(expiredConnection);
                Deny(expiredConnection, steamId, isTicketReceived ? "was not answered for by Steam in time" : "sent no ticket in time");
            }

            _expiredConnections.Clear();
        }

        /// <summary>
        /// Ends a departing client's auth session, which Steam would otherwise keep open.
        /// </summary>
        private void OnRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped)
                return;

            _pendingClients.Remove(connection);
            EndSession(connection);
        }

        /// <summary>
        /// Ends every auth session when the server stops.
        /// </summary>
        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped && !NetworkManager.ServerManager.IsAnyServerStarted())
                EndAllSessions();
        }

        /// <summary>
        /// Ends a client's auth session, if it has one.
        /// </summary>
        private void EndSession(NetworkConnection connection)
        {
            if (!_sessionSteamIdsByConnection.Remove(connection, out ulong steamId))
                return;

            _sessionConnectionsBySteamId.Remove(steamId);

            if (SteamClient.IsValid)
                SteamUser.EndAuthSession(steamId);
            else if (SteamServer.IsValid)
                SteamServer.EndSession(steamId);
        }

        private void EndAllSessions()
        {
            List<NetworkConnection> sessionConnections = new(_sessionSteamIdsByConnection.Keys);

            foreach (NetworkConnection sessionConnection in sessionConnections)
                EndSession(sessionConnection);

            _pendingClients.Clear();
        }

        /// <summary>
        /// Refuses a connecting client and logs why.
        /// </summary>
        /// <param name="reason">Why, as the end of a sentence.</param>
        private void Deny(NetworkConnection connection, ulong steamId, string reason)
        {
            _pendingClients.Remove(connection);
            NetworkManager.LogWarning($"Client [{steamId}] {reason}, so it was refused.");
            OnAuthenticationResult?.Invoke(connection, false);
        }

        /// <summary>
        /// Queues one of Steam's verdicts, which can arrive on Facepunch's callback thread.
        /// </summary>
        private void OnTicketResponse(SteamId steamId, SteamId ownerSteamId, AuthResponse authResponse) =>
            _ticketVerdicts.Enqueue(new TicketVerdict(steamId.Value, authResponse));
        #endregion

        #region Client.
        /// <summary>
        /// Requests this peer's ticket when its client links up to another peer's server, and cancels it when the link drops.
        /// </summary>
        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped)
                CancelOwnTicket();
            else if (args.ConnectionState == LocalConnectionState.Started && !NetworkManager.IsServerStarted)
                RequestOwnTicket();
        }

        /// <summary>
        /// Logs the reason a server gave for kicking this client after Steam withdrew its approval.
        /// </summary>
        private void OnRevokedReceived(SteamAuthRevokedBroadcast revokedBroadcast, Channel channel) =>
            NetworkManager.LogWarning($"The server kicked this client because Steam withdrew its approval: [{revokedBroadcast.Response}].");

        /// <summary>
        /// Asks Steam for this peer's ticket, bound to the server it is linked to; <see cref="ApplyOwnTicketResult"/> sends it once Steam
        /// reports it ready.
        /// </summary>
        /// <remarks>
        /// Sending the ticket before Steam has readied it fails the server's check on a quick rejoin, so this waits through
        /// <see cref="SteamUser.GetAuthSessionTicketAsync(NetIdentity, double)"/>, which answers with null when Steam refuses the ticket or
        /// does not ready it in time. The answer is queued, since the wait may resume off the main thread.
        /// </remarks>
        private async void RequestOwnTicket()
        {
            CancelOwnTicket();

            if (!SteamClient.IsValid)
            {
                NetworkManager.LogError("SteamClient is not initialized, so this client has no Steam ticket and the server will refuse it.");

                return;
            }

            uint ownTicketRequestNumber;

            lock (_ownTicketRequestLock)
                ownTicketRequestNumber = _ownTicketRequestNumber;

            // The ticket is bound to the server's identity, so a server that is handed it cannot replay it to another.
            TryGetServerIdentity(out NetIdentity serverIdentity);

            AuthTicket authTicket;

            try
            {
                authTicket = await SteamUser.GetAuthSessionTicketAsync(serverIdentity, OwnTicketTimeoutSeconds);
            }
            catch (Exception exception)
            {
                NetworkManager.LogError($"Steam failed while readying an auth session ticket: [{exception.Message}], so the server will refuse this client.");

                return;
            }

            lock (_ownTicketRequestLock)
            {
                // A request cancelled, replaced or torn down while Steam was answering is cancelled here, since after a teardown nothing drains the queue.
                if (_isSubscribed && ownTicketRequestNumber == _ownTicketRequestNumber)
                {
                    _ownTicketResults.Enqueue(new OwnTicketResult(ownTicketRequestNumber, authTicket));

                    return;
                }
            }

            CancelTicket(authTicket);
        }

        /// <summary>
        /// Sends this peer's ticket to the server once Steam reports it ready, or cancels it when its request was cancelled or replaced
        /// in the meantime.
        /// </summary>
        private void ApplyOwnTicketResult(OwnTicketResult ownTicketResult)
        {
            AuthTicket authTicket = ownTicketResult.AuthTicket;

            if (ownTicketResult.RequestNumber != _ownTicketRequestNumber || !NetworkManager.ClientManager.Started)
            {
                CancelTicket(authTicket);

                return;
            }

            if (authTicket?.Data is null)
            {
                CancelTicket(authTicket);
                NetworkManager.LogError("Steam did not ready an auth session ticket, so the server will refuse this client.");

                return;
            }

            _ownTicket = authTicket;
            NetworkManager.ClientManager.Broadcast(new SteamAuthTicketBroadcast { Ticket = authTicket.Data });
        }

        /// <summary>
        /// Gets the identity of the FishPunch server this client is linked to.
        /// </summary>
        private bool TryGetServerIdentity(out NetIdentity serverIdentity)
        {
            serverIdentity = default;

            FishPunchTransport transport = NetworkManager.TransportManager.GetTransport<FishPunchTransport>();

            return transport != null && transport.Core is FacepunchSteamCore core && core.Client.TryGetServerIdentity(out serverIdentity);
        }

        /// <summary>
        /// Cancels this peer's outstanding ticket, so it can no longer be used, along with any request Steam has not answered yet.
        /// </summary>
        private void CancelOwnTicket()
        {
            lock (_ownTicketRequestLock)
                _ownTicketRequestNumber++;

            CancelTicket(_ownTicket);
            _ownTicket = null;
        }

        private static void CancelTicket(AuthTicket authTicket)
        {
            if (authTicket is not null && SteamClient.IsValid)
                authTicket.Cancel();
        }
        #endregion

        #region Types.
        /// <summary>
        /// A connecting client this server has not approved yet.
        /// </summary>
        private readonly struct PendingClient
        {
            public readonly ulong SteamId;
            public readonly long Deadline;
            public readonly bool IsTicketReceived;

            public PendingClient(ulong steamId, long deadline, bool isTicketReceived)
            {
                SteamId = steamId;
                Deadline = deadline;
                IsTicketReceived = isTicketReceived;
            }
        }

        /// <summary>
        /// One of Steam's verdicts on a ticket.
        /// </summary>
        private readonly struct TicketVerdict
        {
            public readonly ulong SteamId;
            public readonly AuthResponse Response;

            public TicketVerdict(ulong steamId, AuthResponse response)
            {
                SteamId = steamId;
                Response = response;
            }
        }

        /// <summary>
        /// Steam's answer to one request for this peer's own ticket.
        /// </summary>
        private readonly struct OwnTicketResult
        {
            /// <summary>
            /// The ticket, ready to send, or null when Steam did not ready one.
            /// </summary>
            public readonly AuthTicket AuthTicket;
            /// <summary>
            /// The value <see cref="_ownTicketRequestNumber"/> held when the ticket was requested.
            /// </summary>
            public readonly uint RequestNumber;

            public OwnTicketResult(uint requestNumber, AuthTicket authTicket)
            {
                RequestNumber = requestNumber;
                AuthTicket = authTicket;
            }
        }
        #endregion
    }
}
