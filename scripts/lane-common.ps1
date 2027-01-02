# Shared by run-autotest.ps1, run-suite.ps1 and setup-lane.ps1. Dot-source it; it only
# defines functions.
#
# A lane is one test run with its own game folders and ports, so several run side by side:
#   <LaneRoot>\L<k>\i<n>   k = lane, n = 1..4, i1 is the host
#   ports 7990+10k (host), 7991+10k (fault proxy), 7992+10k (fault proxy control)
# The real install is never an instance and is never written.
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

Set-StrictMode -Version Latest

$RepoRoot = Split-Path -Parent $PSScriptRoot
$RunsRoot = Join-Path $RepoRoot "autotest-runs"
$BuildDir = Join-Path $RunsRoot "build"
$ModConfigName = "dev.wol.multiplayer.cfg"
$SandboxFolderName = "wol-autotest-sandbox"
$RealSaveRoot = Join-Path $env:USERPROFILE "AppData\LocalLow\Contingent99\Wizard of Legend"

# --- Settings ---------------------------------------------------------------

function Get-LocalProp([string]$name, [string]$default) {
    $file = Join-Path $RepoRoot "local.props"
    if (Test-Path -LiteralPath $file) {
        $xml = New-Object System.Xml.XmlDocument
        $xml.Load($file)
        $node = $xml.SelectSingleNode("//*[local-name()='$name']")
        if ($node -and $node.InnerText.Trim()) { return $node.InnerText.Trim() }
    }
    return $default
}

function Get-GameDir { Get-LocalProp "GameDir" "C:\Program Files (x86)\Steam\steamapps\common\Wizard of Legend" }

# --- The loader -------------------------------------------------------------
# winhttp.dll beside the exe (Unity Doorstop) starts BepInEx. Its version 3 calls a method Main of the preloader and reads
# [UnityDoorstop] targetAssembly; version 4 calls Doorstop.Entrypoint.Start and reads [General] target_assembly. A winhttp.dll
# beside a BepInEx of the other kind starts the game WITHOUT any mod, so a test game would play on the real save. The mod
# manager Gale puts version 3 into the owner's game folder, where BepInEx 5.4.23 stands: so a lane takes its loader from
# LoaderDir (local.props, default the game folder), and no game is copied or started beside a pair that does not fit.

