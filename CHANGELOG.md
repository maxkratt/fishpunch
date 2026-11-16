# Changelog

## FishPunch 0.1.0
Package skeleton.
- `FishPunchTransport`, a FishNet transport component with addressing (Steam ID, IP Address, Fake IP), server SteamID or address, port, bind address, maximum clients and timeouts. Its Steam work lives in the `FishPunch.Steam` assembly.
- Facepunch.Steamworks 2.5.2 and Steam's native libraries ship as a package sample instead of in the runtime.
- The editor finds any copy of Facepunch.Steamworks and sets `FISHPUNCH_FACEPUNCH` for the Standalone and Dedicated Server targets, warning about an older copy or Steamworks.NET in the same project.
- The inspector imports the sample with one button when Facepunch.Steamworks is missing, and shows Steam's status and the SteamID with a Copy button. `Tools > FishPunch` has the import and a detection refresh.
- Edit mode tests for the detection and the transport's settings.
