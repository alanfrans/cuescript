# Sample step. Replace this with your own command.
# Environment variables:
#   $env:CUESCRIPT_ITEM      the cue text
#   $env:CUESCRIPT_TRIGGER   the trigger word that matched
#   $env:CUESCRIPT_COUNT     how many times this option has run, including this run
#   $env:CUESCRIPT_OPTION    Main or Alt

Write-Output ("Cue script ran for: {0} (count {1})" -f $env:CUESCRIPT_ITEM, $env:CUESCRIPT_COUNT)