function Get-LoaderDir([string]$gameDir) { return (Get-LocalProp "LoaderDir" $gameDir).TrimEnd('\') }

function Test-FileHolds([string]$file, [string]$text, [System.Text.Encoding]$as) {
    $latin = [System.Text.Encoding]::GetEncoding(28591)
    return $latin.GetString([System.IO.File]::ReadAllBytes($file)).IndexOf($latin.GetString($as.GetBytes($text)), [StringComparison]::Ordinal) -ge 0
}

# 3 or 4, by the argument names that the file holds; 0 = neither.
function Get-LoaderMajor([string]$winhttp) {
    if (Test-FileHolds $winhttp "--doorstop-target-assembly" ([System.Text.Encoding]::Unicode)) { return 4 }
    if (Test-FileHolds $winhttp "--doorstop-target`0" ([System.Text.Encoding]::Unicode)) { return 3 }
    return 0
}

# "" = a game beside the loader files of $loaderDir loads the BepInEx of $bepDir; else why not. -ByArguments: the game is
# told the preloader on its command line, so the settings file does not count.
function Get-LoaderFault([string]$loaderDir, [string]$bepDir, [switch]$ByArguments) {
    $dll = "$loaderDir\winhttp.dll"; $preloader = "$bepDir\BepInEx\core\BepInEx.Preloader.dll"
    if (-not (Test-Path -LiteralPath $dll)) { return "$dll is not there" }
    if (-not (Test-Path -LiteralPath $preloader)) { return "$preloader is not there" }
    $have = Get-LoaderMajor $dll
    if ($have -eq 0) { return "$dll is no loader that the scripts know" }
    # The namespace Doorstop in the preloader's table of names: only BepInEx for version 4 has it.
    $need = $(if (Test-FileHolds $preloader "`0Doorstop`0" ([System.Text.Encoding]::ASCII)) { 4 } else { 3 })
    if ($have -ne $need) { return "$dll is the loader's version $have, but the BepInEx of $bepDir needs version $need (a mod manager replaces that file)" }
    if ($ByArguments) { return "" }
    $ini = "$loaderDir\doorstop_config.ini"
    if (-not (Test-Path -LiteralPath $ini)) { return "$ini is not there" }
    $key = $(if ($have -eq 4) { "target_assembly" } else { "targetAssembly" })
    $lines = @(Get-Content -LiteralPath $ini)
    if (-not ($lines -match "^\s*$key\s*=\s*(\.\\)?BepInEx[\\/]core[\\/]BepInEx\.Preloader\.dll\s*$")) { return "$ini does not name BepInEx\core\BepInEx.Preloader.dll as $key, which the loader's version $have reads" }
    if ($lines -match '^\s*enabled\s*=\s*false\s*$') { return "$ini has the loader switched off" }
    return ""
}

function Assert-LoaderFits([string]$loaderDir, [string]$bepDir, [switch]$ByArguments) {
    $fault = Get-LoaderFault $loaderDir $bepDir -ByArguments:$ByArguments
    if ($fault) { throw "loader: $fault. A game there would start without the mod, on the real save; nothing is copied or started." }
}

function Resolve-LaneRoot([string]$laneRoot) {
    if (-not $laneRoot) { $laneRoot = Get-LocalProp "LaneRoot" "C:\WoL-Lanes" }
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($laneRoot).TrimEnd('\')
    $game = (Get-GameDir).TrimEnd('\')
    if ("$full\".StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase) -or
        "$game\".StartsWith("$full\", [StringComparison]::OrdinalIgnoreCase)) {
        throw "The lane folder must be separate from the real game folder: $full"
    }
    return $full
}

# --- Lane layout ------------------------------------------------------------

# A list with one word per instance, the host's first. Where it ends, the last word holds for the rest
# (or $rest, if given); an empty list is $default for all.
function Expand-PerInstance([string]$what, [string]$list, [int]$instances, [string]$default, [string]$pattern, [string]$rest = "") {
    $words = @($list -split '[,\s]+' | Where-Object { $_ })
    if ($words.Count -gt $instances) { throw "More values for $what ($($words.Count)) than instances ($instances)." }
    foreach ($w in $words) { if ($w -cnotmatch "^($pattern)$") { throw "Unknown $what '$w' ($($pattern -replace '\|', ', '))." } }
    if ($words.Count -eq 0) { $words = @($default) }
    if (-not $rest) { $rest = $words[-1] }
    for ($n = 0; $n -lt $instances; $n++) { if ($n -lt $words.Count) { $words[$n] } else { $rest } }
}

# Every game of a test starts in a window of this size. Without a size on its command line Unity opens a game in the size
# that the registry holds, and every resize of any game on this PC goes there at once.
$WindowShapes = [ordered]@{ "16:9" = "1280x720"; "4:3" = "1024x768"; "21:9" = "1344x576" }

function Get-LanePlan([string]$laneRoot, [int]$lane, [int]$instances, [string]$saveProfiles, [string]$targetFps = "0", [string]$languages = "", [string]$windows = "") {
    $profiles = @(Expand-PerInstance "save profile" $saveProfiles $instances "cleared" "cleared|fresh|advanced" "cleared")
    $rates = @(Expand-PerInstance "frame rate" $targetFps $instances "0" "\d{1,4}")
    $speaks = @(Expand-PerInstance "language" $languages $instances "English" "English|Japanese|Chinese|Spanish|Korean|French|German|Russian")
    $shapes = @(Expand-PerInstance "window shape" $windows $instances "16:9" ($WindowShapes.Keys -join '|'))
    $laneDir = Join-Path $laneRoot "L$lane"
    $list = @(for ($n = 1; $n -le $instances; $n++) {
        $dir = Join-Path $laneDir "i$n"
        [pscustomobject]@{
            Role    = $(if ($n -eq 1) { "host" } else { "client$n" })
            Tag     = "L$lane-i$n"
            Profile = $profiles[$n - 1]
            Fps     = $rates[$n - 1]
            Language = $speaks[$n - 1]
            Shape   = $shapes[$n - 1]
            Window  = $WindowShapes[$shapes[$n - 1]]
            Dir     = $dir
            Exe     = Join-Path $dir "WizardOfLegend.exe"
            Cfg     = Join-Path $dir "BepInEx\config\$ModConfigName"
            Log     = Join-Path $dir "BepInEx\LogOutput.log"
            Process = $null
        }
    })
    return [pscustomobject]@{
        Lane = $lane; Dir = $laneDir; StopFile = Join-Path $laneDir ".stop"
        HostPort = 7990 + 10 * $lane; ProxyPort = 7991 + 10 * $lane; ControlPort = 7992 + 10 * $lane
        Instances = $list
    }
}

function Assert-LaneReady($plan) {
    foreach ($inst in $plan.Instances) {
        if (-not (Test-Path -LiteralPath $inst.Exe) -or -not (Test-Path -LiteralPath $inst.Cfg)) {
            throw "$($inst.Dir) is not set up. Run .\scripts\setup-lane.ps1 -Lane $($plan.Lane) -Instances $($plan.Instances.Count)"
        }
        Assert-LoaderFits $inst.Dir $inst.Dir
    }
}

# Games running from a lane's folders, whoever started them.
function Get-LaneGames([string]$laneDir) {
    return @(Get-Process -Name WizardOfLegend -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith("$laneDir\", [StringComparison]::OrdinalIgnoreCase)
    })
}

# --- Processors -------------------------------------------------------------
# A game wakes one worker thread of the engine for each processor but one, thousands of times a second.
# See docs/BUILDING.md, "How many games fit".

function Get-AllProcessors { [long](([bigint]::Pow(2, [Math]::Min(63, [Environment]::ProcessorCount))) - 1) }

# The processors that share a level 3 cache, one mask for each such group. What moves from one group to another
# has to fetch all it needs anew.
function Get-ProcessorGroups {
    if (-not ('WolProcessors' -as [type])) {
        Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class WolProcessors {
    [DllImport("kernel32.dll")] static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref int bytes);
    public static long[] Groups() {
        const int Row = 32;   // 64 bit: mask, relationship (2 = cache), then the cache's level in the first byte
        int bytes = 0;
        GetLogicalProcessorInformation(IntPtr.Zero, ref bytes);
        IntPtr buffer = Marshal.AllocHGlobal(bytes);
        var masks = new List<long>();
        if (GetLogicalProcessorInformation(buffer, ref bytes))
            for (int at = 0; at + Row <= bytes; at += Row)
                if (Marshal.ReadInt32(buffer, at + 8) == 2 && Marshal.ReadByte(buffer, at + 16) == 3) masks.Add(Marshal.ReadInt64(buffer, at));
        Marshal.FreeHGlobal(buffer);
        masks.Sort((a, b) => ((ulong)a).CompareTo((ulong)b));
        return masks.ToArray();
    }
}
"@
    }
    $groups = [WolProcessors]::Groups()
    if ($groups.Count -eq 0) { $groups = @(Get-AllProcessors) }
    return $groups
}

# The $count lowest processors of a mask.
function Select-Processors([long]$mask, [int]$count) {
    [long]$some = 0
    for ($n = 0; $n -lt 63 -and $count -gt 0; $n++) {
        $bit = [long]1 -shl $n
        if ($mask -band $bit) { $some = $some -bor $bit; $count-- }
    }
    if ($count -gt 0) { throw "There are $count processors too few." }
    return $some
}

# The processors of one lane: $threads of them side by side in one group, lane 0 in the first group, lane 1 in the
# second and so on. When all are given away the next lane shares with lane 0.
function Get-LaneMask([long[]]$groups, [int]$lane, [int]$threads) {
    if ($threads -lt 2 -or $threads % 2) { throw "A lane needs an even number of processors: two are one core." }
    $places = @(foreach ($group in $groups) {
        $left = $group; $inGroup = 0
        while ($true) {
            try { $block = Select-Processors $left $threads } catch { break }
            [pscustomobject]@{ Mask = $block; Order = $inGroup++ }
            $left = $left -band (-bnot $block)
        }
    })
    if ($places.Count -eq 0) { throw "No group of processors has $threads." }
    $number = 0
    foreach ($place in $places) { Add-Member -InputObject $place Number ($number++) }
    $places = @($places | Sort-Object Order, Number)
    return $places[$lane % $places.Count].Mask
}

# Of a program that has ended and whose handle was kept: how long it ran, how many processors it took on average, and
# how much of that in the kernel. A closing game has its exit code before Windows writes down when it ended; until then
# that is the year 1601. One that is still not gone after ten seconds is counted up to now.
function Get-CpuUse($process, $now = $null) {
    [void]$process.WaitForExit(10000)
    $end = $process.ExitTime
    if ($end -lt $process.StartTime) { if ($now) { $end = $now } else { $end = Get-Date } }
    $life = ($end - $process.StartTime).TotalSeconds
    return "{0:0}`t{1:0.00}`t{2:0.00}" -f $life, ($process.TotalProcessorTime.TotalSeconds / $life), ($process.PrivilegedProcessorTime.TotalSeconds / $life)
}

# --- Locks ------------------------------------------------------------------

# The lane belongs to whoever holds its .lock file open. Windows closes the file when the
# owner dies, so a killed run never leaves a stale lock. The file holds the owner's id.
function Lock-Lane($plan) {
    $path = Join-Path $plan.Dir ".lock"
    if (-not (Test-Path -LiteralPath $plan.Dir)) { throw "Lane folder missing: $($plan.Dir) (run .\scripts\setup-lane.ps1 -Lane $($plan.Lane))" }
    try { $lock = New-Object System.IO.FileStream($path, 'OpenOrCreate', 'ReadWrite', 'Read') }
    catch [System.IO.IOException] {
        $owner = "?"
        try {
            $read = New-Object System.IO.FileStream($path, 'Open', 'Read', 'ReadWrite')
            $owner = (New-Object System.IO.StreamReader($read)).ReadToEnd().Trim()
            $read.Dispose()
        } catch { }
        throw "Lane L$($plan.Lane) is in use by process $owner."
    }
    $lock.SetLength(0)
    $bytes = [System.Text.Encoding]::ASCII.GetBytes("$PID")
    $lock.Write($bytes, 0, $bytes.Length)
    $lock.Flush()
    $games = @(Get-LaneGames $plan.Dir)
    if ($games.Count -gt 0) {
        $lock.Dispose()
        throw ("Games from an earlier run are still open in lane L$($plan.Lane). Close them first: Stop-Process -Id " +
            (@($games | ForEach-Object { $_.Id }) -join ','))
    }
    return $lock
}

# Every run holds the gate shared; an exclusive run holds it alone.
function Enter-LaneGate([string]$laneRoot, [bool]$exclusive) {
    $access = 'Read'; $share = 'Read'
    if ($exclusive) { $access = 'ReadWrite'; $share = 'None' }
    $deadline = [DateTime]::UtcNow.AddMinutes(30)
    $told = $false
    while ($true) {
        try { return New-Object System.IO.FileStream((Join-Path $laneRoot ".gate"), 'OpenOrCreate', $access, $share) }
        catch [System.IO.IOException] {
            if ([DateTime]::UtcNow -gt $deadline) { throw "Waited 30 minutes for other lanes to finish." }
            if (-not $told) { Write-Host "[harness] waiting for other lanes to finish..."; $told = $true }
            Start-Sleep -Seconds 2
        }
    }
}

# Machine-wide and recursive. A holder that died hands the mutex over (AbandonedMutexException).
function Enter-NamedMutex([string]$name, [int]$timeoutSec) {
    $mutex = New-Object System.Threading.Mutex($false, "Global\$name")
    $held = $false
    try { $held = $mutex.WaitOne($timeoutSec * 1000) }
    catch [System.Threading.AbandonedMutexException] { $held = $true }
    if (-not $held) { $mutex.Dispose(); throw "Timed out after ${timeoutSec}s waiting for '$name'." }
    return $mutex
}

function Exit-NamedMutex($mutex) {
    if ($mutex) { $mutex.ReleaseMutex(); $mutex.Dispose() }
}

# --- Files ------------------------------------------------------------------

function Test-ReparsePoint([string]$path) {
    return ([int][System.IO.File]::GetAttributes($path) -band [int][System.IO.FileAttributes]::ReparsePoint) -ne 0
}

# Deletes a folder without ever following a link: WizardOfLegend_Data points into the real game.
function Remove-TreeSafe([string]$path) {
    if (-not [System.IO.Directory]::Exists($path)) { return }
    if (Test-ReparsePoint $path) { [System.IO.Directory]::Delete($path, $false); return }
    foreach ($sub in [System.IO.Directory]::GetDirectories($path)) { Remove-TreeSafe $sub }
    foreach ($file in [System.IO.Directory]::GetFiles($path)) {
        [System.IO.File]::SetAttributes($file, [System.IO.FileAttributes]::Normal)
        [System.IO.File]::Delete($file)
    }
    [System.IO.Directory]::Delete($path, $false)
}

function Set-CfgKey([string]$file, [string]$section, [string]$key, [string]$value) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Config not found: $file" }
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($l in @(Get-Content -LiteralPath $file -Encoding UTF8)) { [void]$lines.Add([string]$l) }
    $inSection = $false; $sectionEnd = -1; $replaced = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*\[(.+)\]\s*$') {
            $inSection = ($Matches[1] -eq $section)
            if ($inSection) { $sectionEnd = $i + 1 }
        }
        elseif ($inSection -and $lines[$i] -match ('^\s*' + [regex]::Escape($key) + '\s*=')) {
            $lines[$i] = "$key = $value"; $replaced = $true
        }
    }
    if (-not $replaced) {
        if ($sectionEnd -lt 0) { [void]$lines.Add("[$section]"); $sectionEnd = $lines.Count }
        $lines.Insert($sectionEnd, "$key = $value")
    }
    Set-Content -LiteralPath $file -Value $lines.ToArray() -Encoding UTF8
}

