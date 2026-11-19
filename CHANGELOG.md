# Changelog

## FishPunch 0.1.0
More samples.
- Ban List: the host kicks, bans until restart, or blacklists a player to a file it can edit, refused through `ConnectingClientFilter`, and a kicked player is told why.
- Quick Match: one Find Match button that searches open lobbies at widening distances or creates an invisible lobby and waits, merges two lone waiting players, then loads a game scene where the chosen host serves and only lobby members get in.
- `SampleListRow` in the Shared sample can hold more than one button, such as Kick, Ban and Blacklist.

Documentation and agent skill.
- The README covers which Steam to initialize for each shape, what Facepunch.Steamworks 2.5.2 does not expose and what FishPunch does instead, and shutting Steam down.
- `Skills~/fishpunch`, a skill for AI coding agents, with every setting in `references/settings.md`.

Lobby Browser, Dedicated Server and Voice Chat samples.
- Samples: Lobby Browser (public lobbies with a distance filter and estimated ping), Dedicated Server (a Steam game server on Fake IP or its real IP, listed in Steam's server browser with its address shown and copyable, and a browser that joins either kind), and Voice Chat (push to talk over Steam voice).
- `PlayerNameTag.IsSpeaking` in the Shared sample shows that a player is talking.
- Every sample panel is a uGUI canvas in its scene, in one Steam-styled theme: the Shared sample's nine-sliced sprites (panel, fields, green and blue buttons, tabs, lists), and `SampleCanvas`, `SampleTabs`, `SampleList` and `SampleListRow`, which the panels bind to. `PlayerNameTag` is uGUI too, with a speaking icon over a talking player's name.
- The Lobby Browser centres the lobby line while hosting.

Inspector and Quick Start / Lobbies samples.
- The inspector has a status box tinted by state, shows how clients reach a running server with a Copy button, groups the settings under Connection, Session and a collapsed Advanced section with units, and adds or removes the ticket authenticator with one button. With Share Steam IDs With Clients off nothing extra is sent; the server still reads SteamIDs from `TryGetSteamId`.
- Samples: Shared (Steam bootstrap and helpers), Quick Start (host or join by SteamID and move a capsule), and Lobbies (Steam lobbies, invites, lobby data, and joining from `+connect_lobby`).

Ticket authentication and Steam ID sharing.
- `SteamTicketAuthenticator`, a FishNet `Authenticator` that approves a client once Steam validates its auth session ticket against the SteamID of its link. The host's own client is approved at once. Tickets are bound to the server's identity and sent only once Steam has them ready, sessions end on leave and server stop, a client with no ticket in time is refused, and a verdict withdrawn mid-session kicks the client with `SteamAuthRevokedBroadcast`.
- The transport's Share Steam IDs With Clients (`ShareSteamIds`) shares every client's SteamID with every peer through `SharedSteamIds`, with `TryGetSteamId`, `TryGetClientId`, `TryGetConnection` and `SteamIdChanged`, which is raised for every removal, including those when a server or client stops.
- `FishPunchTransport.TryGetConnectionId(steamId, out clientId)` finds a client by SteamID on the server.
- Play mode tests through a real NetworkManager for the host's own client: approval, sharing, leaving and rejoining, and stopping the server.

Filtering, send tuning, link status and per-connection receive.
- `ConnectingClientFilter` lets the server refuse a client by SteamID before FishNet hears of it.
- Send rate floor and ceiling and the send buffer are settings on the component, with zero leaving Steam's value. The send queue budgets against the configured buffer.
- Per-Connection Receive reads each client through its own `ConnectionManager`, avoiding Facepunch's per-message allocation under IL2CPP.
- `TryGetLinkStatus` and `TryGetServerLinkStatus` return a `SteamLinkStatus`. `GetPacketLoss` on a client reads it twice a second.
- `RefusedReliableSendCount` and `RefusedUnreliableSendCount` count what Steam refused.
- `SetNetworkConditions` simulates latency and loss through Steam.
- Play mode tests for an 8 MiB world state sent in one frame, the admission filter, link status, and Per-Connection Receive in the channel and two-client cases. Edit mode tests for the settings.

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
