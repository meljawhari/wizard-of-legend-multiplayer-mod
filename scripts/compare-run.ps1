# Compares the sync recordings of one test run: each guest's screen against the host's.
# run-autotest.ps1 calls it for every run; it also works on an old run folder.
#
# Reads <run>\recordings_<role>\*.wolrec (saved "_dump" files are not sessions and are left
# out) and writes <run>\compare.txt. Every session of every guest is compared, except one shorter
# than 3 s when the same guest has others (it joined again and left at once).
# In one start of the game the two may change who hosts (scenario roles): each file is named by the part that its game had in that session,
# and a session that a client hosted is compared with the host's file of its time as the guest's.
# compare.txt lists every difference of each guest (--all), not only the first: one run then shows all that is to be repaired.
#
# What is left out, and only that:
#   - the end of a session whose line was cut: the guest's screen goes on by itself until it notices (5 s). Its log
#     says how long it had heard nothing ("Nothing from the host for 5005 ms"), so the session is compared up to the cut;
#   - in a test that disturbs the line or stops a game (_fault-*, _freeze-*), what comes before the host's last
#     "note sync-from <ms>": screens differ while the fault lasts. Its sessions that ended by a cut line are compared up to there;
#   - the earlier sessions of a soak test's guest.
# After a dropout longer than the mod waits (_fault-dropout-8s-*) a guest may end at the title screen with a message.
# In every other fault run, and in the "-rejoin" ones, a guest that left is BAD.
#
# compare.txt says what was left out, in seconds and with the reason ("Left out: ..."), and for each guest how much was
# compared. With -Whole (run-autotest.ps1 gives it for every new run) a guest of whom less than half was compared, or nothing,
# without such a reason is BAD. A scenario whose screens are apart for most of it by intent says why:
# [AUTOTEST] note compares-less <reason>. Nothing at all is never enough.
#
# "COMPARE-WARNING: <text>" lines come first: long frames that the comparer warns of, whatever the result.
# The last output line is "COMPARE: <status> <text>":
#   MATCH     exit 0   every guest was compared and showed what the host showed
#   PARTIAL   exit 0   what was compared matched, but the text names guests that were not compared
#   NONE      exit 0   nothing was compared: no guest took part, or every guest left as it should
#   MISMATCH  exit 1   the screens differed
#   FULL      exit 3   nothing differs but the frame rate, and that because the computer was full: play the run again
#   BAD       exit 2   a guest took part, but there is nothing to compare or it could not be
#                      compared: a failed run. Runs without shared play use -NoCompare <reason>.
#
# Usage: .\scripts\compare-run.ps1 -Path autotest-runs\<run> [-Tool SyncCompare.dll] [-Whole]
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$Tool = "",              # default: the harness build, autotest-runs\build\synccompare
    [switch]$Whole                   # red if less than half was compared and nothing says why
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")

$beside = Get-SharedText $Path   # what the computer's owner played beside this run

# Time of the first and last record. Only the ends of the file are read: long runs make big files.
function Get-Recording([string]$file) {
    $stream = New-Object System.IO.FileStream($file, 'Open', 'Read', 'ReadWrite')
    try {
        $buffer = New-Object byte[] 8192
        $read = $stream.Read($buffer, 0, $buffer.Length)
        $head = [System.Text.Encoding]::UTF8.GetString($buffer, 0, $read) -split "`n"
        [void]$stream.Seek([Math]::Max(0, $stream.Length - $buffer.Length), 'Begin')
        $read = $stream.Read($buffer, 0, $buffer.Length)
        $tail = [System.Text.Encoding]::UTF8.GetString($buffer, 0, $read) -split "`n"
    }
    finally { $stream.Dispose() }
    # What follows the last line break is empty or cut short. A damaged file gets no times; the comparer names it.
    $first = [long]0; $last = [long]0
    if ($head.Count -gt 2) { [void][long]::TryParse(($head[1] -split "`t")[0], [ref]$first) }
    if ($tail.Count -gt 1) { [void][long]::TryParse(($tail[$tail.Count - 2] -split "`t")[0], [ref]$last) }
    return [pscustomobject]@{ File = $file; Name = Split-Path -Leaf $file; First = $first; Last = $last }
}

