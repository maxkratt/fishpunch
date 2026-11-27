# Ban List

Keeping players out by SteamID. The host kicks, bans or blacklists a connected player, lifts those entries again, and a kicked player is told why.

## What it shows

- `FishPunchTransport.ConnectingClientFilter`, set in `Awake` before the server listens. The transport asks it about each remote client before FishNet hears of it, so a refused player costs no FishNet connection and no ticket check.
- A ban, which lasts until the server stops.
- A blacklist, one SteamID per line in `FishPunchBanListBlacklist.txt` under `Application.persistentDataPath`. The panel shows the full path. An admin can edit the file by hand; it is read again each time hosting starts.
- A reason that reaches a player already in: a `BanNotice` broadcast, then `NetworkConnection.Disconnect(false)`, which sends what is pending before the link closes.
- `SampleListRow` with three buttons on one row.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one.
- Steam running and logged in. The App ID (480 for testing) is set on the Shared sample's bootstrap, so no `steam_appid.txt` is needed.

## Testing with two accounts

1. Open `Scenes/FishPunchBanList.unity`, and build it for the second account.
2. On the first account press **Host**, then **Copy my SteamID**.
3. On the second account paste it into **Host's SteamID** and press **Join**.
4. On the host press **Kick**. The player is told it was kicked. Join again.
5. Press **Ban**, and try to join again. The player is refused. Press **Unban** on the host and it can join.
6. Press **Blacklist**, then **Stop hosting** and **Host** again. The player is still refused, and the SteamID is in the file. **Remove** takes it out.

## What to look at

- `BanListPanel.IsAdmitted`: the filter.
- `BanListPanel.Kick`: the notice, then a disconnect that lets it arrive.

## Limits

- A refused player is not told why. Steam lets the transport close a refused link with a code but not a message that Facepunch can read, so the player's client only sees that it never connected.
- The filter sees the SteamID Steam authenticated the link with, not the game's owner. A banned owner can return on an account borrowing the game through Family Sharing; a game that minds checks the owner in the ticket.
- Steam lobbies have no kick, so in a lobby game a ban only stops the FishNet connection.
