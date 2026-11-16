using System;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Steamworks.Data;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// Reads IPv4 and IPv6 addresses, with or without a port, into Steam's form.
    /// </summary>
    internal static class SteamAddress
    {
        /// <summary>
        /// The word read as the IPv4 loopback.
        /// </summary>
        internal const string LocalhostText = "localhost";
        private const int IPv6AddressBytes = 16;
        private const int NetAddressBytes = IPv6AddressBytes + sizeof(ushort);

        /// <summary>
        /// Reads an address such as <c>203.0.113.7</c>, <c>203.0.113.7:27015</c>, <c>2001:db8::7</c> or <c>[2001:db8::7]:27015</c>.
        /// </summary>
        /// <param name="text">The address. <c>localhost</c> is the IPv4 loopback, and empty or null is every interface.</param>
        /// <param name="defaultPort">The port used when <paramref name="text"/> names none.</param>
        /// <param name="netAddress">The address read.</param>
        /// <param name="isPortForced">True to use <paramref name="defaultPort"/> even when <paramref name="text"/> names a port.</param>
        /// <returns>True when <paramref name="text"/> was an address. Host names are not looked up.</returns>
        internal static bool TryParse(string text, ushort defaultPort, out NetAddress netAddress, bool isPortForced)
        {
            netAddress = default;

            if (string.IsNullOrWhiteSpace(text))
            {
                netAddress = NetAddress.AnyIp(defaultPort);

                return true;
            }

            text = text.Trim();

            if (!TrySplit(text, out string hostText, out string portText))
                return false;

            ushort port = defaultPort;

            if (portText is not null)
            {
                if (!ushort.TryParse(portText, out ushort parsedPort))
                    return false;

                if (!isPortForced)
                    port = parsedPort;
            }

            // NetAddress.LocalHost is the IPv6 loopback, which an IPv4 client cannot reach, so localhost is read as 127.0.0.1.
            if (string.Equals(hostText, LocalhostText, StringComparison.OrdinalIgnoreCase))
            {
                netAddress = NetAddress.From(IPAddress.Loopback, port);

                return true;
            }

            if (!IPAddress.TryParse(hostText, out IPAddress ipAddress))
                return false;

            switch (ipAddress.AddressFamily)
            {
                case AddressFamily.InterNetwork:
                    netAddress = NetAddress.From(ipAddress, port);

                    return true;
                // A scope, as in fe80::1%3, has no place in Steam's address, so a link-local address that needs one is refused.
                case AddressFamily.InterNetworkV6 when ipAddress.ScopeId == 0:
                    netAddress = CreateIPv6Address(ipAddress, port);

                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Splits an address into its host and port text; the port is null when none is named.
        /// </summary>
        internal static bool TrySplit(string text, out string hostText, out string portText)
        {
            hostText = text;
            portText = null;

            // An IPv6 address carries colons of its own, so its port is written after brackets: [2001:db8::7]:27015.
            if (text[0] == '[')
            {
                int closeIndex = text.IndexOf(']');

                if (closeIndex < 0)
                    return false;

                hostText = text.Substring(1, closeIndex - 1);

                if (closeIndex + 1 < text.Length)
                {
                    if (text[closeIndex + 1] != ':')
                        return false;

                    portText = text.Substring(closeIndex + 2);
                }

                return true;
            }

            int separatorIndex = text.IndexOf(':');

            // One colon separates an IPv4 address or localhost from its port; more than one is a bare IPv6 address.
            if (separatorIndex >= 0 && separatorIndex == text.LastIndexOf(':'))
            {
                hostText = text.Substring(0, separatorIndex);
                portText = text.Substring(separatorIndex + 1);
            }

            return true;
        }

        /// <summary>
        /// Builds Steam's form of an IPv6 address.
        /// </summary>
        /// <remarks>
        /// Facepunch 2.5.2's <see cref="NetAddress.From(IPAddress, ushort)"/> throws for IPv6, so the address is written in Steam's own layout,
        /// the one <see cref="NetAddress"/> declares: the 16 address bytes in network order, then the port in the machine's order, which is
        /// little endian on every platform Steam ships for.
        /// </remarks>
        private static NetAddress CreateIPv6Address(IPAddress ipAddress, ushort port)
        {
            Span<byte> addressBytes = stackalloc byte[NetAddressBytes];
            ipAddress.TryWriteBytes(addressBytes, out int _);
            BinaryPrimitives.WriteUInt16LittleEndian(addressBytes.Slice(IPv6AddressBytes), port);

            return MemoryMarshal.Read<NetAddress>(addressBytes);
        }
    }
}
