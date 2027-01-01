# One-time setup: creates a second-instance folder WITHOUT a Steam emulator.
# Uses the game's own Steam files. The game's single-instance lock is named after its
# folder, so the copy starts next to the first one.
# Usage: .\scripts\setup-p2-folder-steam.ps1 [-GameDir ...] [-P2Dir ...]

param(
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\Wizard of Legend",
    [string]$P2Dir   = "C:\WoL-P2",
    [string]$AppId   = "445980"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if (-not (Test-Path "$GameDir\WizardOfLegend.exe")) { Write-Error "Game not found: $GameDir"; exit 1 }

New-Item -ItemType Directory -Force -Path $P2Dir | Out-Null
Copy-Item "$GameDir\WizardOfLegend.exe" "$P2Dir\WizardOfLegend.exe" -Force
foreach ($f in @("UnityPlayer.dll", "steam_api64.dll", "steam_api.dll")) {
    if (Test-Path "$GameDir\$f") { Copy-Item "$GameDir\$f" "$P2Dir\$f" -Force; Write-Host "Copied: $f" }
}
Set-Content "$P2Dir\steam_appid.txt" $AppId -Encoding ASCII

$dataLink = "$P2Dir\WizardOfLegend_Data"
if (-not (Test-Path $dataLink)) {
    New-Item -ItemType Junction -Path $dataLink -Target "$GameDir\WizardOfLegend_Data" | Out-Null
}
Write-Host "Linked: WizardOfLegend_Data"

foreach ($item in @("winhttp.dll", "doorstop_config.ini", ".doorstop_version", "BepInEx")) {
    if (Test-Path "$GameDir\$item") { Copy-Item "$GameDir\$item" "$P2Dir\$item" -Recurse -Force; Write-Host "Copied: $item" }
}

Write-Host ""
Write-Host "Second copy ready at: $P2Dir"
