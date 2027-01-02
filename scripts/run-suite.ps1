# Runs a list of test scenarios over several lanes at once and writes one summary.
#
# Builds and deploys once, then keeps every lane busy with run-autotest.ps1. Entries marked
# "exclusive" run alone at the end. Results: autotest-runs\suite-<time>\summary.txt (what needs a
# look) and summary.json (every run). autotest-runs\history.txt keeps the last 10 verdicts of each
# suite line, so that the summary can name the ones that do not always give the same result.
# Exit code 0 only if every run passed and the real save folder is unchanged. A run that
# touches the real save, or could not prove it is protected, ends the whole suite.
#
# Suite file, one entry per line, # starts a comment:
#   <scenario> [instances] [tcp] [profiles=a,b] [chaos=file] [latency=ms] [exclusive] [timeout=seconds] [fps=n[,n]] [lang=a,b] [window=shape[,shape]] [nocompare=reason] [seed=n] [cells=step[,step]] [times=n]
#   (latency: a line that only takes longer, so many ms for a round trip; not together with chaos or tcp;
#    fps: frame rate cap of this line instead of -TargetFps, 0 = uncapped; fps=144,60 = host 144, guests 60;
#    lang: language of the game, the host's first, the last one holds for the rest;
#    window: 16:9, 4:3 or 21:9 at the start, the host's first, the last one holds for the rest; 16:9 if not said;
#    nocompare: the screens are not compared, and the summary says so with the reason;
#    seed: of the random player, moments-random*, and of the grid, moments*: without it that draws other arcana each time;
#    cells: only these steps of the test, by name, * for anything, and times: each so often. Such a line gives PARTIAL and never counts as the test; for a list
#    of your own, not for the suites of this folder)
#   include <file>        another suite file, from the same folder
# A line that is there twice runs once, with the longer timeout. Lines that differ in anything else
# than timeout and exclusive are different tests. Within each repeat the lines with the longest timeout start first, so that no
# long run is left over for one lane at the end.
#
# Usage: .\scripts\run-suite.ps1 -Lanes 3 [-Suite default] [-Repeat 2]
#        .\scripts\run-suite.ps1 -Lanes 3 -DryRun        (prints the queue only)
#        .\scripts\run-suite.ps1 -Calibrate              (how many lanes can this PC run?)
#
# The owner may play their own game (GameDir, ExtraDeployDirs) while a suite runs: a save that it changed is a note, no fault.
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [ValidateRange(1, 16)][int]$Lanes = 1,
    [string]$Suite = "default",      # a file, or a name in scripts\suites
    [ValidateRange(1, 100)][int]$Repeat = 2,
    [string]$LaneRoot = "",          # default: <LaneRoot> in local.props, else C:\WoL-Lanes
    [int]$TargetFps = 120,
    [switch]$SkipBuild,
    [ValidateRange(0, 64)][int]$LaneThreads = 0,   # these three as in run-autotest.ps1
    [ValidateSet("BelowNormal", "Normal", "AboveNormal")][string]$Priority = "Normal",
    [switch]$CompareLast,
    [switch]$Calibrate,              # uses every lane that is set up, at most 6; -Repeat runs are averaged
    [string]$BusyScenario = "coop-move-smoke",
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")

function Write-Step($msg) { Write-Host ("[suite {0:HH:mm:ss}] {1}" -f (Get-Date), $msg) }

function New-Entry([string]$scenario) {
    return [pscustomobject]@{ Scenario = $scenario; Instances = 2; Tcp = $false; Profiles = ""; Chaos = ""; Latency = 0; Exclusive = $false; Timeout = 240; Fps = "$TargetFps"; Lang = ""; Window = ""; NoCompare = ""; Seed = ""; Cells = ""; Times = 1; ThenWithoutMod = $false; Run = 1 }
}

