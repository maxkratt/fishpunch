using Steamworks;
using ConnectionInfo = Steamworks.Data.ConnectionInfo;
using SteamConnection = Steamworks.Data.Connection;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// A connection status change Facepunch reported, queued until the transport's next incoming pass.
    /// </summary>
    /// <remarks>
    /// Facepunch raises status changes from inside <c>RunCallbacks</c>, which runs on its own thread when the game initializes Steam with
    /// async callbacks, so the sockets queue them and apply them on FishNet's tick.
    /// </remarks>
    internal readonly struct SteamStatusChange
    {
        public readonly SteamConnection SteamConnection;
        public readonly ConnectionState State;
        public readonly ulong SteamId;
        public readonly NetConnectionEnd EndReason;

        public SteamStatusChange(SteamConnection steamConnection, ConnectionInfo connectionInfo)
        {
            SteamConnection = steamConnection;
            State = connectionInfo.State;
            SteamId = connectionInfo.Identity.IsSteamId ? connectionInfo.Identity.SteamId.Value : FishPunchTransport.UnsetSteamId;
            EndReason = connectionInfo.EndReason;
        }
    }
}
