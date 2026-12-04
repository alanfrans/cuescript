# Optional starting point for an OBS scene change.
# obsscript does not bundle any OBS library. Point a trigger at this file
# once you have a local way to talk to OBS (obs-cli, a small WebSocket helper,
# or an OBS Advanced Scene Switcher hook).
#
# param(
#     [string]$Scene = "Song Lyrics"
# )
# & obs-cli scene switch $Scene

Write-Output ("OBS scene placeholder. Line={0} Trigger={1} Count={2}" -f $env:OBSSCRIPT_LINE, $env:OBSSCRIPT_TRIGGER, $env:OBSSCRIPT_COUNT)
