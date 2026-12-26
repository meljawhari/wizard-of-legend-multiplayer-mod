# Launches a second WizardOfLegend instance on the same desktop.
# Bypasses the native mutex check by closing the handle in the first instance.
# Needs Sysinternals Handle (-HandleExe, or handle.exe on PATH).
#
# ONE-TIME SETUP: run .\scripts\setup-p2-folder-steam.ps1 (no Steam emulator) or
# .\scripts\setup-p2-folder.ps1 (Goldberg) first.

param(
    [string]$P2Exe = "C:\WoL-P2\WizardOfLegend.exe",
    [string]$HandleExe = "D:\Tools\handle\handle64.exe",
    [switch]$Background          # start without taking keyboard focus (automated tests)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# 1. Close the SingleInstanceMutex in the running first instance
$proc = Get-Process -Name WizardOfLegend -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $proc) {
    Write-Error "WizardOfLegend is not running. Launch it through Steam first."
    exit 1
}
$pid1 = $proc.Id
Write-Host "[1] Found WizardOfLegend PID: $pid1"

$handleCmd = Get-Command handle.exe -ErrorAction SilentlyContinue
$handlePath = if (Test-Path $HandleExe) { $HandleExe } elseif ($handleCmd) { $handleCmd.Source } else { $null }
if (-not $handlePath) { Write-Error "Sysinternals Handle not found at $HandleExe or on PATH."; exit 1 }
$lines     = & $handlePath -p $pid1 -a -nobanner 2>&1
$mutexLine = $lines | Where-Object { $_ -match "SingleInstanceMutex" } | Select-Object -First 1
if ($mutexLine) {
    $handleHex = ($mutexLine -split ":")[0].Trim()
    Write-Host "[2] Closing mutex handle 0x$handleHex..."
    & $handlePath -c $handleHex -p $pid1 -y 2>&1 | Out-Null
    Write-Host "    Done."
} else {
    Write-Host "[2] Mutex not found (may already be closed)."
}

# 2. Launch P2 on the same desktop
if (-not (Test-Path $P2Exe)) {
    Write-Error "P2 exe not found: $P2Exe`nRun .\scripts\setup-p2-folder.ps1 first."
    exit 1
}
Write-Host "[3] Launching P2..."
if ($Background) {
    $p2Id = & (Join-Path $PSScriptRoot "start-in-background.ps1") -Exe $P2Exe
} else {
    $p2Id = (Start-Process $P2Exe -WorkingDirectory (Split-Path $P2Exe) -PassThru).Id
}
Write-Host "    Done. P2 PID: $p2Id"
Write-Host "To kill P2: Stop-Process -Id $p2Id"