function Read-SuiteFile([string]$path) {
    $number = 0
    foreach ($raw in @(Get-Content -LiteralPath $path)) {
        $number++
        $words = @(($raw -replace '#.*$', '').Trim() -split '\s+' | Where-Object { $_ })
        if ($words.Count -eq 0) { continue }
        if ($words[0] -eq 'include') {
            if ($words.Count -ne 2) { throw "${path}:${number}: include needs one file name" }
            $other = Join-Path (Split-Path -Parent $path) $words[1]
            if (-not (Test-Path -LiteralPath $other -PathType Leaf)) { throw "${path}:${number}: suite file not found: $($words[1])" }
            Read-SuiteFile (Resolve-Path -LiteralPath $other).ProviderPath
            continue
        }
        $entry = New-Entry $words[0]
        if ($entry.Scenario -notmatch '^[\w\-]+$') { throw "${path}:${number}: bad scenario name '$($entry.Scenario)'" }
        foreach ($word in @($words | Select-Object -Skip 1)) {
            if ($word -match '^[1-4]$') { $entry.Instances = [int]$word }
            elseif ($word -eq 'tcp') { $entry.Tcp = $true }
            elseif ($word -eq 'exclusive') { $entry.Exclusive = $true }
            elseif ($word -eq 'then-without-mod') { $entry.ThenWithoutMod = $true }
            elseif ($word -match '^profiles=([\w,]+)$') { $entry.Profiles = $Matches[1] }
            elseif ($word -match '^chaos=([^"]+)$') { $entry.Chaos = $Matches[1] }
            elseif ($word -match '^latency=(\d+)$') { $entry.Latency = [int]$Matches[1] }
            elseif ($word -match '^fps=([\d,]+)$') { $entry.Fps = $Matches[1] }
            elseif ($word -match '^lang=([\w,]+)$') { $entry.Lang = $Matches[1] }
            elseif ($word -match '^window=([\d:,]+)$') { $entry.Window = $Matches[1] }
            elseif ($word -match '^nocompare=([\w\-]+)$') { $entry.NoCompare = $Matches[1] }
            elseif ($word -match '^seed=(\d+)$') { $entry.Seed = $Matches[1] }
            elseif ($word -match '^(?:cells|steps)=([^"]+)$') { $entry.Cells = $Matches[1] -replace '\+', ',' }
            elseif ($word -match '^times=(\d+)$') { $entry.Times = [int]$Matches[1] }
            elseif ($word -match '^timeout=(\d+)$') { $entry.Timeout = [int]$Matches[1] }
            else { throw "${path}:${number}: unknown option '$word'" }
        }
        if ($entry.Times -gt 1 -and -not $entry.Cells) { throw "${path}:${number}: times= goes only with cells=" }
        if ($entry.Latency -and ($entry.Chaos -or $entry.Tcp)) { throw "${path}:${number}: latency= does not go with chaos= or tcp" }
        [void](Get-LanePlan "C:\x" 0 $entry.Instances $entry.Profiles $entry.Fps $entry.Lang $entry.Window)   # rejects bad lists now, not mid-suite
        $entry
    }
}

function Get-EntryKey($entry) {
    return "$($entry.Scenario) x$($entry.Instances) tcp=$($entry.Tcp) $($entry.Profiles) $($entry.Chaos) latency=$($entry.Latency) fps=$($entry.Fps) $($entry.Lang) $($entry.Window) nocompare=$($entry.NoCompare) seed=$($entry.Seed)$(if ($entry.Cells) { " cells=$($entry.Cells) times=$($entry.Times)" })"
}

# Each line once, longest timeout first. Sort-Object of PowerShell 5.1 does not keep the order of
# equal lines, hence the line number.
function Get-SuiteOrder($entries) {
    $seen = @{}
    $lines = @(foreach ($e in $entries) {
        $key = Get-EntryKey $e
        if ($seen.ContainsKey($key)) {
            $first = $seen[$key]
            $first.Timeout = [Math]::Max($first.Timeout, $e.Timeout)
            $first.Exclusive = $first.Exclusive -or $e.Exclusive
            $first.ThenWithoutMod = $first.ThenWithoutMod -or $e.ThenWithoutMod
            continue
        }
        $seen[$key] = $e
        [pscustomobject]@{ Entry = $e; Number = $seen.Count }
    })
    $lines | Sort-Object @{ Expression = { $_.Entry.Timeout }; Descending = $true }, Number | ForEach-Object { $_.Entry }
}

