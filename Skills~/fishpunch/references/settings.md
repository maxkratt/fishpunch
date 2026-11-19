# FishPunch settings

## FishPunchTransport (`FishNet.Transporting.FishPunch`)

Each serialized field has a script property of the same name without the underscore, except `_port` and `_maximumClients`, which are read and set through FishNet's `GetPort`/`SetPort` and `GetMaximumClients`/`SetMaximumClients`. Addressing, the remote fields, the port and the bind address apply at the next start. Zero in a send setting or timeout leaves Steam's value alone. Timeouts and send settings are process wide, since Facepunch has no per-connection options.

| Serialized field | Default | Meaning |
| --- | --- | --- |
| `_addressing` | `FishPunchAddressing.SteamId` | `SteamId`, `IpAddress` or `FakeIp` |
| `_remoteSteamId` | `0` (`UnsetSteamId`, join own server) | The SteamID64 a client dials under Steam ID addressing. Ignored while this peer runs a server |
| `_remoteAddress` | empty (join own server) | `ip`, `ip:port`, `[ipv6]:port` or `localhost`, for IP Address and Fake IP. Without a port, `_port` is used. Host names are not looked up |
| `_port` | `27015` (`DefaultPort`) | Steam's virtual port under Steam ID, or the UDP port an IP Address server listens on. Server and clients must agree. Fake IP ignores it |
| `_bindAddress` | empty (every interface) | The local IPv4 or IPv6 address, or `localhost`, an IP Address server listens on |
| `_maximumClients` | `250` (1 to 4095) | A full server refuses at accept. A host's own client takes one place |
| `_connectingTimeoutSeconds` | `10` | How long a link may spend connecting before Steam gives up |
| `_idleTimeoutSeconds` | `15` | How long a peer waits without hearing from the other side. Also FishNet's `GetTimeout` |
| `_sendRateMinimumBytesPerSecond` | `262144` (256 KiB/s) | A Steam ID server sends each client at this rate |
| `_sendRateMaximumBytesPerSecond` | `4194304` (4 MiB/s) | The rate Steam never sends faster than |
| `_sendBufferBytes` | `2097152` (2 MiB) | What Steam may hold queued per connection. FishPunch holds back reliable messages that would overflow it |
| `_perConnectionReceive` | `false` | Servers receive each client through its own call. Recommended for IL2CPP servers |
| `_shareSteamIds` | `false` | The server tells every client every other client's SteamID, read from `SharedSteamIds`. Off registers and sends nothing. Set it the same on every peer |

Code-only members: `ConnectingClientFilter` (`bool (ulong steamId)`, null admits anyone while there is room), `FakeAddress` and `OnFakeAddressChanged`, `TryGetSteamId(clientId, out ulong)`, `TryGetConnectionId(steamId, out int)`, `TryGetLinkStatus(clientId, out SteamLinkStatus)`, `TryGetServerLinkStatus(out SteamLinkStatus)`, `SetNetworkConditions(latencyMilliseconds, packetLoss)` with `SimulatedLatencyMilliseconds` and `SimulatedPacketLoss`, `RefusedReliableSendCount`, `RefusedUnreliableSendCount`, the static `IsFacepunchInstalled` and `GetSteamStatus()`, and the constants `HeaderBytes` (1), `ReliableMtu` (16383), `UnreliableMtu` (1199), `UnsetSteamId` (0) and `UnsetSendSetting` (0).

## SteamTicketAuthenticator (`FishPunch.Steam`)

| Serialized field | Default | Meaning |
| --- | --- | --- |
| `_authenticationTimeoutSeconds` | `15` (at least 1) | How long a connecting client has to send its ticket and get Steam's verdict |

`SessionCount` is the number of open auth sessions. Broadcasts: `SteamAuthTicketBroadcast` (client to server) and `SteamAuthRevokedBroadcast` (server to a kicked client, with Steam's reason).

## SharedSteamIds (`transport.SharedSteamIds`)

Filled while `ShareSteamIds` is on, empty while off. `SteamIds` (client id to SteamID), `TryGetSteamId`, `TryGetClientId`, `TryGetConnection` and `SteamIdChanged` (`int clientId, ulong steamId`, `0` when the client left). It travels as `SteamIdBroadcast`.

## Launch arguments

FishPunch reads none. Steam's own `+connect_lobby <id>` names a lobby, not a host, so the game reads it, as the Lobbies sample's `LobbiesPanel.TryGetLaunchLobby` does.
