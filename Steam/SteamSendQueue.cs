using System;
using System.Buffers;
using System.Collections.Generic;
using Steamworks;
using Steamworks.Data;
using SteamConnection = Steamworks.Data.Connection;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Sends messages to Steam, holding reliable ones back while a connection's Steam send buffer is full.
    /// </summary>
    /// <remarks>
    /// Steam refuses a reliable message that does not fit its send buffer, and a refused reliable message leaves the peers disagreeing, so
    /// the link has to close. Reliable messages therefore wait here and are released each outgoing pass against an estimate of the room left.
    /// Unreliable messages go straight out: one that does not fit is simply lost, as unreliable data may be.
    /// </remarks>
    internal sealed class SteamSendQueue
    {
        /// <summary>
        /// The send buffer, in bytes, each connection opened from now on has. Set from the transport at each start.
        /// </summary>
        public int SendBufferBytes = FishPunchTransport.DefaultSendBufferBytes;
        /// <summary>
        /// Reliable messages Steam refused in the last flush, for the socket to close their links.
        /// </summary>
        public readonly List<RefusedSend> RefusedReliableSends = new();

        private readonly Dictionary<SteamConnection, Queue<QueuedSend>> _queuedReliableSends = new();
        private readonly Dictionary<SteamConnection, int> _estimatedBudgetBytes = new();
        private byte[] _unreliableBuffer = new byte[DefaultUnreliableBufferBytes];

        private const int DefaultUnreliableBufferBytes = 2048;
        /// <summary>
        /// The bytes Steam's own framing is assumed to add to each reliable message, when estimating the room left.
        /// </summary>
        private const int ReliableHeaderAllowanceBytes = 16;
        private const SendType ReliableSendType = SendType.Reliable | SendType.NoNagle;
        private const SendType UnreliableSendType = SendType.Unreliable | SendType.NoNagle;

        /// <summary>
        /// The number of unreliable messages Steam refused, for diagnostics.
        /// </summary>
        public long RefusedUnreliableSendCount { get; private set; }

        /// <summary>
        /// Queues a reliable message, or sends an unreliable one at once.
        /// </summary>
        public void Send(SteamConnection steamConnection, Channel channel, ArraySegment<byte> payload)
        {
            if (channel == Channel.Reliable)
                QueueReliable(steamConnection, payload);
            else
                SendUnreliable(steamConnection, payload);
        }

        /// <summary>
        /// The reliable bytes held back for one connection, waiting for room in Steam's send buffer.
        /// </summary>
        public int GetQueuedReliableBytes(SteamConnection steamConnection)
        {
            if (!_queuedReliableSends.TryGetValue(steamConnection, out Queue<QueuedSend> queuedSends))
                return 0;

            int queuedBytes = 0;

            foreach (QueuedSend queuedSend in queuedSends)
                queuedBytes += queuedSend.MessageBytes;

            return queuedBytes;
        }

        /// <summary>
        /// Hands Steam every reliable message queued for one connection, whatever room is left, before the connection lingers closed.
        /// </summary>
        public void ReleaseAllQueuedReliableSends(SteamConnection steamConnection)
        {
            if (_queuedReliableSends.TryGetValue(steamConnection, out Queue<QueuedSend> queuedReliableSends))
                ReleaseQueuedReliableSends(steamConnection, queuedReliableSends, budgetBytes: int.MaxValue);
        }

        /// <summary>
        /// Releases each connection's queued reliable messages that fit the room Steam has left.
        /// </summary>
        public void Flush()
        {
            if (FacepunchSteamCore.IsSteamShutDown())
            {
                Clear();

                return;
            }

            foreach (KeyValuePair<SteamConnection, Queue<QueuedSend>> queuedReliableSends in _queuedReliableSends)
            {
                if (queuedReliableSends.Value.Count == 0)
                    continue;

                SteamConnection steamConnection = queuedReliableSends.Key;
                int costBytes = queuedReliableSends.Value.Peek().MessageBytes + ReliableHeaderAllowanceBytes;

                // Each status read allocates in Facepunch, so the room is estimated and read again only when the next message does not fit the estimate.
                if (!_estimatedBudgetBytes.TryGetValue(steamConnection, out int budgetBytes) || costBytes > budgetBytes)
                    budgetBytes = GetSendBudgetBytes(steamConnection);

                _estimatedBudgetBytes[steamConnection] = ReleaseQueuedReliableSends(steamConnection, queuedReliableSends.Value, budgetBytes);
            }
        }

        /// <summary>
        /// Drops everything queued for a connection that closed.
        /// </summary>
        public void Discard(SteamConnection steamConnection)
        {
            _estimatedBudgetBytes.Remove(steamConnection);

            if (!_queuedReliableSends.Remove(steamConnection, out Queue<QueuedSend> queuedReliableSends))
                return;

            while (queuedReliableSends.Count > 0)
                ArrayPool<byte>.Shared.Return(queuedReliableSends.Dequeue().Bytes);
        }

        /// <summary>
        /// Drops everything queued for every connection.
        /// </summary>
        public void Clear()
        {
            foreach (KeyValuePair<SteamConnection, Queue<QueuedSend>> queuedReliableSends in _queuedReliableSends)
            {
                while (queuedReliableSends.Value.Count > 0)
                    ArrayPool<byte>.Shared.Return(queuedReliableSends.Value.Dequeue().Bytes);
            }

            _queuedReliableSends.Clear();
            _estimatedBudgetBytes.Clear();
            RefusedReliableSends.Clear();
        }

        private void QueueReliable(SteamConnection steamConnection, ArraySegment<byte> payload)
        {
            if (!_queuedReliableSends.TryGetValue(steamConnection, out Queue<QueuedSend> queuedReliableSends))
            {
                queuedReliableSends = new Queue<QueuedSend>();
                _queuedReliableSends.Add(steamConnection, queuedReliableSends);
            }

            int messageBytes = payload.Count + FishPunchTransport.HeaderBytes;
            byte[] message = ArrayPool<byte>.Shared.Rent(messageBytes);

            message[0] = SteamMessages.ReliableFlag;
            Buffer.BlockCopy(payload.Array!, payload.Offset, message, FishPunchTransport.HeaderBytes, payload.Count);

            queuedReliableSends.Enqueue(new QueuedSend(message, messageBytes));
        }

        private void SendUnreliable(SteamConnection steamConnection, ArraySegment<byte> payload)
        {
            int messageBytes = payload.Count + FishPunchTransport.HeaderBytes;

            if (_unreliableBuffer.Length < messageBytes)
                _unreliableBuffer = new byte[Math.Max(_unreliableBuffer.Length * 2, messageBytes)];

            _unreliableBuffer[0] = 0;
            Buffer.BlockCopy(payload.Array!, payload.Offset, _unreliableBuffer, FishPunchTransport.HeaderBytes, payload.Count);

            Result result = steamConnection.SendMessage(_unreliableBuffer, 0, messageBytes, UnreliableSendType, SteamMessages.UnreliableLane);

            // Unreliable messages share the send buffer, so they lower the estimate too; it stops at zero, which forces the next read.
            if (_estimatedBudgetBytes.TryGetValue(steamConnection, out int budgetBytes))
                _estimatedBudgetBytes[steamConnection] = Math.Max(budgetBytes - messageBytes - ReliableHeaderAllowanceBytes, 0);

            // A link the peer has already closed has no one to reach, and Steam's report of the close is on its way.
            if (result != Result.OK && result != Result.NoConnection)
                RefusedUnreliableSendCount++;
        }

        /// <summary>
        /// Sends queued messages while they fit <paramref name="budgetBytes"/>, always sending at least one into an empty buffer.
        /// </summary>
        /// <returns>The room estimated to be left.</returns>
        private int ReleaseQueuedReliableSends(SteamConnection steamConnection, Queue<QueuedSend> queuedReliableSends, int budgetBytes)
        {
            bool isBufferEmpty = budgetBytes >= SendBufferBytes;

            while (queuedReliableSends.Count > 0)
            {
                QueuedSend queuedSend = queuedReliableSends.Peek();
                int costBytes = queuedSend.MessageBytes + ReliableHeaderAllowanceBytes;

                if (costBytes > budgetBytes && !isBufferEmpty)
                    break;

                queuedReliableSends.Dequeue();

                Result result = steamConnection.SendMessage(queuedSend.Bytes, 0, queuedSend.MessageBytes, ReliableSendType, SteamMessages.ReliableLane);

                if (result != Result.OK && result != Result.NoConnection)
                    RefusedReliableSends.Add(new RefusedSend(steamConnection, queuedSend.MessageBytes, result));

                ArrayPool<byte>.Shared.Return(queuedSend.Bytes);

                budgetBytes -= costBytes;
                isBufferEmpty = false;
            }

            return budgetBytes;
        }

        private int GetSendBudgetBytes(SteamConnection steamConnection)
        {
            ConnectionStatus connectionStatus = steamConnection.QuickStatus();

            return SendBufferBytes - connectionStatus.PendingReliable - connectionStatus.PendingUnreliable - connectionStatus.SentUnackedReliable;
        }

        /// <summary>
        /// A reliable message Steam refused.
        /// </summary>
        public readonly struct RefusedSend
        {
            public readonly SteamConnection SteamConnection;
            public readonly int MessageBytes;
            public readonly Result Result;

            public RefusedSend(SteamConnection steamConnection, int messageBytes, Result result)
            {
                SteamConnection = steamConnection;
                MessageBytes = messageBytes;
                Result = result;
            }
        }

        private readonly struct QueuedSend
        {
            public readonly byte[] Bytes;
            public readonly int MessageBytes;

            public QueuedSend(byte[] bytes, int messageBytes)
            {
                Bytes = bytes;
                MessageBytes = messageBytes;
            }
        }
    }
}