# The player's settings go back to the default that the mod wrote above each: a test that was stopped half way leaves its own behind
# (31 Dec 2026: a name of 32 wide letters, and every later run in that lane failed by the check "layout").
# What each run writes itself stays: [AutoTest], UseUDP, SyncRecord. Returns what it put back.
function Reset-PlayerSettings([string]$cfg) {
    $own = @("UseUDP", "SyncRecord")
    $section = ""; $default = $null; $was = New-Object System.Collections.Generic.List[string]
    $lines = @([System.IO.File]::ReadAllLines($cfg, [System.Text.Encoding]::UTF8))
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match '^\s*\[(.+)\]\s*$') { $section = $Matches[1]; $default = $null }
        elseif ($line -match '^# Default value: ?(.*)$') { $default = $Matches[1].Trim() }
        elseif ($line -match '^(\w+) = ?(.*)$') {
            $key = $Matches[1]; $value = $Matches[2].Trim()
            if ($null -ne $default -and $section -ne "AutoTest" -and $own -cnotcontains $key -and $value -cne $default) {
                $lines[$i] = "$key = $default"
                [void]$was.Add($(if ($key -eq "Password") { $key } else { "$key = $value" }))
            }
            $default = $null
        }
    }
    if ($was.Count -gt 0) { [System.IO.File]::WriteAllLines($cfg, [string[]]$lines, (New-Object System.Text.UTF8Encoding($true))) }
    return $was -join '; '
}

# Leaves the instance as a normal copy: no scenario armed, default transport, the player's settings at their defaults.
function Reset-InstanceConfig([string]$cfg) {
    [void](Reset-PlayerSettings $cfg)
    $off = [ordered]@{ Scenario = ""; ConnectPort = 0; ListenPort = 0; InstanceTag = ""; SaveProfile = "cleared"; TargetFps = 0; Cells = ""; Times = 1; Language = "English"; FaultControlPort = 0; Seed = 1; MomentList = "" }
    foreach ($key in $off.Keys) { Set-CfgKey $cfg "AutoTest" $key $off[$key] }
    Set-CfgKey $cfg "Network" "UseUDP" "true"
}

# --- Build and deploy -------------------------------------------------------

# Whoever builds into a folder keeps everybody out who builds into it or copies from it. Whoever copies from another folder does not wait.
# Until 31 Dec 2026 both asked for the lock of the whole computer: while one lane built for five minutes, no other lane could start a game.
function Enter-BuildLock([string]$dir, [int]$timeoutSec) {
    $full = [System.IO.Path]::GetFullPath($dir).TrimEnd('\').ToLowerInvariant()
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { $sum = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($full)) } finally { $sha.Dispose() }
    return Enter-NamedMutex ("wol-mp-build-" + [BitConverter]::ToString($sum, 0, 8).Replace('-', '')) $timeoutSec
}

