using System;
using Steamworks;
using SteamConnection = Steamworks.Data.Connection;

namespace FishNet.Transporting.FishPunch
{
    /// <summary>
    /// A receive-only wrapper around one accepted client's connection, used while Per-Connection Receive is on.
    /// </summary>
    /// <remarks>
    /// <c>SocketManager.Receive</c> marshals every message's struct, which allocates per message under IL2CPP; <c>ConnectionManager.Receive</c>
    /// reads it by pointer. The connection stays owned by the server socket, so a wrapper is never closed.
    /// </remarks>
    internal sealed class SteamServerLink : ConnectionManager
    {
        private readonly SteamServerSocket _serverSocket;

        public SteamServerLink(SteamServerSocket serverSocket, SteamConnection steamConnection)
        {
            _serverSocket = serverSocket;
            Connection = steamConnection;
        }

        public override void OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel) => _serverSocket.OnClientMessage(Connection, data, size);
    }
}
