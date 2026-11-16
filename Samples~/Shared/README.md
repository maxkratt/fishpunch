# Shared

Pieces every other FishPunch sample uses. Import it beside any of them.

- `SteamBootstrap` initializes the user's Steam with `SteamClient.Init`, or a Steam game server with `SteamServer.Init`, before any other sample component wakes. It starts relay network access, pumps callbacks on the main thread, and on quit stops FishNet before shutting Steam down. Steam outlives a scene load, so the next scene's bootstrap adopts it. FishPunch never initializes Steam itself.
- `SampleGUI` holds the few layout helpers the sample panels share.
- `SteamAvatars` fetches and caches small Steam avatars as textures, and reads players' Steam names.
- `PlayerMover` walks a player's object with WASD or the arrow keys on the peer that owns it. It reads the Input System when that package is installed, otherwise the legacy Input Manager.
- `PlayerNameTag` draws the owner's Steam name above a player's object, from the SteamID `SteamIdSharing` reports. The server fills that from the link Steam authenticated, so a client cannot claim another player's name.
- `Materials/` holds the ground and player materials, made for URP.

Set the bootstrap's App ID (480, Spacewar, for testing), and put `steam_appid.txt` holding the same App ID in the project folder, or beside the executable in a build.
