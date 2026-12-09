# CueScript

CueScript is a Windows app for any live cue list: events, theatre, streams, classes, and rehearsals. It shows one cue per card and can run a list of steps after the cue stays highlighted for a delay.

The cue list is a JSON file (`title`, `items` with `order`, `text`, and optional `time`, `duration`, and inline `steps`). Plain text, one cue per line, is a fallback. A web page URL is optional and is not loaded unless you set one and choose Import page.

Triggers map a word or phrase in the cue text to steps. Begin and End lines, the no-rerun rule, the dwell delay, Alt, cameras, the mixer, OBS, recording names (`{item}`), and Stream Deck import stay part of the app.

Settings live in `config.json` next to the exe, or in `%AppData%\cuescript\config.json`. The camera list starts empty. See README.md for the file format and build steps.

Tech: C# WinForms, .NET 8, MIT, no third-party packages in the product projects.
