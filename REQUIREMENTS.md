# obsscript — Requirements (captured Dec 3, 2026)

Planned implementation: weekend (likely Saturday, Dec 5, 2026).

## Purpose
A Windows app for the LPCC church balcony computer that shows the order of service
from the bulletin (bulletin.lpcc.us) and optionally runs a PowerShell script for each
item as the operator moves through the service.

## Requirements
1. **Load order of service** from bulletin.lpcc.us and display it on the computer.
2. **One line per item** in the order of service.
3. **Per-line script (optional):** each line may or may not have an associated PowerShell script.
4. **Current line highlight:** light green.
5. **Visited lines:** light grey (only lines whose script actually ran / that were "committed" — see delay).
6. **Navigation:**
   - Mouse click on any line (grey or white) makes it the green line.
   - Up / Down arrow keys move the green highlight.
7. **Delay setting (seconds):** a line's script runs only if it stays highlighted green
   for the configured number of seconds.
   - If the highlight moves away before the delay elapses, the script does not run and
     the line does NOT turn grey.
8. **Run counter:** each grey line shows how many times its script has run (normally 1).
   - Re-highlighting a grey line green (and holding past the delay) runs the script again
     and increments the counter.

## Script mapping (decided Dec 3, 2026)
- Scripts are associated with lines by **trigger words**: if a line's text contains a configured trigger word, that word's script runs for the line.
- Still to settle: matching rules (case-insensitive, whole word?) and which script wins if a line matches several trigger words.

## Open questions for implementation day
- How the bulletin's order of service is structured (HTML page/PDF) and how to parse it.
- Lines with no script: do they turn grey after the delay (counter 0 / hidden)?
- Where the delay setting and mappings are saved; whether the visited state resets per service.
- Tech stack (likely C# WinForms/WPF, .NET 8, matching Alan's other apps); typical scripts (e.g. OBS scene changes).

## Implementation defaults (first working version, Dec 3, 2026)

Settled so the first build could ship; Alan can change any of these.

- **Matching:** case-insensitive, whole word or phrase, first matching trigger in config order wins. Typographic apostrophes/quotes are normalized before matching.
- **First of series:** a per-trigger flag (`firstOfSeries`, default false). When true, only the first of a consecutive run of matching lines runs the script; later lines in the group behave like lines with no script. The sample Song trigger has this on.
- **Lines with no script:** still turn grey after the delay, but no run count is shown.
- **Current vs visited color:** the selected line stays light green while it is current (so the operator can always see their place). After the delay it is marked visited and the count appears; when the highlight moves away, that line stays light grey.
- **Reload/Reset:** refetches the bulletin and clears grey highlights, counts, and the current selection so nothing runs until a line is chosen again.
- **Config:** `config.json` next to the exe if present, otherwise `%AppData%\obsscript\config.json`.
- **Tech:** C# WinForms, .NET 8, MIT, no third-party packages in the product projects.

- **OBS:** built-in obs-websocket v5 client (System.Net.WebSockets only). Settings hold host/port/password (default localhost:4455). Triggers may run an OBS action, a script, or both (OBS first). Added in v1.2.0.

- **Alt script (v1.3.0):** each trigger may have an optional secondary PowerShell script (`altScriptPath` / `altCommand`). In the list, a line with Alt shows an Alt cell. Click Alt or press Right to select it (light blue); Left or click the main text to return to Main (light green). Up/Down move between lines and land on Main. Right does nothing when there is no Alt. The same delay applies to both options; going back to Main and waiting the delay runs the main action again. Main and Alt have separate run counts. FirstOfSeries suppresses both Main and Alt on later lines in a group, so only the first line of the series offers Alt.

- **Multi-step actions (v1.4.0):** each trigger’s Main and Alt can be an ordered list of steps: OBS (scene, show/hide source, start/stop stream or record), Open (file, program, URL, or .bat — batch files use cmd /c in the bat’s folder, hidden window), Delay (seconds, decimals allowed), and PowerShell. Steps run in order on a background task so the UI does not freeze. If the operator moves to another line or option mid-sequence, the running sequence is left to finish (Stream Deck behavior). A failed step is logged and the sequence continues. Older single script/OBS (and Alt script) configs are migrated into a short step list. Settings has a step-list editor (add, remove, move, edit) for Main and Alt. Stream Deck Multi Actions can be imported from %APPDATA%\\Elgato\\StreamDeck\\ProfilesV3, ProfilesV2, and Profiles (including nested page/folder manifests). Unknown Stream Deck actions become visible skipped steps. The importer is best-effort and should be verified on the church computer; Settings can export a diagnostic dump.

- **Stream Deck import 1.4.1:** checked against Alan’s real Church profile (Stream Deck 7.6.1). Page manifests use Controllers[0].Actions; Multi Action steps are in action.Actions[0].Actions[]; scene Settings include target program/preview; Open paths may be quoted; Delay is milliseconds; transitionstudio maps to TriggerStudioModeTransition. Choose file opens a .streamDeckProfile. After import, every trigger remains fully editable in Settings (word, add/remove/move steps, scene name, program vs preview, delay, bat path with Browse).

- **Begin and End (v1.4.2):** the order list always shows a synthetic Begin line first and End last. They are not parsed from the bulletin and survive reload/paste. They are selectable and use the same highlight delay as other lines. Their Main/Alt step lists are configured at the top of Settings, saved in config.json as `begin` and `end`, and are empty by default. After a reload, nothing is auto-selected (same as before); Down from no selection lands on Begin.
- **Cameras and mixer (v1.5.0):** camera list in Settings (name, type Fomaku/PTZOptics, IP, PTZOptics login), mixer IP, Camera and Mixer step types with Test now, and a Script Maker that exports .bat (curl) or .ps1 scripts, optionally with logins. Mixer is untested on a real Ui16.
- **Modern look (v1.6.0):** dark default theme with Light option, borderless rounded window with custom title bar (Mica on Windows 11, rounded region on Windows 10), left nav rail (Service, Bulletin, Log, Settings), card-style order of service with glow, dwell ring, spinner and check, Bulletin tab (IE-engine WebBrowser, IE11 emulation), remembered window size. Keyboard behavior unchanged.
