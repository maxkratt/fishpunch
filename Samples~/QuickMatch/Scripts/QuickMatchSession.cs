using UnityEngine;

namespace FishPunch.Samples.QuickMatch
{
    /// <summary>
    /// Carries the matched lobby from the menu scene into the game scene, and holds the names both scenes agree on.
    /// </summary>
    /// <remarks>
    /// Static, because nothing else in the samples outlives the scene load. It is cleared at the head of each play session, so it never
    /// carries a lobby into a later one with domain reload off.
    /// </remarks>
    public static class QuickMatchSession
    {
        /// <summary>
        /// The lobby the game scene plays from, or 0 outside a match.
        /// </summary>
        public static ulong LobbyId;

        /// <summary>
        /// The name of the menu scene.
        /// </summary>
        public const string MenuSceneName = "FishPunchQuickMatch";

        /// <summary>
        /// The name of the game scene.
        /// </summary>
        public const string GameSceneName = "FishPunchQuickMatchGame";

        /// <summary>
        /// The lobby data key naming the SteamID that hosts the match.
        /// </summary>
        public const string HostKey = "host";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => LobbyId = 0;
    }
}
