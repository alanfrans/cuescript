# obsscript

A Windows app for the Lake Phalen Community Church balcony computer. It loads the order of service from [bulletin.lpcc.us](https://bulletin.lpcc.us), shows one line per item, and can run a PowerShell script when a line stays highlighted long enough.

## What it does

- Loads the **Order of Worship** from the bulletin page (the opening welcome line, each item in the list, and the closing blessing).
- The current line is **light green**. Lines that have already been held for the full delay turn **light grey** once you leave them. The selected line stays green so you can always see your place.
- Click any line, or use the **Up** and **Down** arrow keys, to move the green highlight.
- A **delay** (in seconds) controls when a script runs. If you move off a line before the delay is up, nothing runs and the line does not turn grey.
- When the delay passes, the script for that line (if any) runs, and a run count is shown. Going back to a grey line and holding it again runs the script again and adds one to the count.
- Lines with no matching script still turn grey after the delay, but they show no count.
- **Reload** fetches the bulletin again and clears grey highlights and counts.
- If the bulletin site cannot be reached, use **Load file** or **Paste text** to work offline.

## Setup

1. Unzip a release folder onto the balcony computer.
2. For the smaller (framework-dependent) zip, install the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) if it is not already there. The self-contained zip does not need a separate runtime.
3. Open `config.json` next to `ObsScript.exe`, or use **Settings** in the app, and point each trigger at the PowerShell script you actually want (for example an OBS scene change).
4. Start `ObsScript.exe`. It will try to load https://bulletin.lpcc.us.

Settings are saved back to `config.json` next to the exe when that folder is writable, otherwise to `%AppData%\obsscript\config.json`.

## Config format

```json
{
  "bulletinUrl": "https://bulletin.lpcc.us",
  "delaySeconds": 3,
  "triggers": [
    { "word": "Song", "scriptPath": "scripts/example-song.ps1" },
    { "word": "Message", "scriptPath": "scripts/example-sermon.ps1" },
    { "word": "Announcements", "command": "Write-Output 'Announcements'" }
  ]
}
```

- **word** — a word or phrase to look for in the line. Matching is case-insensitive and uses whole words / whole phrases. The first matching trigger in this list wins.
- **scriptPath** — a `.ps1` file. Relative paths are resolved against the config folder, then the app folder.
- **command** — an inline PowerShell command, used when `scriptPath` is empty.

The sample scripts only write a line of text so you can confirm the wiring. They include comments showing where you would hook an OBS scene change. obsscript does not ship an OBS library.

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
| `OBSSCRIPT_COUNT` | How many times this line's script has run, including this run |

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
