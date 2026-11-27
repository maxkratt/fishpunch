# Voice Chat

Push to talk over Steam voice. Hold V, and Steam records and compresses your voice. Each chunk goes to the server as an unreliable `ServerRpc` on your player's object, the server relays it to the other players as an unreliable `ObserversRpc`, and each of them decompresses it and plays it on your capsule's `AudioSource`. A capsule lights up green, and a speaking icon shows over its name tag, while its player talks. Move your capsule with WASD or the arrow keys.

## Requirements

- FishNet 4.7 or later, FishPunch, and the Shared sample imported beside this one. The Input System package is optional; without it the sample reads the legacy Input Manager.
- Steam running and logged in, and a microphone Steam can use (Steam > Settings > Voice). The App ID (480 for testing) is set on the Shared sample's bootstrap, so no `steam_appid.txt` is needed.

## Testing with two accounts

1. Open `Scenes/FishPunchVoiceChat.unity`.
2. On the first account, press **Host**, then **Copy my SteamID** and send it to the second account.
3. On the second account, paste the SteamID and press **Join**.
4. Hold V on either account and talk. The other hears you and sees your capsule light up and the speaking icon over your name. You never hear yourself.

## What to look at

- `VoiceChatPlayer.SendRecordedVoice`: `SteamUser.ReadVoiceData` into a reused stream, then `ServerRelayVoice` with `Channel.Unreliable`. Unreliable because a lost chunk is a short gap, while a resent one would arrive too late to play.
- `VoiceChatPlayer.ServerRelayVoice` and `ObserversPlayVoice`: the server passes each chunk on to every observer except the owner. A dedicated server only relays; a host also plays a remote player's voice for its own player.
- `VoiceChatPlayer.PlayVoice`: `SteamUser.DecompressVoice` at Steam's optimal sample rate into a one second ring that a streamed `AudioClip` plays from, gathering 0.1 s before it starts so uneven arrival does not stutter. It uses Facepunch's pointer overload, since the array and stream overloads allocate on every chunk.
- Facepunch decompresses at `SteamUser.SampleRate`, one setting for the whole process, which this sample sets to `SteamUser.OptimalSampleRate`.
- Facepunch does not expose Steam's call that marks a player as speaking in game, so Steam's friends list is not told.
- Voice is not positional. Set the `AudioSource` spatial blend on the prefab to make it so.
- `VoiceChatPanel` is a copy of the Quick Start panel, so this sample needs nothing but Shared.
