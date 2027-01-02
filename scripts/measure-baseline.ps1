# Measures two versions of the mod against each other, e.g. upstream and this repository, and writes
# one table for the pull request. NOT part of a suite: it needs the PC for itself.
#
# Both versions are built as Release from copies of their sources. Beside each lies the same plugin
# (tools\BaselineProbe): it redirects the save, plays the same session with scripted buttons and measures.
# Sessions alternate theirs, ours, ours, theirs, ..., so a warm PC favours nobody.
#
# It starts games in a lane of its own (default L8, set up on the first run), only while no other lane
# runs and no game is open. Steam must be running. The real save is copied first and compared after
# every session; any change ends the run.
#
# Usage: .\scripts\measure-baseline.ps1 -Theirs <folder> [-Ours <folder>] [-Players 2,4] [-Repeat 3]
#        ... -DryRun      builds both and checks everything, starts no game
#        ... -Phases "fight90-free fight90-free-parts fight90-120-look"      only these situations, for one question: where does the time go?
#            "-parts": the time of each part of a frame, of the game's methods and of our stages. "-look": what is on the screen.
#            Both cost time themselves, so such a phase gives no frame rate. The slowest frames of all others stand at the end of the table.
#        ... -Still "Knight,Rogue"   plays a third version, "still": ours, with these enemies not acting on a guest's screen, as in 1.1.0
#        .\scripts\measure-baseline.ps1 -SelfTest                (checks the table, no game, no build)
#        .\scripts\measure-baseline.ps1 -Table <run folder>      (writes the table of a run again)
#        .\scripts\measure-baseline.ps1 -Zip <WolMultiplayer-vX.Y.Z.zip> [-Lane 8]
#        .\scripts\measure-baseline.ps1 -Zip <for-Thunderstore-only.zip> -Loader <folder> [-Lane 10] [-ArgumentsTwice]
#
# -Zip measures nothing: it tries the file that players get (make-release.ps1). The zip is unpacked into two clean copies of the game, which
# play one session: first room, a floor, a fight on it. Good: both games were in both places, no error stands in either log, the pictures are
# loaded. About 3 minutes; other lanes may run meanwhile. The last line is "ZIP: PASS" or "ZIP: FAIL (why)", the exit code 0 or 1.
# With -Loader (the unpacked BepInExPack_of_Legend, not ours to keep in the repository) it is the package for mod managers, installed and started as a manager does it:
# the loader and the mod in a profile folder with blanks in its name, beside the game only winhttp.dll, and the loader's arguments. A second BepInEx beside the game,
# with the same test save, would load if the arguments were not followed: then the run fails, and never on the real save. The lane is set up anew afterwards.
# The mod must also notice that it was started like that ("Set Up Steam Invites"). -ArgumentsTwice gives the loader its arguments twice, as a manager does it that
# starts through Steam when the line is in the launch options there already.
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [string]$Theirs = "",            # source tree of the other version (holds WolMultiplayer\)
    [string]$Ours = "",              # source tree of our version; default: this repository
    [ValidateRange(2, 4)][int[]]$Players = @(2, 4),
    [ValidateRange(1, 9)][int]$Repeat = 3,
    [ValidateRange(4, 60)][int]$Seconds = 6,   # measured per situation
    [ValidateRange(0, 15)][int]$Lane = 8,
    [string]$LaneRoot = "",
    [switch]$DryRun,
    [switch]$SelfTest,
    [string]$Table = "",
    [string]$Phases = "",            # instead of the full list
    [string]$Still = "",             # enemy types, separated by commas
    [string]$Zip = "",               # the file for players, to be tried
    [switch]$ArgumentsTwice,
    [string]$Loader = ""             # with the package for mod managers: the folder that holds the pack's winhttp.dll and BepInEx
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")

$ProbeConfig = "dev.wol.baseline.cfg"
$ProbePlugin = "BaselineProbe.dll"
# The full list for two players, a shorter one for more. Bad lines are measured in the first room: there
# nothing else happens that could hide them.
$PhasesTwo = "room-60 room-120 room-free room-120-d100 room-120-d200 room-120-l5 floor50-120 floor50-free floor90-free fight-120 fight-free versus-120 versus-free"
$PhasesMore = "room-120 floor50-free floor90-free fight-120 fight-free versus-120"
$PhasesZip = "room-120 floor50-120 fight-120"
$TextValues = "types", "slowest", "parts", "methods", "stages", "seen"
$Culture = [System.Globalization.CultureInfo]::InvariantCulture

function Write-Step($msg) { Write-Host "[baseline] $msg" }

function Get-Phases([int]$count) { if ($Zip) { return @($PhasesZip -split ' ') }; if ($Phases) { return @($Phases.Trim() -split '\s+') }; return @($(if ($count -eq 2) { $PhasesTwo } else { $PhasesMore }) -split ' ') }

# theirs, ours, ours, theirs, theirs, ours: in every pair the other one begins. With the third version: each is once the first, the second and the last.
function Get-Sessions([int[]]$sizes, [int]$repeat, [bool]$withStill = $false) {
    $list = @()
    for ($r = 1; $r -le $repeat; $r++) {
        foreach ($size in $sizes) {
            $order = $(if ($withStill) { $all = "theirs", "ours", "still"; @(0, 1, 2 | ForEach-Object { $all[($_ + $r - 1) % 3] }) }
                elseif ($r % 2 -eq 1) { @("theirs", "ours") } else { @("ours", "theirs") })
            foreach ($version in $order) { $list += [pscustomobject]@{ Version = $version; Players = $size; Repeat = $r; Name = "r${r}_p${size}_$version" } }
        }
    }
    return $list
}

# From how long starts and level changes took in the runs of the test suites.
function Get-ExpectedMinutes($sessions, [int]$seconds) {
    $sum = 0
    foreach ($s in $sessions) {
        $phases = Get-Phases $s.Players
        $sum += 14 * $s.Players + 65 + $phases.Count * ($seconds + 2.5) + 5 * @($phases -match '-[dl]\d+$').Count
    }
    return [int][Math]::Ceiling($sum / 60)
}

# --- Results ----------------------------------------------------------------

# Reads one session: phases as hashtables by "phase|instance", and when each place was ready.
function Read-Session([string]$dir, [int]$count) {
    $result = [pscustomobject]@{ Phases = @{}; Ready = @{}; Load = @{}; Pictures = @{}; Problems = @(); Done = 0 }
    for ($i = 1; $i -le $count; $i++) {
        $file = Join-Path $dir "i$i.tsv"
        if (-not (Test-Path -LiteralPath $file)) { $result.Problems += "game $i wrote nothing"; continue }
        foreach ($line in @(Get-Content -LiteralPath $file)) {
            $part = $line -split "`t"
            if ($part.Count -lt 3) { continue }
            $at = [double]::Parse($part[0], $Culture)
            switch ($part[1]) {
                "ready" { $result.Ready["$($part[2])|$i"] = $at }
                "load" { $result.Load[$part[2]] = $at }
                "pictures" { $result.Pictures[$i] = $part[2] }
                "problem" { $result.Problems += "game ${i}: $($part[2])" }
                "done" { $result.Done++ }
                "phase" {
                    $values = @{}
                    foreach ($p in $part[3..($part.Count - 1)]) {
                        $k, $v = $p -split '=', 2
                        $values[$k] = $(if ($TextValues -contains $k) { $v } else { [double]::Parse($v, $Culture) })
                    }
                    $result.Phases["$($part[2])|$i"] = $values
                }
            }
        }
    }
    return $result
}

