# Lobby Browser (uGUI)

The Lobby Browser sample with its panel built in uGUI instead of IMGUI, to compare the two ways of drawing the samples. It hosts, searches, filters by distance and joins exactly as the Lobby Browser does; only the panel differs.

## How the panel is built

- `Scenes/FishPunchLobbyBrowserUGUI.unity` holds a Screen Space Overlay canvas, laid out with Vertical and Horizontal Layout Groups and Layout Elements, so the panel can be edited in the Scene view.
- `Sprites/` holds the nine-sliced sprites the panel draws with: the gradient panel with its shadow, the text field and its focused ring, the green and blue buttons, tabs, the list frame and row lines, and the Join button. Each button has its own hover and pressed sprite, swapped by the Selectable's Sprite Swap transition.
- `LobbyBrowserCanvas` is the Lobby Browser's `LobbyBrowserPanel` with the drawing replaced: it fills the texts, shows the browse or lobby part, listens to the buttons and tabs, and copies a hidden row for each lobby found.
- `LobbyBrowserRow` fills one row and wires its Join button.
- The scene's EventSystem ships without an input module. The panel adds the Input System's module when that package is installed, otherwise the legacy Standalone module.

Text is Unity's legacy `Text` with the built-in font, so the sample needs no TextMeshPro setup.

## Requirements

- FishNet 4.7 or later, FishPunch, the Shared sample, and the uGUI package (`com.unity.ugui`, in every new project).
- Steam running and logged in, and `steam_appid.txt` (480 for testing) in the project folder, or beside the executable in a build.

Testing is the same as the Lobby Browser's: host on one account, then search and join from the other.
