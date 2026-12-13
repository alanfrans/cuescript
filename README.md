# CueScript

A Windows app for stepping through a cue list during a live event, stream, class, or rehearsal. Each cue is a card. When a cue stays highlighted for a delay, CueScript runs that cue's steps: switch an OBS scene, start or stop recording, open a file or `.bat`, wait, run PowerShell, move a PTZ camera, or send a mixer command.

## What it does

- Loads a **cue list** from JSON (the usual format), from plain text, or from pasted text. **New** starts a blank list; **Add cue** appends one cue by wording; **Save** writes JSON. An optional web page can be imported when you set a URL.
- The list always starts with **Begin** and ends with **End**. They stay in place when you reload or paste. They look muted and italic. Give them steps in Settings if you want them to do something.
- The current cue is highlighted. Cues that have already been held for the full delay are marked visited once you leave them. The selected cue stays highlighted so you can see your place.
- Click a cue, or use **Up** and **Down**, to move. A **delay** (in seconds) controls when steps run. Leave the cue before the delay finishes and nothing runs.
- When the delay passes, the **Main** steps for that cue run in order, and a run count is shown. A cue can also have **Alt** steps. Click Alt, or press **Right**, to select Alt. **Left**, or clicking the cue text, selects Main again. Up and Down always land on Main.
- Coming back to the cue and option that just ran does not run it again. Press **Enter** or double-click to run it now.
- If you move away while steps are still running, the running sequence finishes. A Delay step can opt in to ending that wait early when the highlight moves to a different cue; the steps after it then run immediately. Switching Main and Alt on the same cue does not end the wait. A failed step is logged and the rest continue.
- Cues with no steps still become visited after the delay. They show no count.
- **Reload** loads the same file, paste, or web page again and clears visited state and counts.
- When a cue has a time, it is shown on the card. **Auto-advance by time** is off by default. Turn it on and CueScript highlights a cue when its time arrives. It does not jump back if you move away until the next cue's time.

Triggers map a word or phrase to steps. Matching is against the cue text: case-insensitive, whole word or whole phrase, first match in the trigger list wins. A cue in the JSON file can instead carry its own `steps` (and optional `altSteps`). Those inline steps are used for that cue and are not replaced by a trigger.

## Cue list JSON

```json
{
  "title": "Sample show",
  "items": [
    { "order": 1, "text": "Pre-show", "time": "18:30" },
    { "order": 2, "text": "Welcome", "time": "19:00" },
    { "order": 3, "text": "Segment 1", "time": "19:05", "duration": "15:00" },
    { "order": 4, "text": "Break" },
    { "order": 5, "text": "Closing", "time": "20:00" }
  ]
}
```

A bare array of items is also valid:

```json
[
  { "order": 1, "text": "Pre-show", "time": "18:30" },
  { "order": 2, "text": "Welcome" }
]
```

- **order** — number. Cues are shown in ascending order. The same order keeps the order they appear in the file. Cues that omit `order` are placed after numbered ones, still in file order.
- **text** — required cue text. An empty `items` array is a blank list (New, or `new_script`).
- **time** — optional. `HH:mm`, `HH:mm:ss`, or a full ISO 8601 date-time such as `2026-12-08T19:00:00-06:00`. A clock time uses today's date. The time is shown on the card.
- **duration** — optional, and only for display. A number of seconds (`90` or `"90"`) or `mm:ss` / `h:mm:ss` (`"15:00"`). It does not drive auto-advance.
- **steps** / **altSteps** — optional inline steps, using the same step objects as triggers in `config.json`. A Delay in either list can set `endEarlyOnLeave` to `true`.

**Load file** accepts `.json` and `.txt`. Plain text is one cue per line. Blank lines and lines starting with `#` are ignored. An optional first line `TITLE: …` sets the heading. Pasted text can be JSON or plain lines. A sample file, `cue-list.json`, is included, and `cues.txt` is the plain-text fallback. HTML files are accepted as an optional page import.

## Setup

