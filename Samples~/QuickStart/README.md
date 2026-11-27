# Quick Start

Host or join by SteamID and walk a capsule around.

## What it shows

- A NetworkManager with the FishPunch transport (Steam ID addressing), Share Steam IDs With Clients on, `SteamTicketAuthenticator`, and FishNet's `PlayerSpawner`.
- Hosting: the server starts and its own client joins in process.
- Joining: a client sets `RemoteSteamId` to the host's SteamID64 and starts.
- A player list with Steam names and avatars, and the host kicking a player.
- A client-authoritative `NetworkTransform` carrying each player's capsule, with the owner's Steam name above it.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one.
- Steam running and logged in. The App ID (480 for testing) is set on the Shared sample's bootstrap, so no `steam_appid.txt` is needed.
- The materials are made for URP. In the built-in pipeline, give the ground and the capsule a material of your own.

## Testing with two accounts

1. Open `Scenes/FishPunchQuickStart.unity`. If FishNet asks, let it set the NetworkManager's Spawnable Prefabs to DefaultPrefabObjects.
2. Build it, and run one copy on each Steam account.
3. On the first, press **Host**, then **Copy my SteamID**.
4. On the second, paste the SteamID into **Host's SteamID** and press **Join**. Both capsules appear, each with its owner's name.
5. Move each with WASD. The host can **Kick** the other player.
