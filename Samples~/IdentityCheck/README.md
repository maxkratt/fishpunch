# FishPunch Identity Check

A one-script test bench for Steam ticket authentication and Steam ID sharing across two Steam accounts.

1. Make a scene with one GameObject holding a `NetworkManager`, a `FishPunchTransport` (Addressing: Steam ID), a `SteamTicketAuthenticator`, a `SteamIdSharing` and this sample's `IdentityCheck`.
2. Build it for Windows, Linux or macOS. Put a `steam_appid.txt` holding `480` beside the executable if you run outside Steam.
3. Run one copy on each Steam account. One presses **Host**; the other pastes the host's SteamID and presses **Join**.

The window shows this peer's SteamID, every client the server approved with the SteamID sharing reports for it, and a log of authentication results, Steam ID changes and FishPunch warnings. The host can kick a client, and can refuse a SteamID through `ConnectingClientFilter` to check the filter.

The script initializes `SteamClient` as Spacewar (480) when nothing else has, and pumps its callbacks. A real game owns Steam itself.