# Builds into autotest-runs\build. DeployOnBuild=false: the owner's game folders stay untouched.
function Invoke-ModBuild {
    $mutex = Enter-BuildLock $BuildDir 600
    $turn = $null
    try {
        $turn = Enter-NamedMutex "wol-mp-build" 600   # one build at a time on the whole computer, so that the games keep their cores. Copy-ModToLane never asks for this one
        $projects = @(@("WolMultiplayer\WolMultiplayer.csproj", "mod"), @("tools\NetChaos\NetChaos.csproj", "netchaos"),
            @("tools\SyncCompare\SyncCompare.csproj", "synccompare"), @("tools\WithoutMod\WithoutMod.csproj", "withoutmod"))
        foreach ($p in $projects) {
            $csproj = Join-Path $RepoRoot $p[0]
            if (-not (Test-Path -LiteralPath $csproj)) { continue }
            Write-Host "[harness] Building $($p[1])..."
            $output = @(& dotnet build $csproj -c Debug -p:DeployOnBuild=false -o (Join-Path $BuildDir $p[1]) --nologo)
            if ($LASTEXITCODE -ne 0) {
                $output | Select-Object -Last 15 | Write-Host
                throw "Build failed: $($p[0])"
            }
        }
        # What each patch does in a run (tools/PatchMarks). Without the marks the build is as good, so a failure only shows.
        $game = Get-GameDir
        $output = @(& dotnet run --project (Join-Path $RepoRoot "tools\PatchMarks") -- mark (Join-Path $BuildDir "mod\WolMultiplayer.dll") `
            (Join-Path $game "BepInEx\core") (Join-Path $game "WizardOfLegend_Data\Managed") (Join-Path $BuildDir "marks"))
        $output | Select-Object -Last 3 | Write-Host
        if ($LASTEXITCODE -ne 0) { Write-Host "[harness] This build has no marks of what its patches do." }
    }
    finally { Exit-NamedMutex $turn; Exit-NamedMutex $mutex }
}

function Copy-ModToLane($plan) {
    $dll = Join-Path $BuildDir "mod\WolMultiplayer.dll"
    if (-not (Test-Path -LiteralPath $dll)) { throw "No test build in $BuildDir. Run once without -SkipBuild." }
    $project = Join-Path $RepoRoot "WolMultiplayer"
    $mutex = Enter-BuildLock $BuildDir 600
    try {
        foreach ($inst in $plan.Instances) {
            $plugins = Join-Path $inst.Dir "BepInEx\plugins"
            New-Item -ItemType Directory -Force -Path "$plugins\WolHud" | Out-Null
            Copy-Item -LiteralPath $dll, "$project\lib\LiteNetLib.dll", "$project\lib\System.Runtime.Serialization.dll" -Destination $plugins -Force
            Copy-Item -Path "$project\Assets\WolHud\*.png" -Destination "$plugins\WolHud" -Force
        }
    }
    finally { Exit-NamedMutex $mutex }
}

# --- Real save guard --------------------------------------------------------

# Throws unless this instance will redirect its save. An empty Scenario, or a mod without the
# test sandbox, would be normal play on the player's real save. measure-baseline.ps1 names its own
# plugin, which holds the sandbox there.
function Assert-Sandboxed([string]$gameDir, [string]$tag, [string]$config = $ModConfigName, [string]$plugin = "WolMultiplayer.dll", [string[]]$loader = @("winhttp.dll", "doorstop_config.ini", "BepInEx\core")) {
    $values = @{}; $section = ""
    foreach ($line in @(Get-Content -LiteralPath (Join-Path $gameDir "BepInEx\config\$config") -Encoding UTF8)) {
        if ($line -match '^\s*\[(.+)\]\s*$') { $section = $Matches[1] }
        elseif ($section -eq "AutoTest" -and $line -match '^\s*(\w+)\s*=\s*(.*?)\s*$') { $values[$Matches[1]] = $Matches[2] }
    }
    if (-not $values["Scenario"]) { throw "save-sandbox: no scenario set in $gameDir; it would use the real save." }
    if ($values["InstanceTag"] -cne $tag) { throw "save-sandbox: InstanceTag in $gameDir is '$($values["InstanceTag"])', not '$tag'." }

    foreach ($file in $loader) {
        if (-not (Test-Path -LiteralPath "$gameDir\$file")) { throw "save-sandbox: $file is missing in $gameDir; the mod would not load." }
    }
    # A profile has no winhttp.dll of its own that counts: launch-instance.ps1 holds the one beside the exe against it.
    if ($loader -contains "winhttp.dll") { Assert-LoaderFits $gameDir $gameDir }
    # The sandbox folder name is a UTF-16 string that only Debug builds contain.
    $latin = [System.Text.Encoding]::GetEncoding(28591)
    $marker = $latin.GetString([System.Text.Encoding]::Unicode.GetBytes($SandboxFolderName))
    $dlls = @(Get-ChildItem -LiteralPath "$gameDir\BepInEx\plugins" -Filter $plugin -File -Recurse -ErrorAction SilentlyContinue)
    if ($dlls.Count -eq 0) { throw "save-sandbox: $plugin is not installed in $gameDir." }
    foreach ($dll in $dlls) {
        if ($latin.GetString([System.IO.File]::ReadAllBytes($dll.FullName)).IndexOf($marker, [StringComparison]::Ordinal) -lt 0) {
            throw "save-sandbox: $($dll.FullName) is not a test build with the save sandbox."
        }
        # The name of the class that keeps a test game from signing in to Steam (SteamAway.cs). One that signs in could take an invite or a packet meant for the owner's game.
        if ($latin.GetString([System.IO.File]::ReadAllBytes($dll.FullName)).IndexOf("SteamAway", [StringComparison]::Ordinal) -lt 0) {
            throw "steam: $($dll.FullName) is from before SteamAway and would sign in to Steam as the owner's game does. Build it anew."
        }
    }
}

$SaveChangedLine = '\[AUTOTEST\] note save-changed (.*)$'

# "ok" once the log shows the sandbox of this tag, "waiting" before, else what went wrong.
function Get-SandboxState([string[]]$lines, [string]$tag) {
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST\] FAIL save-sandbox\b.*$') { return $Matches[0] }
    }
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST\] sandbox mode=\S+ path=(.+?) profile=') {
            if ($Matches[1].Contains("/$SandboxFolderName/$tag/")) { return "ok" }
            return "wrong sandbox folder: $($Matches[1])"
        }
    }
    return "waiting"
}

# SHA-256 and write time of everything in the game's data folder, except the tests' own sandbox
# and the game's error logs.
# Files by which the games of a run speak with each other (StageFile.cs). Those of the run before go before the first game starts:
# the games start together, so none of them can do it without taking away what another has just written.
function Clear-StageFiles([int]$lane, [string]$folder = [IO.Path]::GetTempPath()) {
    foreach ($file in @(Get-ChildItem -LiteralPath $folder -Filter "wol-L$lane-*.txt" -File)) {
        if ($file.Name -match "^wol-L$lane-") { Remove-Item -LiteralPath $file.FullName -Force }
    }
}

function New-Launched($process, [string]$tag, [string]$exe, [string]$log) {
    return [pscustomobject]@{ Process = $process; Tag = $tag; Exe = $exe; Log = $log; Since = [DateTime]::UtcNow; LogSince = $null; Proven = $false; Up = $false }
}

# Waits until every one of these games has proven that its save is redirected and has its window, and mutes it. All are looked at in every
# round, so none is unwatched while another is slow. Throws at the first that is not as it must be: the caller stops all it started.
function Wait-GamesUp([object[]]$games, [int]$windowSec = 90, [scriptblock]$windowOf = $null, [scriptblock]$mute = $null, [scriptblock]$now = { [DateTime]::UtcNow }) {
    if (-not $windowOf) { $windowOf = { param($id) [WolDesktop]::WindowOf($id) } }
    if (-not $mute) {
        # Silent for whoever uses the computer. Windows keeps this for each copy of the game, so only its first start is heard for a moment.
        # A computer without a sound device is no reason to fail.
        $mute = {
            param($id)
            try { for ($i = 0; $i -lt 8 -and -not (& (Join-Path $PSScriptRoot "mute-games.ps1") -ProcessId $id); $i++) { Start-Sleep -Milliseconds 250 } }
            catch { Write-Host "the sound could not be switched off: $($_.Exception.Message)" }
        }
    }
    while ($true) {
        foreach ($game in $games) {
            if ($game.Proven) { continue }
            # The sandbox line comes from plugin load, before the game touches a save. Without it the
            # game is on the real save and must go: 15 s after the log starts, 45 s without a log.
            $game.Process.Refresh()
            $exited = $game.Process.HasExited   # read before the log, so a last line is not missed
            if (-not $game.LogSince -and (Test-Path -LiteralPath $game.Log)) { $game.LogSince = & $now }
            $state = Get-SandboxState @(Get-AutotestLines $game.Log) $game.Tag
            if ($state -eq "ok" -or ($state -eq "waiting" -and $exited)) { $game.Proven = $true; continue }   # one that has gone is reported below
            if ($state -ne "waiting") { throw "save-sandbox: $($game.Tag) $state" }
            $late = (& $now) -gt $game.Since.AddSeconds(45) -or ($game.LogSince -and (& $now) -gt $game.LogSince.AddSeconds(15))
            if ($late) { throw "save-sandbox: $($game.Tag) did not log its sandbox in time." }
        }
        foreach ($game in $games) {
            if ($game.Up -or -not $game.Proven) { continue }
            $game.Process.Refresh()
            if ($game.Process.HasExited) { throw "The game quit while starting ($($game.Exe)). Is Steam running?" }
            if ((& $windowOf $game.Process.Id) -ne [IntPtr]::Zero) { $game.Up = $true; continue }
            if ((& $now) -gt $game.Since.AddSeconds($windowSec)) { throw "No game window after ${windowSec}s ($($game.Exe))." }
        }
        if (@($games | Where-Object { -not $_.Up }).Count -eq 0) { break }
        Start-Sleep -Milliseconds 250
    }
    foreach ($game in $games) { [void](& $mute $game.Process.Id) }   # after the proof of all: it can take two seconds a game
}

function Get-RealSaveFiles([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return }
    Get-ChildItem -LiteralPath $root -Force | Where-Object { $_.Name -ne $SandboxFolderName -and $_.Name -notlike "error-*.log" } |
        ForEach-Object { if ($_.PSIsContainer) { Get-ChildItem -LiteralPath $_.FullName -File -Recurse -Force } else { $_ } } | Sort-Object FullName
}

# SHA-256, write time and length of each file. The game saves with File.Create, which fails while anybody reads the file, however it was
# opened. So while the owner's own game runs no file is opened, which is asked again right before each: "-" in the place of the hash.
function Get-RealSaveHashes([string]$root = $RealSaveRoot, [scriptblock]$plays = { Test-OwnerPlays }) {
    $hashes = [ordered]@{}
    foreach ($file in @(Get-RealSaveFiles $root)) {
        $sum = $(if (& $plays) { "-" } else { Get-SharedFileHash $file.FullName })
        $hashes[$file.FullName.Substring($root.Length + 1)] = "$sum $($file.LastWriteTimeUtc.Ticks) $($file.Length)"
    }
    return $hashes
}

function Get-SharedFileHash([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $file = New-Object System.IO.FileStream($path, 'Open', 'Read', 'ReadWrite, Delete')
    try { return [BitConverter]::ToString($sha.ComputeHash($file)).Replace('-', '') }
    finally { $file.Dispose(); $sha.Dispose() }
}

# Copies the files that Get-RealSaveHashes listed into $target and checks the copies.
# Only reads the real folder. Returns $target, or "" if there is nothing to copy. Refuses while the owner's own game runs.
function Copy-RealSave($hashes, [string]$target, [string]$root = $RealSaveRoot, [scriptblock]$plays = { Test-OwnerPlays }) {
    if ($hashes.Count -eq 0) { return "" }
    foreach ($name in $hashes.Keys) {
        if ((& $plays) -or $hashes[$name].StartsWith("- ")) { throw "$OwnerPlaysText, so the real save was not opened and not copied." }
        $copy = Join-Path $target $name
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $copy) | Out-Null
        $from = New-Object System.IO.FileStream((Join-Path $root $name), 'Open', 'Read', 'ReadWrite, Delete')
        try { $to = [System.IO.File]::Create($copy); try { $from.CopyTo($to) } finally { $to.Dispose() } } finally { $from.Dispose() }
        [System.IO.File]::SetLastWriteTimeUtc($copy, (Get-Item -LiteralPath (Join-Path $root $name)).LastWriteTimeUtc)
        if ((Get-SharedFileHash $copy) -ne ($hashes[$name] -split ' ')[0]) {
            throw "Could not make a true copy of the real save ($name); no game was started."
        }
    }
    return $target
}

# The same for a run: without a copy while the owner plays, which is no reason to stop.
function Copy-RealSaveForRun($hashes, [string]$target, [string]$root = $RealSaveRoot, [scriptblock]$plays = { Test-OwnerPlays }) {
    try { return Copy-RealSave $hashes $target $root $plays }
    catch {
        if (-not $_.Exception.Message.StartsWith($OwnerPlaysText)) { throw }
        Write-Host "[harness] $($_.Exception.Message)"
        return ""
    }
}

# A file of which one look has no hash is judged by its write time and length.
function Compare-SaveHashes($before, $after) {
    $names = @(@($before.Keys) + @($after.Keys) | Sort-Object -Unique)
    return @($names | Where-Object {
        $a = "$($before[$_])" -split ' ', 2; $b = "$($after[$_])" -split ' ', 2
        $a.Count -ne 2 -or $b.Count -ne 2 -or $a[1] -cne $b[1] -or ($a[0] -ne $b[0] -and $a[0] -ne "-" -and $b[0] -ne "-")
    })
}

# --- The owner's own game ----------------------------------------------------
# The owner may play on the real save while tests run. Their game has the same name as the tests', so only the place of its exe counts:
# GameDir and ExtraDeployDirs of local.props. One whose place Windows does not tell is not theirs: nothing is let off for it.

$OwnerPlaysText = "The owner's own game runs"
# What the game, Steam and the mod's own backup write into the save folder. Nothing else is the owner's doing.
$OwnerSaveFiles = '^(\d+|wol-mp-backup-[\w-]+)\\(GameData\.gd|GameDataChaos\.gd|GameSettings\.gs|GameVars\.gv|steam_autocloud\.vdf)$'

function Get-OwnerFolders {
    return @(@(Get-GameDir) + @((Get-LocalProp "ExtraDeployDirs" "") -split ';') | ForEach-Object { $_.Trim().Replace('/', '\').TrimEnd('\') } | Where-Object { $_ } | Select-Object -Unique)
}

# $games: objects with Path; default: all that run now.
function Get-OwnerGames([string[]]$folders = @(Get-OwnerFolders), [object[]]$games = @(Get-Process -Name WizardOfLegend -ErrorAction SilentlyContinue)) {
    $own = @($folders | ForEach-Object { "$_\WizardOfLegend.exe" })
    return @($games | Where-Object { $_ -and $_.Path -and $own -contains $_.Path })
}

function Test-OwnerPlays { return @(Get-OwnerGames).Count -gt 0 }

# The profiles of the mod manager Gale: a game that is started with one writes its log there, not beside the exe.
function Get-OwnerProfiles([string]$root = (Get-LocalProp "GaleProfiles" "$env:APPDATA\com.kesomannen.gale\wizard-of-legend\profiles")) {
    return @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
}

# Did it run at any time since then? It runs, or its log was written since: BepInEx writes it from the start of the game to its end.
function Test-OwnerPlayed([DateTime]$sinceUtc, [string[]]$folders = @(Get-OwnerFolders), [scriptblock]$running = { param($f) @(Get-OwnerGames $f).Count -gt 0 }, [string[]]$profiles = @(Get-OwnerProfiles)) {
    if (& $running $folders) { return $true }
    foreach ($folder in @($folders) + @($profiles | Where-Object { $_ })) {
        $log = "$folder\BepInEx\LogOutput.log"
        if ((Test-Path -LiteralPath $log) -and (Get-Item -LiteralPath $log).LastWriteTimeUtc -ge $sinceUtc) { return $true }
    }
    return $false
}

# What a changed real save means. $sandboxes: what Get-SandboxState said of each test game that was started ("<tag> <state>").
# Fault: the tests may have done it. Note: the owner's own game did, as it ran, only files of the game changed, and every test game
# names its own sandbox in its log (and ends itself before it writes anywhere else: GuardWrite in SaveSandbox.cs).
function Get-SaveJudgement([string[]]$changed, [bool]$ownerPlayed, [string[]]$sandboxes = @()) {
    $result = [pscustomobject]@{ Fault = ""; Note = "" }
    $changed = @($changed | Where-Object { $_ })
    if ($changed.Count -eq 0) { return $result }
    $names = $changed -join ', '
    $strange = @($changed | Where-Object { $_ -notmatch $OwnerSaveFiles })
    $loose = @($sandboxes | Where-Object { $_ -and $_ -notmatch ' ok$' })
    if (-not $ownerPlayed) { $result.Fault = "real-save-changed: $names" }
    elseif ($strange.Count -gt 0) { $result.Fault = "real-save-changed: $($strange -join ', ') (the owner's own game ran too, but does not write that)" }
    elseif ($loose.Count -gt 0) { $result.Fault = "real-save-changed: $names (the owner's own game ran too, but a test game did not prove its sandbox: $($loose -join '; '))" }
    else { $result.Note = "The owner played their own game during this run, so the change of the save is theirs: $names. Each test game named its own save folder." }
    return $result
}

# --- The game's settings in the registry -------------------------------------
# Unity keeps the size of the window, full screen or not, and the monitor under the game's name, not its folder: the real
# game shares them with every lane. The first run copies them, the last one to end puts them back. After a kill the
# watcher (put-back-settings.ps1) does it, or else the next run. The copy exists only as long as they are not put back.

$GameSettingsKey = "Software\Contingent99\Wizard of Legend"   # below HKEY_CURRENT_USER
$GameSettingsDir = Join-Path $env:LOCALAPPDATA "wol-autotest"

function Read-GameSettings([string]$key) {
    $open = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($key, $false)
    if (-not $open) { return }
    try {
        foreach ($name in @($open.GetValueNames() | Sort-Object)) {
            [pscustomobject]@{ Name = $name; Kind = "$($open.GetValueKind($name))"
                Data = $open.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames) }
        }
    }
    finally { $open.Dispose() }
}

# Makes the values of a key exactly these: others that are there now go away.
function Write-GameSettings([string]$key, [object[]]$values) {
    $open = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($key, $true)
    if (-not $open) {
        if ($values.Count -eq 0) { return }
        $open = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($key)
    }
    try {
        foreach ($v in $values) {
            $data = $v.Data
            if ($v.Kind -eq "Binary") { $data = [byte[]]$data }
            elseif ($v.Kind -eq "MultiString") { $data = [string[]]$data }
            $open.SetValue($v.Name, $data, [Microsoft.Win32.RegistryValueKind]$v.Kind)
        }
        $names = @($values | ForEach-Object { $_.Name })
        foreach ($name in $open.GetValueNames()) { if ($names -cnotcontains $name) { $open.DeleteValue($name) } }
    }
    finally { $open.Dispose() }
}

function Get-SettingsText([object[]]$values) {
    return @($values | Sort-Object Name | ForEach-Object { "$($_.Name)|$($_.Kind)|$(@($_.Data) -join ',')" }) -join "`n"
}

# Every run holds this file open; Windows closes it when the run is killed.
function Test-SettingsUnused([string]$folder) {
    try { (New-Object System.IO.FileStream("$folder\in-use", 'OpenOrCreate', 'ReadWrite', 'None')).Dispose(); return $true }
    catch [System.IO.IOException] { return $false }
}

# "none" nothing to put back, "in-use" by another run, "games" of a killed run are still open and would write theirs
# when they close, "owner" their own game runs and nobody writes to what it uses, "done". The caller holds the mutex.
function Restore-GameSettings([string]$laneRoot, [string]$key, [string]$folder, [scriptblock]$plays = { Test-OwnerPlays }) {
    $copy = "$folder\game-settings.xml"
    if (-not (Test-Path -LiteralPath $copy)) { return "none" }
    if (& $plays) { return "owner" }
    if (-not (Test-SettingsUnused $folder)) { return "in-use" }
    if (@(Get-LaneGames $laneRoot).Count -gt 0) { return "games" }
    $saved = Import-Clixml -LiteralPath $copy
    if ($saved.Key -cne $key) { throw "$copy belongs to another key: $($saved.Key)" }
    $values = @($saved.Values)
    # Once the owner has played, the rest of the key is newer than the copy.
    if (Test-Path -LiteralPath "$folder\owner-played") { $values = @(Join-WindowValues @(Read-GameSettings $key) $values) }
    Write-GameSettings $key $values
    if ((Get-SettingsText @(Read-GameSettings $key)) -cne (Get-SettingsText $values)) { throw "The game's settings were not put back; the copy is still there: $copy" }
    Remove-Item -LiteralPath $copy -Force
    if (Test-Path -LiteralPath "$folder\owner-played") { Remove-Item -LiteralPath "$folder\owner-played" -Force }
    return "done"
}

# The values that a test changes: width, height, full screen.
function Get-WindowValues([object[]]$values) { return @($values | Where-Object { $_ -and $_.Name -like "Screenmanager *" }) }
function Join-WindowValues([object[]]$rest, [object[]]$window) { return @($rest | Where-Object { $_ -and $_.Name -notlike "Screenmanager *" }) + @(Get-WindowValues $window) }

# Width, height and full screen (1 or 0) as the registry has them, or $null if one is missing.
function Get-WindowShape([object[]]$values) {
    $found = @{}
    foreach ($v in @(Get-WindowValues $values)) { if ($v.Name -match '(Width|Height|Fullscreen)') { $found[$Matches[1]] = [int]$v.Data } }
    if ($found.Count -ne 3) { return $null }
    return "$($found.Width)x$($found.Height) $($found.Fullscreen)"
}

# Is this window what a test leaves there at its start? Tests have windows only, never the full screen.
function Test-StartShape([string]$shape) { return @($WindowShapes.Values | ForEach-Object { "$_ 0" }) -contains $shape }

function Save-Settings([string]$file, [string]$key, [object[]]$values) {
    Export-Clixml -LiteralPath "$file.new" -Depth 4 -InputObject ([pscustomobject]@{ Key = $key; Values = @($values) })
    Move-Item -LiteralPath "$file.new" -Destination $file -Force
}

# One look of the watcher (put-back-settings.ps1, every second), so that the owner's game never starts in a test's window and what they
# choose while they play is kept. Every test game writes its own size there when it starts, changes it or ends.
#   Without the owner's game: their window goes back at once. A test game has its size from its command line and does not read it again.
#   With it: nothing is written. Their choice is told from a test's by their own window ($windows: "<width>x<height> <full screen>" of each of
#   their games): only if the registry says what one of these windows is, it becomes the copy. In doubt the copy stays as it was.
# Says "kept" (a new choice of theirs), "back" or "". The caller holds the mutex.
function Update-OwnerSettings([string]$key, [string]$folder, [bool]$plays, [string[]]$windows = @()) {
    $copy = "$folder\game-settings.xml"
    if (-not (Test-Path -LiteralPath $copy)) { return "" }
    $saved = Import-Clixml -LiteralPath $copy
    if ($saved.Key -cne $key) { throw "$copy belongs to another key: $($saved.Key)" }
    $now = @(Read-GameSettings $key); $shape = Get-WindowShape $now; $had = Get-WindowShape @($saved.Values)
    if ($plays) {
        if (-not (Test-Path -LiteralPath "$folder\owner-played")) { Set-Content -LiteralPath "$folder\owner-played" -Value "" -Encoding ASCII }
        if (-not $shape -or $shape -eq $had -or @($windows) -notcontains $shape) { return "" }
        $values = @(Join-WindowValues @($saved.Values) $now)
        Save-Settings $copy $key $values
        Save-Settings "$folder\owner-window.xml" $key @(Get-WindowValues $values)
        return "kept"
    }
    if (-not $had -or $shape -eq $had) { return "" }
    Write-GameSettings $key @(Join-WindowValues $now @($saved.Values))
    return "back"
}

# Before the first game starts. Keep what it returns for Exit-GameSettings.
function Enter-GameSettings([string]$laneRoot, [string]$key = $GameSettingsKey, [string]$folder = $GameSettingsDir, [bool]$watch = $true) {
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $copy = "$folder\game-settings.xml"
    $mutex = Enter-NamedMutex "wol-mp-game-settings" 120
    try {
        # A copy that is still there after a kill is from before the tests. It stays the one to put back.
        if (-not (Test-Path -LiteralPath $copy)) {
            if (-not (Test-SettingsUnused $folder)) { throw "Another run is on, but its copy of the game's settings is missing: $copy" }
            $values = @(Read-GameSettings $key); $last = "$folder\owner-window.xml"; $shape = Get-WindowShape $values
            # A window of the tests is not taken for the owner's (31 Dec 2026: a copy made where no run had put theirs back held 1280x720).
            if ($shape -and (Test-StartShape $shape)) {
                if (Test-Path -LiteralPath $last) {
                    $own = Import-Clixml -LiteralPath $last
                    if ($own.Key -ceq $key -and (Get-WindowShape @($own.Values)) -ne $shape) {
                        Write-Host "[harness] the registry holds a test's window ($shape); the owner's last one is taken: $(Get-WindowShape @($own.Values))"
                        $values = @(Join-WindowValues $values @($own.Values))
                    }
                }
                else { Write-Host "[harness] WARNING: the window in the registry ($shape) looks like a test's, and no other of the owner's is known." }
            }
            elseif ($shape) { Save-Settings $last $key @(Get-WindowValues $values) }
            Save-Settings $copy $key $values
        }
        $file = New-Object System.IO.FileStream("$folder\in-use", 'OpenOrCreate', 'Read', 'Read')
    }
    finally { Exit-NamedMutex $mutex }
    if ($watch) {
        Start-Process powershell.exe -WindowStyle Hidden -ArgumentList ("-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " +
            "`"$(Join-Path $PSScriptRoot 'put-back-settings.ps1')`" -LaneRoot `"$laneRoot`" -Wait")
    }
    return [pscustomobject]@{ File = $file; LaneRoot = $laneRoot; Key = $key; Folder = $folder }
}

# After the last game has closed: a game writes its size as it closes.
function Exit-GameSettings($hold, [scriptblock]$plays = { Test-OwnerPlays }) {
    if (-not $hold) { return "none" }
    $mutex = Enter-NamedMutex "wol-mp-game-settings" 120
    try {
        $hold.File.Dispose()
        return Restore-GameSettings $hold.LaneRoot $hold.Key $hold.Folder $plays
    }
    finally { Exit-NamedMutex $mutex }
}

# --- Log parsing and verdict ------------------------------------------------

function Get-AutotestLines([string]$log) {
    if (-not (Test-Path -LiteralPath $log)) { return @() }
    return @(Select-String -LiteralPath $log -Pattern '\[AUTOTEST' | ForEach-Object { $_.Line })
}

# "<tag> <state>" (Get-SandboxState) of each game that was started. With $withoutMod: of the games that were started once more without
# the mod, each by its own log, which Invoke-WithoutMod has put into that folder.
function Get-SandboxProofs($instances, [string]$withoutMod = "") {
    foreach ($inst in $instances) {
        if (-not $inst.Process) { continue }
        if ($withoutMod) { "$($inst.Tag) without-mod $(Get-SandboxState @(Get-AutotestLines "$withoutMod\WithoutMod_$($inst.Role).log") $inst.Tag)" }
        else { "$($inst.Tag) $(Get-SandboxState @(Get-AutotestLines $inst.Log) $inst.Tag)" }
    }
}

# A line repeated 12+ times in a row is a wedged action loop. Coverage tags and notes may repeat.
function Get-StuckLine([string[]]$lines) {
    $last = $null; $count = 0
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST-COVERAGE\]|\[AUTOTEST\] note\b') { continue }
        if ($line -ceq $last) { $count++ } else { $last = $line; $count = 1 }
    }
    if ($count -lt 12) { return "" }
    return "identical line x$count -> " + $last.Substring(0, [Math]::Min(140, $last.Length))
}

# Why a game ended before its scenario did, or "". The run cannot pass any more. The other games end by
# themselves within seconds (RunOver.cs in AutoTest).
function Get-EarlyEnd([string[]]$lines) {
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST\] FAIL ((?:exception|scripted-input|sandbox-seed|sandbox-ready) .*)$') {
            return $Matches[1].Substring(0, [Math]::Min(400, $Matches[1].Length))
        }
    }
    return ""
}

