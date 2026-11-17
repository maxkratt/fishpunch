# Lobby Browser

A public lobby list with a distance filter and an estimated ping for each lobby. Hosts open public lobbies, and players search, pick one by its ping and join.

## What it shows

- Hosting a public lobby that publishes a name, a sample tag and the host's Steam ping location as lobby data. The host starts its server before it creates the lobby, as in the Lobbies sample.
- Searching with `SteamMatchmaking.LobbyList`, filtered to this sample's tag and to a distance (Close, Default, Far, Worldwide), and sorted by ping.
- Estimating each lobby's ping without contacting its host. The host publishes `SteamNetworkingUtils.LocalPingLocation` as a string, and `SteamNetworkingUtils.EstimatePingTo` combines it with this peer's own. A host whose relay measurement is not ready yet waits on `SteamNetworkingUtils.WaitForPingDataAsync` before publishing.
- Joining a listed lobby, connecting to the game server its host named, and leaving the lobby once the client stops.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one.
- Steam running and logged in, and `steam_appid.txt` (480 for testing) in the project folder, or beside the executable in a build.

## Testing with two accounts

1. Open `Scenes/FishPunchLobbyBrowser.unity`.
2. On the first account, set a lobby name and press **Host public lobby**.
3. On the second account, pick a distance and press **Search**. The lobby is listed with its member count and estimated ping. Press **Join**.
4. Press **Leave** on the host. Its server stops, and the player's client stops and leaves the lobby too.

The estimate runs through Steam's relays, so it is not zero even for a lobby on the same machine. On App ID 480 every developer's public lobbies share one list, which is why searches filter to this sample's tag.

## What to look at

- `LobbyBrowserPanel.CreateLobbyQuery`: the tag, result count and distance filters. Facepunch has no call for Steam's default distance, so Default adds no distance filter.
- `LobbyBrowserPanel.EstimatePingMilliseconds`: the ping estimate for each lobby.
- `LobbyBrowserPanel.PublishPingLocation`: the host's side.
- `LobbyBrowserPanel.DrawBrowser`: the panel, drawn with the Shared sample's `SampleSkin` unless the panel's GUI Skin field is set.