function Get-Mean([double[]]$v) { if ($v.Count -eq 0) { return $null }; return ($v | Measure-Object -Average).Average }

function Get-Median([double[]]$v) {
    if ($v.Count -eq 0) { return $null }
    $s = @($v | Sort-Object); $m = [int][Math]::Floor($s.Count / 2)
    if ($s.Count % 2) { return $s[$m] }
    return ($s[$m - 1] + $s[$m]) / 2
}

function Get-TypeBytes([string]$types, [string]$name) {
    foreach ($t in $types -split ',') { $p = $t -split ':'; if ($p[0] -eq $name) { return [double]$p[2] } }
    return 0
}

# "name:a:b,..." as rows "<game>: <what> <name><unit>", the last number of each.
function Add-Named($rows, [string]$game, [string]$what, [string]$text, [string]$unit) {
    foreach ($t in $text -split ',') { $p = $t -split ':'; if ($p.Count -ge 2) { $rows["${game}: $what$($p[0])$unit"] = [double]::Parse($p[-1], $Culture) } }
}

# Of a phase "-parts" or "-look": only what it is there for. More than one guest: the first.
function Get-Inside($h, $g) {
    $n = [ordered]@{}
    foreach ($one in @{ Name = "Host"; Of = $h }, @{ Name = "Guest"; Of = $g }) {
        Add-Named $n $one.Name "part " $one.Of['parts'] " (ms a frame)"
        Add-Named $n $one.Name "" $one.Of['methods'] " (ms a frame, with what it calls)"
        Add-Named $n $one.Name "stage " $one.Of['stages'] " (ms a frame)"
        Add-Named $n $one.Name "" $one.Of['seen'] " on the screen or heard"
    }
    return $n
}

# The numbers of one phase in one session, by row name. $null: could not be measured.
function Get-Numbers($session, [string]$phase, [int]$count) {
    $h = $session.Phases["$phase|1"]
    $guests = @(for ($i = 2; $i -le $count; $i++) { if ($session.Phases.ContainsKey("$phase|$i")) { $session.Phases["$phase|$i"] } })
    $n = [ordered]@{}
    if ($null -eq $h -or $guests.Count -ne $count - 1) { return $n }
    if ($phase -match '-(parts|look)$') { return Get-Inside $h $guests[0] }
    $n["Host: frames per second"] = 1000 / $h.frameMs
    $n["Host: frame time, mean (ms)"] = $h.frameMs
    $n["Host: frame time, p99 (ms)"] = $h.frameP99
    $n["Host: CPU time per frame, all threads (ms)"] = $h.cpuPerFrame
    $n["Host: the mod's own step per frame (ms)"] = $h.modPerFrame
    $n["Host: new managed memory (KB/s)"] = $h.allocKBps
    $n["Host: memory kept after the phase (KB)"] = $h.liveKB
    $n["Host: garbage collections"] = $h.collections
    $n["Guest: frames per second"] = Get-Mean @($guests | ForEach-Object { 1000 / $_.frameMs })
    $n["Guest: frame time, p99 (ms)"] = Get-Mean @($guests | ForEach-Object { $_.frameP99 })
    $n["Guest: the mod's own step per frame (ms)"] = Get-Mean @($guests | ForEach-Object { $_.modPerFrame })
    $n["Guest: new managed memory (KB/s)"] = Get-Mean @($guests | ForEach-Object { $_.allocKBps })
    # 28 bytes of IPv4 and UDP header per packet, which LiteNetLib does not count.
    $n["Host to each guest (KB/s, with headers)"] = ($h.bytes + 28 * $h.packets) / 1024 / $h.seconds / $guests.Count
    $n["Host to each guest (packets/s)"] = $h.packets / $h.seconds / $guests.Count
    foreach ($type in "PlayerState", "EnemyState", "InputState") {
        $n["- of it $type (KB/s, content only)"] = (Get-TypeBytes $h.types $type) / 1024 / $h.seconds / $guests.Count
    }
    $n["Guest to host (KB/s, with headers)"] = Get-Mean @($guests | ForEach-Object { ($_.bytes + 28 * $_.packets) / 1024 / $_.seconds })
    $n["Guest to host (packets/s)"] = Get-Mean @($guests | ForEach-Object { $_.packets / $_.seconds })
    if ($h.ages -gt 0) {
        $n["Age of a guest's input on the host, mean (ms)"] = $h.ageMs
        $n["Age of a guest's input on the host, p99 (ms)"] = $h.ageP99
    }
    if ($h.presses -gt 0) {
        $n["Press on the guest until the host has it, mean (ms)"] = $h.pressMs
        $n["Press on the guest until the host has it, worst (ms)"] = $h.pressMax
    }
    $n["Presses that arrived (of about $([int][Math]::Round($h.seconds) * $guests.Count))"] = $h.presses
    $n["Enemies on the host"] = $h.enemiesAfter
    $n["Enemies on a guest"] = Get-Mean @($guests | ForEach-Object { $_.enemiesAfter })
    $n["Probe's own work per frame (ms)"] = $h.probePerFrame
    return $n
}

function Get-LoadNumbers($session, [string]$place, [int]$count) {
    $n = [ordered]@{}
    if (-not $session.Ready.ContainsKey("$place|1")) { return $n }
    $hostAt = $session.Ready["$place|1"]
    $guests = @(for ($i = 2; $i -le $count; $i++) { if ($session.Ready.ContainsKey("$place|$i")) { $session.Ready["$place|$i"] } })
    if ($guests.Count -ne $count - 1) { return $n }
    if ($session.Load.ContainsKey($place)) {
        $n["Host: from the start of loading until it stands there (s)"] = ($hostAt - $session.Load[$place]) / 1000
        $n["Everybody there (s)"] = ((@($guests) + $hostAt | Measure-Object -Maximum).Maximum - $session.Load[$place]) / 1000
    }
    $n["Last guest after the host (s)"] = (($guests | Measure-Object -Maximum).Maximum - $hostAt) / 1000
    return $n
}

function Format-Number($v) {
    if ($null -eq $v) { return "-" }
    $a = [Math]::Abs($v)
    $f = $(if ($a -ge 100) { "0" } elseif ($a -ge 10) { "0.0" } elseif ($a -ge 1) { "0.00" } else { "0.000" })
    return ([double]$v).ToString($f, $Culture)
}