1. Unzip a release folder, or build from source (below).
2. For the framework-dependent build, install the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) if it is not already there. A self-contained publish does not need a separate runtime.
3. Edit `config.json` next to `CueScript.exe`, or use **Settings**, and set each trigger's steps. The sample triggers are Pre-show, Welcome, Segment, Break, and Closing.
4. Start `CueScript.exe`. If you have not chosen a cue list yet, it opens `cue-list.json` when that file is next to the exe. **New** starts a blank list, **Add cue** appends a card, and **Save** writes JSON. **Load file** or **Paste text** replaces the list. The path you load or save is remembered for the next launch.

Settings are saved to `config.json` next to the exe when that folder is writable, otherwise to `%AppData%\cuescript\config.json`.

## Config

```json
{
  "delaySeconds": 3,
  "autoAdvanceByTime": false,
  "webPageUrl": "",
  "obs": { "host": "localhost", "port": 4455, "password": "" },
  "triggers": [
    {
      "word": "Welcome",
      "steps": [
        { "type": "Obs", "obsAction": "SetCurrentProgramScene", "obsScene": "Host" },
        { "type": "Open", "path": "C:\\show\\welcome-slide.bat" },
        { "type": "Delay", "seconds": 1.5 },
        { "type": "PowerShell", "scriptPath": "scripts/example-cue.ps1" }
      ]
    }
  ],
  "cameras": [],
  "mixer": { "ip": "" }
}
```

Older config files that still use a single `obsAction` / `scriptPath` (and `altScriptPath`) are loaded and turned into a one- or two-step list. An older `bulletinUrl` or `bulletinPageUrl` is still read as the web page URL when `webPageUrl` is empty.

- **word** — a word or phrase to look for in the cue text. The first matching trigger wins.
- **steps** — the Main sequence. Each step has a **type**:
  - `Obs` — `obsAction` is one of `SetCurrentProgramScene`, `SetCurrentPreviewScene` (studio mode preview), `TriggerStudioModeTransition`, `ShowSource`, `HideSource`, `StartStream`, `StopStream`, `StartRecord`, `StopRecord`. Scene and source names go in `obsScene` / `obsSource`. In Settings, pick them from a dropdown after a successful Test connection, or type the name.
  - `Open` — `path` is a file, program, shortcut, or URL, with optional `arguments`. `.bat` and `.cmd` files are started with `cmd /c`, the working folder set to the bat's folder, and no console window.
  - `Delay` — `seconds` (decimals are allowed), for example `3` or `1.5`. Optional `endEarlyOnLeave` (default false, omitted from the file when false) ends that wait as soon as the highlight moves to a different cue, and the next steps run right away. Older configs that leave the field out keep waiting the full time. The same field works on a cue's inline `steps` and `altSteps`.
  - `PowerShell` — `scriptPath` and/or `command`. Relative script paths resolve against the config folder, then the app folder.
  - `Camera` and `Mixer` — see below.
- **altSteps** — the optional Alt sequence, using the same step types.
- **firstOfSeries** — optional, default `false`. When `true`, Main and Alt run only on the first of a consecutive group of cues that match this trigger. Later cues in that group still become visited after the delay, with no count and no Alt cell.
- **autoAdvanceByTime** — optional, default `false`.
- **webPageUrl** — optional page for the Web page tab and for **Import page**. Leave it empty and the tab shows an empty state.
- **obs** — `host` (default `localhost`), `port` (default `4455`), and `password`. The password is stored in `config.json`. It is never written to the on-screen log.
- **timeouts** — optional. A missing key keeps the default, and a value below 1 is treated as that default, so an older `config.json` behaves the same.
  - `obsRequestSeconds` (8) — how long to wait for OBS to connect or answer.
  - `obsReconnectInitialMilliseconds` (2000) and `obsReconnectMaxMilliseconds` (15000) — reconnect backoff.
  - `obsCloseSeconds` (1) — how long to wait when closing the OBS socket.
  - `cameraHttpSeconds` (5) — camera HTTP timeout, and how long a VISCA connection may take. Script Maker uses the same value.
  - `mixerConnectSeconds` (5) — mixer websocket connect timeout.
  - `mixerMuteGroupWaitMilliseconds` (400) — how long to wait for the mixer to report the mute-group mask.
  - `bulletinFetchSeconds` (20) — web-page download timeout.
  - `recordingFileSeconds` (30) — how long to wait for a recording file and to retry a locked rename.
  - `recordingPollMilliseconds` (1000) — pause between those retries.
  - `recordingRemuxWatchSeconds` (120) — how long to watch for a remuxed mp4.
  - `recordingRemuxPollMilliseconds` (2000) — pause between remux checks.
  - `mcpHttpSeconds` (60) — timeout for the `--mcp-stdio` bridge when it calls the loopback server.
