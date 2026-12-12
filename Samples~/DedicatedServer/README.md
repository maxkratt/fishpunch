# Dedicated Server

A headless Steam game server with ticket authentication, listed in Steam's server browser, that players reach by a fake IP through Steam's relay or by its real IP. A second scene lists those servers and joins one.

## What it shows

- `Scenes/FishPunchDedicatedServer.unity`: `SteamBootstrap` with its game server option on (anonymous logon), the FishPunch transport on Fake IP with ticket authentication, and `DedicatedServerListing`, which starts the server and sets its name, map, player limit and game tags through `SteamServer`. On Fake IP, the fake address Steam grants goes into the game tags, so a browsing client reads it from the server's entry. The panel shows the server's address with a copy button.
- `Scenes/FishPunchServerBrowser.unity`: `ServerBrowserPanel` lists this sample's servers with `ServerList.Internet` (filtered by game tag) or `ServerList.LocalNetwork`, with name, map, players and ping, and joins one by the fake address in its tags, or by the IP and game port Steam lists for a server that published none. An address of either kind can also be pasted. The transport is on Fake IP with ticket authentication; a client on Fake IP or IP Address dials an address the same way, so it joins both kinds of server.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one.
- The App ID set on `SteamBootstrap` (480 for testing). The server needs no Steam client; the browser does.

## Testing

1. Build `FishPunchDedicatedServer.unity` alone as a Windows or Linux build (the Dedicated Server build target, or any build run with `-batchmode -nographics`) and run it. Its log shows the game server logging on and the fake address Steam granted.
2. On a machine logged into Steam, open `FishPunchServerBrowser.unity`, press Play and **Refresh internet**. Steam's master server can take a minute or two to list a new server. Press **Join** beside it.
3. Or press the copy button beside the server's address on its panel, paste it into **Server address** in the browser, and press **Join address**.
4. Stop the server. The client returns to the browser.

`SteamBootstrap` starts either a game server or the user's Steam, not both, so run the server and the browser as two processes.

## Fake IP or real IP

The server follows its FishPunch transport's **Addressing**. Set it on the dedicated server scene's NetworkManager:

| | Fake IP (the default) | IP Address |
| --- | --- | --- |
| How players reach it | Through Valve's relay, at a fake address Steam grants each start. | Directly over UDP, at the server's public IP and the transport's port. |
| Address | Hidden, so the server cannot be attacked by its IP. | Public. |
| Ports | None need opening. | The UDP port must be open, and forwarded to the machine behind a router. |
| Ping | Through the relay, often close to direct. | Direct, with no relay in between. |

For IP Address, keep the transport's **Port** the same as the bootstrap's **Game Server Port** (27015 by default): Steam lists the game port, and browsers dial it. The server warns when they differ. Steam ID addressing cannot reach a dedicated server, since an anonymous game server gets a new SteamID each run, so the server refuses to start on it.

A machine often cannot reach its own public IP, so to try IP Address on one machine, use **Refresh LAN**, which lists the server's local address.

## Notes

- Steam grants a new fake address every time the server starts, which is why it is published in the listing rather than configured.
- Facepunch.Steamworks logs a game server on anonymously only, so the server gets a new SteamID each run.
- Steam lists only servers whose version has four parts, such as `1.0.0.0`, and reports nothing about the others. Unity's own version is often `1.0`, so `SteamBootstrap` has a **Game Server Version** of its own.
- The player count Steam lists comes from the auth sessions the server opens, which ticket authentication opens for each player.
