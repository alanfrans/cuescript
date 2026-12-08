# obsscript

A Windows app for the Lake Phalen Community Church balcony computer. It loads the order of service from [bulletin.lpcc.us](https://bulletin.lpcc.us), shows one line per item, and can run a Stream Deck-style list of steps (switch an OBS scene, open a file or .bat, wait, or run PowerShell) when a line stays highlighted long enough.

## What it does

- Loads the **Order of Worship** from the bulletin page (the opening welcome line, each item in the list, and the closing blessing).
- The list always starts with **Begin** and ends with **End**. These lines are not part of the bulletin; they stay in place when you reload or paste a new order. They look slightly muted and italic, but you can click them or reach them with the arrow keys. Configure their Main and Alt steps in Settings (they do nothing until you add steps).
- The current line is **light green**. Lines that have already been held for the full delay turn **light grey** once you leave them. The selected line stays green so you can always see your place.
- Click any line, or use the **Up** and **Down** arrow keys, to move the green highlight.
- A **delay** (in seconds) controls when a script runs. If you move off a line before the delay is up, nothing runs and the line does not turn grey.
- When the delay passes, the **Main** step list for that line (if any) runs in order, and a run count is shown. Going back to a grey line and holding it again runs the sequence again and adds one to the count.
- A trigger can also have an optional **Alt** step list. Lines with Alt show an Alt cell. Click it, or press **Right**, to select Alt (highlighted in light blue). **Left**, or clicking the main text, selects Main again (light green). Up and Down still move between lines and always land on Main. Right does nothing on a line with no Alt. The same delay applies: sit on Alt to run the Alt sequence; go back to Main and sit to run the main sequence again, even if it already ran. Switching before the delay cancels the pending run. Main and Alt each have their own run count.
- If you move to another line or option while a sequence is still running, **the running sequence is left to finish**, the same way Stream Deck multi-actions behave. A failed step is written to the log and the rest of the sequence continues.
- Lines with no matching script still turn grey after the delay, but they show no count.
- **Reload** fetches the bulletin again and clears grey highlights and counts.
- If the bulletin site cannot be reached, use **Load file** or **Paste text** to work offline.

## Setup

1. Unzip a release folder onto the balcony computer.
2. For the smaller (framework-dependent) zip, install the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) if it is not already there. The self-contained zip does not need a separate runtime.
3. Open `config.json` next to `ObsScript.exe`, or use **Settings** in the app, and set each trigger’s step list (OBS scene, Open, Delay, PowerShell). The sample Opening trigger is already filled in.
4. Start `ObsScript.exe`. It will try to load https://bulletin.lpcc.us.

Settings are saved back to `config.json` next to the exe when that folder is writable, otherwise to `%AppData%\obsscript\config.json`.

## Config format

```json
{
  "bulletinUrl": "https://bulletin.lpcc.us",
  "delaySeconds": 3,
  "obs": { "host": "localhost", "port": 4455, "password": "" },
  "triggers": [
    {
      "word": "Opening",
      "steps": [
        { "type": "Obs", "obsAction": "SetCurrentProgramScene", "obsScene": "Front Camera" },
        { "type": "Open", "path": "C:\\camera\\FrontCamPos0.bat" },
        { "type": "Delay", "seconds": 3 },
        { "type": "Obs", "obsAction": "SetCurrentProgramScene", "obsScene": "Front Camera" },
        { "type": "Open", "path": "C:\\camera\\MainPos6.bat" },
        { "type": "Delay", "seconds": 1 },
        { "type": "Obs", "obsAction": "SetCurrentProgramScene", "obsScene": "Main Camera" }
      ]
    }
  ]
}
```

The sample `config.json` includes this **Opening** trigger (the seven-step camera move used on the balcony Stream Deck) plus Song, Message, Sermon, Scripture, and Announcements. Older config files that still use a single `obsAction` / `scriptPath` (and `altScriptPath`) are loaded and turned into a one- or two-step list automatically.

- **word** — a word or phrase to look for in the line. Matching is case-insensitive and uses whole words / whole phrases. The first matching trigger in this list wins.
- **steps** — the Main sequence. Each step has a **type**:
  - `Obs` — `obsAction` is one of `SetCurrentProgramScene`, `SetCurrentPreviewScene` (studio mode preview), `TriggerStudioModeTransition`, `ShowSource`, `HideSource`, `StartStream`, `StopStream`, `StartRecord`, `StopRecord`. Scene and source names go in `obsScene` / `obsSource`. In Settings, pick them from a dropdown after a successful Test connection, or type the name.
  - `Open` — `path` is a file, program, shortcut, or URL, with optional `arguments`. This is Stream Deck’s System: Open. `.bat` and `.cmd` files are started with `cmd /c`, the working folder set to the bat’s folder, and no console window.
  - `Delay` — `seconds` (decimals are allowed), for example `3` or `1.5`.
  - `PowerShell` — `scriptPath` and/or `command`, same as the old single-script fields. Relative script paths resolve against the config folder, then the app folder.