# The host has given its result and it is a failed one: its first failed check, else "". What the others still do cannot make the run pass any more, and most of it waits for the
# host. Not for a host that is content: a guest may rightly have more to do then.
function Get-HostFailed([string[]]$lines) {
    $result = $lines | Where-Object { $_ -match '\[AUTOTEST-RESULT\].*\bpassed=\d+\s+failed=\d+' } | Select-Object -Last 1
    if (-not $result -or $result -match '\bfailed=0+\b') { return "" }
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST\] FAIL (.+)$') { return $Matches[1].Substring(0, [Math]::Min(400, $Matches[1].Length)) }
    }
    return "its result line says so"
}

# So long the others may go on after that, in seconds. A brake for a long hang only: the latest result of a guest in the runs of 28 to 30 December came 300 s after the host's,
# and what a guest finds late is worth more than the lane's time.
$HostFailedSec = 330

function Test-HasResult([string[]]$lines) {
    return @($lines -match '\[AUTOTEST-RESULT\].*\bpassed=\d+\s+failed=\d+').Count -gt 0
}

# A game that has closed without a result: when, how, and the last it wrote. An endless recursion ends a game without a word of its own, and the verdict
# said only that a result was missing (moments-random-fight 2026-12-29_18-27-37). $process: ended, its handle kept.
function Get-GoneText([string]$role, $process, [string]$log) {
    $when = ""; $code = "not known"; $runs = $false
    try {
        $runs = -not $process.WaitForExit(10000)
        if ($process.ExitTime -ge $process.StartTime) {
            $when = " {0:0} s after its start, at {1:HH:mm:ss}" -f ($process.ExitTime - $process.StartTime).TotalSeconds, $process.ExitTime
        }
        if ($null -ne $process.ExitCode) {
            $code = "$($process.ExitCode)"
            $means = @{ "C00000FD" = "stack overflow: endless recursion"; "C0000005" = "access violation"; "C0000409" = "ended by Windows after damage to its memory"
                "C000013A" = "closed from outside"; "FFFFFFFF" = "ended by force" }
            $hex = "{0:X8}" -f [int]$process.ExitCode
            if ([int]$process.ExitCode -lt 0) { $code = "0x$hex" }
            if ($means.ContainsKey($hex)) { $code += " ($($means[$hex]))" }
        }
    } catch { }
    $last = @()
    if (Test-Path -LiteralPath $log) {
        $last = @(Get-Content -LiteralPath $log -Tail 12 -Encoding UTF8 | Where-Object { $_.Trim() } | Select-Object -Last 3 |
            ForEach-Object { $_.Trim().Substring(0, [Math]::Min(160, $_.Trim().Length)) })
    }
    $wrote = $(if ($last.Count) { "the last lines of its log: " + ($last -join ' | ') } else { "it wrote no log" })
    # Until 2026-12-31 one that was still running was said to have gone.
    if ($runs) { return "the game of $role was still running after 10 s of waiting for its end; $wrote" }
    return "the game of $role has gone$when, exit code $code; $wrote"
}

