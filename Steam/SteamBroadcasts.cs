using FishNet.Broadcast;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// The Steam auth session ticket a client sends the server so <see cref="SteamTicketAuthenticator"/> can check it with Steam.
    /// </summary>
    /// <remarks>Sent before the client is authenticated, so the server registers it with <c>requireAuthentication: false</c>.</remarks>
    public struct SteamAuthTicketBroadcast : IBroadcast
    {
        /// <summary>
        /// The ticket as Steam wrote it.
        /// </summary>
        public byte[] Ticket;
    }

    /// <summary>
    /// The reason a <see cref="SteamTicketAuthenticator"/> server gives a client it kicks because Steam withdrew its approval mid-session.
    /// </summary>
    /// <remarks>
    /// Steam withdraws an approved ticket when, for example, the account is VAC banned, its licence is revoked, or a Family Sharing owner
    /// starts playing. The client's authenticator logs the reason; a game that wants to show it registers its own handler for this broadcast.
    /// </remarks>
    public struct SteamAuthRevokedBroadcast : IBroadcast
    {
        /// <summary>
        /// Steam's verdict, the name of its <c>AuthResponse</c> value.
        /// </summary>
        public string Response;
    }

    /// <summary>
    /// The server's word to a client that a connected client has a SteamID, or has left, sent by <see cref="SteamIdSharing"/>.
    /// </summary>
    public struct SteamIdBroadcast : IBroadcast
    {
        /// <summary>
        /// The <c>NetworkConnection.ClientId</c> of the client this is about.
        /// </summary>
        public int ClientId;
        /// <summary>
        /// The client's SteamID64 as Steam authenticated its link, or <see cref="FishPunchTransport.UnsetSteamId"/> when the client has left.
        /// </summary>
        public ulong SteamId;
    }
}
