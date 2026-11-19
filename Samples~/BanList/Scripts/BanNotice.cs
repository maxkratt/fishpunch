using FishNet.Broadcast;

namespace FishPunch.Samples.BanList
{
    /// <summary>
    /// The reason the host gives a player it kicks, bans or blacklists, sent just before the player is disconnected.
    /// </summary>
    public struct BanNotice : IBroadcast
    {
        /// <summary>
        /// The reason shown to the player.
        /// </summary>
        public string Reason;
    }
}