# Turns the [AUTOTEST*] lines of all instances into one verdict.
#   $instances: objects with Role ("host", "client2", ...), Lines, and Gone if its game closed by itself without a result (Get-GoneText).
# An instance counts only if it reported, checked something, failed nothing, and its own
# numbers agree with its FAIL lines (also those after the result line). A save failure beats
# everything else, then a game that ended with an error: the others may have no result for that. $needSaveProof: every instance must also log PASS save-untouched, which the
# game leaves out of passed=. "required-tags" may fire on any instance;
# "required-tags-host" must fire on the host and "required-tags-client" on every client.
# A game that sees the real save change says "note save-changed": a fault like FAIL save-untouched, unless the owner's own game ran
# ($ownerPlayed). Which files it may have changed is judged from outside (Get-SaveJudgement).
function Get-RunVerdict([object[]]$instances, [string]$stuck, [bool]$needSaveProof, [bool]$ownerPlayed = $false) {
    $gone = @(); $silent = @(); $empty = @(); $failed = @(); $unsafe = @(); $ended = @()
    $required = @{ any = @(); host = @(); client = @() }
    $residue = @(); $fired = @{}; $hostFailed = ""
    foreach ($inst in $instances) {
        $passSum = 0; $failSum = 0; $results = 0; $failLines = 0; $zero = $false; $proof = $false; $tags = @{}
        foreach ($line in $inst.Lines) {
            if ($line -match '\[AUTOTEST-COVERAGE\]\s+role=\S+\s+tag=([\w.\-+]+)') { $tags[$Matches[1]] = $true }
            elseif ($line -match '\[AUTOTEST\] FAIL\b') {
                $failLines++
                if ($line -match 'FAIL (save-(?:sandbox|untouched)\b.*)$') { $unsafe += "$($inst.Role): $($Matches[1])" }
            }
            elseif ($line -match '\[AUTOTEST\] PASS save-untouched\b') { $proof = $true }
            elseif ($line -match $SaveChangedLine) {
                if ($ownerPlayed) { $proof = $true } else { $unsafe += "$($inst.Role): save-untouched $($Matches[1])" }
            }
            elseif ($line -match '\[AUTOTEST-RESULT\].*\bpassed=(\d+)\s+failed=(\d+)') {
                $results++; $failSum += [int]$Matches[2]
                if ([int]$Matches[1] -eq 0) { $zero = $true }
            }
            elseif ($line -match '\[AUTOTEST\]\s+(required-tags(?:-(host|client))?|residue-tags)\s+(.+)$') {
                $names = @($Matches[3] -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
                if ($Matches[1] -eq 'residue-tags') { $residue += $names }
                elseif ($Matches[1] -eq 'required-tags') { $required.any += $names }
                else { $required[$Matches[2]] += $names }
            }
        }
        $fired[$inst.Role] = @($tags.Keys | Sort-Object)
        $early = Get-EarlyEnd $inst.Lines
        if ($early) { $ended += "$($inst.Role) ended with an error: $early" }
        if ($inst.Role -eq "host") { $hostFailed = Get-HostFailed $inst.Lines }
        if ($failSum -gt 0 -or $failLines -gt 0) {
            $text = "$($inst.Role): $failLines failed check(s)"
            if ($results -gt 0 -and $failSum -ne $failLines) { $text += ", but its result line says $failSum" }
            $failed += $text
        }
        if ($needSaveProof -and $results -gt 0 -and -not $proof -and $failLines -eq 0) { $failed += "$($inst.Role): no PASS save-untouched" }
        if ($results -eq 0) {
            if ($inst.PSObject.Properties['Gone'] -and $inst.Gone) { $gone += $inst.Gone }
            $silent += $inst.Role
        }
        elseif ($zero -and $failSum -eq 0) { $empty += $inst.Role }
    }

    $missing = @(); $unfired = @()
    $wanted = @()
    foreach ($tag in @($required.any | Select-Object -Unique)) { $wanted += , @($tag, "any") }
    foreach ($inst in $instances) {
        $side = $(if ($inst.Role -eq "host") { "host" } else { "client" })
        foreach ($tag in @($required[$side] | Select-Object -Unique)) { $wanted += , @($tag, $inst.Role) }
    }
    $firedAnywhere = @($fired.Values | ForEach-Object { $_ })
    foreach ($w in $wanted) {
        if ($w[1] -eq "any") { $ok = $firedAnywhere -ccontains $w[0]; $label = $w[0] }
        else { $ok = $fired[$w[1]] -ccontains $w[0]; $label = "$($w[0]) ($($w[1]))" }
        if ($ok) { continue }
        if ($residue -ccontains $w[0]) { $unfired += $label } else { $missing += $label }
    }

    # Where a game without a result stood (AutoTestRunner.SayWhereItStands).
    $stood = @(foreach ($inst in $instances) {
        if ($silent -notcontains $inst.Role) { continue }
        $last = $inst.Lines | Where-Object { $_ -match '\[AUTOTEST\] note waits ' } | Select-Object -Last 1
        if ($last) { "$($inst.Role) waits " + ($last -replace '^.*?\[AUTOTEST\] note waits ', '') }
    })

    $problems = @($failed)
    if ($missing.Count -gt 0) { $problems += "required tags did not fire: " + ($missing -join ', ') }
    if ($unsafe.Count -gt 0) { $verdict = "FAIL"; $code = 1; $reason = $unsafe -join '; ' }
    elseif ($ended.Count -gt 0) {
        $verdict = "FAIL"; $code = 1
        if ($silent.Count -gt 0) { $problems += "no result from " + ($silent -join ', ') }
        $reason = ($ended + $problems) -join '; '
    }
    elseif ($hostFailed -and $silent.Count -gt 0) {
        # The harness has ended the others itself, or they hung: either way the host's failed check is what the run found.
        $verdict = "FAIL"; $code = 1
        $reason = (@("host failed: $hostFailed") + $problems + $gone + @("no result from " + ($silent -join ', ')) + $stood) -join '; '
    }
    elseif ($gone.Count -gt 0) {
        $verdict = "FAIL"; $code = 1
        $reason = ($gone + @("no result from " + ($silent -join ', ')) + $stood + $problems) -join '; '
    }
    elseif ($stuck) { $verdict = "STUCK"; $code = 4; $reason = $stuck }
    elseif ($silent.Count -gt 0) {
        $verdict = "INCOMPLETE"; $code = 2
        $reason = (@("no result from " + ($silent -join ', ')) + $stood + $failed) -join '; '
    }
    elseif ($failed.Count -gt 0) { $verdict = "FAIL"; $code = 1; $reason = $problems -join '; ' }
    elseif ($empty.Count -gt 0) { $verdict = "INCOMPLETE"; $code = 2; $reason = "nothing was checked on " + ($empty -join ', ') }
    elseif ($missing.Count -gt 0) { $verdict = "FAIL"; $code = 1; $reason = $problems -join '; ' }
    else { $verdict = "PASS"; $code = 0; $reason = "all $($instances.Count) instances reported, no failed checks, coverage met" }
    return [pscustomobject]@{
        Verdict = $verdict; ExitCode = $code; Reason = $reason; Fired = $fired; ResidueNotFired = $unfired
    }
}

# A fault test proves nothing if the fault was not there. Delay and dropouts are measured by the
# game; packet loss and a narrow line can only be seen in the log of the fault tool.
# Returns "" or what is missing. $lines: the log, $settings: "base" of the profile.
function Get-MissingFault([string[]]$lines, $settings) {
    $value = @{ lossPct = 0; bandwidthKbps = 0; delayMs = 0; jitterMs = 0 }
    foreach ($p in $settings.PSObject.Properties) { $value[$p.Name] = $p.Value }
    if ($value.lossPct -gt 0 -and @($lines -match ' drop loss$').Count -eq 0) { return "no packet was lost" }
    if ($value.bandwidthKbps -gt 0) {
        # Packets that waited for the line arrive later than delay and jitter explain.
        $usual = $value.delayMs + $value.jitterMs + 5
        $culture = [System.Globalization.CultureInfo]::InvariantCulture
        foreach ($line in $lines) {
            if ($line -match ' drop queue$') { return "" }
            if ($line -match ' deliver \+([\d.]+)$' -and [double]::Parse($Matches[1], $culture) -gt $usual) { return "" }
        }
        return "no packet ever waited for the narrow line"
    }
    return ""
}

# Folds the result of compare-run.ps1 into a run's verdict. A difference, or recordings that
# cannot be compared, fail a run that passed and are added to the reason of one that did not.
# What the recorder says it cannot record. The comparer takes a kind that nobody recorded for one that
# never happened, so such a run proves nothing.
# A part of the mod that did not start: the run then tested something that players do not get.
function Get-LostFeatures([string[]]$lines) {
    @($lines | ForEach-Object {
        if ($_ -match '^\[Error.*\[(?:Feature\] |Patch\] Deferred patch FAILED: )([^:\s]+)') { $Matches[1] }
    } | Sort-Object -Unique) -join ', '
}

# How long the mod's own part of closing the game took, if it is too long: the player looks at a window that does not go.
# It should be well under a second; the limit leaves room for a busy computer.
$SlowQuitMs = 10000
function Get-SlowQuit([string[]]$lines) {
    $longest = 0
    foreach ($line in $lines) {
        if ($line -match '\[Quit\] .*\. After (\d+) ms\.' -and [int]$Matches[1] -gt $longest) { $longest = [int]$Matches[1] }
    }
    if ($longest -gt $SlowQuitMs) { "$longest ms" } else { "" }
}

# A frame stage or a message of the mod that threw: what it does was left out there. A scenario that brings one
# about says so before, with the start of the text after "Stage '" or "msg ": [AUTOTEST] note provokes <text>
# The lines are those of ONE game: what one announces does not excuse the others.
function Get-ModFaults([string[]]$lines) {
    $announced = @()
    @($lines | ForEach-Object {
        if ($_ -match '\[AUTOTEST\] note provokes (\S.*)$') { $announced += $Matches[1].Trim() }
        elseif ($_ -match "\[Pump\] Stage '([^']+)' failed" -or $_ -match '\[Net\] Error handling msg (0x[0-9A-Fa-f]{2} len=\d+)' -or $_ -match "\[Wire\] '([^']+)' does not fit") {
            $what = $Matches[1]
            if (-not @($announced | Where-Object { $what.StartsWith($_, [StringComparison]::Ordinal) })) { $what }
        }
    } | Sort-Object -Unique) -join ', '
}

# What no log and no recording may hold: players send those along. A test game writes its password, join secret and session token
# into this file (AutoTest/RunSecrets.cs); it is read here and deleted.
$SecretsFile = "BepInEx\wol-run-secrets.txt"
$LeastSecretLength = 4   # shorter ones stand in any text by chance

# Every way in which code may have written one.
function Get-SecretForms([string]$kind, [string]$value) {
    if ($kind -ne "session-token") {
        if ($value.Length -lt $LeastSecretLength) { return }
        # The files are read byte by byte.
        [System.Text.Encoding]::GetEncoding(28591).GetString([System.Text.Encoding]::UTF8.GetBytes($value))
        return
    }
    $bytes = [BitConverter]::GetBytes([uint64]$value)
    $value
    [BitConverter]::ToInt64($bytes, 0).ToString([System.Globalization.CultureInfo]::InvariantCulture)
    $turned = [byte[]]@($bytes); [Array]::Reverse($turned)
    foreach ($order in @($bytes, $turned)) {
        $dashed = [BitConverter]::ToString([byte[]]$order)
        $plain = $dashed.Replace("-", "")
        $dashed; $dashed.ToLowerInvariant(); $plain; $plain.ToLowerInvariant()
    }
}

# "" or which secret stands in which file, never the secret itself. $list: the lines "<kind> TAB <value>" of all games of the run.
function Find-Secrets([string[]]$list, [string[]]$files) {
    $forms = New-Object System.Collections.Hashtable ([StringComparer]::Ordinal)   # by the text to look for; @{} takes A for a
    foreach ($line in $list) {
        $kind, $value = $line -split "`t", 2
        if ($kind -eq "start" -or -not $value) { continue }
        foreach ($form in @(Get-SecretForms $kind $value)) { $forms[$form] = $kind }
    }
    if ($forms.Count -eq 0) { return "" }
    $overlap = ($forms.Keys | Measure-Object -Property Length -Maximum).Maximum - 1
    $buffer = New-Object char[] (4MB)
    $found = @(foreach ($file in $files) {
        $stream = New-Object System.IO.FileStream($file, "Open", "Read", "ReadWrite")
        $reader = New-Object System.IO.StreamReader($stream, [System.Text.Encoding]::GetEncoding(28591), $false)
        try {
            $rest = ""
            while (($n = $reader.ReadBlock($buffer, 0, $buffer.Length)) -gt 0) {
                $text = $rest + (New-Object string($buffer, 0, $n))
                foreach ($form in $forms.Keys) {
                    if ($text.IndexOf($form, [StringComparison]::Ordinal) -ge 0) { "$($forms[$form]) in $(Split-Path -Leaf $file)" }
                }
                $rest = $text.Substring([Math]::Max(0, $text.Length - $overlap))
            }
        }
        finally { $reader.Dispose() }
    })
    return (@($found | Sort-Object -Unique) -join ", ")
}

# The log stays in the player's folder and is sent along. A host's line of every frame made it grow by 25 MB an hour once (versus-match-air
# 2026-12-27_12-59-53: "round over", 79412 times); whole runs with three wizards write 1.7 MB an hour. What only test builds write does not count.
$MostLogMBPerHour = 5
$LeastLogSeconds = 600   # of play: before that the start of the game weighs too much

# "" or how much it grew. $lines: the log of one game.
function Get-LogGrowthFault([string[]]$lines, [double]$seconds) {
    if ($seconds -lt $LeastLogSeconds) { return "" }
    [long]$size = 0
    $often = @{}
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST') { continue }
        $size += $line.Length + 2
    }
    $rate = $size / 1MB / $seconds * 3600
    if ($rate -le $MostLogMBPerHour) { return "" }
    foreach ($line in $lines) { if ($line -notmatch '\[AUTOTEST') { $often[($line -replace '[-\d.]+', '#')]++ } }
    $most = $often.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1
    $name = $most.Key.Substring(0, [Math]::Min(80, $most.Key.Length))
    return [string]::Format([System.Globalization.CultureInfo]::InvariantCulture, "{0:0.0} MB an hour, at most {1}; {2} times: {3}", $rate, $MostLogMBPerHour, $most.Value, $name)
}