function Get-Recordings([string]$role) {
    $folder = Join-Path $Path "recordings_$role"
    @(Get-ChildItem -LiteralPath $folder -Filter "*.wolrec" -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notmatch '_dump' } | Sort-Object { $_.Name -replace '^.*_(\d{8}-\d{6}).*$', '$1' } | ForEach-Object { Get-Recording $_.FullName })
}

function Get-Transcript([string]$role) {
    $file = Join-Path $Path "transcript_$role.txt"
    if (Test-Path -LiteralPath $file) { @(Get-Content -LiteralPath $file -Encoding UTF8) }
}

# For each recording of a guest, in order: how long it had heard nothing from the host as it gave the line up, 0 if it did not.
# Nothing at all if the log and the recordings do not tell the same number of sessions.
function Get-Silences([string]$role, [int]$sessions) {
    $file = Join-Path $Path "rawlogs\LogOutput_$role.log"
    if (-not (Test-Path -LiteralPath $file)) { return }
    $all = New-Object System.Collections.ArrayList
    foreach ($line in @(Select-String -LiteralPath $file -Pattern '\[Recorder\] on \(', '\[Net\] Nothing from the host for (\d+) ms - the connection is lost' | ForEach-Object { $_.Line })) {
        if ($line -match 'Nothing from the host for (\d+) ms') { if ($all.Count -gt 0) { $all[$all.Count - 1] = [long]$Matches[1] } }
        else { [void]$all.Add([long]0) }
    }
    if ($all.Count -eq $sessions) { $all.ToArray() }
}

function Format-Sec([double]$ms) { [string]::Format([System.Globalization.CultureInfo]::InvariantCulture, "{0:0.0} s", $ms / 1000) }

$log = New-Object System.Collections.ArrayList
$warned = New-Object System.Collections.ArrayList
function Complete([string]$status, [string]$text, [int]$code) {
    foreach ($w in @($warned | Select-Object -Unique)) { "COMPARE-WARNING: $w" } # two guests tell the same about the host
    $line = "COMPARE: $status $($text -replace '\s+', ' ')".TrimEnd()
    [void]$log.Add($line)
    Set-Content -LiteralPath (Join-Path $Path "compare.txt") -Value $log.ToArray() -Encoding UTF8
    $line
    exit $code
}

if (-not (Test-Path -LiteralPath $Path -PathType Container)) { throw "Run folder not found: $Path" }
$Path = (Resolve-Path -LiteralPath $Path).ProviderPath

# The guests of this run: everyone who left a transcript or a recording.
$roles = @(@(Get-ChildItem -LiteralPath $Path | ForEach-Object {
    if ($_.Name -match '^(?:transcript|recordings)_(client\d+)(?:\.txt)?$') { $Matches[1] }
}) | Sort-Object -Unique)
$hostFiles = @(Get-Recordings "host")
$guestFiles = @{}
foreach ($role in $roles) { $guestFiles[$role] = @(Get-Recordings $role) }
$recorded = @($roles | Where-Object { $guestFiles[$_].Count -gt 0 })

$scenario = ""
if ((Split-Path -Leaf $Path) -match '_L\d+_(.+?)(?:\+steps)?$') { $scenario = $Matches[1] }
$from = $null; $less = ""
foreach ($line in @(Get-Transcript "host")) {
    if ($line -match '\[AUTOTEST\] note sync-from (\d+)') { $from = [long]$Matches[1] }
    elseif ($line -match '\[AUTOTEST\] note compares-less (\S.*)$') { $less = $Matches[1].Trim() }
}
$mayLeave = $scenario -match '^fault-dropout-8s-' -and $scenario -notmatch '-rejoin$'
$fault = $null -ne $from -or $scenario -match '^(fault|soak)-'
if ($scenario -match '^soak-') { $from = $null }
$disturbs = $null -ne $from -and $scenario -match '^(fault|freeze)-'

