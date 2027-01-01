# The night job of the random player: plays one new seed after the other in one lane, and makes every stretch that failed shorter.
#
# Each seed is one run of moments-random (some 6 minutes). A stretch that fails is saved by the run; moments-shorten then plays it up to five
# times. It counts if the same fault is there in 3 of 5, and then becomes shorter until it needs all that is left (up to 40 minutes).
# menus, menus-versus: nothing is shortened. Every event that failed is in a file of its own (recordings_host\moments-menus-<seed>-<event>.txt),
# and run-autotest.ps1 -Scenario moments-random-menus -Instances 3 -MomentList <that file> plays it alone.
# At the end: the list of what was found, also in autotest-runs\moments-<time>.txt. A shortened list is a new row for `moments`.
#
# Usage: .\scripts\run-moments.ps1 -From 1000 -Count 12 [-Form coop|fight|versus|refused|menus|menus-versus] [-Lane 0] [-NoShorten]
#        .\scripts\run-moments.ps1 -List autotest-runs\...\recordings_host\moments-1000-7.txt      (only makes this one shorter)
#        .\scripts\run-moments.ps1 -From 1000 -DryRun      (prints what it would start, no game)
#        .\scripts\run-moments.ps1 -SelfTest               (no game)
#
# Exit code 0 only if every seed passed, or with -List if the stretch became as short as it can. The first run builds the mod.
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [ValidateRange(1, 1000000)][int]$From = 1000,   # 1 to 999 are for the fixed seeds of suites\moments-random.txt
    [ValidateRange(1, 500)][int]$Count = 12,
    [ValidateSet("coop", "fight", "versus", "refused", "menus", "menus-versus")][string]$Form = "coop",
    [string]$List = "",
    [ValidateRange(0, 15)][int]$Lane = 0,
    [string]$LaneRoot = "",
    [ValidateSet("BelowNormal", "Normal", "AboveNormal")][string]$Priority = "Normal",
    [switch]$NoShorten,              # only says what each seed found
    [switch]$SkipBuild,              # use the last build in autotest-runs\build
    [switch]$DryRun,
    [switch]$SelfTest
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")

