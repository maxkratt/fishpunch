using System;
using FishNet.Managing;
using UnityEngine;
using UnityEngine.Serialization;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// A FishNet transport over Steam Networking Sockets, through Facepunch.Steamworks.
    /// </summary>
    /// <remarks>
    /// Put it on the NetworkManager's GameObject and assign it to the TransportManager. The game initializes, pumps and shuts down Steam;
    /// the transport never does. The Steam work lives in the FishPunch.Steam assembly, which compiles only when Facepunch.Steamworks is in the
    /// project. Without it this component still loads, so scenes keep it, and starting logs an error instead.
    /// </remarks>
    [DisallowMultipleComponent]
    [AddComponentMenu("FishNet/Transport/FishPunch")]
    public class FishPunchTransport : Transport
    {
        #region Constants.
        /// <summary>
        /// The bytes FishPunch adds to every message: one header byte carrying the channel.
        /// </summary>
        public const int HeaderBytes = 1;
        /// <summary>
        /// The largest reliable payload one message carries; FishNet splits larger packets into pieces of this size.
        /// </summary>
        /// <remarks>
        /// Steam takes messages up to 512 KiB, but FishNet gives every connection a send bundle of this size (two, with its send-last bundle),
        /// so a large value costs memory per client: 1 MiB, as FishyFacepunch uses, is 2 MiB per client. Steam fragments reliable messages
        /// itself, so 16 KiB costs FishNet's split header only once per 16 KiB of a large message.
        /// </remarks>
        public const int ReliableMtu = 16 * 1024 - HeaderBytes;
        /// <summary>
        /// The largest unreliable payload one message carries. Steam fragments longer unreliable messages, and losing one fragment loses the message.
        /// </summary>
        public const int UnreliableMtu = 1200 - HeaderBytes;
        /// <summary>
        /// The SteamID64 meaning "no SteamID": a client with it set joins this peer's own server.
        /// </summary>
        public const ulong UnsetSteamId = 0;
        /// <summary>
        /// The port and virtual port used unless another is set.
        /// </summary>
        public const ushort DefaultPort = 27015;
        #endregion

        #region Serialized.
        [Tooltip("How the server is reached. Steam ID goes through Valve's relay by SteamID64; IP Address dials an IPv4 or IPv6 address directly; Fake IP reaches a game server by the fake address Steam granted it, so its real IP stays hidden.")]
        [SerializeField]
        private FishPunchAddressing _addressing = FishPunchAddressing.SteamId;

        [Tooltip("Steam ID only. The SteamID64 a client connects to, such as 76561198012345678. Zero, or any value while this peer runs a server, joins this peer's own server.")]
        [SerializeField]
        [FormerlySerializedAs("_serverSteamId")]
        private ulong _remoteSteamId = UnsetSteamId;

        [Tooltip("IP Address and Fake IP. The ip, ip:port, [ipv6]:port or localhost a client connects to. Host names are not looked up. Empty joins this peer's own server.")]
        [SerializeField]
        [FormerlySerializedAs("_serverAddress")]
        private string _remoteAddress = string.Empty;

        [Tooltip("Steam's virtual port by Steam ID, or the UDP port an IP Address server listens on. Server and clients must agree. Fake IP ignores it.")]
        [SerializeField]
        private ushort _port = DefaultPort;

        [Tooltip("IP Address servers only. The local IPv4 or IPv6 address, or localhost, to listen on. Empty listens on every interface.")]
        [SerializeField]
        private string _bindAddress = string.Empty;

        [Tooltip("The most clients the server accepts at once. A full server refuses at accept. A host's own client takes one place.")]
        [Range(1, 4095)]
        [SerializeField]
        private int _maximumClients = 250;

        [Tooltip("How long a link may spend connecting before Steam gives up, in seconds. Zero leaves Steam's value alone. Process wide.")]
        [Min(0)]
        [SerializeField]
        private int _connectingTimeoutSeconds = 10;

        [Tooltip("How long a peer waits without hearing from the other side before the link drops, in seconds. Steam keeps links alive on its own thread, so a game hitch does not trip it. Zero leaves Steam's value alone. Process wide.")]
        [Min(0)]
        [SerializeField]
        private int _idleTimeoutSeconds = 15;
        #endregion

        #region Public.
        /// <summary>
        /// How the server is reached; applied at the next start.
        /// </summary>
        public FishPunchAddressing Addressing
        {
            get => _addressing;
            set => _addressing = value;
        }

        /// <summary>
        /// The SteamID64 a client connects to by <see cref="FishPunchAddressing.SteamId"/>; applied at the next client start.
        /// </summary>
        public ulong RemoteSteamId
        {
            get => _remoteSteamId;
            set => _remoteSteamId = value;
        }

        /// <summary>
        /// The address a client connects to by <see cref="FishPunchAddressing.IpAddress"/> or <see cref="FishPunchAddressing.FakeIp"/>; applied at the next client start.
        /// </summary>
        public string RemoteAddress
        {
            get => _remoteAddress;
            set => _remoteAddress = value ?? string.Empty;
        }

        /// <summary>
        /// The local address an <see cref="FishPunchAddressing.IpAddress"/> server listens on; applied at the next server start.
        /// </summary>
        public string BindAddress
        {
            get => _bindAddress;
            set => _bindAddress = value ?? string.Empty;
        }

        /// <summary>
        /// Seconds a link may spend connecting, or zero to leave Steam's value alone.
        /// </summary>
        public int ConnectingTimeoutSeconds
        {
            get => _connectingTimeoutSeconds;
            set => _connectingTimeoutSeconds = Math.Max(0, value);
        }

        /// <summary>
        /// Seconds without hearing from the other side before a link drops, or zero to leave Steam's value alone.
        /// </summary>
        public int IdleTimeoutSeconds
        {
            get => _idleTimeoutSeconds;
            set => _idleTimeoutSeconds = Math.Max(0, value);
        }

        /// <summary>
        /// The fake address Steam granted this <see cref="FishPunchAddressing.FakeIp"/> server, such as <c>169.254.12.34:27015</c>, which clients
        /// set as their <see cref="RemoteAddress"/>. Empty until Steam grants one, and again once the server stops.
        /// </summary>
        public string FakeAddress { get; private set; } = string.Empty;

        /// <summary>
        /// Raised on the server with <see cref="FakeAddress"/> when Steam grants it, which can be seconds after the server starts, and with an
        /// empty string when the server stops. Advertise the address from here, such as in a lobby or the server browser.
        /// </summary>
        public event Action<string> OnFakeAddressChanged;

        /// <summary>
        /// True when Facepunch.Steamworks is in the project and FishPunch's Steam core has compiled.
        /// </summary>
        public static bool IsFacepunchInstalled => SteamCoreRegistry.IsRegistered;

        /// <summary>
        /// Reads what Steam reports about this process: whether it is initialized, the SteamID, name and App ID.
        /// </summary>
        public static SteamStatus GetSteamStatus() => SteamCoreRegistry.ReadStatus();
        #endregion

        /// <summary>
        /// Records <see cref="FakeAddress"/> for the Steam core and raises <see cref="OnFakeAddressChanged"/> when it changes.
        /// </summary>
        internal void SetFakeAddress(string fakeAddress)
        {
            fakeAddress ??= string.Empty;

            if (fakeAddress == FakeAddress)
                return;

            FakeAddress = fakeAddress;
            OnFakeAddressChanged?.Invoke(fakeAddress);
        }

        #region Private.
        /// <summary>
        /// The Steam core, or null when FishPunch.Steam is not compiled.
        /// </summary>
        private ISteamCore _core;
        #endregion

        #region Initialization.
        /// <inheritdoc/>
        public override void Initialize(NetworkManager networkManager, int transportIndex)
        {
            base.Initialize(networkManager, transportIndex);

            _core?.Shutdown();
            _core = SteamCoreRegistry.CreateCore(this);
        }

        private void OnDestroy()
        {
            _core?.Shutdown();
            _core = null;
        }
        #endregion

        #region Connection states.
        /// <inheritdoc/>
        public override event Action<ClientConnectionStateArgs> OnClientConnectionState;
        /// <inheritdoc/>
        public override event Action<ServerConnectionStateArgs> OnServerConnectionState;
        /// <inheritdoc/>
        public override event Action<RemoteConnectionStateArgs> OnRemoteConnectionState;

        /// <inheritdoc/>
        public override void HandleClientConnectionState(ClientConnectionStateArgs connectionStateArgs) => OnClientConnectionState?.Invoke(connectionStateArgs);

        /// <inheritdoc/>
        public override void HandleServerConnectionState(ServerConnectionStateArgs connectionStateArgs) => OnServerConnectionState?.Invoke(connectionStateArgs);

        /// <inheritdoc/>
        public override void HandleRemoteConnectionState(RemoteConnectionStateArgs connectionStateArgs) => OnRemoteConnectionState?.Invoke(connectionStateArgs);

        /// <inheritdoc/>
        public override LocalConnectionState GetConnectionState(bool server) => _core?.GetConnectionState(server) ?? LocalConnectionState.Stopped;

        /// <inheritdoc/>
        public override RemoteConnectionState GetConnectionState(int connectionId) => _core?.GetConnectionState(connectionId) ?? RemoteConnectionState.Stopped;

        /// <summary>
        /// Gets a client's Steam-authenticated SteamID64, as a string.
        /// </summary>
        /// <param name="connectionId">The client's connection id.</param>
        /// <returns>The SteamID64, or an empty string when the client is unknown.</returns>
        public override string GetConnectionAddress(int connectionId) => _core?.GetConnectionAddress(connectionId) ?? string.Empty;

        /// <summary>
        /// Gets a client's Steam-authenticated SteamID64 on the server. The host's own client reports this peer's SteamID.
        /// </summary>
        /// <param name="connectionId">The client's connection id, as FishNet's <c>NetworkConnection.ClientId</c>.</param>
        /// <param name="steamId">The SteamID64.</param>
        /// <returns>True when the client is connected to this server.</returns>
        public bool TryGetSteamId(int connectionId, out ulong steamId)
        {
            steamId = UnsetSteamId;

            return _core is not null && _core.TryGetSteamId(connectionId, out steamId);
        }

        /// <inheritdoc/>
        public override bool IsLocalTransport(int connectionId) => _core?.IsLocalTransport(connectionId) ?? false;
        #endregion

        #region Starting and stopping.
        /// <inheritdoc/>
        public override bool StartConnection(bool server)
        {
            if (_core is null && !TryCreateCore())
            {
                NetworkManager.LogError("FishPunch cannot start: Facepunch.Steamworks is not in this project. Import it from the FishPunch Transport inspector, or with Tools > FishPunch > Import Facepunch.Steamworks.");

                return false;
            }

            return _core.StartConnection(server);
        }

        /// <inheritdoc/>
        public override bool StopConnection(bool server) => _core?.StopConnection(server) ?? false;

        /// <summary>
        /// Disconnects a remote client.
        /// </summary>
        /// <param name="connectionId">The client.</param>
        /// <param name="immediately">True to close at once. False lets what was already sent, such as a kick's reason, reach the client before the close.</param>
        public override bool StopConnection(int connectionId, bool immediately) => _core?.StopConnection(connectionId, immediately) ?? false;

        /// <inheritdoc/>
        public override void Shutdown() => _core?.Shutdown();

        /// <summary>
        /// Creates the Steam core if FishPunch.Steam has loaded since <see cref="Initialize"/>.
        /// </summary>
        private bool TryCreateCore()
        {
            _core = SteamCoreRegistry.CreateCore(this);

            return _core is not null;
        }
        #endregion

        #region Sending and receiving.
        /// <inheritdoc/>
        public override void SendToServer(byte channelId, ArraySegment<byte> segment) => _core?.SendToServer(channelId, segment);

        /// <inheritdoc/>
        public override void SendToClient(byte channelId, ArraySegment<byte> segment, int connectionId) => _core?.SendToClient(channelId, segment, connectionId);

        /// <inheritdoc/>
        public override event Action<ClientReceivedDataArgs> OnClientReceivedData;
        /// <inheritdoc/>
        public override event Action<ServerReceivedDataArgs> OnServerReceivedData;

        /// <inheritdoc/>
        public override void HandleClientReceivedDataArgs(ClientReceivedDataArgs receivedDataArgs) => OnClientReceivedData?.Invoke(receivedDataArgs);

        /// <inheritdoc/>
        public override void HandleServerReceivedDataArgs(ServerReceivedDataArgs receivedDataArgs) => OnServerReceivedData?.Invoke(receivedDataArgs);

        /// <inheritdoc/>
        public override void IterateIncoming(bool asServer) => _core?.IterateIncoming(asServer);

        /// <inheritdoc/>
        public override void IterateOutgoing(bool asServer) => _core?.IterateOutgoing(asServer);

        /// <inheritdoc/>
        public override float GetPacketLoss(bool asServer) => _core?.GetPacketLoss(asServer) ?? 0f;

        /// <inheritdoc/>
        public override int GetMTU(byte channel) => channel == (byte)Channel.Unreliable ? UnreliableMtu : ReliableMtu;
        #endregion

        #region Settings.
        /// <inheritdoc/>
        public override float GetTimeout(bool asServer) => _idleTimeoutSeconds;

        /// <summary>
        /// Sets the idle timeout, in seconds, for both server and client: Steam's timeouts are process wide. Applied at the next start.
        /// </summary>
        public override void SetTimeout(float value, bool asServer) => IdleTimeoutSeconds = (int)Math.Ceiling(value);

        /// <inheritdoc/>
        public override int GetMaximumClients() => _maximumClients;

        /// <inheritdoc/>
        public override void SetMaximumClients(int value) => _maximumClients = Math.Max(1, value);

        /// <summary>
        /// Sets the server a client joins: a SteamID64 when <see cref="Addressing"/> is <see cref="FishPunchAddressing.SteamId"/>, else an address.
        /// </summary>
        /// <param name="address">A SteamID64 such as <c>76561198012345678</c>, or an address such as <c>203.0.113.7:27015</c> or <c>[2001:db8::7]:27015</c>.</param>
        public override void SetClientAddress(string address)
        {
            if (_addressing is FishPunchAddressing.SteamId)
            {
                if (string.IsNullOrWhiteSpace(address))
                    _remoteSteamId = UnsetSteamId;
                else if (ulong.TryParse(address.Trim(), out ulong steamId))
                    _remoteSteamId = steamId;
                else
                    NetworkManager.LogError($"[{address}] is not a SteamID64. Set Addressing to IP Address or Fake IP to join by address.");

                return;
            }

            RemoteAddress = address;
        }

        /// <summary>
        /// Gets the server a client joins: the SteamID64 by Steam ID, else the address.
        /// </summary>
        public override string GetClientAddress() => _addressing is FishPunchAddressing.SteamId ? _remoteSteamId.ToString() : _remoteAddress;

        /// <summary>
        /// Sets <see cref="BindAddress"/>. FishPunch listens on one address, so the IPv4 and IPv6 values are the same field.
        /// </summary>
        public override void SetServerBindAddress(string address, IPAddressType addressType) => BindAddress = address;

        /// <inheritdoc/>
        public override string GetServerBindAddress(IPAddressType addressType) => _bindAddress;

        /// <summary>
        /// Sets the virtual port (Steam ID) and the UDP port (IP Address); applied at the next start.
        /// </summary>
        public override void SetPort(ushort port) => _port = port;

        /// <inheritdoc/>
        public override ushort GetPort() => _port;
        #endregion
    }
}