# Without both sides there is nothing to compare.
if ($roles.Count -eq 0) {
    if ($fault) { Complete "BAD" "no guest took part" 2 }
    Complete "NONE" "no guest took part" 0
}
if ($hostFiles.Count -eq 0 -and $recorded.Count -eq 0) { Complete "BAD" "no recordings" 2 }
if ($hostFiles.Count -eq 0) { Complete "BAD" "no recording from the host" 2 }

if (-not $Tool) { $Tool = Join-Path $BuildDir "synccompare\SyncCompare.dll" }
if (-not (Test-Path -LiteralPath $Tool)) { Complete "BAD" "the comparer (tools\SyncCompare) is not built" 2 }

$compared = 0; $skipped = @(); $different = @(); $bad = @(); $full = @()
foreach ($role in $roles) {
    if ($fault -and @(@(Get-Transcript $role) -match '\[AUTOTEST\] PASS title-with-message\b').Count -gt 0) {
        if (-not $mayLeave) {
            $bad += "${role}: lost the connection and stayed away"
            continue
        }
        $skipped += "$role left with a message"
    }
    $files = @($guestFiles[$role])
    if ($files.Count -eq 0) {
        $bad += "${role}: no recording"
        continue
    }
    $newest = $files[-1]
    $silences = @(Get-Silences $role $files.Count)
    $cut = @{}
    for ($i = 0; $i -lt $silences.Count; $i++) { if ($silences[$i] -gt 0) { $cut[$files[$i].Name] = $silences[$i] } }
    $left = $skipped -contains "$role left with a message"
    if ($left -and $cut.Count -eq 0) { continue } # an old run without its log: nothing says where the line was cut
    # Without a word on where the lines were cut, the earlier sessions of a guest that left cannot be judged.
    $lastOnly = $fault -and ($scenario -match '^soak-' -or $silences.Count -eq 0)
    if ($disturbs) { $files = @($files | Where-Object { $_ -eq $newest -or $cut.ContainsKey($_.Name) }) }
    elseif ($lastOnly) {
        if ($files.Count -gt 1) { [void]$log.Add("Left out: $role's first $($files.Count - 1) session(s), $(if ($scenario -match '^soak-') { 'a soak test, judged from the last time that it joined' } else { 'nothing says where their lines were cut' })") }
        $files = @($newest)
    }
    $together = [double]0; $seen = [double]0
    # A guest that joined and soon left: its other sessions are compared. The comparer needs 2 s in one
    # scene, and joining takes some of the time.
    $short = @($files | Where-Object { $_.Last - $_.First -lt 3000 })
    if ($short.Count -lt $files.Count) {
        foreach ($guest in $short) { [void]$log.Add("== $role : $($guest.Name) is shorter than 3 s, left out") }
        $files = @($files | Where-Object { $short -notcontains $_ })
    }
    foreach ($guest in $files) {
        $start = $guest.First; $end = $guest.Last
        if ($cut.ContainsKey($guest.Name)) { $end = $guest.Last - $cut[$guest.Name] }
        # Only what the test disturbs, and what nothing tells the cuts of, is judged from the host's word on.
        $begins = $null
        if ($null -ne $from -and ($disturbs -or $lastOnly) -and -not ($cut.ContainsKey($guest.Name) -and $from -ge $end)) { $begins = $from }
        if ($null -ne $begins) { $start = [Math]::Max($start, $begins) }
        if ($end - $start -lt 3000 -and $cut.ContainsKey($guest.Name)) {
            [void]$log.Add("Left out: $role : $($guest.Name), its line was cut within 3 s")
            continue
        }
        # The host's session that shares the most time with this one.
        $swapped = $guest.Name -like "rec_host_*"
        $others = @($hostFiles | Where-Object { ($_.Name -like "rec_host_*") -ne $swapped })
        if ($others.Count -eq 0) {
            $bad += "${role}: $($guest.Name) has no recording of the other side"
            continue
        }
        $best = @($others | Sort-Object { [Math]::Min($_.Last, $guest.Last) - [Math]::Max($_.First, $start) })[-1]
        $arguments = @($Tool, $best.File, $guest.File, "--all")
        if ($swapped) { $arguments = @($Tool, $guest.File, $best.File, "--all") }
        if ($null -ne $begins) { $arguments += "--from", "$begins" }
        if ($cut.ContainsKey($guest.Name)) { $arguments += "--to", "$end" }
        if ($beside) { $arguments += "--beside", $beside }
        # The other guests' own recordings of the same time: how evenly a friend's wizard went where it is played.
        foreach ($other in @($roles | Where-Object { $_ -ne $role -and -not $swapped })) {
            $friends = @($guestFiles[$other] | Where-Object { $_ -and $_.Name -notlike "rec_host_*" -and $_.Last - $_.First -ge 3000 -and $_.Last -gt $start -and $_.First -lt $guest.Last })
            foreach ($friend in $friends) { $arguments += "--other-guest", $friend.File }
        }
        $output = @(& dotnet $arguments)
        $code = $LASTEXITCODE
        [void]$log.Add("== $role : $($best.Name) / $($guest.Name)$(if ($swapped) { ', hosted by the second' })")
        if ($cut.ContainsKey($guest.Name)) { [void]$log.Add("Left out: the last $(Format-Sec $cut[$guest.Name]) of this session, its line was cut and the guest did not know yet") }
        if ($null -ne $begins -and $begins -gt $guest.First) { [void]$log.Add("Left out: $(Format-Sec ($begins - $guest.First)) before the host's word that all is well again$(if ($disturbs) { ', the test disturbs the line or stops a game' })") }
        foreach ($line in $output) { [void]$log.Add($line) }
        # What a disturbing test leaves out has its reason; what nobody can tell the cuts of has none.
        $counts = if ($disturbs) { $start } else { $guest.First }
        $together += [Math]::Max(0, [Math]::Min($best.Last, $end) - [Math]::Max($best.First, $counts))
        foreach ($line in $output) {
            if ($line -match '^Compared from (-?[\d.]+) s to (-?[\d.]+) s') {
                $seen += 1000 * ([double]::Parse($Matches[2], [System.Globalization.CultureInfo]::InvariantCulture) - [double]::Parse($Matches[1], [System.Globalization.CultureInfo]::InvariantCulture))
            }
        }
        foreach ($line in @($output -match '^WARNING: ')) { [void]$warned.Add(($line -replace '^WARNING: ', '')) }
        $result = @($output -match '^RESULT: ') | Select-Object -Last 1
        if ($code -eq 0 -and $result) { $compared++ }
        elseif ($code -eq 1 -and $result) { $different += "${role}: $($result -replace '^RESULT: MISMATCH - ', '')" }
        elseif ($code -eq 3 -and $result) { $full += "${role}: $($result -replace '^RESULT: COMPUTER TOO FULL - ', '')" }
        else {
            $why = "the comparer failed with exit code $code"
            if ($result) { $why = $result -replace '^RESULT: BAD INPUT - ', '' }
            $bad += "${role}: $why"
        }
    }
    if ($together -gt 0) {
        $short = $seen -lt $together / 2
        $text = "$role : $(Format-Sec $seen) compared of $(Format-Sec $together) that both recorded"
        if ($short -and $less -and $seen -gt 0) { $text += "; less by intent: $less" }
        elseif ($short) {
            $text += ", and nothing says why"
            if ($Whole) { $bad += "${role}: only $(Format-Sec $seen) of $(Format-Sec $together) that both recorded could be compared, and nothing says why" }
        }
        [void]$log.Add($text)
    }
}

$problems = @($different) + @($bad)
if ($problems.Count -gt 0) {
    $text = $problems[0]
    if ($problems.Count -gt 1) { $text += " (and $($problems.Count - 1) more, see compare.txt)" }
    if ($different.Count -gt 0) { Complete "MISMATCH" $text 1 }
    Complete "BAD" $text 2
}
if ($full.Count -gt 0) { Complete "FULL" $full[0] 3 }
if ($compared -eq 0) { Complete "NONE" ($skipped -join ', ') 0 }
if ($skipped.Count -gt 0) { Complete "PARTIAL" ($skipped -join ', ') 0 }
Complete "MATCH" "" 0
