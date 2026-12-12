# Changelog

All notable changes to CueScript are recorded here. Newest changes go at the top.

## [Unreleased]

### Added

- Camera profiles: camera types are now JSON profiles. Built-in Fomaku, PTZOptics, and VISCA (Sony UDP 52381 and raw TCP) profiles are read-only; user profiles live in a `camera-types` folder next to `config.json`. Work in progress.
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
