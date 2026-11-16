using System;
using Steamworks;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// The Steam side of <see cref="FishPunchTransport"/>, over Facepunch.Steamworks: a server socket and a client socket.
    /// </summary>
    /// <remarks>
    /// The game owns Steam: the transport never initializes, pumps or shuts it down, and makes no Steam call once it is down, since some
    /// Facepunch calls after a shutdown crash the process rather than throw.
    /// </remarks>
    internal sealed class FacepunchSteamCore : ISteamCore
    {
        internal FacepunchSteamCore(FishPunchTransport transport)
        {
            Server = new SteamServerSocket(transport, this);
            Client = new SteamClientSocket(transport, this);
        }

        internal SteamServerSocket Server { get; }

        internal SteamClientSocket Client { get; }

        /// <summary>
        /// True when the game has not initialized Steam, or has shut it down: no Steam call may be made.
        /// </summary>
        internal static bool IsSteamShutDown() => !SteamClient.IsValid && !SteamServer.IsValid;

        /// <summary>
        /// Gets this peer's own SteamID64 from whichever Steam interface is up, the client's first.
        /// </summary>
        internal static ulong GetOwnSteamId()
        {
            if (SteamClient.IsValid)
                return SteamClient.SteamId.Value;

            return SteamServer.IsValid ? SteamServer.SteamId.Value : FishPunchTransport.UnsetSteamId;
        }

        /// <summary>
        /// Reads Steam's status for the inspector and diagnostics. Each call allocates the player's name, so poll it, do not call it every frame.
        /// </summary>
        internal static SteamStatus ReadStatus()
        {
            bool isClientInitialized = SteamClient.IsValid;
            bool isServerInitialized = SteamServer.IsValid;

            if (isClientInitialized)
                return new SteamStatus(true, isServerInitialized, SteamClient.SteamId.Value, SteamClient.Name, SteamClient.AppId.Value);

            if (isServerInitialized)
                return new SteamStatus(false, true, SteamServer.SteamId.Value, null, 0);

            return new SteamStatus(false, false, 0, null, 0);
        }

        public LocalConnectionState GetConnectionState(bool server) => server ? Server.State : Client.State;

        public RemoteConnectionState GetConnectionState(int connectionId) => Server.GetConnectionState(connectionId);

        public string GetConnectionAddress(int connectionId) => Server.GetConnectionAddress(connectionId);

        public bool TryGetSteamId(int connectionId, out ulong steamId) => Server.TryGetSteamId(connectionId, out steamId);

        public bool StartConnection(bool server) => server ? Server.Start() : Client.Start();

        public bool StopConnection(bool server) => server ? Server.Stop() : Client.Stop();

        public bool StopConnection(int connectionId, bool immediately) => Server.StopConnection(connectionId, immediately);

        public void Shutdown()
        {
            Client.Stop();
            Server.Stop();
        }

        public void IterateIncoming(bool asServer)
        {
            if (asServer)
                Server.IterateIncoming();
            else
                Client.IterateIncoming();
        }

        public void IterateOutgoing(bool asServer)
        {
            if (asServer)
                Server.IterateOutgoing();
            else
                Client.IterateOutgoing();
        }

        public void SendToServer(byte channelId, ArraySegment<byte> segment) => Client.Send(channelId, segment);

        public void SendToClient(byte channelId, ArraySegment<byte> segment, int connectionId) => Server.Send(channelId, segment, connectionId);

        public bool IsLocalTransport(int connectionId) => connectionId != SteamServerSocket.UnsetId && connectionId == Server.LoopbackId;

        public float GetPacketLoss(bool asServer) => 0f;
    }
}
