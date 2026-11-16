# Changelog

## FishPunch 0.1.0
Filtering, send tuning, link status and per-connection receive.
- `ConnectingClientFilter` lets the server refuse a client by SteamID before FishNet hears of it.
- Send rate floor and ceiling and the send buffer are settings on the component, with zero leaving Steam's value. The send queue budgets against the configured buffer.
- Per-Connection Receive reads each client through its own `ConnectionManager`, avoiding Facepunch's per-message allocation under IL2CPP.
- `TryGetLinkStatus` and `TryGetServerLinkStatus` return a `SteamLinkStatus`. `GetPacketLoss` on a client reads it twice a second.
- `RefusedReliableSendCount` and `RefusedUnreliableSendCount` count what Steam refused.
- `SetNetworkConditions` simulates latency and loss through Steam.
- `ApplyCommandLineArguments` reads `-addressing`, `-port`, `-bind`, `-address` and `-steamid`.
- Play mode tests for an 8 MiB world state sent in one frame, the admission filter, link status, and Per-Connection Receive in the channel and two-client cases. Edit mode tests for launch arguments and the settings.

Fake IP and naming.
- Fake IP servers: the server asks Steam for one fake port and listens behind the relay. A grant that arrives late, as on a game server still logging on, is still applied, and an unanswered request is read back after five seconds.
- `FishPunchTransport.FakeAddress` and `OnFakeAddressChanged` give the game the address to advertise. The inspector shows it.
- Renamed Server SteamID and Server Address to Remote Steam ID and Remote Address (`RemoteSteamId`, `RemoteAddress`).
- The inspector spells acronyms in capitals: Steam ID, IP Address, Fake IP.

Hosting and joining by SteamID or IP address.
- Server and client sockets over Steam Networking Sockets. Steam's status changes are queued off its callbacks, and the messages each pass receives are handed to FishNet only after the receive, so a handler can kick safely.
- One header byte carries the channel. Reliable and unreliable messages travel on separate Steam lanes, so a backed-up reliable stream does not delay unreliable state.
- Reliable sends are queued and released within an estimate of Steam's send buffer each outgoing pass. A refused reliable send closes the link, since the peers can no longer agree.
- The reliable MTU is 16 KiB less the header and the unreliable one 1199 bytes. FishNet splits anything larger.
- A host's own client joins its server in process. Stopping the server stops it too, and kicking it delivers what was sent to it first, as a remote kick lingers.
- Every kick lingers, so a final message such as a kick reason arrives before the link closes.
- Connection ids are reused only after five minutes, so FishNet never mistakes a new client for one it is still tearing down.
- IP Address servers listen on IPv4, IPv6 or both. Clients dial `host:port`, `[v6]:port`, or a bare host on the transport's port.
- `FishPunchTransport.TryGetSteamId` reads a client's SteamID on the server.
- Play mode tests on a running Steam: host loopback, kicks, rejoining, two clients, both address families, messages at the MTU, and channel order both ways.

Package skeleton.
- `FishPunchTransport`, a FishNet transport component with addressing (Steam ID, IP Address, Fake IP), server SteamID or address, port, bind address, maximum clients and timeouts. Its Steam work lives in the `FishPunch.Steam` assembly.
- Facepunch.Steamworks 2.5.2 and Steam's native libraries ship as a package sample instead of in the runtime.
- The editor finds any copy of Facepunch.Steamworks and sets `FISHPUNCH_FACEPUNCH` for the Standalone and Dedicated Server targets, warning about an older copy or Steamworks.NET in the same project.
- The inspector imports the sample with one button when Facepunch.Steamworks is missing, and shows Steam's status and the SteamID with a Copy button. `Tools > FishPunch` has the import and a detection refresh.
- Edit mode tests for the detection and the transport's settings.
