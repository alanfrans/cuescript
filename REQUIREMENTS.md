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
- **Lines with no script:** still turn grey after the delay, but no run count is shown.
- **Current vs visited color:** the selected line stays light green while it is current (so the operator can always see their place). After the delay it is marked visited and the count appears; when the highlight moves away, that line stays light grey.
- **Reload/Reset:** refetches the bulletin and clears grey highlights, counts, and the current selection so nothing runs until a line is chosen again.
- **Config:** `config.json` next to the exe if present, otherwise `%AppData%\obsscript\config.json`.
- **Tech:** C# WinForms, .NET 8, MIT, no third-party packages in the product projects.
