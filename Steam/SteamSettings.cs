using FishNet.Managing;
using Steamworks;
using Steamworks.Data;
using SteamConnection = Steamworks.Data.Connection;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Writes the transport's settings into Steam, which keeps them for the whole process.
    /// </summary>
    /// <remarks>
    /// Facepunch's listen and connect calls take no options, so every setting is process wide and also affects any other Steam connection
    /// in the game. They are applied at each start.
    /// </remarks>
    internal static class SteamSettings
    {
        /// <summary>
        /// The two lanes' priorities: equal, so neither starves the other.
        /// </summary>
        private static readonly int[] LanePriorities = { 0, 0 };
        /// <summary>
        /// The two lanes' weights while both wait: unreliable state gets three parts of the send rate to reliable's one.
        /// </summary>
        private static readonly ushort[] LaneWeights = { 1, 3 };

        /// <summary>
        /// Starts relay discovery and applies the transport's settings, unless Steam is down.
        /// </summary>
        /// <returns>True when Steam is ready for a listen or connect call.</returns>
        internal static bool TryPrepareSteam(FishPunchTransport transport)
        {
            if (FacepunchSteamCore.IsSteamShutDown())
            {
                transport.NetworkManager.LogError("Steam is not initialized. Call SteamClient.Init, or SteamServer.Init for a dedicated server, before starting FishPunch.");

                return false;
            }

            SteamNetworkingUtils.InitRelayNetworkAccess();

            // Turned off explicitly, so a setting elsewhere in the game cannot let an unidentified peer connect by IP address.
            SteamNetworkingUtils.AllowWithoutAuth = 0;

            if (transport.ConnectingTimeoutSeconds > 0)
                SteamNetworkingUtils.ConnectionTimeout = transport.ConnectingTimeoutSeconds * 1000;

            if (transport.IdleTimeoutSeconds > 0)
                SteamNetworkingUtils.Timeout = transport.IdleTimeoutSeconds * 1000;

            if (transport.SendRateMinimumBytesPerSecond != FishPunchTransport.UnsetSendSetting)
                SteamNetworkingUtils.SendRateMin = transport.SendRateMinimumBytesPerSecond;

            if (transport.SendRateMaximumBytesPerSecond != FishPunchTransport.UnsetSendSetting)
                SteamNetworkingUtils.SendRateMax = transport.SendRateMaximumBytesPerSecond;

            if (transport.SendBufferBytes != FishPunchTransport.UnsetSendSetting)
                SteamNetworkingUtils.SendBufferSize = transport.SendBufferBytes;

            ApplyNetworkConditions(transport);

            return true;
        }

        /// <summary>
        /// The send buffer Steam gives each connection, which the send queue budgets against.
        /// </summary>
        internal static int GetSendBufferBytes(FishPunchTransport transport) =>
            transport.SendBufferBytes != FishPunchTransport.UnsetSendSetting ? transport.SendBufferBytes : SteamNetworkingUtils.SendBufferSize;

        /// <summary>
        /// Writes the transport's simulated latency and loss into Steam, if Steam is up.
        /// </summary>
        internal static void ApplyNetworkConditions(FishPunchTransport transport)
        {
            if (FacepunchSteamCore.IsSteamShutDown())
                return;

            SteamNetworkingUtils.FakeSendPacketLag = transport.SimulatedLatencyMilliseconds;
            SteamNetworkingUtils.FakeSendPacketLoss = transport.SimulatedPacketLoss * 100f;
        }

        /// <summary>
        /// Reads Steam's status of a link, adding what FishPunch's own send queue holds back.
        /// </summary>
        /// <remarks>Facepunch allocates on every status read.</remarks>
        internal static bool TryReadLinkStatus(SteamConnection steamConnection, int queuedReliableBytes, out SteamLinkStatus linkStatus)
        {
            linkStatus = default;

            if (FacepunchSteamCore.IsSteamShutDown())
                return false;

            ConnectionStatus connectionStatus = steamConnection.QuickStatus();

            linkStatus = new SteamLinkStatus(connectionStatus.Ping, connectionStatus.ConnectionQualityLocal, connectionStatus.ConnectionQualityRemote,
                connectionStatus.OutBytesPerSec, connectionStatus.InBytesPerSec, connectionStatus.PendingReliable, connectionStatus.PendingUnreliable,
                connectionStatus.SentUnackedReliable, queuedReliableBytes);

            return true;
        }

        /// <summary>
        /// Gives a connection its reliable and unreliable lanes, so unreliable state never waits behind a reliable burst.
        /// </summary>
        /// <remarks>Done once, before any traffic: reconfiguring lanes on a link that has carried traffic proved unreliable.</remarks>
        internal static void ConfigureLanes(FishPunchTransport transport, SteamConnection steamConnection)
        {
            Result result = steamConnection.ConfigureConnectionLanes(LanePriorities, LaneWeights);

            if (result != Result.OK)
                transport.NetworkManager.LogError($"Steam could not configure lanes: [{result}]. Unreliable messages will share the reliable lane.");
        }
    }
}
