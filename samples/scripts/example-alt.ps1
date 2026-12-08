# Placeholder Alt script. Point a trigger's Alt script path at this file
# (or at your own .ps1) for a second PowerShell action on that line.
# Environment:
#   $env:OBSSCRIPT_LINE      the full order-of-service text
#   $env:OBSSCRIPT_TRIGGER   the trigger word that matched
#   $env:OBSSCRIPT_COUNT     how many times this Alt script has run (including this run)
#   $env:OBSSCRIPT_OPTION    "Alt"

Write-Output ("Alt script ran for: {0} (count {1})" -f $env:OBSSCRIPT_LINE, $env:OBSSCRIPT_COUNT)
