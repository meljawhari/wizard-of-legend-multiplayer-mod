# A player takes the mod away after an online session: the games of a lane are started once more on the saves that their session
# left, with nothing beside them but tools\WithoutMod, which keeps the real save away and says what the game makes of the save.
#
# Dot-sourced by run-autotest.ps1 (-ThenWithoutMod, suite word then-without-mod), after lane-common.ps1. It holds the lane, the gate
# and the copy of the real save. It only defines functions.
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

$WithoutModConfig = "dev.wol.withoutmod.cfg"
$WithoutModPlugin = "WithoutMod.dll"
$WithoutModSec = 420   # each of its waits may take 90 s

# "" or what is wrong with the lines of one game. Without the last step the save was not written again.
function Get-WithoutModFault([string[]]$lines) {
    $failed = @($lines | ForEach-Object { if ($_ -match '\[AUTOTEST\] FAIL (.*)$') { $Matches[1] } })
    if ($failed.Count -gt 0) { return $failed -join '; ' }
    if (-not (Test-HasResult $lines)) { return "no result" }
    foreach ($check in "mod-is-gone", "file-shape", "save-read", "hub", "loadout", "relic", "platinum", "saved-again", "no-error") {
        if (@($lines -match "\[AUTOTEST\] PASS without-mod\.$check ").Count -ne 1) { return "$check was not looked at" }
    }
    return ""
}

# Returns "" or why. Afterwards the mod is back in the lane.
function Invoke-WithoutMod($plan, [string]$runDir, $started, [long]$mask) {
    $dll = Join-Path $BuildDir "withoutmod\$WithoutModPlugin"
    if (-not (Test-Path -LiteralPath $dll)) { throw "tools\WithoutMod is not built." }
    New-Item -ItemType Directory -Path "$runDir\rawlogs" -Force | Out-Null
    $wrong = @()
    try {
        foreach ($inst in $plan.Instances) {
            Move-Item -LiteralPath $inst.Log -Destination "$runDir\rawlogs\LogOutput_$($inst.Role).log" -Force   # not copied: it must not speak for the next game
            $plugins = Join-Path $inst.Dir "BepInEx\plugins"
            Remove-TreeSafe $plugins
            Remove-TreeSafe (Join-Path $inst.Dir "BepInEx\cache")
            New-Item -ItemType Directory -Path $plugins | Out-Null
            Copy-Item -LiteralPath $dll -Destination $plugins
            Set-Content -Encoding ASCII -LiteralPath (Join-Path (Split-Path -Parent $inst.Cfg) $WithoutModConfig) -Value @(
                "[AutoTest]", "Scenario = without-mod", "InstanceTag = $($inst.Tag)", "SaveProfile = kept", "TargetFps = 60", "Language = $($inst.Language)")
        }
        $games = @{}
        foreach ($inst in $plan.Instances) {
            $games[$inst.Role] = & (Join-Path $PSScriptRoot "launch-instance.ps1") -Exe $inst.Exe -InstanceTag $inst.Tag -Started $started `
                -SandboxConfig $WithoutModConfig -SandboxPlugin $WithoutModPlugin -Window $inst.Window -Mask $mask
        }
        $deadline = [DateTime]::UtcNow.AddSeconds($WithoutModSec)
        do {
            Start-Sleep -Seconds 2
            $open = @($plan.Instances | Where-Object { -not $games[$_.Role].HasExited -and -not (Test-HasResult @(Get-AutotestLines $_.Log)) })
        } while ($open.Count -gt 0 -and [DateTime]::UtcNow -lt $deadline)
    }
    finally {
        foreach ($game in $started) { try { if (-not $game.HasExited) { $game.Kill(); [void]$game.WaitForExit(10000) } } catch { } }
        foreach ($inst in $plan.Instances) {
            $left = Join-Path (Split-Path -Parent $inst.Cfg) $WithoutModConfig
            if (Test-Path -LiteralPath $left) { Remove-Item -LiteralPath $left -Force }
            Remove-TreeSafe (Join-Path $inst.Dir "BepInEx\plugins")
            # Also after an error: whoever keeps the logs later would take it for that of the game with the mod.
            if ((Test-Path -LiteralPath "$runDir\rawlogs\LogOutput_$($inst.Role).log") -and (Test-Path -LiteralPath $inst.Log)) {
                Move-Item -LiteralPath $inst.Log -Destination "$runDir\rawlogs\WithoutMod_$($inst.Role).log" -Force }
        }
        Copy-ModToLane $plan
    }
    foreach ($inst in $plan.Instances) {
        $lines = @(Get-AutotestLines "$runDir\rawlogs\WithoutMod_$($inst.Role).log")
        Set-Content -LiteralPath "$runDir\without-mod_$($inst.Role).txt" -Value $lines -Encoding UTF8
        $lines | Where-Object { $_ -match '\[AUTOTEST\] (PASS|FAIL)' } | Write-Host
        $fault = Get-WithoutModFault $lines
        if ($fault) { $wrong += "$($inst.Role): $fault" }
    }
    return $wrong -join '; '
}