function Get-MomentArguments([string]$scenario, [int]$seed, [string]$file, [int]$timeout, [bool]$skipBuild) {
    $a = "-Scenario $scenario -Instances 3 -Lane $Lane -TimeoutSec $timeout -TargetFps 120 -Priority $Priority"
    if ($LaneRoot) { $a += " -LaneRoot `"$LaneRoot`"" }
    if ($seed) { $a += " -Seed $seed" }
    if ($file) { $a += " -MomentList `"$file`" -NoCompare searches-for-a-fault" }
    if ($skipBuild) { $a += " -SkipBuild" }   # but copied into the lane each time: something else may have run there in between
    return $a
}

# The stretches that a run saved because they failed, not the whole list (-all) and not a shortened one.
function Get-Findings([string]$runDir) {
    if (-not $runDir) { return }
    $folder = Join-Path $runDir "recordings_host"
    if (-not (Test-Path -LiteralPath $folder)) { return }
    Get-ChildItem -LiteralPath $folder -Filter "moments-*.txt" | Where-Object { $_.Name -match '^moments-\d+-(\d+)\.txt$' } |
        Sort-Object { [int]($_.BaseName -split '-')[2] } | ForEach-Object { $_.FullName }
}

function Read-Run([string[]]$lines) {
    $run = [pscustomobject]@{ Verdict = "ERROR"; Reason = "no verdict"; Dir = "" }
    foreach ($line in $lines) {
        if ($line -match '^VERDICT: (\w+) \((.*)\)$') { $run.Verdict = $Matches[1]; $run.Reason = $Matches[2] }
        elseif ($line -match '^Evidence: (.+)$') { $run.Dir = $Matches[1] }
    }
    return $run
}

function Invoke-Moment([string]$arguments) {
    if ($DryRun) { Write-Host "run-autotest.ps1 $arguments"; return [pscustomobject]@{ Verdict = "PASS"; Reason = "dry run"; Dir = "" } }
    New-Item -ItemType Directory -Path $RunsRoot -Force | Out-Null
    $log = Join-Path $RunsRoot ("moments-L{0}.log" -f $Lane)
    $process = Start-Process powershell.exe -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -ArgumentList (
        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'run-autotest.ps1')`" " + $arguments)
    [void]$process.Handle   # without this ExitCode is empty later
    $process.WaitForExit()
    $run = Read-Run @(Get-Content -LiteralPath $log)
    if ($run.Verdict -eq "PASS" -and $process.ExitCode -ne 0) { $run.Verdict = "ERROR"; $run.Reason = "PASS but exit code $($process.ExitCode)" }
    if ($run.Reason -match 'real-save-changed|save-sandbox|save-untouched') { throw "stopped to protect the real save: $($run.Reason)" }
    return $run
}

function Invoke-SelfTest {
    $script:bad = 0
    function Test-Same([string]$name, [string]$expected, [string]$got) {
        if ($expected -ne $got) { $script:bad++; Write-Host "WRONG ${name}: expected '$expected', got '$got'" }
    }
    $run = Read-Run @("[harness] x", "VERDICT: FAIL (host: stretch-7 (a; b))", "Evidence: C:\runs\one")
    Test-Same "verdict" "FAIL host: stretch-7 (a; b) C:\runs\one" "$($run.Verdict) $($run.Reason) $($run.Dir)"
    Test-Same "no verdict" "ERROR" (Read-Run @("nothing")).Verdict
    Test-Same "a seed" $true ((Get-MomentArguments "moments-random" 5 "" 1200 $false) -match '^-Scenario moments-random -Instances 3 .* -Seed 5$')
    Test-Same "a list" $true ((Get-MomentArguments "moments-shorten" 0 "C:\a b\x.txt" 3600 $true) -match '-MomentList "C:\\a b\\x.txt" -NoCompare \S+ -SkipBuild$')
    Test-Same "nothing found without a run" "" (@(Get-Findings "") -join ",")
    $folder = Join-Path ([IO.Path]::GetTempPath()) ("wol-moments-" + [Guid]::NewGuid().ToString("N"))
    $names = "moments-1000-all.txt", "moments-1000-12.txt", "moments-1000-7.txt", "moments-short-1000-7.txt", "other.txt"
    New-Item -ItemType Directory -Path "$folder\recordings_host" -Force | Out-Null
    try {
        foreach ($name in $names) { Set-Content -LiteralPath "$folder\recordings_host\$name" -Value "x" }
        Test-Same "what failed, in order" "moments-1000-7.txt,moments-1000-12.txt" (@(Get-Findings $folder | ForEach-Object { Split-Path -Leaf $_ }) -join ",")
    }
    finally {
        foreach ($name in $names) { Remove-Item -LiteralPath "$folder\recordings_host\$name" -ErrorAction SilentlyContinue }
        Remove-Item -LiteralPath "$folder\recordings_host"
        Remove-Item -LiteralPath $folder
    }
    Write-Host ("SELF-TEST: " + $(if ($script:bad -eq 0) { "PASS" } else { "FAIL ($($script:bad) wrong)" }))
}

if ($SelfTest) {
    Invoke-SelfTest
    exit $(if ($script:bad -eq 0) { 0 } else { 1 })
}

$summary = New-Object System.Collections.ArrayList
$good = $true
$built = [bool]$SkipBuild

function Add-Line([string]$text) { [void]$summary.Add($text); Write-Host $text }

function Invoke-Shorten([string]$file) {
    $run = Invoke-Moment (Get-MomentArguments "moments-shorten" 0 $file 3600 $script:built)
    $script:built = $true
    $short = @()
    if ($run.Dir -and (Test-Path -LiteralPath "$($run.Dir)\recordings_host")) {
        $short = @(Get-ChildItem -LiteralPath "$($run.Dir)\recordings_host" -Filter "moments-short-*.txt" | ForEach-Object { $_.FullName })
    }
    Add-Line "  shorten $(Split-Path -Leaf $file): $($run.Verdict) $($run.Reason)"
    foreach ($one in $short) { Add-Line "    $one" }
    return $run.Verdict -eq "PASS"
}

if ($List) {
    $good = Invoke-Shorten (Resolve-Path -LiteralPath $List).ProviderPath
}
else {
    $scenario = $(if ($Form -eq "coop") { "moments-random" } else { "moments-random-$Form" })
    for ($seed = $From; $seed -lt $From + $Count; $seed++) {
        $run = Invoke-Moment (Get-MomentArguments $scenario $seed "" 1800 $built)
        $built = $true
        Add-Line "seed ${seed}: $($run.Verdict) $($run.Reason) $($run.Dir)"
        if ($run.Verdict -ne "PASS") { $good = $false }
        foreach ($file in @(Get-Findings $run.Dir)) { if ($NoShorten) { Add-Line "  $file" } else { [void](Invoke-Shorten $file) } }
    }
}
if (-not $DryRun) {
    $report = Join-Path $RunsRoot ("moments-{0}.txt" -f (Get-Date -Format "yyyy-MM-dd_HH-mm-ss"))
    Set-Content -LiteralPath $report -Value $summary.ToArray() -Encoding ASCII
    Write-Host "Summary: $report"
}
exit $(if ($good) { 0 } else { 1 })