- **altSteps** — the optional Alt sequence, using the same step types. Older `altScriptPath` / `altCommand` values become a single PowerShell step.
- **firstOfSeries** — optional, default `false`. When `true`, Main and Alt run only on the first of a consecutive group of lines that match this trigger. Later lines in that group still turn grey after the delay, with no count and no Alt cell. A later song after a non-song line starts a new group. The sample Song trigger uses this.
- **obs** — connection settings: `host` (default `localhost`), `port` (default `4455`), and `password`. The password is stored in `config.json` so the balcony computer can reconnect, but it is never written to the on-screen log.

### Settings editor

Open **Settings**. The left list starts with **Begin** and **End**, then the triggers. Select one, then use the **Main actions** and **Alt actions** lists to Add, Edit, Remove, or Move up/down. Add offers Switch OBS scene, Show/Hide source, Start/Stop streaming or recording, Open a file/program/URL, Delay, and PowerShell script.

### Import from Stream Deck

**Import from Stream Deck…** opens a dialog with **Usual folders**, **Choose file…**, and **Choose folder…**. Usual folders are `%APPDATA%\Elgato\StreamDeck\ProfilesV3`, `ProfilesV2`, and `Profiles` (including nested page and folder manifests). **Choose file…** accepts a `.streamDeckProfile` file (the Stream Deck export, which is a zip). The importer was checked against a real Stream Deck 7.6.1 Church profile: it reads Multi Actions from `Controllers[0].Actions` and `action.Actions[0].Actions[]`, maps OBS scene (program or preview), System Open (quotes around bat paths are stripped), Delay (milliseconds), and studio-mode transition. Unknown or unmapped actions stay as visible skipped steps. Page navigation and PowerPoint keys are skipped with a note. Single Open, OBS scene, and studio-transition keys can be imported as one-step actions.

A preview lists each multi-action by its title (for example Opening, Music, Greetings). Check the ones to import, set a trigger word, and assign them to Main or Alt. After you save, they are fully editable in Settings: change the trigger word; add, remove, or move steps; edit a scene name and whether it goes to program or preview; change a delay; and change a bat path (with **Browse…**). **Export what I found…** writes a text dump you can send back if a mapping is still wrong.

Camera and mixer steps in config.json look like this:

```json
{ "type": "Camera", "camera": "Front", "cameraAction": "PresetCall", "preset": 0 }
{ "type": "Camera", "cameras": ["Side"], "cameraAction": "PanTilt", "direction": "Left", "panSpeed": 2, "tiltSpeed": 2, "seconds": 35 }
{ "type": "Mixer", "mixerAction": "MuteChannel", "mixerChannel": 1 }
```

The camera list and mixer IP:

```json
"cameras": [
  { "name": "Front", "type": "Fomaku", "ip": "192.168.0.110", "user": "", "password": "" },
  { "name": "Main", "type": "PTZOptics", "ip": "192.168.0.56", "user": "", "password": "" },
  { "name": "Side", "type": "PTZOptics", "ip": "192.168.0.111", "user": "", "password": "" }
],
"mixer": { "ip": "" }
```

## Enabling OBS

obsscript talks to OBS Studio through the built-in obs-websocket v5 server. No extra OBS plugin is required on current OBS versions.

1. In OBS, open **Tools > WebSocket Server Settings**.
2. Enable the WebSocket server.
3. Leave the port at **4455** unless you changed it.
4. Set a password if you use one, then copy that same password into obsscript Settings (or `config.json`).
5. Create the scenes you want to switch to, for example **Worship** and **Sermon**, with the exact names used in the triggers.
6. In obsscript, open **Settings**, click **Test connection**. You should see the OBS version and the scene list. Then add an OBS step and pick a scene (or source) from the dropdown, or type a name if OBS was not running.

If OBS is closed, or the server is off, the log will say **OBS not reachable** and the rest of the app keeps working. If the password is wrong, the log will say authentication failed. The app connects the first time an action needs OBS, and it will try to reconnect if OBS is restarted.

The sample PowerShell scripts only write a line of text so you can confirm the wiring. Built-in OBS steps talk to obs-websocket directly; Open steps start a file or program. obsscript does not ship an OBS library.

