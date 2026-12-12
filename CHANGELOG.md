# Changelog

## 1.0.2

### Fixed
- Dedicated Server sample: Steam's internet list now shows the server. Steam leaves out a server whose version does not have four parts, and the sample sent Unity's own version. `SteamBootstrap` now has a Game Server Version field, `1.0.0.0` by default.

## 1.0.1

### Fixed
- IL2CPP builds no longer strip FishPunch.Steam, which made starting a connection report that Facepunch.Steamworks was missing.

## 1.0.0

### Added
- Ban List sample: the host kicks, bans until restart, or blacklists a player to a file it can edit. Refusals go through `ConnectingClientFilter`, and a kicked player is told why.
- Quick Match sample: one Find Match button searches open lobbies at widening distances or creates an invisible lobby and waits, merges two lone waiting players, then loads a game scene where the chosen host serves and only lobby members get in.
- `SampleListRow` in the Shared sample can hold several buttons, such as Kick, Ban and Blacklist.
- The inspector shows the version of the Facepunch.Steamworks copy it found.

### Changed
- Share Steam IDs With Clients is now a checkbox on the transport (`ShareSteamIds`), read through `transport.SharedSteamIds`, instead of a separate component.
- The Dedicated Server sample can also run on its real IP, and shows its address with a Copy button.
- The inspector's identity rows have Remove buttons.
- Quick Start, Voice Chat and Ban List show when Steam has approved a joining player.

### Fixed
- Clients still connecting now count against Maximum Clients, so several clients joining at once can no longer go over it.
- The Steam ID broadcast is registered once the ClientManager is ready.
- `SteamTicketAuthenticator` no longer refuses a player who joins again before the server sees their old link drop. Steam answered `DuplicateRequest`, so the old connection's session is now ended and that connection kicked.

### Removed
- The Identity Check sample.

## 0.7.0

### Changed
- Every sample panel is a uGUI canvas in its scene, in one Steam-style theme: the Shared sample's nine-sliced sprites, and `SampleCanvas`, `SampleTabs`, `SampleList` and `SampleListRow`, which the panels bind to.
- `PlayerNameTag` is uGUI, with a speaking icon over a talking player's name.

### Fixed
- Input fields show their caret and selection, and paired fields keep one size.
- The Lobby Browser waits for this peer's ping data before estimating lobby pings, and centres its lobby line while hosting.

## 0.6.0

### Added
- A full inspector: a status box tinted by state, how clients reach a running server with a Copy button, settings grouped under Connection, Session and a collapsed Advanced section with units, and one button to add the ticket authenticator.
- Samples: Shared (Steam bootstrap and helpers), Quick Start, Lobbies (with `+connect_lobby`), Lobby Browser, Dedicated Server and Voice Chat.
- `PlayerNameTag.IsSpeaking` in the Shared sample.
- README sections on which Steam to initialize for each setup, what Facepunch.Steamworks 2.5.2 does not expose, and shutting Steam down.
- `Skills~/fishpunch`, a skill for AI coding agents, with every setting in `references/settings.md`.

## 0.5.0

### Added
- `SteamTicketAuthenticator`, a FishNet `Authenticator` that approves a client once Steam validates its auth session ticket against the SteamID of its link. The host's own client is approved at once, a client with no ticket in time is refused, and a verdict Steam withdraws mid-session kicks the client with `SteamAuthRevokedBroadcast`.
- Steam ID sharing, with `TryGetSteamId`, `TryGetClientId`, `TryGetConnection` and `SteamIdChanged`, which is raised for every removal, including when a server or client stops.
- `FishPunchTransport.TryGetConnectionId(steamId, out clientId)`.

## 0.4.0

### Added
- `ConnectingClientFilter` refuses a client by SteamID before FishNet hears of it.
- Send rate minimum and maximum and the send buffer size are settings, with zero leaving Steam's value.
- Per Connection Receive, which avoids Facepunch's per-message allocation under IL2CPP.
- `TryGetLinkStatus` and `TryGetServerLinkStatus`, returning a `SteamLinkStatus`. `GetPacketLoss` on a client reads it twice a second.
- `RefusedReliableSendCount` and `RefusedUnreliableSendCount`.
- `SetNetworkConditions` simulates latency and loss through Steam.

## 0.3.0

### Added
- Fake IP addressing: the server asks Steam for a fake port and listens behind Valve's relay. `FakeAddress` and `OnFakeAddressChanged` give the game the address to advertise.

### Changed
- Server SteamID and Server Address are now Remote Steam ID and Remote Address (`RemoteSteamId`, `RemoteAddress`).

## 0.2.0

### Added
- Hosting and joining by SteamID through Valve's relay, or by IPv4 or IPv6 address.
- Separate Steam lanes for reliable and unreliable messages, so a backed-up reliable stream does not delay unreliable state.
- A send queue that keeps reliable messages within Steam's send buffer.
- A host's own client joins its server in process.
- Kicks linger, so a final message such as a kick reason arrives before the link closes.
- `FishPunchTransport.TryGetSteamId` reads a client's SteamID on the server.

## 0.1.0

### Added
- The `FishPunchTransport` component, with Steam ID, IP Address and Fake IP addressing settings.
- Facepunch.Steamworks 2.5.2 and Steam's native libraries as a package sample, imported with one button from the inspector or **Tools > FishPunch**.
- Detection of Facepunch.Steamworks, which sets `FISHPUNCH_FACEPUNCH` for the Standalone and Dedicated Server targets and warns about an older copy or Steamworks.NET.