- **cameras[].port** — HTTP or VISCA port. HTTP defaults to `80`, which is left off the URL (`http://192.0.2.10/...`). VISCA over IP defaults to `52381`. VISCA TCP defaults to `5678`.
- **cameras[].address** — optional VISCA camera number, 1–7. Omitted means the profile default (1).
- **mixer.port** — websocket port, default `80`. Port 80 is left off (`ws://192.0.2.50`). Set in **Cameras and mixer…** with the camera port.
- **nameRecordings** and **recordingNameFormat** — when recording is renamed, the format can include `{date}`, `{time}`, `{item}`, `{option}`, and `{trigger}`. The default is `{date} {item}`.
- **recordingStopWarningSeconds** — after you leave a cue that started an OBS recording, CueScript waits this many seconds (default 10) and then sends OBS StopRecord. 0 stops as soon as you leave. **Keep recording** on the warning banner cancels that stop.

### Settings

Open **Settings**. The left list starts with **Begin** and **End**, then the triggers. Select one, then use the **Main actions** and **Alt actions** lists to Add, Edit, Remove, or Move up/down. A Delay step has the seconds box and **End early if I move to another item**. Script Maker uses the same editor.

### Import from Stream Deck

**Import from Stream Deck…** opens a dialog with **Usual folders**, **Choose file…**, and **Choose folder…**. Usual folders are `%APPDATA%\Elgato\StreamDeck\ProfilesV3`, `ProfilesV2`, and `Profiles` (including nested page and folder manifests). **Choose file…** accepts a `.streamDeckProfile` file (a zip). The importer reads Multi Actions, and maps OBS scene (program or preview), System Open (quotes around paths are stripped), Delay (milliseconds), and studio-mode transition. Unknown actions stay as visible skipped steps. Page navigation keys are skipped with a note.

A preview lists each multi-action by its title. Check the ones to import, set a trigger word, and assign them to Main or Alt. After you save, they are editable in Settings. **Export what I found…** writes a text dump if a mapping looks wrong.

## Cameras and mixer

The camera list starts empty. Add cameras in **Settings → Cameras and mixer…** (name, type, IP, port, optional VISCA address, and a user/password only when the camera asks). The type list is the camera profiles: built-in Fomaku and PTZOptics, built-in VISCA over IP and VISCA TCP, and any profile you add. The mixer IP is blank until you enter it. Logins are stored in `config.json` the same way as the OBS password. Samples leave them blank.

The product name is Fomaku. A config that still says `Fomako` loads as Fomaku and sends the same commands.

```json
"cameras": [
  { "name": "Wide", "type": "Fomaku", "ip": "192.0.2.10", "port": 80 },
  { "name": "Main", "type": "PTZOptics", "ip": "192.0.2.11", "port": 80, "user": "", "password": "" },
  { "name": "Side", "type": "VISCA over IP", "ip": "192.0.2.12", "port": 52381, "address": 1 }
],
"mixer": { "ip": "192.0.2.50", "port": 80 }
```

Port 80 is left off an HTTP URL. VISCA over IP uses UDP port 52381 unless that row sets another port. VISCA TCP uses port 5678 unless the row sets another one (some Avonic cameras listen on 1259). Address is the VISCA camera number, from 1 to 7. Leave it blank to use the profile default, which is 1.

### Camera profiles

**Settings → Camera types…** lists every profile. Built-in profiles stay in the app. Saving one writes a JSON file that replaces that built-in; delete the file to restore it. Add, duplicate, and delete apply to your own profiles. Import and export use the same JSON. The test panel picks a camera from Cameras and mixer, an action on the profile, and sends it.

