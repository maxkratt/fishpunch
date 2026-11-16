using System;
using FishNet.Managing;
using Steamworks;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// The Steam side of <see cref="FishPunchTransport"/>, over Facepunch.Steamworks.
    /// </summary>
    /// <remarks>
    /// Initial skeleton: checks Steam and reports its status without opening sockets yet.
    /// </remarks>
    internal sealed class FacepunchSteamCore : ISteamCore
    {
        private readonly FishPunchTransport _transport;

        internal FacepunchSteamCore(FishPunchTransport transport) => _transport = transport;

        /// <summary>
        /// True when the game has not initialized Steam, or has shut it down: no Steam call may be made.
        /// </summary>
        /// <remarks>The game owns Steam, and some Facepunch calls after its shutdown crash the process rather than throw.</remarks>
        internal static bool IsSteamShutDown() => !SteamClient.IsValid && !SteamServer.IsValid;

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

        public LocalConnectionState GetConnectionState(bool server) => LocalConnectionState.Stopped;

        public RemoteConnectionState GetConnectionState(int connectionId) => RemoteConnectionState.Stopped;

        public string GetConnectionAddress(int connectionId) => string.Empty;

        public bool StartConnection(bool server)
        {
            if (IsSteamShutDown())
            {
                _transport.NetworkManager.LogError("Steam is not initialized. Call SteamClient.Init, or SteamServer.Init for a dedicated server, before starting FishPunch.");

                return false;
            }

            _transport.NetworkManager.LogError("FishPunch's sockets are not implemented yet.");

            return false;
        }

        public bool StopConnection(bool server) => false;

        public bool StopConnection(int connectionId, bool immediately) => false;

        public void Shutdown() { }

        public void IterateIncoming(bool asServer) { }

        public void IterateOutgoing(bool asServer) { }

        public void SendToServer(byte channelId, ArraySegment<byte> segment) { }

        public void SendToClient(byte channelId, ArraySegment<byte> segment, int connectionId) { }

        public bool IsLocalTransport(int connectionId) => false;

        public float GetPacketLoss(bool asServer) => 0f;
    }
}
