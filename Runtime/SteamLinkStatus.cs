namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Steam's live view of one link: its ping, its quality each way, its rates and what is still queued on it.
    /// </summary>
    /// <remarks>
    /// Read through <see cref="FishPunchTransport.TryGetLinkStatus"/> or <see cref="FishPunchTransport.TryGetServerLinkStatus"/>. Steam
    /// measures these itself, beside FishNet's own round trip time. Each read allocates inside Facepunch, so read a few times a second
    /// rather than every frame.
    /// </remarks>
    public readonly struct SteamLinkStatus
    {
        /// <summary>
        /// Steam's current estimate of the round trip time, in milliseconds.
        /// </summary>
        public readonly int PingMilliseconds;
        /// <summary>
        /// The share of packets this side received intact, from 0 to 1, or a negative value while Steam has no measurement.
        /// </summary>
        public readonly float LocalQuality;
        /// <summary>
        /// The share of packets the other side received intact, from 0 to 1, or a negative value while Steam has no measurement.
        /// </summary>
        public readonly float RemoteQuality;
        /// <summary>
        /// The bytes a second currently sent.
        /// </summary>
        public readonly float OutBytesPerSecond;
        /// <summary>
        /// The bytes a second currently received.
        /// </summary>
        public readonly float InBytesPerSecond;
        /// <summary>
        /// The reliable bytes Steam holds queued and not yet sent. A figure that keeps growing means the link cannot keep up.
        /// </summary>
        public readonly int PendingReliableBytes;
        /// <summary>
        /// The unreliable bytes Steam holds queued and not yet sent.
        /// </summary>
        public readonly int PendingUnreliableBytes;
        /// <summary>
        /// The reliable bytes sent and not yet acknowledged.
        /// </summary>
        public readonly int SentUnacknowledgedReliableBytes;
        /// <summary>
        /// The reliable bytes FishPunch holds back because Steam's send buffer is full, released as it drains.
        /// </summary>
        public readonly int QueuedReliableBytes;

        internal SteamLinkStatus(int pingMilliseconds, float localQuality, float remoteQuality, float outBytesPerSecond, float inBytesPerSecond, int pendingReliableBytes, int pendingUnreliableBytes, int sentUnacknowledgedReliableBytes, int queuedReliableBytes)
        {
            PingMilliseconds = pingMilliseconds;
            LocalQuality = localQuality;
            RemoteQuality = remoteQuality;
            OutBytesPerSecond = outBytesPerSecond;
            InBytesPerSecond = inBytesPerSecond;
            PendingReliableBytes = pendingReliableBytes;
            PendingUnreliableBytes = pendingUnreliableBytes;
            SentUnacknowledgedReliableBytes = sentUnacknowledgedReliableBytes;
            QueuedReliableBytes = queuedReliableBytes;
        }

        /// <summary>
        /// The share of packets lost on the way to this side, from 0 to 1, or 0 while Steam has no measurement.
        /// </summary>
        public float LocalPacketLoss => LocalQuality < 0f ? 0f : 1f - LocalQuality;
    }
}