function Get-RunArguments($entry, [string]$lane) {
    $a = "-Scenario $($entry.Scenario) -Instances $($entry.Instances) -Lane $lane -LaneRoot `"$LaneRoot`" -TimeoutSec $($entry.Timeout)" +
        " -TargetFps `"$($entry.Fps)`" -SkipBuild -SkipDeploy"
    if ($LaneThreads) { $a += " -LaneThreads $LaneThreads" }
    if ($Priority -ne "Normal") { $a += " -Priority $Priority" }
    if ($CompareLast) { $a += " -CompareLast" }
    if ($entry.Tcp) { $a += " -UseTcp" }
    if ($entry.Profiles) { $a += " -SaveProfiles `"$($entry.Profiles)`"" }
    if ($entry.Lang) { $a += " -Languages `"$($entry.Lang)`"" }
    if ($entry.Window) { $a += " -Window `"$($entry.Window)`"" }
    if ($entry.Chaos) { $a += " -Chaos `"$($entry.Chaos)`"" }
    if ($entry.Latency) { $a += " -LatencyMs $($entry.Latency)" }
    if ($entry.Exclusive) { $a += " -Exclusive" }
    if ($entry.ThenWithoutMod) { $a += " -ThenWithoutMod" }
    if ($entry.Seed) { $a += " -Seed $($entry.Seed)" }
    if ($entry.NoCompare) { $a += " -NoCompare $($entry.NoCompare)" }
    if ($entry.Cells) { $a += " -Cells `"$($entry.Cells)`" -Times $($entry.Times)" }
    return $a
}

# --- Jobs: one run-autotest.ps1 process each --------------------------------

$script:jobNumber = 0

function Start-TestRun($entry, [int]$lane) {
    $script:jobNumber++
    $log = Join-Path $suiteDir ("{0:000}_L{1}_{2}.log" -f $script:jobNumber, $lane, $entry.Scenario)
    $process = Start-Process powershell.exe -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -ArgumentList (
        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'run-autotest.ps1')`" " + (Get-RunArguments $entry $lane))
    [void]$process.Handle   # without this ExitCode is empty later
    $job = [pscustomobject]@{
        Entry = $entry; Lane = $lane; Process = $process; Log = $log; Started = Get-Date
        StopFile = (Get-LanePlan $LaneRoot $lane 2 "").StopFile; Killed = $false
    }
    [void]$jobs.Add($job)
    return $job
}

function Request-Stop($job) {
    if (-not $job.Process.HasExited) { New-Item -ItemType File -Path $job.StopFile -Force | Out-Null }
}

function Get-JobResult($job) {
    $job.Process.WaitForExit()
    $verdict = "ERROR"; $reason = "no verdict in $($job.Log)"; $evidence = ""
    $compare = "NONE"; $compareText = "the run ended before the comparison"; $warnings = @()
    foreach ($line in @(Get-Content -LiteralPath $job.Log)) {
        if ($line -match '^VERDICT: (\w+) \((.*)\)$') { $verdict = $Matches[1]; $reason = $Matches[2] }
        elseif ($line -match '^Evidence: (.+)$') { $evidence = $Matches[1] }
        elseif ($line -match '^COMPARE-WARNING: (.+)$') { $warnings += $Matches[1] }
        elseif ($line -match '^COMPARE: (\w+) ?(.*)$') { $compare = $Matches[1]; $compareText = $Matches[2] }
    }
    if ($job.Killed) { $verdict = "ERROR"; $reason = "the test script hung and was stopped" }
    elseif ($verdict -eq "PASS" -and $job.Process.ExitCode -ne 0) { $verdict = "ERROR"; $reason = "PASS but exit code $($job.Process.ExitCode)" }
    return [pscustomobject]@{
        scenario = $job.Entry.Scenario; instances = $job.Entry.Instances; run = $job.Entry.Run
        transport = $(if ($job.Entry.Tcp) { "tcp" } else { "udp" }); profiles = $job.Entry.Profiles; chaos = $job.Entry.Chaos
        latency = $(if ($job.Entry.Latency) { "latency=$($job.Entry.Latency)" } else { "" })
        rates = $(if ($job.Entry.Fps -match ',') { "fps=$($job.Entry.Fps)" } else { "" }); language = $job.Entry.Lang
        window = $(if ($job.Entry.Window) { "window=$($job.Entry.Window)" } else { "" })
        cells = $(if ($job.Entry.Cells) { "cells=$($job.Entry.Cells)" } else { "" })
        seed = $(if ($job.Entry.Seed) { "seed=$($job.Entry.Seed)" } else { "" })
        lane = $job.Lane; verdict = $verdict; reason = $reason; compare = $compare; compareText = $compareText; warnings = @($warnings)
        seconds = [int]($job.Process.ExitTime - $job.Started).TotalSeconds; runDir = $evidence
    }
}

function Assert-SaveSafe($result) {
    if ($result.reason -match 'real-save-changed|save-sandbox|save-untouched') {
        throw "stopped to protect the real save: $($result.scenario) on L$($result.lane): $($result.reason)"
    }
}

# run-autotest.ps1 limits its own steps; this only catches one that hangs anyway. Its games may
# survive a kill, so the lane is not used again.
function Stop-HungJob($job) {
    $age = ((Get-Date) - $job.Started).TotalSeconds
    $limit = $job.Entry.Timeout + 3600
    if ($age -gt $limit) { Request-Stop $job }
    if ($age -gt $limit + 180 -and -not $job.Process.HasExited) { $job.Killed = $true; $job.Process.Kill() }
}

# One line of a suite file, run any number of times.
function Get-HistoryKey($result) {
    return (@($result.scenario, "x$($result.instances)", $result.transport, $result.profiles, $result.chaos, $result.latency, $result.rates, $result.language, $result.window, $result.seed, $result.cells) | Where-Object { $_ }) -join ' '
}

# Keeps the last 10 verdicts of each suite line, oldest first.
function Read-History {
    $history = @{}
    $file = Join-Path $RunsRoot "history.txt"
    if (Test-Path -LiteralPath $file) {
        foreach ($line in @(Get-Content -LiteralPath $file -Encoding UTF8)) {
            $key, $verdicts = $line -split "`t", 2
            if ($verdicts) { $history[$key] = $verdicts }
        }
    }
    return $history
}

function Add-History($result) {
    $mutex = Enter-NamedMutex "wol-mp-history" 60
    try {
        $history = Read-History
        $key = Get-HistoryKey $result
        $all = @(@($history[$key] -split ' ') + $result.verdict | Where-Object { $_ })
        $history[$key] = ($all | Select-Object -Last 10) -join ' '
        Set-Content -LiteralPath (Join-Path $RunsRoot "history.txt") -Encoding UTF8 -Value @(
            $history.Keys | Sort-Object | ForEach-Object { "$_`t$($history[$_])" })
    }
    finally { Exit-NamedMutex $mutex }
}

# summary.txt is what a person reads: the result, what went wrong, what is flaky and what was
# not compared. Runs that passed are only counted; summary.json has every run.
function Save-Summary([string]$closing) {
    $passed = @($results | Where-Object { $_.verdict -eq "PASS" }).Count
    $lines = @($closing, "$passed of $($results.Count) finished runs passed.")
    foreach ($r in @($results | Where-Object { $_.verdict -ne "PASS" })) {
        $lines += ""
        $lines += "{0,-10} {1} run {2}  L{3} {4}s  {5}" -f $r.verdict, (Get-HistoryKey $r), $r.run, $r.lane, $r.seconds,
            $(if ($r.runDir) { Split-Path -Leaf $r.runDir })
        $lines += "           $($r.reason)"
    }

    $history = Read-History
    $flaky = @(foreach ($key in @($results | ForEach-Object { Get-HistoryKey $_ } | Sort-Object -Unique)) {
        $verdicts = @($history[$key] -split ' ' | Where-Object { $_ })
        if ($verdicts -contains "PASS" -and @($verdicts | Where-Object { $_ -ne "PASS" }).Count -gt 0) {
            "  {0,-40} {1}" -f $key, ($verdicts -join ' ')
        }
    })
    if ($flaky.Count -gt 0) { $lines += @("", "Flaky (last 10 results, newest last):") + $flaky }

    $matched = @($results | Where-Object { $_.compare -eq "MATCH" }).Count
    $differed = @($results | Where-Object { $_.compare -eq "MISMATCH" -or $_.compare -eq "BAD" }).Count
    $lines += @("", "Screens compared: $matched runs matched, $differed differed or could not be compared.")
    $warned = @($results | Where-Object { $_.warnings.Count -gt 0 })
    if ($warned.Count -gt 0) {
        $lines += "WARNINGS in $($warned.Count) runs (long frames):"
        foreach ($r in $warned) { $lines += "  $(Get-HistoryKey $r) run $($r.run) $($r.verdict): $($r.warnings -join '; ')" }
    }
    $full = @($results | Where-Object { $_.compare -eq "FULL" })
    if ($full.Count -gt 0) { $lines += "The computer was too full in $($full.Count) runs, play them again: $(@($full | ForEach-Object { $_.scenario } | Sort-Object -Unique) -join ', ')" }
    # Grouped by cause, so that many runs stay a few lines.
    foreach ($kind in @(@("PARTIAL", "Compared only in part"), @("NONE", "NOT compared"))) {
        foreach ($group in @($results | Where-Object { $_.compare -eq $kind[0] } | Group-Object compareText)) {
            $names = @($group.Group | ForEach-Object { $_.scenario } | Sort-Object -Unique)
            $lines += "$($kind[1]) ($($group.Name)): $($group.Count) runs: $($names -join ', ')"
        }
    }
    Set-Content -LiteralPath (Join-Path $suiteDir "summary.txt") -Value $lines -Encoding UTF8
    ConvertTo-Json -Depth 4 -InputObject ([ordered]@{ closing = $closing; runs = @($results) }) |
        Set-Content -LiteralPath (Join-Path $suiteDir "summary.json") -Encoding UTF8
}

# --- Modes ------------------------------------------------------------------

function Invoke-Queue($queue) {
    $parallel = New-Object System.Collections.ArrayList
    $alone = New-Object System.Collections.ArrayList
    foreach ($e in $queue) { if ($e.Exclusive) { [void]$alone.Add($e) } else { [void]$parallel.Add($e) } }
    $free = New-Object System.Collections.ArrayList
    for ($k = 0; $k -lt $Lanes; $k++) { [void]$free.Add($k) }
    $running = New-Object System.Collections.ArrayList

    while ($parallel.Count + $alone.Count + $running.Count -gt 0) {
        foreach ($job in @($running)) {
            Stop-HungJob $job
            if (-not $job.Process.HasExited) { continue }
            $running.Remove($job)
            if (-not $job.Killed) { [void]$free.Add($job.Lane) }
            $result = Get-JobResult $job
            [void]$results.Add($result)
            Add-History $result
            Write-Step ("{0,-10} {1} run {2} (L{3}, {4}s) {5}" -f $result.verdict, $result.scenario, $result.run, $result.lane, $result.seconds,
                $(if ($result.verdict -ne "PASS") { $result.reason }))
            Save-Summary "still running: $($parallel.Count + $alone.Count + $running.Count) to go"
            Assert-SaveSafe $result
        }
        while ($free.Count -gt 0 -and $parallel.Count -gt 0) {
            $entry = $parallel[0]; $lane = $free[0]
            $parallel.RemoveAt(0); $free.RemoveAt(0)
            [void]$running.Add((Start-TestRun $entry $lane))
        }
        if ($parallel.Count -eq 0 -and $running.Count -eq 0 -and $alone.Count -gt 0 -and $free.Count -gt 0) {
            $entry = $alone[0]; $lane = $free[0]
            $alone.RemoveAt(0); $free.RemoveAt(0)
            [void]$running.Add((Start-TestRun $entry $lane))
        }
        if ($running.Count -eq 0 -and $free.Count -eq 0 -and $parallel.Count + $alone.Count -gt 0) { throw "No usable lane left." }
        Start-Sleep -Seconds 1
    }
}

# Average timing of input-latency on lane 0 while lanes 1..(n-1) loop a normal scenario.
function Measure-Lanes([int]$n) {
    $busy = @{}
    $samples = @()
    for ($r = 1; $r -le $Repeat; $r++) {
        for ($k = 1; $k -lt $n; $k++) { if (-not $busy[$k]) { $busy[$k] = Start-TestRun (New-Entry $BusyScenario) $k } }
        $entry = New-Entry "input-latency"
        $entry.Run = $r
        $job = Start-TestRun $entry 0
        while (-not $job.Process.HasExited) {
            Stop-HungJob $job
            foreach ($k in @($busy.Keys)) { if ($busy[$k].Process.HasExited) { Assert-SaveSafe (Get-JobResult $busy[$k]); $busy[$k] = Start-TestRun (New-Entry $BusyScenario) $k } }
            Start-Sleep -Seconds 1
        }
        $result = Get-JobResult $job
        [void]$results.Add($result)
        Assert-SaveSafe $result
        $hit = @(Get-Content -LiteralPath $job.Log | Where-Object { $_ -match '\] PASS input-delay ' })
        if ($result.verdict -eq "PASS" -and $hit.Count -gt 0 -and $hit[-1] -match 'median=(\d+)ms p95=(\d+)ms .*?(\d+) fps') {
            $samples += [pscustomobject]@{ median = [int]$Matches[1]; p95 = [int]$Matches[2]; fps = [int]$Matches[3] }
        }
    }
    foreach ($job in $busy.Values) { Request-Stop $job }
    foreach ($job in $busy.Values) { while (-not $job.Process.HasExited) { Stop-HungJob $job; Start-Sleep -Seconds 1 } }
    if ($samples.Count -lt $Repeat) { return $null }
    $m = [pscustomobject]@{ Lanes = $n }
    foreach ($name in "median", "p95", "fps") { $m | Add-Member $name ($samples | Measure-Object $name -Average).Average }
    return $m
}

function Invoke-Calibration([int]$max) {
    $solo = Measure-Lanes 1
    if (-not $solo) { throw "input-latency did not pass on its own; nothing to compare with." }
    $text = "{0} lane(s): median {1:N1} ms, p95 {2:N1} ms, {3:N0} fps"
    Write-Step ($text -f 1, $solo.median, $solo.p95, $solo.fps)
    $best = 1
    for ($n = 2; $n -le $max; $n++) {
        $m = Measure-Lanes $n
        if (-not $m) { Write-Step "$n lanes: input-latency did not pass."; break }
        # The log rounds to whole ms, so allow 1 ms of rounding on top of the 10%.
        $ok = $m.median -le $solo.median * 1.1 + 1 -and $m.p95 -le $solo.p95 * 1.1 + 1 -and $m.fps -ge $solo.fps * 0.9
        Write-Step (($text -f $n, $m.median, $m.p95, $m.fps) + $(if ($ok) { "  ok" } else { "  too slow" }))
        if (-not $ok) { break }
        $best = $n
    }
    return $best
}

# --- Main -------------------------------------------------------------------

$jobs = New-Object System.Collections.ArrayList
$results = New-Object System.Collections.ArrayList
$suiteDir = ""
$settings = $null
$exitCode = 1
try {
    $LaneRoot = Resolve-LaneRoot $LaneRoot
    $queue = @()
    if ($Calibrate) {
        $count = 0
        while ($count -lt 6 -and (Test-Path -LiteralPath "$LaneRoot\L$count\i2\WizardOfLegend.exe")) { $count++ }
        if ($count -lt 2) { throw "Calibration needs at least two lanes. Run .\scripts\setup-lane.ps1 for lanes 0-5." }
        $Lanes = $count
        Write-Host "Calibrating with up to $Lanes lanes."
        if ($DryRun) { return }
    }
    else {
        $file = $Suite
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { $file = Join-Path $PSScriptRoot "suites\$Suite.txt" }
        if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Suite not found: $Suite" }
        $entries = @(Get-SuiteOrder @(Read-SuiteFile $file))
        $queue = @(for ($r = 1; $r -le $Repeat; $r++) { foreach ($e in $entries) { $copy = $e.PSObject.Copy(); $copy.Run = $r; $copy } })
        if ($queue.Count -eq 0) { throw "The suite is empty: $file" }
        if ($DryRun) {
            Write-Host "$($queue.Count) runs over $Lanes lane(s), lane folder $LaneRoot"
            foreach ($e in $queue) { Write-Host "  $(Get-RunArguments $e '<k>')" }
            return
        }
    }

    $most = 2
    foreach ($e in $queue) { $most = [Math]::Max($most, $e.Instances) }
    $plans = @(for ($k = 0; $k -lt $Lanes; $k++) { Get-LanePlan $LaneRoot $k $most "" })
    foreach ($plan in $plans) { Assert-LaneReady $plan }

    if (-not $SkipBuild) { Invoke-ModBuild }
    foreach ($plan in $plans) {
        $lock = Lock-Lane $plan
        try { Copy-ModToLane $plan } finally { $lock.Dispose() }
    }

    $suiteDir = Join-Path $RunsRoot ("suite-" + (Get-Date -Format "yyyy-MM-dd_HH-mm-ss"))
    New-Item -ItemType Directory -Path $suiteDir -Force | Out-Null
    $saveSince = [DateTime]::UtcNow
    $saveBefore = Get-RealSaveHashes
    $saveCopy = Copy-RealSaveForRun $saveBefore (Join-Path $suiteDir "real-save-copy")
    if ($saveBefore.Count -eq 0) { Write-Step "WARNING: no real save found in $RealSaveRoot; nothing to guard." }

    $settings = Enter-GameSettings $LaneRoot   # held for the whole suite: put back once, at its end
    $closing = ""
    if ($Calibrate) { $closing = "CALIBRATION: use $(Invoke-Calibration $Lanes) lane(s) (tested up to $Lanes)" }
    else { Invoke-Queue $queue }

    $bad = @($results | Where-Object { $_.verdict -ne "PASS" }).Count
    if (-not $Calibrate) { $closing = "SUITE: $(if ($bad) { 'FAIL' } else { 'PASS' }) ($($results.Count - $bad) of $($results.Count) runs passed)" }
    $changed = @(Compare-SaveHashes $saveBefore (Get-RealSaveHashes))
    # Each run has judged its own games' sandboxes by itself (Assert-SaveSafe ends the suite).
    $judged = Get-SaveJudgement $changed (Test-OwnerPlayed $saveSince)
    if ($judged.Fault) { $closing = "SUITE: FAIL $($judged.Fault); copy from before the suite: $saveCopy; $closing" }
    if ($judged.Note) { Write-Step $judged.Note }
    Save-Summary $closing
    Write-Host ""
    Get-Content -LiteralPath "$suiteDir\summary.txt" | Write-Host
    Write-Host "Summary: $suiteDir\summary.txt"
    try { & (Join-Path $PSScriptRoot "review-pack.ps1") -Path $suiteDir | Out-Host }
    catch { Write-Step "review pack failed: $($_.Exception.Message)" }
    if ($changed.Count -eq 0 -and ($Calibrate -or $bad -eq 0)) { $exitCode = 0 }
}
catch {
    Write-Host "SUITE: ERROR ($($_.Exception.Message))"
    if ($suiteDir) { Save-Summary "SUITE: ERROR ($($_.Exception.Message))" }
    $exitCode = 3
}
finally {
    # After Ctrl+C the test scripts stop their own games and reset their lanes.
    foreach ($job in $jobs) { Request-Stop $job }
    try { [void](Exit-GameSettings $settings) }   # if a run is still ending, it does it
    catch { Write-Step "the game's settings in the registry: $($_.Exception.Message)" }
}
exit $exitCode