# median (lowest to highest; mean) of the sessions of one version
function Format-Cell([double[]]$v) {
    if ($v.Count -eq 0) { return "not measured" }
    $m = $v | Measure-Object -Minimum -Maximum -Average
    return "$(Format-Number (Get-Median $v)) ($(Format-Number $m.Minimum) to $(Format-Number $m.Maximum); mean $(Format-Number $m.Average); n=$($v.Count))"
}

# "clear" only if the worst value of one version is still better than the best of the other.
function Format-Difference([double[]]$t, [double[]]$o) {
    if ($t.Count -eq 0 -or $o.Count -eq 0) { return "-" }
    $a = Get-Median $t; $b = Get-Median $o
    $text = $(if ([Math]::Abs($a) -lt 0.0005) { Format-Number ($b - $a) } else { ((($b - $a) / [Math]::Abs($a)) * 100).ToString("+0;-0;0", $Culture) + " %" })
    $tm = $t | Measure-Object -Minimum -Maximum; $om = $o | Measure-Object -Minimum -Maximum
    if ($tm.Maximum -lt $om.Minimum -or $om.Maximum -lt $tm.Minimum) { return $text }
    return "$text, within the spread"
}

function Get-Table([string]$dir) {
    $about = Get-Content -LiteralPath (Join-Path $dir "about.json") -Raw | ConvertFrom-Json
    $chosen = $(if ($about.PSObject.Properties["phases"]) { $about.phases } else { "" })   # runs from before have none
    $Phases = $chosen
    $sessions = @(foreach ($s in $about.sessions) {
        $folder = Join-Path $dir $s.Name
        if (Test-Path -LiteralPath $folder) { [pscustomobject]@{ Info = $s; Data = Read-Session $folder $s.Players } }
    })
    $out = @("### Measured: theirs against ours", "",
        "Theirs: $($about.theirs). Ours: $($about.ours). Both Release builds, $($about.seconds) s per situation, same PC, same scripted input,",
        "all games on one PC, alternating. A cell is the median of the sessions (lowest to highest; mean; number of sessions).",
        "`"within the spread`" means that the two ranges overlap: do not read a difference into such a row.", "")
    foreach ($count in @($about.players)) {
        $set = @($sessions | Where-Object { $_.Info.Players -eq $count })
        $parts = @(@(Get-Phases $count | ForEach-Object { @{ Title = $_; Phase = $true } }) +
            @(@{ Title = "Ice"; Phase = $false }, @{ Title = "PvPArena"; Phase = $false }))
        foreach ($part in $parts) {
            $rows = [ordered]@{}
            foreach ($s in $set) {
                $n = $(if ($part.Phase) { Get-Numbers $s.Data $part.Title $count } else { Get-LoadNumbers $s.Data $part.Title $count })
                foreach ($k in $n.Keys) {
                    if (-not $rows.Contains($k)) { $rows[$k] = @{ theirs = @(); ours = @(); still = @() } }
                    $rows[$k][$s.Info.Version] += [double]$n[$k]
                }
            }
            $title = $(if ($part.Phase) { $part.Title } else { "loading $($part.Title)" })
            $out += "#### $count players, $title", ""
            if ($rows.Count -eq 0) { $out += "Not measured.", ""; continue }
            $third = @($set | Where-Object { $_.Info.Version -eq "still" }).Count -gt 0
            $out += "| | Theirs | Ours | Ours against theirs |$(if ($third) { ' Ours, enemies still |' })", "|---|---|---|---|$(if ($third) { '---|' })"
            foreach ($k in $rows.Keys) {
                $t = [double[]]$rows[$k].theirs; $o = [double[]]$rows[$k].ours
                $out += "| $k | $(Format-Cell $t) | $(Format-Cell $o) | $(Format-Difference $t $o) |$(if ($third) { " $(Format-Cell ([double[]]$rows[$k].still)) |" })"
            }
            $out += ""
        }
    }
    if ($chosen) {
        $out += "The slowest frames, each with its end in the phase and its length (ms):", ""
        foreach ($s in $sessions) {
            foreach ($key in @($s.Data.Phases.Keys | Where-Object { $_ -notmatch '-(parts|look)\|' } | Sort-Object)) {
                $out += "- $($s.Info.Name), $($key -replace '\|', ', game '): $($s.Data.Phases[$key]['slowest'] -replace ',', ' ')"
            }
        }
        $out += ""
    }
    $bad = @($sessions | ForEach-Object { $name = $_.Info.Name; $_.Data.Problems | ForEach-Object { "- ${name}: $_" } })
    if ($bad.Count -gt 0) { $out += "Problems during the run:", "" + $bad }
    return $out
}

function Write-Table([string]$dir) {
    $file = Join-Path $dir "table.md"
    Set-Content -LiteralPath $file -Value (Get-Table $dir) -Encoding UTF8
    Write-Step "Table: $file"
}

# --- The file for players -------------------------------------------------------

# What went wrong in the session of a zip. $logs: the lines of each game's log, the host's first.
function Get-ZipSessionFaults($session, [object[]]$logs, [string]$version, [bool]$managed = $false) {
    $session.Problems
    for ($i = 1; $i -le 2; $i++) {
        foreach ($place in "PlayerRoom", "Ice") { if (-not $session.Ready.ContainsKey("$place|$i")) { "game $i was never ready in $place" } }
        foreach ($phase in $PhasesZip -split ' ') {
            $values = $session.Phases["$phase|$i"]
            if ($null -eq $values) { "game $i did not play $phase" }
            elseif ($values.frames -lt 60) { "game $i showed $($values.frames) pictures in $phase" }
            elseif ($values.wizards -ne 2) { "game $i had $($values.wizards) wizards in $phase" }
        }
        if ($session.Pictures[$i] -ne "3 of 3") { "game $i loaded $(if ($session.Pictures[$i]) { $session.Pictures[$i] } else { 'none' }) of the pictures" }
        $lines = @($logs[$i - 1])
        if (@($lines | Where-Object { $_ -match 'Loading \[Wol Multiplayer ([\d.]+)\]' -and $Matches[1] -eq $version }).Count -ne 1) { "game $i did not load version $version" }
        $noticed = @($lines | Where-Object { $_ -match '\[Steam\] Started by a mod manager' }).Count
        if ($noticed -ne [int]$managed) { "game $i said $noticed times that a mod manager had started it" }
        $errors = @($lines | Where-Object { $_ -match '^\[(Error|Fatal)\b|Exception\b' })
        if ($errors.Count -gt 0) { "game $i has $($errors.Count) lines with errors, the first: $($errors[0])" }
    }
    if ($session.Done -ne 2) { "$($session.Done) of 2 games came to the end" }
}

# A game that has just ended can hold its file a moment longer. $true once whoever wants to write it can.
function Wait-FileFree([string]$file, [int]$seconds = 60) {
    $until = (Get-Date).AddSeconds($seconds)
    while ($true) {
        if (-not (Test-Path -LiteralPath $file)) { return $true }
        try { [System.IO.File]::Open($file, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None).Dispose(); return $true }
        catch { if ((Get-Date) -ge $until) { return $false } }
        Start-Sleep -Milliseconds 250
    }
}

# The usual loader into the lane again. "" or why not: what was played before counts all the same.
function Reset-LoaderLane([object[]]$instances, [scriptblock]$setup, [int]$seconds = 60) {
    try {
        foreach ($inst in $instances) {
            if (-not (Wait-FileFree $inst.Exe $seconds)) { return "$($inst.Exe) is still held $seconds s after the end" }
            Remove-TreeSafe (Join-Path $inst.Dir "mod manager")
        }
        & $setup | Out-Null
        return ""
    }
    catch { return $_.Exception.Message }
}

# --- Self-test ----------------------------------------------------------------

function Invoke-SelfTest {
    $script:bad = 0
    function Test-That([string]$name, $expected, $actual) {
        $ok = "$expected" -ceq "$actual"
        if (-not $ok) { $script:bad++ }
        Write-Host ("{0}{1}: {2}" -f $(if ($ok) { "ok  " } else { "BAD " }), $name, $actual)
    }
    Test-That "order" "theirs ours ours theirs theirs ours" ((Get-Sessions @(2) 3 | ForEach-Object { $_.Version }) -join ' ')
    Test-That "sessions" 12 @(Get-Sessions @(2, 4) 3).Count
    Test-That "median of three" 2 (Get-Median @(9, 1, 2))
    Test-That "median of two" 1.5 (Get-Median @(1, 2))
    Test-That "clear difference" "-50 %" (Format-Difference @(10, 11, 9) @(5, 4, 6))
    Test-That "ours is worse" "+70 %" (Format-Difference @(23, 23, 23) @(39, 39, 39))
    Test-That "overlap" "+10 %, within the spread" (Format-Difference @(10, 9, 12) @(11, 10, 13))
    Test-That "nothing measured" "not measured" (Format-Cell @())
    Test-That "bytes of one type" 230 (Get-TypeBytes "PlayerState:10:230,Ping:1:9," "PlayerState")
    Test-That "bytes of a missing type" 0 (Get-TypeBytes "Ping:1:9," "PlayerState")

    # A made-up run: theirs 100 fps, ours 200 fps; one session of ours lacks a guest's phase.
    $dir = Join-Path ([System.IO.Path]::GetTempPath()) "wol-baseline-selftest-$PID"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    try {
        $list = Get-Sessions @(2) 3
        @{ theirs = "a"; ours = "b"; seconds = 6; players = @(2); sessions = $list } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $dir "about.json") -Encoding UTF8
        foreach ($s in $list) {
            $folder = New-Item -ItemType Directory -Path (Join-Path $dir $s.Name)
            $ms = $(if ($s.Version -eq "ours") { 5 } else { 10 })
            $values = "seconds=6`tframes=600`tframesLost=0`tframeMs=$ms`tframeP99=12.5`tframeMax=20`tcpuPerFrame=4`tmodPerFrame=0.2`tprobePerFrame=0.01`tallocKBps=50`tcollections=0" +
                "`tpackets=600`tbytes=61440`ttypes=PlayerState:600:12288,`tages=600`tageMs=8`tageP99=16`tpresses=6`tpressMs=9`tpressMax=15`tliveKB=3`tenemiesBefore=0`tenemiesAfter=0`twizards=2"
            Set-Content -LiteralPath "$folder\i1.tsv" -Encoding ASCII -Value "1000`tload`tIce", "9000`tready`tIce", "9500`tphase`troom-120`t$values", "9600`tdone`t"
            $guest = @("10500`tready`tIce", "10600`tphase`troom-120`t$values", "10700`tdone`t")
            if ($s.Name -eq "r3_p2_ours") { $guest = @("10500`tready`tIce", "10600`tproblem`twaited in vain", "10700`tdone`t") }
            Set-Content -LiteralPath "$folder\i2.tsv" -Encoding ASCII -Value $guest
        }
        $text = Get-Table $dir
        Test-That "frames per second" "| Host: frames per second | 100 (100 to 100; mean 100; n=3) | 200 (200 to 200; mean 200; n=2) | +100 % |" @($text -match '^\| Host: frames per')[0]
        Test-That "traffic with headers" "| Host to each guest (KB/s, with headers) | 12.7 (12.7 to 12.7; mean 12.7; n=3) | 12.7 (12.7 to 12.7; mean 12.7; n=2) | 0 %, within the spread |" @($text -match '^\| Host to each guest \(KB')[0]
        Test-That "guest after the host" "| Last guest after the host (s) | 1.50 (1.50 to 1.50; mean 1.50; n=3) | 1.50 (1.50 to 1.50; mean 1.50; n=3) | 0 %, within the spread |" @($text -match '^\| Last guest')[0]
        Test-That "phases without numbers say so" 13 @($text -match '^Not measured').Count
        Test-That "problems are listed" "- r3_p2_ours: game 2: waited in vain" @($text -match '^- r3')[0]
    }
    finally { Remove-TreeSafe $dir }

    # The same with chosen phases and the third version.
    Test-That "order with the third version" "theirs ours still ours still theirs still theirs ours" ((Get-Sessions @(2) 3 $true | ForEach-Object { $_.Version }) -join ' ')
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    try {
        $list = Get-Sessions @(2) 1 $true
        @{ theirs = "a"; ours = "b"; seconds = 6; players = @(2); sessions = $list; phases = "fight90-free-parts fight90-120-look" } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $dir "about.json") -Encoding UTF8
        foreach ($s in $list) {
            $folder = New-Item -ItemType Directory -Path (Join-Path $dir $s.Name)
            $ms = @{ theirs = "1.5"; ours = "3"; still = "2" }[$s.Version]
            foreach ($i in 1, 2) {
                Set-Content -LiteralPath "$folder\i$i.tsv" -Encoding ASCII -Value "9500`tphase`tfight90-free-parts`tframeMs=9`tslowest=250:9.1`tparts=update:1:$ms,drawing:1:2`tmethods=Enemy.Update:102:0.5`tstages=",
                    "9600`tphase`tfight90-120-look`tframeMs=9`tslowest=250:9.1`tseen=sounds:3.5", "9700`tphase`tfight90-free`tframeMs=9`tslowest=250:9.1,500:8", "9800`tdone`t"
            }
        }
        $text = Get-Table $dir
        Test-That "a part of a frame" "| Guest: part update (ms a frame) | 1.50 (1.50 to 1.50; mean 1.50; n=1) | 3.00 (3.00 to 3.00; mean 3.00; n=1) | +100 % | 2.00 (2.00 to 2.00; mean 2.00; n=1) |" @($text -match '^\| Guest: part update')[0]
        Test-That "a method of the game" 1 @($text -match '^\| Host: Enemy\.Update \(ms a frame, with').Count
        Test-That "what is heard" 1 @($text -match '^\| Host: sounds on the screen or heard \| 3\.50').Count
        Test-That "no frame rate from such a phase" 0 @($text -match 'frames per second').Count
        Test-That "the slowest frames" "- r1_p2_ours, fight90-free, game 2: 250:9.1 500:8" @($text -match '^- r1_p2_ours.*game 2')[0]
    }
    finally { Remove-TreeSafe $dir }

    # A session of a zip, and each way in which it may not be one.
    function Get-Fake([scriptblock]$spoil, [bool]$managed = $false) {
        $values = @{ frames = 700.0; wizards = 2.0 }
        $s = [pscustomobject]@{ Phases = @{}; Ready = @{}; Pictures = @{}; Problems = @(); Done = 2 }
        foreach ($i in 1, 2) {
            foreach ($place in "PlayerRoom", "Ice") { $s.Ready["$place|$i"] = 1.0 }
            foreach ($phase in $PhasesZip -split ' ') { $s.Phases["$phase|$i"] = $values.Clone() }
            $s.Pictures[$i] = "3 of 3"
        }
        $logs = @(@("[Info   :   BepInEx] Loading [Wol Multiplayer 1.2.0]", "[Info   :Baseline] ready"), @("[Info   :   BepInEx] Loading [Wol Multiplayer 1.2.0]"))
        . $spoil
        return @(Get-ZipSessionFaults $s $logs "1.2.0" $managed) -join '; '
    }
    Test-That "zip: a good session" "" (Get-Fake { })
    Test-That "zip: a game never on the floor" "game 2 was never ready in Ice" (Get-Fake { $s.Ready.Remove("Ice|2") })
    Test-That "zip: a phase left out" "game 1 did not play fight-120" (Get-Fake { $s.Phases.Remove("fight-120|1") })
    Test-That "zip: a wizard missing" "game 2 had 1 wizards in room-120" (Get-Fake { $s.Phases["room-120|2"].wizards = 1.0 })
    Test-That "zip: no pictures" "game 1 loaded 0 of 3 of the pictures" (Get-Fake { $s.Pictures[1] = "0 of 3" })
    Test-That "zip: nobody looked at them" "game 1 loaded none of the pictures" (Get-Fake { $s.Pictures.Remove(1) })
    Test-That "zip: an error" "game 2 has 1 lines with errors, the first: NullReferenceException: x" (Get-Fake { $logs[1] += "NullReferenceException: x" })
    Test-That "zip: another version" "game 1 did not load version 1.2.0" (Get-Fake { $logs[0] = @("[Info   :   BepInEx] Loading [Wol Multiplayer 1.1.0]") })
    $manager = "[Info   :Wol Multiplayer] [Steam] Started by a mod manager: the line for Steam's launch options is offered."
    Test-That "zip: as a manager starts it" "" (Get-Fake { $logs[0] += $manager; $logs[1] += $manager } $true)
    Test-That "zip: the manager not noticed" "game 2 said 0 times that a mod manager had started it" (Get-Fake { $logs[0] += $manager } $true)
    Test-That "zip: a manager where none was" "game 1 said 1 times that a mod manager had started it" (Get-Fake { $logs[0] += $manager })
    Test-That "zip: a game closed" "1 of 2 games came to the end" (Get-Fake { $s.Done = 1 })

    # A lane whose game still holds its file is waited for, and if that does not help the verdict is not lost.
    $held = Join-Path ([System.IO.Path]::GetTempPath()) "wol-baseline-held-$PID"
    New-Item -ItemType Directory -Force -Path $held | Out-Null
    try {
        $fake = [pscustomobject]@{ Dir = $held; Exe = "$held\game.exe" }
        Set-Content -LiteralPath $fake.Exe -Value "x"
        Test-That "lane: free" "" (Reset-LoaderLane @($fake) { } 1)
        Test-That "lane: the setup fails" "no room" (Reset-LoaderLane @($fake) { throw "no room" } 1)
        $open = [System.IO.File]::Open($fake.Exe, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        try { Test-That "lane: held" "$($fake.Exe) is still held 1 s after the end" (Reset-LoaderLane @($fake) { throw "set up while it was held" } 1) } finally { $open.Dispose() }
        $holder = Start-Job { param($f) $s = [System.IO.File]::Open($f, 'Open', 'Read', 'Read'); "held"; Start-Sleep 3; $s.Dispose() } -ArgumentList $fake.Exe
        while (-not (Receive-Job $holder -Keep)) { Start-Sleep -Milliseconds 50 }
        Test-That "lane: free after a while" "" (Reset-LoaderLane @($fake) { } 30)
        Remove-Job $holder -Force
    }
    finally { Remove-TreeSafe $held }

    # The launch check must refuse a game whose probe would not redirect the save.
    $game = Join-Path ([System.IO.Path]::GetTempPath()) "wol-baseline-game-$PID"
    New-Item -ItemType Directory -Force -Path "$game\BepInEx\config", "$game\BepInEx\plugins", "$game\BepInEx\core" | Out-Null
    try {
        [System.IO.File]::WriteAllBytes("$game\winhttp.dll", [System.Text.Encoding]::Unicode.GetBytes("--doorstop-target-assembly"))
        Set-Content -LiteralPath "$game\doorstop_config.ini" -Value "[General]", "target_assembly=BepInEx\core\BepInEx.Preloader.dll"
        [System.IO.File]::WriteAllBytes("$game\BepInEx\core\BepInEx.Preloader.dll", [System.Text.Encoding]::ASCII.GetBytes("`0Doorstop`0"))
        function Get-Refusal { try { Assert-Sandboxed $game "L8-i1" $ProbeConfig $ProbePlugin; "accepted" } catch { $_.Exception.Message -replace [regex]::Escape($game), "<game>" } }
        $config = "$game\BepInEx\config\$ProbeConfig"
        Set-Content -LiteralPath $config -Value "[AutoTest]", "Scenario = ", "InstanceTag = L8-i1"
        Test-That "no scenario" "save-sandbox: no scenario set in <game>; it would use the real save." (Get-Refusal)
        Set-Content -LiteralPath $config -Value "[AutoTest]", "Scenario = baseline", "InstanceTag = L8-i1"
        Test-That "no probe" "save-sandbox: $ProbePlugin is not installed in <game>." (Get-Refusal)
        Set-Content -LiteralPath "$game\BepInEx\plugins\$ProbePlugin" -Value "no sandbox in here"
        Test-That "a probe without the sandbox" "save-sandbox: <game>\BepInEx\plugins\$ProbePlugin is not a test build with the save sandbox." (Get-Refusal)
        [System.IO.File]::WriteAllBytes("$game\BepInEx\plugins\$ProbePlugin", [System.Text.Encoding]::Unicode.GetBytes("..$SandboxFolderName.."))
        Test-That "a probe that signs in to Steam" "steam: <game>\BepInEx\plugins\$ProbePlugin is from before SteamAway and would sign in to Steam as the owner's game does. Build it anew." (Get-Refusal)
        [System.IO.File]::WriteAllBytes("$game\BepInEx\plugins\$ProbePlugin", [System.Text.Encoding]::Unicode.GetBytes("..$SandboxFolderName..") + [System.Text.Encoding]::ASCII.GetBytes("SteamAway"))
        Test-That "the real probe" "accepted" (Get-Refusal)
    }
    finally { Remove-TreeSafe $game }
    Write-Host ("SELF-TEST: " + $(if ($script:bad -eq 0) { "PASS" } else { "FAIL ($($script:bad) wrong)" }))
}

