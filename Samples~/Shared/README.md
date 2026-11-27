# Shared

Pieces every other FishPunch sample uses. Import it beside any of them.

- `SteamBootstrap` initializes the user's Steam with `SteamClient.Init`, or a Steam game server with `SteamServer.Init`, before any other sample component wakes. It starts relay network access, pumps callbacks on the main thread, and on quit stops FishNet before shutting Steam down. Steam outlives a scene load, so the next scene's bootstrap adopts it. FishPunch never initializes Steam itself.
- `Sprites/` holds the nine-sliced sprites every sample panel is drawn with: the gradient panel with its shadow, the text field and its focus ring, the green and blue buttons, tabs, the list frame and row lines, the small list button, and a copy icon. Each button has its own hover and pressed sprite, swapped by the Selectable's Sprite Swap transition.
- `UI/` holds the scripts the panels bind to:
  - `SampleCanvas` sits on each panel's canvas and gives the scene's EventSystem the Input System's UI module when that package is installed, otherwise the legacy Standalone module. The scenes ship their EventSystem without one, since the legacy module throws in a project set to the Input System only.
  - `SampleTabs` turns a row of toggles in a toggle group into tabs, and recolours the picked tab's label.
  - `SampleList` is the framed list with a header line: it copies a hidden template row for each entry and grows up to a set number of rows, then scrolls.
  - `SampleListRow` fills one row: an optional avatar, its labels, an optional badge such as YOU or HOST, and optional buttons such as Join, or Kick, Ban and Blacklist side by side.
- `SteamAvatars` fetches and caches small Steam avatars as textures, and reads players' Steam names.
- `PlayerMover` walks a player's object with WASD or the arrow keys on the peer that owns it. It reads the Input System when that package is installed, otherwise the legacy Input Manager.
- `PlayerNameTag` shows the owner's Steam name above a player's object, from the SteamID the transport's `SharedSteamIds` reports, so the transport needs Share Steam IDs With Clients on. The server fills that from the link Steam authenticated, so a client cannot claim another player's name. Every tag is a uGUI text on one overlay canvas the tags share, under the panels.
- `Textures/SpeakingIcon.png` is the sprite `PlayerNameTag` shows over a talking player's name.
- `Materials/` holds the ground and player materials, made for URP.

Each panel is a Screen Space Overlay canvas in its sample's scene, laid out with Vertical and Horizontal Layout Groups and Layout Elements, so it can be edited in the Scene view. Its script only fills texts, shows or hides parts and listens to buttons. Text is Unity's legacy `Text` with the built-in font, so the samples need no TextMeshPro setup, and the uGUI package (`com.unity.ugui`, in every new project) is required.

Set the bootstrap's App ID (480, Spacewar, for testing). Facepunch hands it to Steam itself, so `steam_appid.txt` is not needed. If you add one anyway, keep it out of shipped builds: while it sits beside the executable, Steam ignores the bootstrap's relaunch through Steam.
