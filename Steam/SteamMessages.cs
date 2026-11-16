using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// The message layout and limits both sockets share, and the buffer received messages are copied into.
    /// </summary>
    /// <remarks>
    /// Every message starts with one header byte, because Facepunch's receive callbacks report neither the message's flags nor its lane.
    /// FishNet already splits packets above <see cref="FishPunchTransport.GetMTU"/>, so each FishNet packet is exactly one Steam message.
    /// </remarks>
    internal static class SteamMessages
    {
        /// <summary>
        /// The header bit set on a message that rode the reliable channel.
        /// </summary>
        internal const byte ReliableFlag = 1;
        /// <summary>
        /// The most messages taken from Steam in one receive call; Facepunch keeps calling until the queue is empty.
        /// </summary>
        internal const int MaximumMessagesPerReceive = 256;
        /// <summary>
        /// The reason code a connection this transport closes is closed with: Steam's first application-defined reason.
        /// </summary>
        internal const int ApplicationCloseReason = (int)NetConnectionEnd.App_Min;
        /// <summary>
        /// The lane reliable messages ride.
        /// </summary>
        internal const ushort ReliableLane = 0;
        /// <summary>
        /// The lane unreliable messages ride.
        /// </summary>
        internal const ushort UnreliableLane = 1;

        /// <summary>
        /// Gets the header byte for a FishNet channel.
        /// </summary>
        internal static byte GetHeader(Channel channel) => channel == Channel.Unreliable ? (byte)0 : ReliableFlag;

        /// <summary>
        /// Gets the FishNet channel a header byte names.
        /// </summary>
        internal static Channel GetChannel(byte header) => (header & ReliableFlag) != 0 ? Channel.Reliable : Channel.Unreliable;

        /// <summary>
        /// Gets the channel FishNet asked for, treating an unknown channel as reliable as FishNet's own transports do.
        /// </summary>
        internal static Channel ToChannel(byte channelId) => channelId == (byte)Channel.Unreliable ? Channel.Unreliable : Channel.Reliable;
    }

    /// <summary>
    /// Holds the messages one receive pass took from Steam, copied out of Steam's buffers, until they are handed to FishNet.
    /// </summary>
    /// <remarks>
    /// Messages are handed over only after Steam's receive call returns, because FishNet may disconnect a client from inside its handler,
    /// which must not happen while Facepunch is still walking the messages. One array grows to the largest pass and is reused, so no garbage.
    /// </remarks>
    internal sealed class SteamReceiveBuffer
    {
        private byte[] _bytes = new byte[InitialBytes];
        private int _usedBytes;
        private readonly List<Entry> _entries = new();
        private const int InitialBytes = 64 * 1024;

        /// <summary>
        /// The number of messages held.
        /// </summary>
        internal int Count => _entries.Count;

        /// <summary>
        /// Copies one received message in, or ignores it when it is too short to carry a header.
        /// </summary>
        /// <param name="data">The message, which Facepunch releases once the callback returns.</param>
        /// <param name="size">Its length, header included.</param>
        /// <param name="connectionId">The client it came from, or any value on the client.</param>
        internal void Add(IntPtr data, int size, int connectionId)
        {
            // A peer running this transport always sends a header, so a shorter message is not a packet.
            if (size <= FishPunchTransport.HeaderBytes)
                return;

            int payloadBytes = size - FishPunchTransport.HeaderBytes;

            if (_bytes.Length < _usedBytes + payloadBytes)
                Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, _usedBytes + payloadBytes));

            byte header = Marshal.ReadByte(data);
            Marshal.Copy(data + FishPunchTransport.HeaderBytes, _bytes, _usedBytes, payloadBytes);

            _entries.Add(new Entry(connectionId, SteamMessages.GetChannel(header), _usedBytes, payloadBytes));
            _usedBytes += payloadBytes;
        }

        /// <summary>
        /// Reads one held message. Its bytes stay valid until <see cref="Clear"/>.
        /// </summary>
        internal void Get(int index, out int connectionId, out Channel channel, out ArraySegment<byte> payload)
        {
            Entry entry = _entries[index];
            connectionId = entry.ConnectionId;
            channel = entry.Channel;
            payload = new ArraySegment<byte>(_bytes, entry.Offset, entry.Count);
        }

        /// <summary>
        /// Forgets every held message, keeping the array for the next pass.
        /// </summary>
        internal void Clear()
        {
            _entries.Clear();
            _usedBytes = 0;
        }

        private readonly struct Entry
        {
            public readonly int ConnectionId;
            public readonly Channel Channel;
            public readonly int Offset;
            public readonly int Count;

            public Entry(int connectionId, Channel channel, int offset, int count)
            {
                ConnectionId = connectionId;
                Channel = channel;
                Offset = offset;
                Count = count;
            }
        }
    }
}
