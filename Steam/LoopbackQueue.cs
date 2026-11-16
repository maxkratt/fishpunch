using System;
using System.Buffers;
using System.Collections.Generic;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Carries packets between the host's own client and its server in process, never touching Steam.
    /// </summary>
    /// <remarks>Each packet is copied into a pooled array, since FishNet reuses the array it sent from.</remarks>
    internal sealed class LoopbackQueue
    {
        private readonly Queue<Packet> _packets = new();

        internal int Count => _packets.Count;

        internal void Enqueue(ArraySegment<byte> segment, Channel channel)
        {
            byte[] bytes = ArrayPool<byte>.Shared.Rent(Math.Max(segment.Count, 1));
            Buffer.BlockCopy(segment.Array!, segment.Offset, bytes, 0, segment.Count);
            _packets.Enqueue(new Packet(bytes, segment.Count, channel));
        }

        /// <summary>
        /// Takes the oldest packet. The caller hands it to FishNet and then calls <see cref="Release"/>.
        /// </summary>
        internal bool TryDequeue(out ArraySegment<byte> segment, out Channel channel)
        {
            if (_packets.Count == 0)
            {
                segment = default;
                channel = default;

                return false;
            }

            Packet packet = _packets.Dequeue();
            segment = new ArraySegment<byte>(packet.Bytes, 0, packet.Count);
            channel = packet.Channel;

            return true;
        }

        /// <summary>
        /// Returns a dequeued packet's array to the pool, once FishNet has read it.
        /// </summary>
        internal static void Release(ArraySegment<byte> segment) => ArrayPool<byte>.Shared.Return(segment.Array!);

        internal void Clear()
        {
            while (_packets.Count > 0)
                ArrayPool<byte>.Shared.Return(_packets.Dequeue().Bytes);
        }

        private readonly struct Packet
        {
            public readonly byte[] Bytes;
            public readonly int Count;
            public readonly Channel Channel;

            public Packet(byte[] bytes, int count, Channel channel)
            {
                Bytes = bytes;
                Count = count;
                Channel = channel;
            }
        }
    }
}
