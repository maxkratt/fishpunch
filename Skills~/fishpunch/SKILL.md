---
name: fishpunch
description: Covers FishPunch, the FishNet transport for Steam Networking Sockets built on Facepunch.Steamworks. Explains the FishPunchTransport component, addressing (Steam ID through Valve's relay, IP Address dialled directly over IPv4 or IPv6, Fake IP for game servers), RemoteSteamId and RemoteAddress, the FISHPUNCH_FACEPUNCH define and importing Facepunch.Steamworks, who initializes, pumps and shuts down Steam (SteamClient or SteamServer), finding the host through a Steam lobby (CreateLobbyAsync, Lobby.SetGameServer, GetGameServer, OnGameLobbyJoinRequested, +connect_lobby), dedicated servers listed in Steam's server browser with a fake address, SteamTicketAuthenticator, ShareSteamIds and SharedSteamIds, ConnectingClientFilter, TryGetSteamId and TryGetConnectionId, Per Connection Receive for IL2CPP servers, send rate and send buffer settings, TryGetLinkStatus and SteamLinkStatus, SetNetworkConditions, the samples, and testing on App ID 480. Load it when a FishNet project uses Facepunch.Steamworks or FishPunch, when code touches any of these names, when a Steam client cannot connect, or when someone asks how to join a friend, invite through Steam or run a Steam dedicated server with FishNet.
---

# FishNet over Steam with FishPunch

FishNet's own model (NetworkManager, ServerManager, ClientManager, authenticators, broadcasts, RPCs) is FishNet's. This skill covers what is specific to Steam through FishPunch and Facepunch.Steamworks.

Confirm any API against the package source (`Packages/com.maxkratt.fishpunch/`, or `Library/PackageCache/` when installed by git URL) before using it.

## Setup

- FishNet 4.7 or later, and Facepunch.Steamworks 2.5.2 or later. FishPunch does not ship Facepunch in its runtime. A project without it imports it from the package's **Facepunch.Steamworks** sample: the **Import** button on the transport's inspector, or **Tools > FishPunch > Import Facepunch.Steamworks**.
- The Steam code lives in the `FishPunch.Steam` assembly, which compiles only under `FISHPUNCH_FACEPUNCH`. The editor sets that define for the Standalone and Dedicated Server targets when it finds Facepunch, and removes it when Facepunch is gone. Without it the component still loads, and a start logs an error.
- Steamworks.NET cannot share a project with Facepunch: both declare the `Steamworks` namespace. FishPunch turns its Steam code off and says so in the inspector when it finds both.
- Add **FishNet > Transport > FishPunch** (`FishPunchTransport`, namespace `FishNet.Transporting.FishPunch`) beside the NetworkManager and assign it to the TransportManager.
- The transport never initializes, pumps or shuts down Steam. The game does: `SteamClient.Init(appId, false)` before the first start and `SteamClient.RunCallbacks()` every frame, or `SteamServer.Init(appId, init, false)`, `SteamServer.LogOnAnonymous()` and `SteamServer.RunCallbacks()` on a dedicated server. Facepunch does not read `steam_appid.txt` for the App ID, so pass it. The Shared sample's `SteamBootstrap` does all of this.
- Call `SteamNetworkingUtils.InitRelayNetworkAccess()` right after init. A process's first Steam ID connection otherwise waits several seconds, sometimes over ten, for relay access and a route.
- Shut Steam down only at quit: stop FishNet's server and client first, then `SteamClient.Shutdown()` or `SteamServer.Shutdown()`. Keep Steam up across scene loads and leaves. With domain reload off, adopt a running Steam (`SteamClient.IsValid`) instead of initializing again.
- For testing, App ID 480 (Spacewar), passed to the init call. `steam_appid.txt` is not needed; keep it out of shipped builds, since Steam skips `RestartAppIfNecessary` while it sits beside the executable.

## Pick a shape

| Shape | `Addressing` | Steam the game initializes | The client sets |
| --- | --- | --- | --- |
| Player hosts, friends join | `SteamId` (default) | `SteamClient` | `RemoteSteamId` = the host's SteamID64 |
| Dedicated server, IP hidden behind Valve's relay | `FakeIp` | `SteamServer` on the server | `RemoteAddress` = the server's `FakeAddress` |
| Dedicated server on a public port, or two processes on one Steam account | `IpAddress` | `SteamServer`, or `SteamClient` for local tests | `RemoteAddress` = `"ip:port"` or `"[ipv6]:port"` |

- There is no game server toggle: the transport uses whichever Steam is up, and the client's wins when both are. A process wanting both must `SteamClient.Init` first; the other order throws `VersionMismatch`.
- A host starts the server, then the client: `ServerManager.StartConnection()`, then `ClientManager.StartConnection()`. Its client joins in process whatever the remote fields hold.
- A pure client sets `RemoteSteamId` or `RemoteAddress`, or FishNet's `SetClientAddress` (which sets the Steam ID under Steam ID addressing, and the address otherwise), then calls `ClientManager.StartConnection()`.
- A Fake IP server's address comes from Steam after start, sometimes seconds later on a game server still logging on. Read `FakeAddress` or listen to `OnFakeAddressChanged`, and advertise it through a lobby or the server browser's game tags. It is new every start.
- Steam ID between two machines needs two Steam accounts. One account across two processes needs IP Address.
- Steam ID links are not relay only: Facepunch exposes no setting for it, so players may connect directly and learn each other's IP addresses. Use Fake IP behind a game server where that matters.
- A game server logs on anonymously only, so its SteamID changes each run. Never store it.

## Find the host through a lobby

FishPunch ships no lobby code; the lobby only tells a joiner which SteamID to dial.

1. The host starts its server and waits until it is started, then starts its own client, then calls `SteamMatchmaking.CreateLobbyAsync(maxMembers)`. It sets the lobby type (`SetFriendsOnly`, `SetPublic`), since Facepunch creates every lobby invisible, and calls `lobby.SetGameServer(SteamClient.SteamId)`. Doing it in this order means nobody dials a server that is not listening.
2. A joiner enters the lobby: from an invite or the friends list while the game runs (`SteamFriends.OnGameLobbyJoinRequested`, then `lobby.Join()`), or from `+connect_lobby <id>` when Steam launched the game to accept an invite. Read that from `Environment.GetCommandLineArgs()`; it is Steam's flag, not FishPunch's.
3. Once entered, the joiner skips the rest when `lobby.Owner.IsMe`, then reads `lobby.GetGameServer(ref ip, ref port, ref serverSteamId)`. If none is set, it waits for `SteamMatchmaking.OnLobbyGameCreated`. A game server that is no longer the owner means the host left. Otherwise it sets `RemoteSteamId` and starts the client.
4. On leaving, call `lobby.Leave()` and stop the client. Leave the lobby too when the client stops, since the server went with the host. Unsubscribe Facepunch's static events in `OnDestroy`.

The Lobbies sample (`LobbiesPanel`) shows the whole flow. The Lobby Browser sample searches with `SteamMatchmaking.LobbyList` and estimates ping from a published `NetPingLocation` through `SteamNetworkingUtils.EstimatePingTo`.

## Dedicated server in Steam's server browser

Give `SteamServerInit` a mod directory and a `VersionString` of four numbers such as `1.0.0.0`: Steam leaves a server with a shorter version, such as Unity's `1.0`, out of its internet list without an error. Set `SteamServer.ServerName`, `MapName`, `MaxPlayers`, `GameTags` and `AdvertiseServer = true`, and put the fake address in the game tags. Clients list servers with `ServerList.Internet` (filtered by game tag) or `ServerList.LocalNetwork`, read the address from the tags, set `RemoteAddress` and start. The Dedicated Server sample does both sides.

## Identity and admission

- On the server, `GetConnectionAddress(clientId)` is the client's SteamID64 as Steam authenticated it, and `TryGetSteamId(clientId, out ulong steamId)` returns it as a number. `TryGetConnectionId(steamId, out int clientId)` looks the other way. The host's own client reports the host's SteamID. Never let a client report its own SteamID.
- `SteamTicketAuthenticator` (a FishNet `Authenticator`, in `FishPunch.Steam`) admits a client only once Steam validates its auth session ticket against the link's SteamID and the account owns the game. Put it beside the NetworkManager on every peer; the ServerManager picks it up from the same GameObject. A client with no verdict within `AuthenticationTimeoutSeconds` (15 s) is refused, the host's own client is approved at once, and a verdict withdrawn later (a VAC ban, a Family Sharing owner starting to play) sends `SteamAuthRevokedBroadcast` and kicks the client. Under Multipass, a client of any other transport is refused. Clients need `SteamClient`.
- The transport's `ShareSteamIds` (Share Steam IDs With Clients, off by default, set the same on every peer) tells every client every other client's SteamID once FishNet authenticates it; off sends nothing. Read `transport.SharedSteamIds`: `TryGetSteamId(connection or clientId, out ulong)`, `TryGetClientId`, `TryGetConnection`, `SteamIds`, and subscribe to `SteamIdChanged` (`int clientId, ulong steamId`; `0` when the client left, raised for every removal, including when a peer stops). The IDs arrive after the client joins.
- `ConnectingClientFilter`, a `bool (ulong steamId)`, refuses a client before FishNet hears of it. One that throws refuses. The host's own client is never asked. A full server (Maximum Clients) refuses at the same point, and the host's own client takes one place.

## Behaviour worth knowing

- **IL2CPP servers:** turn on Per Connection Receive. Facepunch's socket-wide receive allocates per message under IL2CPP; receiving each client through its own call avoids it.
- **Steam ID servers send at the minimum send rate** (256 KiB/s by default), so large messages crawl there. Raise Send Rate Minimum Bytes Per Second within the host's upload across all clients.
- Every send setting and timeout is process wide, applied at each start, and affects any other Steam connection in the process. Zero leaves Steam's own value.
- MTUs are 16 KiB less one byte (reliable) and 1199 bytes (unreliable). Each message carries its channel in a one byte header. FishNet splits anything larger itself.
- FishPunch holds back reliable messages that would overflow Steam's send buffer and releases them as it drains. `RefusedReliableSendCount` above zero means a link closed because Steam refused a reliable message: raise Send Buffer Bytes.
- `TryGetLinkStatus(clientId, out SteamLinkStatus)` on the server, and `TryGetServerLinkStatus` on a client, read Steam's ping, quality, rates and queued bytes. Each read allocates inside Facepunch, so read a few times a second.
- `SetNetworkConditions(latencyMilliseconds, packetLoss)` simulates latency and loss only, process wide; the host's own client is unaffected.
- Call Facepunch only while `SteamClient.IsValid` or `SteamServer.IsValid`: some calls crash the process after shutdown.
- Inside the `FishNet.*` namespaces, a bare `Object` or `Component` resolves to FishNet's namespaces. Write `UnityEngine.Object` and `UnityEngine.Component`.

## Samples

Shared (`SteamBootstrap`, the uGUI panel pieces, avatars, a player mover and name tags; every other sample needs it), Quick Start, Lobbies, Lobby Browser, Dedicated Server, Voice Chat (Steam voice as unreliable RPCs that the server relays), Ban List (kick, ban and a blacklist file through `ConnectingClientFilter`), and Quick Match (lobby matchmaking at widening distances that starts the match in a second scene). Each has a README with a two-account test.

Every field and default: [references/settings.md](references/settings.md).