User profiles are `*.json` files in a `camera-types` folder next to `config.json` (or next to where that file will be saved). A file whose profile name matches a built-in replaces that profile. Any other name adds a type. A file that does not parse is skipped, and the message is written to the log.

A profile has a name, `protocol` (`http` or `visca`), a default port, `auth` (`none` or `digest`; digest is HTTP only), and a map of actions. A VISCA profile also sets `transport` to `udp-sony` or `tcp-raw`, and a camera address from 1 to 7. Each action is one or more command templates, plus an optional stop action used when the move has a duration.

HTTP placeholders are `{ip}`, `{port}`, `{host}`, `{preset}`, `{panSpeed}`, `{tiltSpeed}`, `{zoomSpeed}`, `{user}`, `{password}`, `{panPosition}`, `{tiltPosition}`, and `{address}`. `{host}` is the IP, or `ip:port` when the port is not 80. VISCA templates are whitespace-separated bytes. Their placeholders are `{address}`, `{preset}`, `{panSpeed}`, `{tiltSpeed}`, `{zoomSpeed}`, `{zoomTele}`, and `{zoomWide}`. Speeds are clamped to the profile ranges. On a VISCA profile those ranges are pan 1–24, tilt 1–20, and zoom 0–7.

```json
{
  "name": "Chapel",
  "protocol": "http",
  "defaultPort": 80,
  "auth": "none",
  "actions": {
    "presetRecall": {
      "commands": [
        { "method": "GET", "template": "http://{host}/chapel?preset={preset}" }
      ]
    },
    "home": {
      "commands": [
        { "method": "GET", "template": "http://{host}/chapel?cmd=home" }
      ]
    }
  }
}
```

Save that as `Chapel.json` in the camera-types folder, then set a camera's type to Chapel and its IP to an address such as `192.0.2.10`.

**VISCA over IP** is Sony-style VISCA on UDP. Each packet starts with an 8-byte header: payload type `01 00`, the payload length, and a sequence number that starts at 1 for that camera. **VISCA TCP** sends the VISCA payload with no header. The address byte is `0x80` plus the camera address (1–7). The built-in actions are preset recall and set, pan and tilt (including diagonals) and stop, zoom in, zoom out, and stop, home, and stop. They do not include absolute position.

```json
{ "type": "Camera", "camera": "Wide", "cameraAction": "PresetCall", "preset": 1 }
{ "type": "Camera", "cameras": ["Wide"], "cameraAction": "PanTilt", "direction": "Left", "panSpeed": 2, "tiltSpeed": 2, "seconds": 5 }
{ "type": "Mixer", "mixerAction": "MuteChannel", "mixerChannel": 1 }
```

A step list's **Add** menu has **Camera…** and **Mixer…**. A Camera step picks one or more cameras and an action: go to preset, save preset (asks to confirm), pan/tilt for a number of seconds then stop, zoom in/out for a number of seconds then stop, absolute position when that profile defines it (PTZOptics does; Fomaku and the built-in VISCA profiles do not), home, or stop. The speed boxes follow the selected profiles. **Test now** sends the step right away. A failed camera or mixer step is logged and the sequence continues.

**Script Maker…** (in Settings) builds the same camera and mixer steps and delays, shows a preview, and saves a standalone `.bat` (curl) or `.ps1`. HTTP profiles can use either format. VISCA exports as `.ps1` only: the script uses `System.Net.Sockets` to send the same bytes the app sends. Mixer actions are PowerShell only. Logins are included only if **Include login in script** is ticked. A VISCA script does not include a login.

Command confidence:

- Fomaku `preset_call` follows the camera's ajaxcom preset request.
- Fomaku pan/tilt (`left_start` and the other direction starts), zoom (`zoomadd_start`, `zoomdec_start`), `preset_set`, `go_home`, and the `_stop` commands follow the same ajaxcom API used by similar cameras. **Fomaku pan and zoom are untested on a real camera.**
- PTZOptics preset, pan then stop, and absolute position follow the HTTP-CGI sheet, including up/down/diagonals, zoom, home, and speed ranges (pan 1–24, tilt 1–20, zoom 0–7).
- Mixer: websocket `ws://<mixer ip>`, frames prefixed `3:::`, keep-alive `3:::ALIVE`, `SETD^i.<n>.mute`, `SETD^i.<n>.mix`, `SETD^m.mix`, `SETD^mgmask`, `LOADSHOW^`, `LOADSNAPSHOT^show^snapshot`. **The Soundcraft Ui16 mixer feature is untested on a real mixer.** Fade starts from 0 because the current fader is not read.

## OBS

CueScript talks to OBS Studio through the built-in obs-websocket v5 server. No extra OBS plugin is required on current OBS versions.

1. In OBS, open **Tools > WebSocket Server Settings**.
2. Enable the WebSocket server.
3. Leave the port at **4455** unless you changed it.
4. Set a password if you use one, then copy that same password into CueScript Settings (or `config.json`).
5. Create the scenes you want to switch to, with the exact names used in the triggers.
6. In CueScript, open **Settings**, click **Test connection**. You should see the OBS version and the scene list.

If OBS is closed, or the server is off, the log says **OBS not reachable** and the rest of the app keeps working. If the password is wrong, the log says authentication failed. The app connects the first time an action needs OBS, and it tries to reconnect if OBS is restarted.

The sample PowerShell script only writes a line of text so you can confirm the wiring. Built-in OBS steps talk to obs-websocket directly. CueScript does not ship an OBS library.

Scripts are started with:

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File <script>
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command <inline>
```

The window is hidden and the UI stays responsive. Stdout and stderr show up in the log. Each run also gets these environment variables:

| Variable | Meaning |
| --- | --- |
| `CUESCRIPT_ITEM` | The cue text |
| `CUESCRIPT_TRIGGER` | The trigger word that matched, or the cue text when the cue has inline steps |
| `CUESCRIPT_COUNT` | How many times this option (Main or Alt) has run, including this run |
| `CUESCRIPT_OPTION` | `Main` or `Alt` |
| `CUESCRIPT_INDEX` | 1-based position in the list, counting Begin when it is shown |
| `CUESCRIPT_DATE` | Today's date, `yyyy-MM-dd` |
| `CUESCRIPT_LAST_RECORDING` | Path of the recording that was just renamed, when there is one |

`CUESCRIPT_LINE` is also set to the same text as `CUESCRIPT_ITEM`.

## Web page

The left rail has **Cues**, **Board**, **Web page**, **Log**, and **Settings**. **Web page** shows the URL from Settings (`webPageUrl`). With no URL, the tab explains that it is optional and does not load a site. **Import page** reads that URL with the optional HTML importer (a page that has an "Order of Worship" heading or a `ul.order-list`) and turns the lines into cues. It is not the default source. The tab uses the built-in WinForms WebBrowser (Internet Explorer engine) with IE11 emulation set for `CueScript.exe` under HKCU. **Reload** and **Open in browser** are on the tab. WebView2 is not used because it needs `WebView2Loader.dll` shipped with the app.

## Image board

The left rail's **Board** tab is a clickable picture. Pick a PNG, JPG, or BMP with **Choose image…** and it appears as a light pencil sketch. The sketch is made in CueScript from plain pixel math on the GDI+ bitmap, so it needs no extra libraries. **Show original** switches to the photo, and **Sketch darkness** (0 to 100%) sets how heavy the lines are.

- **Edit zones** turns on edit mode. Drag on the picture to draw a zone. Drag inside a zone to move it, or drag a corner or edge handle to resize it. The side panel renames the zone and picks its script: Begin, End, or any trigger word from Settings. **Delete** (or the Delete key) removes the selected zone. **Done editing** returns to run mode.
- **Run mode** (the default). Click a zone to run its script through the same runner the cue list uses, Main steps only. Labels show each zone's name, and the zone highlights on hover and while pressed.
- **Wireframe** (toolbar button or the **W** key) draws an outline and a label for every zone over the sketch, so you can see what is clickable. It is saved in the board file as `showWireframe`. With it off, run mode looks as before.
- **Keyboard** works in run mode once the Board tab has focus. Focus starts on the top-left zone. The arrow keys move a focus ring to the nearest zone in that direction, judged by zone centers, and stay put when there is none. **Enter** or **Space** runs the focused zone, the same as a click. The focus ring shows with wireframe on or off. Arrow keys do nothing in edit mode, and they don't reach the board while a text box in the side panel has focus.
- Zones are stored as fractions of the picture (0 to 1), so they stay on the same part of the picture when the window is resized.
- Edits autosave to `image-board.json` next to `config.json`. The board file path is saved in config as `imageBoardPath`. **Open board…** loads a different board file. A relative `imagePath` is resolved against the board file's folder. If the picture is missing, the tab shows a blank frame and zones can still be edited.

Board file format:

```json
{
  "version": 1,
  "imagePath": "C:\\pictures\\room.jpg",
  "sketch": { "darkness": 50, "showOriginal": false, "showWireframe": false },
  "zones": [
    { "name": "Welcome", "scriptWord": "Welcome", "rect": { "x": 0.1, "y": 0.2, "width": 0.3, "height": 0.2 } }
  ]
}
```

Tunables live in the `board` section of `config.json`: `sketchMaxDimension` (longest side of the working copy, default 1600), `sketchBlurRadius` (default 6), `defaultDarkness` (default 50), `maxInkGain` (default 3), `minZoneSize` (smallest zone as a fraction of the picture, default 0.02), `handlePixels` (side of the resize handles, default 8), `placeholderWidth` and `placeholderHeight` (blank frame shape, default 16 by 9), and `saveDelayMilliseconds` (autosave delay, default 500). Wireframe and focus styling: `wireframeColor` (`#1E2A3A`), `wireframeAlpha` (220, 0 to 255), `wireframeThickness` (1.5 pixels), `wireframeDashed` (false), `focusColor` (`#F5A623`), `focusThickness` (3 pixels), and `navigationCrossWeight` (2). The cross weight sets how much sideways offset counts against a zone when arrow keys pick the next one. Higher values prefer zones straight ahead, and 0 picks by plain distance. Changes to the sketch size or blur apply the next time a picture loads. Images are read without applying EXIF rotation.

