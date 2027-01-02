# Creates (or refreshes) one test lane: <LaneRoot>\L<k>\i1..i4, each a small copy of the game
# whose WizardOfLegend_Data is a link to the real install. Uses the game's own Steam files.
# The real install is only read.
#
# Usage: .\scripts\setup-lane.ps1 -Lane 0 [-Instances 4] [-LaneRoot C:\WoL-Lanes]
#        .\scripts\setup-lane.ps1 -Lane 0 -Remove      (deletes the lane, never the linked game data)

param(
    [Parameter(Mandatory = $true)][ValidateRange(0, 15)][int]$Lane,
    [ValidateRange(1, 4)][int]$Instances = 4,
    [string]$LaneRoot = "",      # default: <LaneRoot> in local.props, else C:\WoL-Lanes
    [string]$GameDir = "",       # default: <GameDir> in local.props
    [string]$LoaderDir = "",     # winhttp.dll and its settings; default: <LoaderDir> in local.props, else the game folder
    [string]$AppId = "445980",
    [switch]$Remove
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")

if (-not $GameDir) { $GameDir = Get-GameDir }
$GameDir = $GameDir.TrimEnd('\')
if (-not $LoaderDir) { $LoaderDir = Get-LoaderDir $GameDir }
$LoaderDir = $LoaderDir.TrimEnd('\')
$LaneRoot = Resolve-LaneRoot $LaneRoot
$plan = Get-LanePlan $LaneRoot $Lane $Instances ""

if ($Remove) {
    if (-not (Test-Path -LiteralPath $plan.Dir)) { Write-Host "[lane] L$Lane does not exist."; return }
    $lock = Lock-Lane $plan
    try { foreach ($sub in @(Get-ChildItem -LiteralPath $plan.Dir -Directory)) { Remove-TreeSafe $sub.FullName } }
    finally { $lock.Dispose() }
    Remove-TreeSafe $plan.Dir
    Write-Host "[lane] Removed $($plan.Dir)"
    return
}

foreach ($needed in @("WizardOfLegend.exe", "WizardOfLegend_Data", "steam_api64.dll", "BepInEx\core")) {
    if (-not (Test-Path -LiteralPath "$GameDir\$needed")) { throw "$needed not found in $GameDir. The game needs BepInEx installed." }
}
Assert-LoaderFits $LoaderDir $GameDir   # before anything is made or copied

New-Item -ItemType Directory -Force -Path $plan.Dir | Out-Null
$lock = Lock-Lane $plan
try {
    foreach ($inst in $plan.Instances) {
        $dir = $inst.Dir
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        foreach ($pattern in @("WizardOfLegend.exe", "UnityPlayer.dll", "steam_api*.dll")) {
            Get-ChildItem -Path "$GameDir\$pattern" -File -Force -ErrorAction SilentlyContinue | Copy-Item -Destination $dir -Force
        }
        # None of an earlier setup is left: the version file of another loader would speak for this one.
        foreach ($name in "winhttp.dll", "doorstop_config.ini", ".doorstop_version") {
            if (Test-Path -LiteralPath "$dir\$name") { Remove-Item -LiteralPath "$dir\$name" -Force }
            if (Test-Path -LiteralPath "$LoaderDir\$name") { Copy-Item -LiteralPath "$LoaderDir\$name" -Destination $dir -Force }
        }
        Set-Content -LiteralPath "$dir\steam_appid.txt" -Value $AppId -Encoding ASCII

        $link = "$dir\WizardOfLegend_Data"
        if (Test-Path -LiteralPath $link) {
            if (-not (Test-ReparsePoint $link)) { throw "$link is a real folder, not a link. Remove it by hand." }
            Remove-TreeSafe $link
        }
        New-Item -ItemType Junction -Path $link -Target "$GameDir\WizardOfLegend_Data" | Out-Null

        # Own BepInEx. The mod's config starts empty (BepInEx fills in defaults), so neither a
        # test scenario nor the player's own settings carry over.
        Remove-TreeSafe "$dir\BepInEx"
        New-Item -ItemType Directory -Path "$dir\BepInEx" | Out-Null
        Get-ChildItem -LiteralPath "$GameDir\BepInEx" -Force |
            Where-Object { $_.Name -notlike "LogOutput*" -and $_.Name -ne "wol-recordings" } |
            Copy-Item -Destination "$dir\BepInEx" -Recurse -Force
        New-Item -ItemType Directory -Force -Path "$dir\BepInEx\config" | Out-Null
        Set-Content -LiteralPath $inst.Cfg -Value "[AutoTest]" -Encoding UTF8
        Reset-InstanceConfig $inst.Cfg
        Write-Host "[lane] Ready: $dir"
    }
}
finally { $lock.Dispose() }
