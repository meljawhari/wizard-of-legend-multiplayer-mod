# Puts the game's own settings in the registry (size of the window, full screen, monitor) back to what they were
# before the tests, if a killed run left them changed. See lane-common.ps1, "The game's settings in the registry".
#
# Usage: .\scripts\put-back-settings.ps1          (now, and says what it did)
#        .\scripts\put-back-settings.ps1 -Wait    (every run starts this hidden: it waits until all runs and
#                                                  their games are gone, then ends; one waits at a time)
# While it waits it looks once a second: the owner's window goes back whenever a test has written its own, and while the owner's
# own game runs it writes nothing and keeps what they choose (Update-OwnerSettings).
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [string]$LaneRoot = "",          # default: <LaneRoot> in local.props, else C:\WoL-Lanes
    [switch]$Wait
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")
$LaneRoot = Resolve-LaneRoot $LaneRoot
New-Item -ItemType Directory -Force -Path $GameSettingsDir | Out-Null

$only = $null
if ($Wait) {
    . (Join-Path $PSScriptRoot "owner-window.ps1")
    try { $only = New-Object System.IO.FileStream("$GameSettingsDir\watcher-2", 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [System.IO.IOException] { exit 0 }
}
$looks = 0
while ($true) {
    # The owner's games are looked for right before anything is written, so none is taken by surprise.
    $mutex = Enter-NamedMutex "wol-mp-game-settings" 120
    try {
        $state = "in-use"
        if (-not $Wait -or $looks % 5 -eq 0) { $state = Restore-GameSettings $LaneRoot $GameSettingsKey $GameSettingsDir }
        $looks++
        if ($Wait -and $state -ne "none" -and $state -ne "done") {
            $own = @(Get-OwnerGames)
            [void](Update-OwnerSettings $GameSettingsKey $GameSettingsDir ($own.Count -gt 0) @($own | ForEach-Object { [WolOwnerWindow]::Shape($_.Id) }))
        }
        # Within the mutex: a run that starts from here on gets a watcher of its own.
        if ($only -and ($state -eq "none" -or $state -eq "done")) { $only.Dispose() }
    }
    finally { Exit-NamedMutex $mutex }
    if (-not $Wait -or $state -eq "none" -or $state -eq "done") { break }
    Start-Sleep -Seconds 1
}
Write-Host $(switch ($state) {
    "none" { "Nothing to put back." }
    "done" { "The game's own settings are back." }
    "in-use" { "A test run is on; it puts them back at its end." }
    "owner" { "Your own game is open; close it first." }
    "games" { "Test games are still open; close them first." }
})
