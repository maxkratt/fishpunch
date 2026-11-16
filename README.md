# FishPunch

A Steam Networking Sockets transport for [FishNet](https://github.com/FirstGearGames/FishNet), built on [Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks). Players host and join each other by SteamID through Valve's relay, dedicated servers run as Steam game servers behind a Fake IP, and two processes can also dial each other by IPv4 or IPv6 address.

> **Status: package skeleton.** The package installs, finds or imports Facepunch.Steamworks, and shows Steam's status in the inspector. Sockets are not implemented yet, so starting a server or client logs an error.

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
- **Don't have it?** Press **Import Facepunch.Steamworks 2.5.2** on the FishPunch Transport inspector, or use **Tools > FishPunch > Import Facepunch.Steamworks**. It imports the package's sample into `Assets/Samples/FishPunch/`.

FishPunch's Steam code lives in its own assembly, `FishPunch.Steam`, which compiles only when the `FISHPUNCH_FACEPUNCH` define is set. The editor adds that define for the Standalone and Dedicated Server targets when it finds Facepunch.Steamworks, and removes it when Facepunch is gone. Without it the transport component still loads, so your scenes keep it, and starting logs an error.

Steamworks.NET cannot share a project with Facepunch.Steamworks, since both declare the `Steamworks` namespace. FishPunch turns its Steam code off and says so in the inspector when it finds both.

## Steam

The transport never initializes, pumps or shuts down Steam. Your game does: `SteamClient.Init(appId, false)` before the first start and `SteamClient.RunCallbacks()` every frame, or `SteamServer.Init(...)` on a dedicated server. Shut Steam down only when the game quits.

## Tests

The edit mode tests (`FishPunch.Tests.Editor`) run in the Test Runner when the package is listed under `testables` in `Packages/manifest.json`:

```json
"testables": ["com.maxkratt.fishpunch"]
```

## Licence

MIT, see [LICENSE](LICENSE). Facepunch.Steamworks is MIT, see the sample's licence. Steam's native libraries are Valve's, distributed under the Steamworks SDK terms.