Scripts are started with:

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File <script>
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command <inline>
```

The window is hidden and the UI stays responsive. Stdout and stderr show up in the log panel. Each run also gets these environment variables:

| Variable | Meaning |
| --- | --- |
| `OBSSCRIPT_LINE` | The full text of the service line |
| `OBSSCRIPT_TRIGGER` | The trigger word that matched |
| `OBSSCRIPT_COUNT` | How many times this option (Main or Alt) has run, including this run |
| `OBSSCRIPT_OPTION` | `Main` or `Alt` |

## Offline fallback

- **Load file** accepts bulletin HTML or a plain-text file (one item per line).
- **Paste text** does the same from the clipboard.
- Blank lines and lines starting with `#` are ignored. An optional first line `TITLE: …` sets the heading.
- A sample text file, `order-of-service.txt`, is included in the zip.

## Building

Requires the .NET 8 SDK. Product projects use only the BCL and Windows Forms (no third-party packages). The test project uses xUnit, which is dev-only.

```bash
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_ROOT="$HOME/.dotnet"
dotnet test ObsScript.sln
dotnet publish src/ObsScript.App/ObsScript.App.csproj -c Release -r win-x64 --self-contained false
dotnet publish src/ObsScript.App/ObsScript.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

On Linux the tests (the Core library) run; the WinForms app is built with `EnableWindowsTargeting` and is meant to be run on Windows.

## License

MIT. Copyright (c) 2026 Alan Frans.

## Cameras and mixer (v1.5.0)

Settings has a **Cameras and mixer…** button. The camera list is pre-filled with Front (Fomaku, 192.168.0.110), Main (PTZOptics, 192.168.0.56) and Side (PTZOptics, 192.168.0.111). User and password are only needed for PTZOptics (digest login). They are stored in config.json the same way as the OBS password, and the samples leave them blank. The mixer IP is blank until you enter it.

A step list's **Add** menu has **Camera…** and **Mixer…**. A Camera step picks one or more cameras and an action: go to preset, save preset (asks to confirm), pan/tilt in a direction at a speed for X seconds then stop, zoom in/out for X seconds then stop, absolute position (PTZOptics), home, stop. **Test now** sends the step right away. A failed camera or mixer step is logged and the sequence continues.

**Script Maker…** (in Settings) builds the same camera and mixer steps and delays, shows a preview, and saves a standalone `.bat` (curl, same style as the camera batch files, with `%` doubled) or `.ps1`. Mixer actions are PowerShell only. Logins are included only if **Include login in script** is ticked.

Command confidence:

- Fomaku `preset_call`: same request as the FrontCamPos batch files.
- Fomaku pan/tilt (`left_start`…, `up_start`…), zoom (`zoomadd_start`, `zoomdec_start`), `preset_set`, `go_home` and the `_stop` commands: from the same ajaxcom API documented for similar cameras (Avonic, CV612). Untested on this Fomaku.
- PTZOptics preset, pan then stop, absolute: same as Alan's PTZOptics files. up/down/diagonals, zoom, home, posset and speed ranges (pan 1-24, tilt 1-20, zoom 0-7) from the PTZOptics HTTP-CGI sheet.
- Mixer: websocket `ws://<mixer ip>`, frames prefixed `3:::`, keep-alive `3:::ALIVE`, `SETD^i.<n>.mute`, `SETD^i.<n>.mix`, `SETD^m.mix`, `SETD^mgmask`, `LOADSHOW^`, `LOADSNAPSHOT^show^snapshot`, from the MIT soundcraft-ui-connection project. Whole mixer feature untested on a real Ui16. Fade starts from 0 because the current fader is not read. Exported mute-group scripts set only that group.

## Look and feel (v1.6.0)

- **Dark theme by default** (deep navy with a teal accent; warm gold for Alt). Settings → Theme switches to Light. The choice is saved as `"theme": "dark"` or `"light"` in config.json.
- **Borderless window with a custom title bar** (drag to move, minimize, maximize, close, resize from any edge). On Windows 11 it uses rounded corners, dark title-bar mode and the Mica backdrop; on Windows 10 it falls back to a rounded window shape. Dialogs share the same look.
- **Default size 1100×720**, remembered between runs in config.json (`"window"`).
- **Order of service as cards.** The current card glows and pulses softly in the accent colour (gold for Alt). While it waits for the delay it shows a progress ring with the seconds left; while its steps run it shows a spinner; afterwards a check mark. Begin and End are muted. Keyboard use is unchanged (Up/Down, Left/Right, Alt, click an Alt pill).
- **Left rail:** Service, Bulletin, Log, Settings.
- **Bulletin tab** shows `https://bulletin.lpcc.us` (change it in Settings → Bulletin tab page, config key `bulletinPageUrl`). It uses the built-in WinForms WebBrowser (Internet Explorer engine) with IE11 emulation set for ObsScript.exe under HKCU. Reload and **Open in browser** buttons are always there. WebView2 was not used because it needs WebView2Loader.dll shipped with the app (or an undocumented runtime export).
- `ObsScript.exe --render-screens <folder>` writes PNG screenshots of the main window, Settings, Bulletin tab and Script Maker using sample data (development aid).