# A test build logs the size of its window once it is up. "" or what is wrong with it.
function Get-WindowFault([string[]]$lines, [string]$wanted) {
    foreach ($line in $lines) {
        if ($line -match '\[AUTOTEST\] note window (\d+x\d+)') { return $(if ($Matches[1] -eq $wanted) { "" } else { "$($Matches[1]) instead of $wanted" }) }
    }
    return "size not logged"
}

# A full disk cuts logs and recordings short, and the checks then blame the mod. A long run writes about 100 MB; several lanes run at once.
$LeastFreeDiskGB = 5
function Get-DiskFault([string]$drive, [long]$free) {
    if ($free -ge $LeastFreeDiskGB * 1GB) { return "" }
    return "drive $drive has $([Math]::Floor($free / 1MB)) MB free, a run needs $LeastFreeDiskGB GB"
}

function Assert-DiskSpace([string[]]$folders) {
    foreach ($root in @($folders | ForEach-Object { [System.IO.Path]::GetPathRoot($_) } | Sort-Object -Unique)) {
        $fault = Get-DiskFault $root ([System.IO.DriveInfo]$root).AvailableFreeSpace
        if ($fault) { throw "Not started: $fault." }
    }
}

function Get-RecorderGaps([string[]]$lines) {
    @($lines | ForEach-Object {
        if ($_ -match '\[Recorder\] (\S+) (?:not found; not recorded|could not be hooked)') { $Matches[1] }
        elseif ($_ -match '\[Recorder\] Could not write a recording') { "a file could not be written" }
    } | Sort-Object -Unique) -join ', '
}