if ($SelfTest) { Invoke-SelfTest; exit $(if ($script:bad -eq 0) { 0 } else { 1 }) }
if ($Table) { Write-Table $Table; exit 0 }

# --- Build ----------------------------------------------------------------------

function Invoke-Build([string]$project, [string]$configuration, [string]$to) {
    $output = @(& dotnet build $project -c $configuration -p:DeployOnBuild=false "-p:GameDir=$(Get-GameDir)" -o $to -maxcpucount:4 --disable-build-servers --nologo)
    if ($LASTEXITCODE -ne 0) { $output | Select-Object -Last 15 | Write-Host; throw "Build failed: $project" }
}

# Builds a copy, so the given folder is only read. The copy gets no local.props: nothing can be deployed.
function Build-Version([string]$name, [string]$tree, [string]$build) {
    if (-not (Test-Path -LiteralPath "$tree\WolMultiplayer\WolMultiplayer.csproj")) { throw "No WolMultiplayer project in '$tree' (-$name)." }
    Write-Step "Building $name (Release) from $tree"
    $source = "$build\src-$name\WolMultiplayer"
    New-Item -ItemType Directory -Force -Path $source | Out-Null
    Get-ChildItem -LiteralPath "$tree\WolMultiplayer" -Force | Where-Object { $_.Name -ne "bin" -and $_.Name -ne "obj" } | Copy-Item -Destination $source -Recurse
    Invoke-Build "$source\WolMultiplayer.csproj" "Release" "$build\out-$name"
    $plugins = "$build\plugins-$name"
    New-Item -ItemType Directory -Force -Path "$plugins\WolHud" | Out-Null
    Copy-Item -LiteralPath "$build\out-$name\WolMultiplayer.dll", "$source\lib\LiteNetLib.dll", "$source\lib\System.Runtime.Serialization.dll", "$build\probe\$ProbePlugin" -Destination $plugins
    Copy-Item -Path "$source\Assets\WolHud\*.png" -Destination "$plugins\WolHud"

    # A Debug build would carry the test harness. Steam invites tell the two versions apart.
    $latin = [System.Text.Encoding]::GetEncoding(28591)
    $text = $latin.GetString([System.IO.File]::ReadAllBytes("$plugins\WolMultiplayer.dll"))
    if ($text.Contains("AutoTestRunner")) { throw "$name is not a Release build." }
    if ($text.Contains("SteamInvites") -ne ($name -eq "ours")) { throw "$tree does not look like the version for -$name." }
}

