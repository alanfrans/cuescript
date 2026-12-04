# Placeholder script for lines that contain the trigger word "Song".
# On the balcony computer, replace this with a call that changes the OBS scene
# or starts playback. The current line is passed in environment variables:
#   $env:OBSSCRIPT_LINE      the full order-of-service text
#   $env:OBSSCRIPT_TRIGGER   the trigger word that matched
#   $env:OBSSCRIPT_COUNT     how many times this line's script has run (including this run)
#
# Example OBS WebSocket idea (not wired in — keep this file as a simple log for now):
#   # obs-cli scene switch "Song Lyrics"
#   # or a curl/Invoke-RestMethod call to a local OBS WebSocket helper.

Write-Output ("Song script ran for: {0} (count {1})" -f $env:OBSSCRIPT_LINE, $env:OBSSCRIPT_COUNT)
