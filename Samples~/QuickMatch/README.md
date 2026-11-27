# Quick Match

One Find Match button. It searches for an open lobby, widening the distance until one is found, or creates a lobby and waits. When the lobby is full, every member loads the game scene and the match starts there.

## What it shows

- Filtered lobby searches (sample tag, game version, open state, one free slot) at Close, Default, Far and Worldwide.
- Invisible lobbies: Steam's searches return them, but friends lists do not show them.
- No server until the lobby is full, so matchmaking costs no session. The menu scene has no NetworkManager.
- Two players who search together both create a lobby, so a lone owner keeps searching and moves into any waiting lobby with a lower lobby ID. Only one of the two can do that.
- Carrying a lobby across a scene load in `QuickMatchSession`, then `Lobby.SetGameServer` and `SteamMatchmaking.OnLobbyGameCreated`, so nobody dials a server that is not listening yet.
- Only lobby members get in, through `FishPunchTransport.ConnectingClientFilter`.
- Closing the lobby: a member leaves it once it is authenticated, and the host leaves once it is alone.
- A game scene NetworkManager with **Dont Destroy On Load** off, so each match starts with a fresh one and returning to the menu takes it away.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one.
- Steam running and logged in. The App ID (480 for testing) is set on the Shared sample's bootstrap, so no `steam_appid.txt` is needed.
- **Both scenes in the build.** Importing a sample does not add them. Select **QuickMatch** in `Scenes/FishPunchQuickMatch.unity` and press **Add both scenes to the build** in its inspector.

## Testing with two accounts

1. Open `Scenes/FishPunchQuickMatch.unity`, add the scenes as above, and build it for the second account, with the menu scene first.
2. Press **Find Match** on one account, then on the other. Both load the game scene and connect, and both are listed.
3. Also try both pressing it together, **Cancel** while waiting, the host leaving while the other is loading, and a second match after **Leave match**.

Distance widening cannot be tested on one machine.

## What to look at

- `QuickMatchPanel.ReadLobby`: the owner, read on every update, starts a full lobby.
- `QuickMatchPanel.SearchForMerge`: the rule that lets exactly one of two waiting players move.
- `QuickMatchGame.TryStartClientFromLobby`: reading the game server for a member that loaded after the host named it.
- `QuickMatchGame.IsLobbyMember`: the member check.
