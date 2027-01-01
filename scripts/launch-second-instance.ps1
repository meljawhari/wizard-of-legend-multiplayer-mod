# Starts the second copy of the game, next to the first one or on its own.
# It touches no other running game: the game's single-instance lock is named after its folder, so
# copies in different folders never block each other.
#
# ONE-TIME SETUP: run .\scripts\setup-p2-folder-steam.ps1 (no Steam emulator) or
# .\scripts\setup-p2-folder.ps1 (Goldberg) first.

param(
    [string]$P2Exe = "C:\WoL-P2\WizardOfLegend.exe",
    [switch]$Background          # start without taking keyboard focus (automated tests)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $P2Exe)) {
    Write-Error "P2 exe not found: $P2Exe`nRun .\scripts\setup-p2-folder-steam.ps1 first."
    exit 1
}
$P2Exe = (Resolve-Path -LiteralPath $P2Exe).ProviderPath

# From the same folder the game would only close itself again.
$name = [System.IO.Path]::GetFileNameWithoutExtension($P2Exe)
$running = @(Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $P2Exe })
if ($running.Count -gt 0) {
    Write-Error "The second copy is running already (PID $($running[0].Id))."
    exit 1
}

if ($Background) {
    $p2Id = & (Join-Path $PSScriptRoot "start-in-background.ps1") -Exe $P2Exe
} else {
    $p2Id = (Start-Process $P2Exe -WorkingDirectory (Split-Path $P2Exe) -PassThru).Id
}
Write-Host "Started the second copy. PID: $p2Id"
Write-Host "To stop it: Stop-Process -Id $p2Id"
