namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// What Steam reports about this process, read for the inspector and for diagnostics.
    /// </summary>
    public readonly struct SteamStatus
    {
        /// <summary>
        /// True when Facepunch.Steamworks is in the project and FishPunch's Steam core has compiled.
        /// </summary>
        public readonly bool IsFacepunchInstalled;
        /// <summary>
        /// True when the game has initialized Steam's client interface (<c>SteamClient.Init</c>).
        /// </summary>
        public readonly bool IsClientInitialized;
        /// <summary>
        /// True when the game has initialized Steam's game server interface (<c>SteamServer.Init</c>).
        /// </summary>
        public readonly bool IsServerInitialized;
        /// <summary>
        /// This process's SteamID64, from the client interface when it is up, else the game server's. Zero when neither is up.
        /// </summary>
        public readonly ulong SteamId;
        /// <summary>
        /// The signed-in player's Steam name, or null when the client interface is not up.
        /// </summary>
        public readonly string PersonaName;
        /// <summary>
        /// The App ID the client interface was initialized with, or zero when it is not up.
        /// </summary>
        public readonly uint AppId;

        /// <summary>
        /// The status of a project without Facepunch.Steamworks.
        /// </summary>
        public static readonly SteamStatus NotInstalled = default;

        /// <summary>
        /// True when either Steam interface is up, so Steam calls may be made.
        /// </summary>
        public bool IsInitialized => IsClientInitialized || IsServerInitialized;

        internal SteamStatus(bool isClientInitialized, bool isServerInitialized, ulong steamId, string personaName, uint appId)
        {
            IsFacepunchInstalled = true;
            IsClientInitialized = isClientInitialized;
            IsServerInitialized = isServerInitialized;
            SteamId = steamId;
            PersonaName = personaName;
            AppId = appId;
        }
    }
}