# A run with -Cells tried only some steps of its test, so it is never the test's PASS, nor its FAIL: a word of its own, which
# nothing counts. Its folder ends with $StepsMark, so that no list takes it for a run of the test either. Only a real save that was
# changed stays FAIL. Exit code: 5 where the steps are good, else as without -Cells.
$StepsMark = "+steps"

# What the host says of each chosen step at its end: "<step> passed 4 of 5". Written to steps.txt of the run.
function Get-StepSums([string[]]$lines) { return @($lines | ForEach-Object { if ($_ -match '\[AUTOTEST-STEP\] (.+)$') { $Matches[1].Trim() } }) }

# "" or why single steps of this scenario cannot be asked for, read from its source before anything is built or started. Whether a name
# is one of a step is known only in the game, which says so before the first step.
function Get-StepsFault([string]$scenario, [string]$folder) {
    foreach ($file in @(Get-ChildItem -LiteralPath $folder -Filter *.cs)) {
        $text = [System.IO.File]::ReadAllText($file.FullName)
        $at = $text.IndexOf("[Scenario(`"$scenario`"")
        if ($at -lt 0) { continue }
        $class = $text.IndexOf(" class ", $at)
        $end = $(if ($class -ge 0) { $text.IndexOf("`n    [Scenario(", $class) } else { -1 })
        $own = $(if ($end -ge 0) { $text.Substring($at, $end - $at) } else { $text.Substring($at) })
        if ($own -match 'override (System\.)?Func<IEnumerable<string>>\??\s+StepNames') { return "" }
        return "the steps of $scenario cannot be played alone ($($file.Name) has no StepNames; docs\BUILDING.md, Some steps alone)"
    }
    return "the steps of $scenario cannot be played alone (docs\BUILDING.md, Some steps alone)"
}

function Get-PartVerdict($verdict, [string]$cells, [string[]]$sums = @()) {
    if (-not $cells.Trim() -or $verdict.Reason -match 'save-sandbox|save-untouched') { return $verdict }
    # Not the word that a whole test ends with: a list that looked for it anywhere in the line took such a run for green.
    $gave = $(if ($verdict.Verdict -eq "PASS") { "were good" } else { "gave $($verdict.Verdict)" })
    $short = @($sums | Where-Object { $_ -match ' passed (\d+) of (\d+)' -and $Matches[1] -ne $Matches[2] })
    $each = $(if ($sums.Count) { " ($($sums.Count) steps$(if ($short.Count) { "; $($short -join '; ')" }))" } else { "" })
    $verdict.Reason = "only the steps '$cells', never the result of the test. They $gave${each}: $($verdict.Reason)"
    if ($verdict.Verdict -eq "PASS") { $verdict.ExitCode = 5 }
    $verdict.Verdict = "PARTIAL"
    return $verdict
}

# What the owner of this computer may play beside a test: names of programs, or whole paths (their own Wizard of Legend, whose name the tests' games have too), one a line, in shares-computer.txt of the lane folder (not in the repository). No file: nothing is looked for.
# Only these names are looked for, and only a name and the share of the looks in which it was there are noted (beside.txt of the run folder).
function Get-SharedNames([string]$root) {
    $file = Join-Path $root "shares-computer.txt"
    if (-not (Test-Path -LiteralPath $file)) { return @() }
    return @(Get-Content -LiteralPath $file | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^([A-Za-z]:[\\/].+\.exe|[A-Za-z0-9 ._-]+)$' })
}

# A path counts only for a program started from there.
function Test-SharedProgram([string]$name, [object[]]$running = $null) {
    $path = $(if ($name -match '^[A-Za-z]:') { $name.Replace('/', '\') } else { "" })
    if ($null -eq $running) { $running = @(Get-Process -Name $(if ($path) { [IO.Path]::GetFileNameWithoutExtension($path) } else { $name }) -ErrorAction SilentlyContinue) }
    if ($path) { return @($running | Where-Object { $_.Path -eq $path }).Count -gt 0 }
    return $running.Count -gt 0
}

function Add-SharedLook([hashtable]$seen, [string[]]$names, [scriptblock]$there = { param($n) Test-SharedProgram $n }) {
    if ($names.Count -eq 0) { return }
    $seen["looks"] = 1 + [int]$seen["looks"]
    $here = @($names | Where-Object { & $there $_ } | ForEach-Object { if ($_ -match '^[A-Za-z]:') { [IO.Path]::GetFileNameWithoutExtension($_) } else { $_ } } | Select-Object -Unique)
    foreach ($name in $here) { $seen["is $name"] = 1 + [int]$seen["is $name"] }
}

# One line for each that was there: its name, a tab, percent of the looks.
function Get-SharedLines([hashtable]$seen) {
    return @($seen.Keys | Where-Object { $_ -like "is *" } | Sort-Object | ForEach-Object { "{0}`t{1:0}" -f $_.Substring(3), (100.0 * $seen[$_] / $seen["looks"]) })
}

# For the comparison: those that were there for at least half of the run.
function Get-SharedText([string]$run) {
    $file = Join-Path $run "beside.txt"
    if (-not (Test-Path -LiteralPath $file)) { return "" }
    return @(Get-Content -LiteralPath $file | ForEach-Object { ,($_ -split "`t") } | Where-Object { $_.Count -eq 2 -and [int]$_[1] -ge 50 } | ForEach-Object { "$($_[0]) $($_[1]) %" }) -join ", "
}

function Add-CompareResult($verdict, [string]$status, [string]$text) {
    # Neither good nor a fault: played again. Whoever does that lets it go twice in a row at most; then it counts, so that a change that slows the game cannot hide.
    if ($status -eq "FULL" -and $verdict.Verdict -eq "PASS") {
        $verdict.Verdict = "INCOMPLETE"; $verdict.ExitCode = 2; $verdict.Reason = "the computer was too full, play it again: $text"
    }
    if ($status -ne "MISMATCH" -and $status -ne "BAD") { return $verdict }
    $why = "screens differ: $text"
    if ($status -eq "BAD") { $why = "screens could not be compared: $text" }
    if ($verdict.Verdict -eq "PASS") {
        $verdict.Verdict = "FAIL"; $verdict.ExitCode = 1; $verdict.Reason = $why
    }
    else { $verdict.Reason += "; $why" }
    return $verdict
}
