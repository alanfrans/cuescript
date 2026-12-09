# Sample Alt step. Point a trigger's Alt steps at this file for a second action.
# Environment variables:
#   $env:CUESCRIPT_ITEM      the cue text
#   $env:CUESCRIPT_TRIGGER   the trigger word that matched
#   $env:CUESCRIPT_COUNT     how many times this Alt option has run, including this run
#   $env:CUESCRIPT_OPTION    Alt

Write-Output ("Alt script ran for: {0} (count {1})" -f $env:CUESCRIPT_ITEM, $env:CUESCRIPT_COUNT)
