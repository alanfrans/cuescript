# Changelog

All notable changes to CueScript are recorded here. Newest changes go at the top.

## [Unreleased]

## [2.3.1] - 2026-12-13

### Fixed

- Cue list header no longer clips the title, the “N cues” line, or the New / Add cue / Save / Auto-advance row. The header row sizes to its contents instead of a fixed 84px, so it stays clear of the script list at 100%/125%/150% DPI. Long titles ellipsize and show the full name on hover.

### Changed

- Product version is 2.3.1. The MCP `initialize` result uses that version.

## [2.3.0] - 2026-12-13

### Added

- Leaving a cue that started an OBS recording shows a non-blocking warning with a countdown, then auto-stops the recording. **Keep recording** (or MCP `keep_recording`) cancels that stop. **Stop now** (or MCP `stop_recording`) stops immediately. The countdown length is **Settings → Stop warning (s)**, default 10, saved as `recordingStopWarningSeconds`.
- `get_status` includes a `recording` object (active, warning, held, remaining seconds, owner cue). Tool results still omit passwords, the MCP token, and camera logins.

### Changed

- Product version is 2.3.0. The MCP `initialize` result uses that version.

## [2.2.0] - 2026-12-13

### Added

- MCP camera tools on the running app: `list_cameras`, `list_camera_types`, `recall_camera_preset`, `save_camera_preset`, and `move_camera`. They reuse the same camera profiles and `CameraClient` path as a Camera step (Test now). `save_camera_preset` requires `confirm` true because it overwrites a preset on the camera. Tool results do not include user names, passwords, or the MCP token.
- Ad-hoc cue list tools: `new_script`, `set_script_title`, `clear_script`, `add_cue`, `update_cue`, `move_cue`, `remove_cue`, `add_step`, `remove_step`, `get_script`, and `save_script`. Build a list without pasting JSON. `add_step` takes type-specific fields (camera preset, delay seconds, OBS scene, and so on). Destructive calls (`new_script` when replacing cues or unsaved edits, `clear_script`, `remove_cue`, overwriting a file with `save_script`) require `confirm` true. Validation returns plain errors instead of JSON exceptions.
- Cue list window: **New**, **Add cue**, and **Save**. New starts a blank list (with a confirm if cues or unsaved edits exist). Add cue appends wording, optional time, and duration. Save writes the live JSON and remembers the path for Reload.
- README MCP client config now shows Claude Desktop, Cursor, and other stdio hosts using `CueScript.exe --mcp-stdio`.

### Changed

- Product version is 2.2.0. The MCP `initialize` result uses that version.

## [2.1.0] - 2026-12-12

### Added

- Camera profiles replace the hard-coded Fomaku and PTZOptics command lists. A profile is JSON (name, `http` or `visca`, VISCA transport `udp-sony` or `tcp-raw`, default port, auth, and action templates). Built-in Fomaku and PTZOptics match the previous commands, and `Fomako` still loads as Fomaku. Built-in VISCA over IP uses Sony's 8-byte UDP header on port 52381; VISCA TCP sends the raw payload (PTZOptics often uses port 5678, and some Avonic cameras use 1259). User JSON in a `camera-types` folder next to the config adds a type or replaces a built-in by name. Settings includes a Camera types screen to edit, duplicate, delete, import, export, and send a test action. HTTP scripts still export as `.bat` or `.ps1`. VISCA exports as `.ps1` only.
- **Image board** (new **Board** tab in the left rail). Pick a PNG, JPG, or BMP and see it as a light pencil sketch with a darkness control and a **Show original** toggle. The sketch is pure pixel math in `CueScript.Core` (grayscale, invert, Gaussian blur, color dodge) and runs on a LockBits copy of the bitmap.
- Edit zones on the picture: draw, move, resize, rename, delete, and assign each zone a cue script (Begin, End, or a trigger word). Run mode runs a zone's Main steps through the same runner as the cue list, with labels and hover and pressed highlights.
- Zones are stored as 0 to 1 fractions of the picture and scale with the window.
- Board file `image-board.json` (System.Text.Json, autosaved next to `config.json`), with the path saved as `imageBoardPath`. The new `board` config section holds the tunables. A missing picture shows a blank frame.
- MCP tools `list_board_zones` and `press_board_zone`.
- Wireframe mode on the image board (toolbar button or **W**): outlines and labels for every zone over the sketch. The state is saved as `showWireframe` in the board file. Outline and focus styling live in the `board` config section (`wireframeColor`, `wireframeAlpha`, `wireframeThickness`, `wireframeDashed`, `focusColor`, `focusThickness`).
- Keyboard navigation in run mode on the image board: arrow keys move a focus ring to the nearest zone in that direction (`BoardNavigation` in `CueScript.Core`, tuned by `navigationCrossWeight`). Enter or Space runs the focused zone through the same path as a click. Focus starts on the top-left zone.

### Changed

- The cue run path is shared by the cue list and board zones (`ExecuteStepsAsync`). Behavior is unchanged.
- Saving Settings keeps `imageBoardPath` and `board`.
