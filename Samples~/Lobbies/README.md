# Lobbies

Finding the host through a Steam lobby. The host starts its server, creates a lobby, and names itself the lobby's game server. A player who enters the lobby connects to that SteamID. The lobby only finds the host; the session runs over FishPunch.

## What it shows

- Hosting a public, friends-only or private lobby.
- Inviting through the Steam overlay, and accepting an invite or "Join game" from Steam. This works while the game runs (`SteamFriends.OnGameLobbyJoinRequested`), and when Steam starts the game with `+connect_lobby <lobby id>`.
- Joining a friend who is in a lobby of this game, or a lobby ID typed or pasted.
- The member list with Steam names and avatars, kept current from Facepunch's lobby events.
- Lobby data: the host sets a game mode and map, and every member reads them.
- Leaving, and the host leaving. Steam passes the lobby to another member, but the server went with the host, so each member leaves the lobby once its client stops.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one.
- Steam running and logged in. The App ID (480 for testing) is set on the Shared sample's bootstrap, so no `steam_appid.txt` is needed.

## Testing with two accounts

1. Open `Scenes/FishPunchLobbies.unity` and build it. Invites and `+connect_lobby` start a build, not the editor.
2. On the first account, pick a lobby type and press **Host lobby**.
3. Join from the second account in any of these ways:
   - **Invite friends** on the host, and accept in Steam.
   - **Refresh friends**, then **Join** beside the host.
   - **Copy lobby ID** on the host, and paste it into **Lobby ID**.
   - Start the build with `+connect_lobby <lobby id>` on its command line.
4. Change the game mode or map on the host and press **Apply lobby data**. The member sees it.
5. Press **Leave** on the host. The member's client stops and it leaves the lobby too.

On App ID 480 (Spacewar), a public lobby is visible to every developer testing on it, so prefer friends-only or private while testing.

## What to look at

- `LobbiesPanel.Host` starts the server and waits for it before `SteamMatchmaking.CreateLobbyAsync`, so nobody can dial a server that is not listening yet. It then sets the lobby type and names this peer the game server with `Lobby.SetGameServer`.
- `LobbiesPanel.JoinLobby` enters the lobby, sets `FishPunchTransport.RemoteSteamId` to the lobby's game server, and starts the client. A lobby whose game server is no longer its owner lost its host, so the joiner leaves it at once.
- `LobbiesPanel.TryGetLaunchLobby` reads `+connect_lobby <lobby id>`. Steam passes it when a player accepts an invite while the game is not running. A game needs nothing else to support joining from outside.
