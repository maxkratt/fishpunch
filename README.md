# FishPunch

A Steam Networking Sockets transport for [FishNet](https://github.com/FirstGearGames/FishNet), built on [Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks). Players host and join each other by SteamID through Valve's relay, dedicated servers run as Steam game servers behind a Fake IP, and two processes can also dial each other by IPv4 or IPv6 address.

## Requirements

- Unity 2022.3 or later, building for Windows, Linux or macOS.
- FishNet 4.7 or later.
- Facepunch.Steamworks 2.5.2 or later. If your project does not have it, FishPunch imports it for you (see below).
- Steam running and logged in. App ID 480 (Spacewar) works for testing: put `steam_appid.txt` holding `480` in the project folder, and beside the executable in a build.

## Install

1. Import FishNet.
2. In the Package Manager, **+ > Install package from git URL**, add:
   ```
   https://github.com/maxkratt/fishpunch.git
   ```
3. Add **FishNet > Transport > FishPunch** to your NetworkManager's GameObject and assign it to the TransportManager.

### Facepunch.Steamworks

FishPunch does not ship Facepunch.Steamworks in its runtime, so a project that already has a copy keeps it.

- **Already have it?** Nothing to do. FishPunch finds any loaded copy and turns its Steam code on.
- **Don't have it?** Press **Import Facepunch.Steamworks 2.5.2** on the FishPunch Transport inspector, or use **Tools > FishPunch > Import Facepunch.Steamworks**. It imports the package's sample into `Assets/Samples/FishPunch/`. To install it yourself instead, the inspector links to [Facepunch.Steamworks' releases](https://github.com/Facepunch/Facepunch.Steamworks/releases).

FishPunch's Steam code lives in its own assembly, `FishPunch.Steam`, which compiles only when the `FISHPUNCH_FACEPUNCH` define is set. The editor adds that define for the Standalone and Dedicated Server targets when it finds Facepunch.Steamworks, and removes it when Facepunch is gone. Without it the transport component still loads, so your scenes keep it, and starting logs an error.

Steamworks.NET cannot share a project with Facepunch.Steamworks, since both declare the `Steamworks` namespace. FishPunch turns its Steam code off and says so in the inspector when it finds both.

## Steam

The transport never initializes, pumps or shuts down Steam. Your game does: `SteamClient.Init(appId, false)` before the first start and `SteamClient.RunCallbacks()` every frame, or `SteamServer.Init(...)` on a dedicated server. The Shared sample's `SteamBootstrap` does all of this and can serve as a starting point.

| Shape | Addressing | Steam the game initializes | The client sets |
| --- | --- | --- | --- |
| Player hosts, friends join | Steam ID (default) | `SteamClient` | **Remote Steam ID** |
| Dedicated server behind Valve's relay | Fake IP | `SteamServer` on the server | **Remote Address**, the server's fake address |
| Public port, or two processes on one account | IP Address | `SteamServer`, or `SteamClient` for local tests | **Remote Address**, `ip:port` or `[ipv6]:port` |

A dedicated server runs on `SteamServer.Init(appId, init, false)`, `SteamServer.LogOnAnonymous()` and `SteamServer.RunCallbacks()` every frame, with no Steam client on the machine. A client always uses the user's Steam. A process that wants both must call `SteamClient.Init` first, since the other order throws `VersionMismatch`. Steam ID addressing between two machines needs two Steam accounts; one account across two processes needs IP Address.

### What Facepunch.Steamworks 2.5.2 does not expose

| Feature | What FishPunch does instead |
| --- | --- |
| Relay-only Steam ID links | Not available. Steam ID links follow each player's Steam setting for direct connections, so **a player may learn another player's IP address**. Use Fake IP behind a game server where that matters. |
| Game server login token | Not available. A game server logs on anonymously only, so its SteamID changes each run. Advertise it through the server browser or a fake address, never a stored SteamID. |
| Choosing the Steam interface | There is no toggle. The transport uses whichever Steam the game initialized: `SteamClient`, or `SteamServer` on a dedicated server. With both up, the client's wins. |
| Per-connection options | Timeouts, send rates and the send buffer are process wide, applied at each start, and also affect any other Steam connection in the process. |
| Message flags on receive | Each message carries its channel in one header byte, so each MTU is one byte under Steam's. |
| Zero-copy send | Each send copies the payload and header, into a reused buffer when unreliable and a pooled array when reliable. No garbage either way. |
| Simulated jitter, reordering and duplication | Only latency and loss are simulated, through `SetNetworkConditions`. |
| Steam's estimated send rate in the link status | Left out. `SteamLinkStatus` has the other fields. |
| Telling the friends list a player is speaking | Not available (see the Voice Chat sample). |

### Shutting Steam down

Shut Steam down only when the game quits: stop FishNet's server and client first, so their closes reach the other side while Steam can still send them, and then call `SteamClient.Shutdown()` or `SteamServer.Shutdown()`. Otherwise the other peer waits out its idle timeout. Keep Steam up across scene loads and leaves. Call Facepunch only while `SteamClient.IsValid` or `SteamServer.IsValid`: some of its calls crash the process once Steam is down. FishPunch makes no Steam call once Steam is down.

## Connecting

Pick **Addressing** on the transport:

| Addressing | Server | Client sets |
| --- | --- | --- |
| **Steam ID** | Listens on Valve's relay, on the virtual port **Port**. No port forwarding. | **Remote Steam ID**, the host's SteamID64. |
| **IP Address** | Listens on **Bind Address** and **Port**. Empty listens on every IPv4 and IPv6 interface, `localhost` on 127.0.0.1. | **Remote Address**, such as `203.0.113.7:27015` or `[2001:db8::7]:27015`. A missing port uses **Port**. |
| **Fake IP** | Asks Steam for a fake address and listens behind Valve's relay, so its real IP stays hidden. **Port** is ignored. | **Remote Address**, the fake address Steam granted the server, such as `169.254.12.34:27015`. |

FishNet's `SetClientAddress` sets the Remote Steam ID when Addressing is Steam ID, and the Remote Address otherwise. A host that starts its server and then its client joins in process, without Steam carrying its traffic.

A Fake IP server's address arrives from Steam after it starts, sometimes seconds later on a game server still logging on. Read it from `FakeAddress`, or listen for `OnFakeAddressChanged`, and advertise it to clients through a lobby or the server browser. The inspector shows it beside the SteamID while it is held. It clears when the server stops.

On the server, `GetConnectionAddress(clientId)` returns the client's SteamID64 as Steam authenticated it, and `TryGetSteamId(clientId, out ulong steamId)` returns it as a number. The host's own client reports the host's SteamID.

On the server, `TryGetConnectionId(steamId, out int clientId)` finds the client playing as a SteamID.

A process's first Steam ID connection takes several seconds, sometimes over ten, while Steam reaches its relay network and finds a route; later ones take about a second. FishPunch starts relay access when the transport starts. Call `SteamNetworkingUtils.InitRelayNetworkAccess()` right after `SteamClient.Init` to have it ready before the player joins.

### Packet sizes

The reliable channel's MTU is 16 KiB less one byte, and the unreliable one's 1199 bytes. FishNet splits anything larger itself. FishNet sizes each connection's send bundles by the MTU, so a larger one would cost memory for every client.

## Running a server

### Who may join

`ConnectingClientFilter` is asked about every client before FishNet hears of it, with the SteamID Steam authenticated:

```csharp
transport.ConnectingClientFilter = steamId => !bannedSteamIds.Contains(steamId);
```

A refused client's start ends stopped. The host's own client is never asked, and a filter that throws refuses the client. A full server refuses at the same point.

### Send tuning

| Setting | Default | What it does |
| --- | --- | --- |
| **Send Rate Minimum Bytes Per Second** | 256 KiB/s | The rate Steam never sends slower than. A Steam ID server sends at this rate, so Steam's own 128 KiB/s makes large messages crawl. |
| **Send Rate Maximum Bytes Per Second** | 4 MiB/s | The rate Steam never sends faster than. |
| **Send Buffer Bytes** | 2 MiB | What Steam may hold queued per connection. FishPunch holds back reliable messages that would overflow it and releases them as it drains. |
| **Per Connection Receive** | Off | Receives each client through its own call. Facepunch's socket-wide receive allocates per message under IL2CPP, and this does not. |

Zero leaves Steam's own value. Steam keeps these for the whole process, so they also apply to any other Steam connection the game makes. `RefusedReliableSendCount` above zero means a link closed because Steam refused a reliable message: raise the send buffer.

### Link status

`TryGetLinkStatus(clientId, out SteamLinkStatus)` on the server, and `TryGetServerLinkStatus(out SteamLinkStatus)` on a client, read Steam's ping, quality each way, rates, and the bytes Steam and FishPunch hold queued. Each read allocates inside Facepunch, so read a few times a second. FishNet's `GetPacketLoss` on a client reads it twice a second; on the server it is 0, since one figure cannot stand for every client.

### Simulated lag and loss

`SetNetworkConditions(latencyMilliseconds, packetLoss)` has Steam delay and drop what this process sends. It affects every peer in the process, but never the host's own client, which does not cross Steam. FishNet's own latency simulator can run on top.

## Identity

FishPunch's links already carry the SteamID Steam authenticated. Two optional features build on it: the `SteamTicketAuthenticator` component, and the transport's **Share Steam IDs With Clients** checkbox. Set either the same on every peer.

### Steam ticket authentication

`SteamTicketAuthenticator`, in `FishPunch.Steam`, is a FishNet `Authenticator` that admits a client only once Steam confirms its auth session ticket belongs to the SteamID its link was authenticated as, and that the account owns the game. Add it beside the `NetworkManager` on every peer, or with the **Add** button under Identity on the transport's inspector. The ServerManager picks it up from the same GameObject, or assign it as the ServerManager's Authenticator.

- The client asks Steam for a ticket once its link is up, bound to the server's identity so it cannot be replayed elsewhere, and sends it only once Steam has it ready.
- The server begins an auth session bound to the link's SteamID and approves the client when Steam answers OK. A client that sends no ticket, or that Steam does not answer for, within **Authentication Timeout Seconds** (15 s) is refused.
- The host's own client is approved at once.
- If Steam later withdraws its approval, for example after a VAC ban or when a Family Sharing owner starts playing, the server sends `SteamAuthRevokedBroadcast` with Steam's reason and kicks the client.
- Sessions end when a client leaves and when the server stops. A destroyed authenticator unsubscribes from Steam, so a rejoin never meets a stale one.
- A player who joins again before the server sees their old link drop, such as after a crash, takes over: the old connection's session is ended and that connection is kicked, since Steam allows one session per SteamID.
- Under Multipass, a client of any other transport has no SteamID and is refused.

The server opens sessions on `SteamUser` when `SteamClient` is up, otherwise on `SteamServer`. Clients need `SteamClient`.

### Sharing Steam IDs

Turn on **Share Steam IDs With Clients** on the transport, on the server and every client, and it tells every client the SteamID of every other client once FishNet authenticates it. Off, it registers and sends nothing, and the server still reads each client's SteamID from `transport.TryGetSteamId`. The IDs are read from `SharedSteamIds`:

```csharp
SharedSteamIds sharing = transport.SharedSteamIds;

if (sharing.TryGetSteamId(connection, out ulong steamId))
    nameLabel.text = new Friend(steamId).Name;

sharing.SteamIdChanged += (clientId, steamId) => { /* steamId is 0 when the client left */ };
```

`TryGetClientId(steamId, out int clientId)` and `TryGetConnection(steamId, out NetworkConnection)` look the other way. Only the server's records count: a client learns them from the server, and the host's own client shares the server's.

## Samples

Import them from the Package Manager: select FishPunch, open **Samples**, and press **Import**. Each has a README with a two-account test.

| Sample | What it shows |
| --- | --- |
| **Shared** | `SteamBootstrap`, which starts Steam for a scene, plus the helpers the other samples share. Import it beside any of them. |
| **Quick Start** | Host or join by SteamID and walk a capsule around, with Steam names over each player and ticket authentication. |
| **Lobbies** | Create, join and leave Steam lobbies, invite friends, read lobby data, and join from Steam's `+connect_lobby <id>`. |
| **Lobby Browser** | Host public lobbies and browse them by distance, with an estimated ping for each lobby. |
| **Dedicated Server** | A headless Steam game server reached by fake IP and listed in Steam's server browser, and a scene that lists and joins it. |
| **Voice Chat** | Push to talk over Steam voice, relayed by the server as unreliable RPCs. |
| **Ban List** | Kick, ban or blacklist a player by SteamID, refused through `ConnectingClientFilter` before FishNet hears of them, and tell a kicked player why. |
| **Quick Match** | One Find Match button that searches open lobbies at widening distances, or creates one and waits, then starts the match in a game scene. |

The sample scenes' materials are made for URP.

## Agent skill

`Skills~/fishpunch` is a skill for AI coding agents that covers setup, addressing, lobbies, dedicated servers, identity and every setting. Copy the folder into your agent's skills folder.

## Tests

The edit mode tests (`FishPunch.Tests.Editor`) run in the Test Runner when the package is listed under `testables` in `Packages/manifest.json`:

```json
"testables": ["com.maxkratt.fishpunch"]
```

The play mode tests (`FishPunch.Tests.Runtime`) also need `FISHPUNCH_FACEPUNCH` and the Steam client running. They start Steam as Spacewar (480) if nothing else has, never shut it down, and drive bare transports rather than NetworkManagers, since FishNet keeps one NetworkManager per process. Every peer runs on your one account, so remote clients join by IP address on the loopback. They are skipped when Steam is not running. `FishPunchIdentityTests` runs one real NetworkManager as a host, so it covers the authenticator and sharing for the host's own client only; a remote client's ticket needs a second account, such as a Quick Start build run on two accounts.

## Licence

MIT, see [LICENSE](LICENSE). Facepunch.Steamworks is MIT, see the sample's licence. Steam's native libraries are Valve's, distributed under the Steamworks SDK terms.
