# Starts one prepared test instance in the background, waits until its log proves that the save
# is redirected and its window is up. Outputs the process object. Refuses an instance that
# would use the real save; those errors start with "save-sandbox".
# Launches are serialized machine-wide so that only one run at a time loads its games.
# The game's single-instance lock is named after its folder, so lane copies never block each other.
#
# Needs Steam running.
#
# Used by run-autotest.ps1, which writes the instance's config first.

param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$InstanceTag,
    [int]$WindowTimeoutSec = 90,
    [string]$SteamAppId = "445980",
    [string]$SandboxConfig = "dev.wol.multiplayer.cfg",   # the plugin that redirects the save, and its settings
    [string]$SandboxPlugin = "WolMultiplayer.dll",
    [ValidatePattern('^\d{3,4}x\d{3,4}$')][string]$Window = "1280x720",   # never the size that another game left
    [long]$Mask = 0,             # the processors it may use, bit n = processor n (0 = all)
    [string]$Priority = "Normal",
    [switch]$StartOnly,          # does not wait: the caller does, with Wait-GamesUp, for all its games at once
    [System.Collections.IList]$Started = $null   # receives the process at once, so the caller can stop it if this fails
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")
if ($StartOnly -and $null -eq $Started) { throw "-StartOnly needs -Started: somebody must be able to stop the game." }

$gameDir = Split-Path -Parent $Exe
$log = Join-Path $gameDir "BepInEx\LogOutput.log"
Assert-Sandboxed $gameDir $InstanceTag $SandboxConfig $SandboxPlugin
if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }   # an old log must not count as proof

. (Join-Path $PSScriptRoot "test-desktop.ps1")
$launchLock = Enter-NamedMutex "wol-mp-launch" 900
$game = $null
$ok = $false
try {
    # With SteamAppId set the game does not relaunch itself through Steam, whose popup takes focus.
    $env:SteamAppId = $SteamAppId
    $width, $height = $Window -split 'x'
    $desktop = [WolDesktop]::Open()
    $id = & (Join-Path $PSScriptRoot "start-in-background.ps1") -Exe $Exe -Arguments "-screen-width $width -screen-height $height -screen-fullscreen 0" -KeepSeconds ($WindowTimeoutSec + 30) -Mask $Mask -Priority $Priority -Desktop ([WolDesktop]::Name)
    $game = Get-Process -Id $id
    [void]$game.Handle   # holds the process object, so its id cannot be reused
    if ($null -ne $Started) { [void]$Started.Add($game) }

    if (-not $StartOnly) { Wait-GamesUp @(New-Launched $game $InstanceTag $Exe $log) $WindowTimeoutSec }

    $ok = $true
    $game
}
finally {
    if ($desktop) { [WolDesktop]::Close($desktop) }   # it stays as long as a game is on it
    if (-not $ok -and $null -eq $Started -and $game -and -not $game.HasExited) { $game.Kill() }
    Exit-NamedMutex $launchLock
}