## Look and feel

- **Dark theme by default** (deep navy with a teal accent; warm gold for Alt). Settings → Theme switches to Light. Saved as `"theme": "dark"` or `"light"`.
- **Borderless window** with a custom title bar (drag to move, minimize, maximize, close, resize from any edge). On Windows 11 it uses rounded corners, dark title-bar mode, and the Mica backdrop; on Windows 10 it falls back to a rounded window shape. Dialogs share the same look.
- **Default size 1100×720**, remembered between runs in config.json (`"window"`).
- **Cues as cards.** The current card glows. While it waits for the delay it shows a progress ring; while its steps run it shows a spinner; afterwards a check mark. A cue with a time shows that time on the card. Begin and End are muted. Keyboard use is unchanged.

`CueScript.exe --render-screens <folder>` writes PNG screenshots of the main window and dialogs using sample data (a development aid).

## Delay that ends when you move on

A Delay step can end early when you leave that cue. One case is Start Record, a 300 second delay with **End early if I move to another item** checked, then Stop Record. If you move to the next cue two minutes in, Stop Record runs right away. Moving back does not undo that. Main and Alt on the same cue are not leaving. The same leave happens when **Auto-advance by time** moves the highlight, and when MCP `next_item`, `previous_item`, `go_to_item`, or `load_cue_list` moves it. Delays without the checkbox still wait the full time, and so does the rest of a running sequence. Script Maker still writes the full `timeout` or `Start-Sleep`, plus a comment that the early end only happens inside CueScript.

## Leaving a recording cue

When a cue's steps include OBS **Start recording** (or **Toggle recording** while nothing is tracked) and that sequence does **not** already contain **Stop recording**, CueScript remembers that this cue started the recording.

