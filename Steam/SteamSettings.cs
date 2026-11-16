using FishNet.Managing;
using Steamworks;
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
        /// How much Steam may hold queued per connection. Steam's own default is 512 KiB; a late-join snapshot can need more.
        /// </summary>
        internal const int DefaultSendBufferBytes = 2 * 1024 * 1024;
        /// <summary>
        /// The rate Steam never sends slower than on one connection. A server listening by Steam ID sends every client at this rate rather
        /// than the maximum, so Steam's 128 KiB/s default makes large messages crawl there.
        /// </summary>
        internal const int DefaultSendRateMinimumBytesPerSecond = 256 * 1024;
        /// <summary>
        /// The rate Steam never sends faster than on one connection. Steam's own default is 256 KiB/s.
        /// </summary>
        internal const int DefaultSendRateMaximumBytesPerSecond = 4 * 1024 * 1024;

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

            SteamNetworkingUtils.SendRateMin = DefaultSendRateMinimumBytesPerSecond;
            SteamNetworkingUtils.SendRateMax = DefaultSendRateMaximumBytesPerSecond;
            SteamNetworkingUtils.SendBufferSize = DefaultSendBufferBytes;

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