# --- Run ------------------------------------------------------------------------

# As a player does it: everything of the zip into BepInEx\plugins, and nothing else. Only the probe comes beside it.
function Expand-Zip([string]$file, [string]$build) {
    $plugins = "$build\plugins-ours"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if ($Loader) {
        # As the managers do it: what lies in plugins/ goes into a folder named after team and package, with its folders, and the package's own files beside it.
        $own = "$plugins\Somebody-Online_Multiplayer"
        [System.IO.Compression.ZipFile]::ExtractToDirectory($file, $own)
        Get-ChildItem -LiteralPath "$own\plugins" -Force | Move-Item -Destination $own
        Remove-Item -LiteralPath "$own\plugins"
    }
    else { [System.IO.Compression.ZipFile]::ExtractToDirectory($file, $plugins) }
    Copy-Item -LiteralPath "$build\probe\$ProbePlugin" -Destination $plugins
}

function Get-OpenGames { return @(Get-Process -Name WizardOfLegend -ErrorAction SilentlyContinue) }

function Assert-NothingRuns([int[]]$ports) {
    $open = @(if (-not $Zip) { Get-OpenGames })   # a zip is tried, not measured
    if ($open.Count -gt 0) { throw "A game is open (process $(@($open | ForEach-Object { $_.Id }) -join ', ')). Close it first: it would spoil the numbers." }
    $net = [System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties()
    $used = @($net.GetActiveUdpListeners() + $net.GetActiveTcpListeners() | ForEach-Object { $_.Port })
    foreach ($port in $ports) { if ($used -contains $port) { throw "Port $port is in use by another program." } }
}

function Assert-SaveUnchanged($before) {
    $changed = @(Compare-SaveHashes $before (Get-RealSaveHashes))
    if ($changed.Count -gt 0) { throw "real-save-changed: $($changed -join ', ')" }
}

function Stop-Started($started, $proxy) {
    foreach ($game in $started) {
        try { if (-not $game.HasExited) { $game.Kill(); [void]$game.WaitForExit(10000) } } catch { Write-Step "could not stop process $($game.Id): $($_.Exception.Message)" }
    }
    if ($proxy -and -not $proxy.HasExited) { try { $proxy.Kill() } catch { } }
}

function Get-ModProfile($inst) { return Join-Path $inst.Dir "mod manager\My Profile" }

# The loader as the pack brings it: winhttp.dll and its settings beside the game, a BepInEx in the profile, and the one that must not load.
function Set-LoaderPack($inst) {
    $profileDir = Get-ModProfile $inst
    foreach ($old in "$($inst.Dir)\BepInEx", $profileDir) { Remove-TreeSafe $old }
    if (Test-Path -LiteralPath "$($inst.Dir)\.doorstop_version") { Remove-Item -LiteralPath "$($inst.Dir)\.doorstop_version" -Force }
    foreach ($file in @(Get-ChildItem -LiteralPath $Loader -File -Force)) { Copy-Item -LiteralPath $file.FullName -Destination $inst.Dir -Force }
    New-Item -ItemType Directory -Force -Path $profileDir | Out-Null
    foreach ($to in $inst.Dir, $profileDir) { Copy-Item -LiteralPath "$Loader\BepInEx" -Destination $to -Recurse; New-Item -ItemType Directory -Force -Path "$to\BepInEx\config" | Out-Null }
}

function Set-Lane($plan, $session, [string]$folder, [string]$build) {
    if ($Loader) {
        foreach ($inst in $plan.Instances) { Set-LoaderPack $inst }
        $beside = @($plan.Instances | ForEach-Object { $copy = $_.PSObject.Copy(); $root = "$(Get-ModProfile $_)\BepInEx"; $copy.Dir = Split-Path -Parent $root; $copy.Cfg = "$root\config\$(Split-Path -Leaf $_.Cfg)"; $copy.Log = "$root\LogOutput.log"; $copy })
    }
    else { $beside = @() }
    foreach ($inst in @($plan.Instances) + $beside) {
        $plugins = Join-Path $inst.Dir "BepInEx\plugins"
        $config = Split-Path -Parent $inst.Cfg
        Remove-TreeSafe $plugins
        Remove-TreeSafe (Join-Path $inst.Dir "BepInEx\cache")
        Remove-TreeSafe (Join-Path $inst.Dir "BepInEx\wol-recordings")
        Copy-Item -LiteralPath "$build\plugins-$(if ($session.Version -eq 'still') { 'ours' } else { $session.Version })" -Destination $plugins -Recurse
        # Every session starts with the default settings of its version.
        foreach ($old in @(Get-ChildItem -LiteralPath $config -File | Where-Object { $_.Name -ne "BepInEx.cfg" })) { Remove-Item -LiteralPath $old.FullName -Force }
        if ($session.Version -eq "still") { Set-Content -Encoding UTF8 -LiteralPath (Join-Path $config "dev.wol.multiplayer.cfg") -Value "[Diagnostics]", "StillEnemies = $Still" }
        $number = [int]($inst.Tag -replace '^.*-i', '')
        Set-Content -Encoding UTF8 -LiteralPath (Join-Path $config $ProbeConfig) -Value @(
            "[AutoTest]", "Scenario = baseline", "Role = $(if ($number -eq 1) { 'host' } else { 'client' })", "InstanceTag = $($inst.Tag)",
            "SaveProfile = cleared", "TargetFps = 0", "", "[Probe]", "Version = $(if ($session.Version -eq 'still') { 'ours' } else { $session.Version })", "Instance = $number", "Players = $($session.Players)",
            "Seconds = $Seconds", "Phases = $((Get-Phases $session.Players) -join ' ')", "Folder = $($folder -replace '\\', '/')",
            "ListenPort = $($plan.HostPort)", "ConnectPort = $($plan.ProxyPort)", "ControlPort = $($plan.ControlPort)")
        if (Test-Path -LiteralPath $inst.Log) { Remove-Item -LiteralPath $inst.Log -Force }
    }
}

# Plays one session. Returns "" or why it is not complete.
function Invoke-Session($session, [string]$folder, [string]$build, $saveBefore) {
    $plan = Get-LanePlan $LaneRoot $Lane $session.Players ""
    Assert-NothingRuns @($plan.HostPort, $plan.ProxyPort, $plan.ControlPort)
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    Set-Lane $plan $session $folder $build
    $started = New-Object System.Collections.ArrayList
    $proxy = $null
    $why = ""
    try {
        $line = Join-Path $folder "line.json"
        Set-Content -LiteralPath $line -Encoding ASCII -Value '{"seed":1,"base":{}}'
        $proxy = Start-Process dotnet -WindowStyle Hidden -PassThru -ArgumentList ("`"$build\netchaos\NetChaos.dll`" --listen $($plan.ProxyPort) --target $($plan.HostPort) " +
            "--control $($plan.ControlPort) --profile `"$line`" --log `"$folder\line.log`"")
        Start-Sleep -Seconds 1
        if ($proxy.HasExited) { throw "The fault proxy stopped at once." }
        foreach ($inst in $plan.Instances) {
            & (Join-Path $PSScriptRoot "launch-instance.ps1") -Exe $inst.Exe -InstanceTag $inst.Tag -Started $started -SandboxConfig $ProbeConfig -SandboxPlugin $ProbePlugin -ModProfile $(if ($Loader) { Get-ModProfile $inst } else { "" }) -ArgumentsTwice:$ArgumentsTwice | Out-Null
        }
        $deadline = (Get-Date).AddSeconds(240 + (Get-Phases $session.Players).Count * ($Seconds + 6))
        while ($true) {
            Start-Sleep -Seconds 2
            $data = Read-Session $folder $session.Players
            if ($data.Done -ge $session.Players) { break }
            if (@($started | Where-Object { $_.HasExited }).Count -gt 0) { $why = "a game closed"; break }
            if ((Get-Date) -gt $deadline) { $why = "not done in time"; break }
        }
        $data = Read-Session $folder $session.Players
        if (-not $why -and $data.Problems.Count -gt 0) { $why = $data.Problems[0] }
    }
    catch {
        if ($_.Exception.Message -like "save-sandbox*") { throw }
        $why = $_.Exception.Message
    }
    finally {
        Stop-Started $started $proxy
        foreach ($inst in $plan.Instances) {
            if ($Loader) {
                if (Test-Path -LiteralPath $inst.Log) { $why = "the loader did not follow its arguments: the BepInEx beside the game was started"; Copy-Item -LiteralPath $inst.Log -Destination "$folder\beside-the-game_$($inst.Tag).log" -Force }
                $inst.Log = "$(Get-ModProfile $inst)\BepInEx\LogOutput.log"
            }
            if (Test-Path -LiteralPath $inst.Log) { Copy-Item -LiteralPath $inst.Log -Destination "$folder\LogOutput_$($inst.Tag).log" -Force }
        }
    }
    Assert-SaveUnchanged $saveBefore
    return $why
}

$size = 4   # copies of the game in the lane
if ($Zip) {
    $Zip = (Resolve-Path -LiteralPath $Zip).ProviderPath
    if ((Split-Path -Leaf $Zip) -eq "for-Thunderstore-only.zip") {
        if (-not $Loader) { throw "The package for mod managers needs -Loader: the unpacked BepInExPack_of_Legend." }
        $Loader = (Resolve-Path -LiteralPath $Loader).ProviderPath.TrimEnd('\')
        foreach ($needed in "winhttp.dll", "doorstop_config.ini", "BepInEx\core\BepInEx.Preloader.dll") { if (-not (Test-Path -LiteralPath "$Loader\$needed")) { throw "$needed is not in $Loader" } }
        Assert-LoaderFits $Loader $Loader
        if (-not $PSBoundParameters.ContainsKey("Lane")) { $Lane = 10 }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $open = [System.IO.Compression.ZipFile]::OpenRead($Zip)
        try { $reader = New-Object System.IO.StreamReader $open.GetEntry("manifest.json").Open(); $zipVersion = [string]($reader.ReadToEnd() | ConvertFrom-Json).version_number; $reader.Dispose() } finally { $open.Dispose() }
    }
    elseif ($Loader) { throw "-Loader belongs to for-Thunderstore-only.zip." }
    elseif ((Split-Path -Leaf $Zip) -notmatch '^WolMultiplayer-v(\d+\.\d+\.\d+)(-trial)?\.zip$') { throw "Not named like a release: $Zip" }
    else { $zipVersion = $Matches[1] }
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "make-release.ps1") -Check $Zip | Write-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "ZIP: FAIL (its contents are wrong)"; exit 1 }
    $Players = @(2); $Repeat = 1; $size = 2
}
elseif (-not $Theirs) { throw "Name the other version: -Theirs <folder>." }
if (-not $Ours) { $Ours = $RepoRoot }
if (-not $Zip) { $Theirs = (Resolve-Path -LiteralPath $Theirs).ProviderPath.TrimEnd('\') }
$Ours = (Resolve-Path -LiteralPath $Ours).ProviderPath.TrimEnd('\')
$LaneRoot = Resolve-LaneRoot $LaneRoot
$sessions = @(Get-Sessions $Players $Repeat ([bool]$Still) | Where-Object { -not $Zip -or $_.Version -eq "ours" })
$minutes = Get-ExpectedMinutes $sessions $Seconds
$runDir = Join-Path $RunsRoot ($(if ($Zip) { "zip_" } else { "baseline_" }) + (Get-Date -Format "yyyy-MM-dd_HH-mm-ss"))
$build = Join-Path $runDir "build"
New-Item -ItemType Directory -Force -Path $build | Out-Null

Invoke-Build (Join-Path $RepoRoot "tools\BaselineProbe\BaselineProbe.csproj") "Release" "$build\probe"
Invoke-Build (Join-Path $RepoRoot "tools\NetChaos\NetChaos.csproj") "Release" "$build\netchaos"
if ($Zip) { Expand-Zip $Zip $build }
else {
    Build-Version "theirs" $Theirs $build
    Build-Version "ours" $Ours $build
}
$versions = @($(if (-not $Zip) { "theirs" }), "ours" | Where-Object { $_ })
@{ theirs = $(if ($Zip) { "" } else { Split-Path -Leaf $Theirs }); ours = Split-Path -Leaf $Ours; seconds = $Seconds; players = @($Players); sessions = $sessions; phases = $Phases; still = $Still
    dlls = @(foreach ($v in $versions) { "$v $((Get-FileHash -LiteralPath @(Get-ChildItem -LiteralPath "$build\plugins-$v" -Filter WolMultiplayer.dll -Recurse -File)[0].FullName -Algorithm SHA256).Hash)" }) } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $runDir "about.json") -Encoding UTF8

Write-Step "$($sessions.Count) sessions, about $minutes minutes: $(@($sessions | ForEach-Object { $_.Name }) -join ' ')"
foreach ($p in $Players) { Write-Step "  $p players: $((Get-Phases $p) -join ' ')" }
if ($DryRun) { Write-Step "Dry run: built and checked in $runDir, no game started."; exit 0 }

$gate = $null; $lock = $null; $settings = $null; $saveBefore = $null; $saveCopy = ""; $exitCode = 1; $again = @()
try {
    if (-not (Get-Process -Name steam -ErrorAction SilentlyContinue)) { throw "Steam is not running." }
    $gate = Enter-LaneGate $LaneRoot (-not $Zip)
    Assert-NothingRuns @()
    $full = Get-LanePlan $LaneRoot $Lane $size ""
    if (@($full.Instances | Where-Object { -not (Test-Path -LiteralPath $_.Exe) }).Count -gt 0) {
        & (Join-Path $PSScriptRoot "setup-lane.ps1") -Lane $Lane -Instances $size -LaneRoot $LaneRoot
    }
    foreach ($inst in $full.Instances) { Assert-LoaderFits $inst.Dir $inst.Dir }
    $lock = Lock-Lane $full
    $saveBefore = Get-RealSaveHashes
    $saveCopy = Copy-RealSave $saveBefore (Join-Path $runDir "real-save-copy")

    $settings = Enter-GameSettings $LaneRoot
    foreach ($s in $sessions) {
        Write-Step "$(Get-Date -Format HH:mm:ss) $($s.Name)"
        $why = Invoke-Session $s (Join-Path $runDir $s.Name) $build $saveBefore
        if ($why) { Write-Step "  incomplete: $why"; $again += $s }
    }
    # Once more for the incomplete ones; the first try stays beside it.
    foreach ($s in $again) {
        $folder = Join-Path $runDir $s.Name
        Write-Step "$(Get-Date -Format HH:mm:ss) $($s.Name), second try"
        Move-Item -LiteralPath $folder -Destination "${folder}_first-try"
        $why = Invoke-Session $s $folder $build $saveBefore
        if ($why) { Write-Step "  incomplete again: $why" }
    }
    $exitCode = 0
}
catch {
    Write-Step "STOPPED: $($_.Exception.Message)"
    if ($saveCopy -and $_.Exception.Message -match 'real-save-changed|save-sandbox') { Write-Step "Copy of the real save from before: $saveCopy" }
}
finally {
    try { [void](Exit-GameSettings $settings) } catch { Write-Step "the game's settings in the registry: $($_.Exception.Message)" }
    if ($lock) {
        # Neither version stays in the lane. As with every lane: never start its exe by hand.
        foreach ($inst in (Get-LanePlan $LaneRoot $Lane $size "").Instances) {
            Remove-TreeSafe (Join-Path $inst.Dir "BepInEx\plugins")
            $left = Join-Path (Split-Path -Parent $inst.Cfg) $ProbeConfig
            if (Test-Path -LiteralPath $left) { Remove-Item -LiteralPath $left -Force }
            Set-Content -LiteralPath $inst.Cfg -Value "[AutoTest]" -Encoding UTF8
        }
        $lock.SetLength(0); $lock.Dispose()
        # Nobody else may play with this loader without knowing it.
        if ($Loader) {
            $left = Reset-LoaderLane (Get-LanePlan $LaneRoot $Lane $size "").Instances { & (Join-Path $PSScriptRoot "setup-lane.ps1") -Lane $Lane -Instances $size -LaneRoot $LaneRoot }
            if ($left) { Write-Step "LANE $Lane STILL HAS THE PACK'S LOADER ($left). Before a test plays there: setup-lane.ps1 -Lane $Lane -Instances $size" }
        }
    }
    if ($gate) { $gate.Dispose() }
}
if ($Zip) {
    $folder = Join-Path $runDir $sessions[0].Name
    $faults = @(if ($exitCode -ne 0) { "the session was not played to the end" })
    if (Test-Path -LiteralPath $folder) {
        $logs = @(foreach ($n in 1, 2) { , @(Get-Content -LiteralPath "$folder\LogOutput_L$Lane-i$n.log" -ErrorAction SilentlyContinue) })
        $faults += @(Get-ZipSessionFaults (Read-Session $folder 2) $logs $zipVersion ([bool]$Loader))
    }
    Write-Step "Evidence: $runDir"
    Write-Host $(if ($faults.Count -eq 0) { "ZIP: PASS" } else { "ZIP: FAIL ($($faults -join '; '))" })
    exit $(if ($faults.Count -eq 0) { 0 } else { 1 })
}
if (Test-Path -LiteralPath (Join-Path $runDir $sessions[0].Name)) { Write-Table $runDir }
exit $exitCode