If you then highlight a different cue, a banner counts down (default 10 seconds, **Settings → Stop warning (s)**). When it reaches zero, CueScript sends OBS StopRecord — the same request a Stop recording step uses. **Keep recording** cancels the auto-stop; moving further does not warn again until you return to the recording cue and leave it once more. **Stop now** stops immediately. Returning to the recording cue during the countdown cancels the warning and leaves OBS recording.

This does not apply to PowerShell, Open, or hotkey steps. Those can start other software, but CueScript cannot stop that software, so it does not show a stop countdown for them. Put an OBS Start recording step on the cue if you want the leave warning. A Start Record + Delay (end early on leave) + Stop Record sequence still stops itself on leave, as above; the banner is not used for that case.

## MCP

CueScript can expose the running cue list to an assistant over the Model Context Protocol. The server is off until you turn it on. It listens only on `127.0.0.1`, checks the `Origin` header, and can require a bearer token. Passwords, camera logins, the mixer IP, and the token itself are not returned by any tool.

In **Settings**, tick **MCP → Enabled**, set the port (default **8765**), and leave the token blank unless you want clients to send `Authorization: Bearer`. The token is stored in `config.json` with the other settings and is never written to the on-screen log. Save settings, and the log should say the server is listening. If the log says the server did not start, the port is in use or the loopback prefix was refused; the rest of CueScript keeps running. The HTTP endpoint is:

```text
http://127.0.0.1:8765/mcp
```

POST a JSON-RPC 2.0 message and the response is JSON. GET returns 405. The server speaks protocol versions `2025-06-18`, `2025-03-26`, and `2024-11-05`.

```json
{
  "mcpEnabled": true,
  "mcpPort": 8765,
  "mcpToken": ""
}
```

A missing or empty `mcpToken` means no auth. A non-empty token is required on every request.

Highlighting and running steps are separate, the same as the window. `next_item`, `previous_item`, and `go_to_item` move the highlight (arrow keys or a click) and land on Main. Steps run after the highlight delay, or immediately when you call `run_current_steps` (Enter). Those three tools, and `load_cue_list`, count as leaving the current cue: a Delay with `endEarlyOnLeave` ends and the steps after it run immediately. Auto-advance by time does the same when it moves the highlight.

### Claude Desktop, Cursor, and other stdio clients

The client launches a command and speaks MCP on that process's stdin and stdout (JSON-RPC 2.0, one message per line). CueScript's window is already running; the extra process is only a bridge. It reads the port and token from `config.json` and forwards each line to the HTTP endpoint on `127.0.0.1`. Start CueScript and leave MCP enabled before the client connects. If the app is not running, the bridge returns a JSON-RPC error that says so.

`--mcp-stdio` is on `CueScript.exe` rather than a second project so the client starts the same binary that sits next to `config.json`. A WinExe has no console window; when the client redirects stdin and stdout, those handles are enough.

Claude Desktop (`claude_desktop_config.json`), Cursor (`.cursor/mcp.json` or the MCP servers UI), and a local MCP host for Grok Bot can all use:

```json
{
  "mcpServers": {
    "cuescript": {
      "command": "C:\\path\\to\\CueScript.exe",
      "args": ["--mcp-stdio"]
    }
  }
}
```

`--mcp-stdio` does not open the window. Stdout is only JSON-RPC lines. The token stays in `config.json`; it is not put in the client config and it is not written to stdout.

### Tools

