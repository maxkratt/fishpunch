using System;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// The part of the transport that talks to Steam, implemented in the FishPunch.Steam assembly.
    /// </summary>
    /// <remarks>
    /// FishPunch.Steam compiles only when Facepunch.Steamworks is in the project (the FISHPUNCH_FACEPUNCH define), so the
    /// <see cref="FishPunchTransport"/> component never references Facepunch itself and a scene keeps its transport when Facepunch is missing.
    /// </remarks>
    internal interface ISteamCore
    {
        LocalConnectionState GetConnectionState(bool server);
        RemoteConnectionState GetConnectionState(int connectionId);
        string GetConnectionAddress(int connectionId);
        bool TryGetSteamId(int connectionId, out ulong steamId);
        bool TryGetConnectionId(ulong steamId, out int connectionId);
        bool StartConnection(bool server);
        bool StopConnection(bool server);
        bool StopConnection(int connectionId, bool immediately);
        void Shutdown();
        void IterateIncoming(bool asServer);
        void IterateOutgoing(bool asServer);
        void SendToServer(byte channelId, ArraySegment<byte> segment);
        void SendToClient(byte channelId, ArraySegment<byte> segment, int connectionId);
        bool IsLocalTransport(int connectionId);
        float GetPacketLoss(bool asServer);
        bool TryGetLinkStatus(int connectionId, out SteamLinkStatus linkStatus);
        bool TryGetServerLinkStatus(out SteamLinkStatus linkStatus);
        long RefusedReliableSendCount { get; }
        long RefusedUnreliableSendCount { get; }
        void ApplyNetworkConditions();
    }

    /// <summary>
    /// Where FishPunch.Steam registers itself when it loads, and where the transport and inspector find it.
    /// </summary>
    internal static class SteamCoreRegistry
    {
        /// <summary>
        /// Creates the Steam core for one transport.
        /// </summary>
        internal delegate ISteamCore CoreFactory(FishPunchTransport transport);

        private static CoreFactory _coreFactory;
        private static Func<SteamStatus> _statusReader;

        /// <summary>
        /// True once FishPunch.Steam has loaded, which means Facepunch.Steamworks is in the project.
        /// </summary>
        internal static bool IsRegistered => _coreFactory is not null;

        /// <summary>
        /// Called by FishPunch.Steam as it loads, in the editor and in builds.
        /// </summary>
        internal static void Register(CoreFactory coreFactory, Func<SteamStatus> statusReader)
        {
            _coreFactory = coreFactory;
            _statusReader = statusReader;
        }

        /// <summary>
        /// Creates a Steam core for <paramref name="transport"/>, or returns null when FishPunch.Steam is not compiled.
        /// </summary>
        internal static ISteamCore CreateCore(FishPunchTransport transport) => _coreFactory?.Invoke(transport);

        /// <summary>
        /// Reads Steam's status, or <see cref="SteamStatus.NotInstalled"/> when FishPunch.Steam is not compiled.
        /// </summary>
        internal static SteamStatus ReadStatus() => _statusReader is null ? SteamStatus.NotInstalled : _statusReader();
    }
}