| Tool | What it does |
| --- | --- |
| `get_status` | Loaded file, title, current index, cue count, delay, auto-advance, whether OBS is connected, and `recording` (cue-started OBS recording, leave warning, remaining seconds). Camera and mixer state is only "configured" or not. |
| `keep_recording` | Cancel the auto-stop after leaving a cue that started an OBS recording. |
| `stop_recording` | Stop that OBS recording now. |
| `list_items` | Every on-screen row, including Begin and End. Index, order, text, time, duration, and whether Main or Alt steps will run. |
| `get_current_item` | The highlighted row. |
| `next_item` | Highlight the next row (Down). Does not run steps immediately. |
| `previous_item` | Highlight the previous row (Up). Does not run steps immediately. |
| `go_to_item` | Highlight by `order` (the number from the file) or `index` (0-based, Begin is 0). Pass one of them. |
| `run_current_steps` | Run the highlighted row now (Enter), Main or Alt, whichever is selected. |
| `load_cue_list` | Load a file `path`, or inline `content` (JSON or one cue per line). |
| `new_script` | Start a blank cue list in the live window. If the current list has cues or unsaved edits, pass `confirm` true. |
| `set_script_title` | Set the cue list heading. |
| `clear_script` | Remove every cue. Requires `confirm` true. |
| `add_cue` | Append or insert one cue by `text`. Optional `at` (0-based among cues), `time`, and `duration`. |
| `update_cue` | Change `text`, `time`, and/or `duration` on one cue (`index` or `order`). Pass `time` or `duration` as null to clear. |
| `move_cue` | Reorder: `from` and `to` are 0-based indexes among cues. Order numbers become 1..n. |
| `remove_cue` | Delete one cue (`index` or `order`). Requires `confirm` true. |
| `add_step` | Add a Main or Alt step (`option`). Pass `type` and type-specific fields (Camera `camera`/`preset`, Delay `seconds`, Obs `obsAction`, and so on). Does not run the step. Image board zones stay on the Board tab. |
| `remove_step` | Remove one Main or Alt step. Pass `index` or `order`, and `step` (0-based). |
| `get_script` | The live list as editable JSON, including PowerShell `command` and Open `arguments`. No passwords, camera logins, mixer IP, or MCP token. |
| `save_script` | Write the live list to a `path`. If that file exists, pass `confirm` true. Remembers the path for Reload. |
| `set_auto_advance` | Turn auto-advance by time on or off. |
| `list_board_zones` | Zones on the image board: name, the script each runs, and its rectangle as 0 to 1 fractions of the picture. Runs nothing. |
| `press_board_zone` | Run the script of the zone with this `name`, the same as clicking it. Main steps only. |
| `list_cameras` | Cameras in Settings: name, type, IP, port, optional VISCA address, protocol, and whether a login is stored. No user names or passwords. |
| `list_camera_types` | Camera profiles (built-in and `camera-types` JSON): name, protocol, VISCA transport, default port, auth kind, and action keys. No command templates or credentials. |
| `recall_camera_preset` | Recall `preset` on `camera`, the same as a Camera step PresetCall (Test now). |
| `save_camera_preset` | Save the current position into `preset` on `camera`. Overwrites that slot. Requires `confirm` true. |
| `move_camera` | Move `camera` now: `PanTilt` (needs `direction` and `seconds`), `ZoomIn` / `ZoomOut` (need `seconds`), `Home`, `Stop`, or `Absolute` (`panPosition` and `tiltPosition` as 4 hex digits). Timed pan/tilt and zoom wait, then send stop. |

Camera tools send through the same `CameraClient` / profile templates as a Camera step. They need CueScript running with MCP on. They do not move the cue list highlight.

Ad-hoc script tools edit the live list the same way **New** / **Add cue** / **Save** do. Cue indexes are 0-based and do not include Begin or End. `new_script` (when replacing cues or unsaved edits), `clear_script`, `remove_cue`, and overwriting a file with `save_script` require `confirm` true. Bad arguments return a plain error; they do not throw a JSON exception to the client.

`resources/list` and `resources/read` expose the loaded cue list at `cuescript://cuelist`. That JSON is the cue list only (no Begin or End). Inline script text and Open-step arguments are left out. Use `get_script` when you need those fields to keep editing.

## Building

Requires the .NET 8 SDK. Product projects use only the BCL and Windows Forms (no third-party packages). The test project uses xUnit, which is dev-only.

```bash
dotnet test CueScript.sln -p:EnableWindowsTargeting=true
dotnet publish src/CueScript.App/CueScript.App.csproj -c Release -r win-x64 --self-contained false -p:EnableWindowsTargeting=true
dotnet publish src/CueScript.App/CueScript.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableWindowsTargeting=true
```

On Linux the tests (the Core library) run; the WinForms app is built with `EnableWindowsTargeting` and is meant to be run on Windows.

## License

[MIT](LICENSE). Copyright (c) 2026 Alan Frans.
