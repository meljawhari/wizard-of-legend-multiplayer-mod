# Runs one test scenario in one lane and prints a verdict.
#
# Builds the mod (Debug), copies it into the lane's own game folders, starts a host and 0-3
# clients in the background, watches their logs for [AUTOTEST-RESULT] lines, takes window
# screenshots when a scenario asks for one and at the end, stops the games it started, and
# stores all evidence in autotest-runs\<time>_L<k>_<scenario>\. Then compare-run.ps1 compares
# the recordings of host and guests.
#
# Verdicts: PASS (exit 0) / FAIL (1) / INCOMPLETE (2) / ERROR (3) / STUCK (4)
#   FAIL        the real save changed (unless the owner's own game ran: owner-played.txt) or was not protected (stops the run at once), failed checks, numbers that disagree,
#               required coverage tags that did not fire, a network fault that was not there, or screens that differ or cannot be compared
#   INCOMPLETE  an instance never reported, or reported without checking anything; or the computer was too full to judge the frame rate
#   STUCK       the same log line 12+ times in a row: aborted early
#
# Lanes do not share anything, so runs in different lanes can overlap; run-suite.ps1 does that.
# Set lanes up once with setup-lane.ps1. Steam must be running.
#
# Usage: .\scripts\run-autotest.ps1 -Scenario versus-2p [-Instances 2] [-Lane 0] [-UseTcp] [-LatencyMs 200]
#        .\scripts\run-autotest.ps1 -Scenario versus-2p -Lane 1 -DryRun     (prints the plan only)
#        .\scripts\run-autotest.ps1 -SelfTest                              (checks the verdict rules, no game)
#
# Keep this file PURE ASCII: PowerShell 5.1 reads BOM-less scripts as ANSI.

param(
    [string]$Scenario = "udp-validate",
    [ValidateRange(1, 4)][int]$Instances = 2,
    [ValidateRange(0, 15)][int]$Lane = 0,
    [string]$LaneRoot = "",          # default: <LaneRoot> in local.props, else C:\WoL-Lanes
    [int]$TimeoutSec = 240,          # counted from the moment all games are up
    [switch]$SkipBuild,              # use the last build in autotest-runs\build
    [switch]$SkipDeploy,             # keep the mod already in the lane
    [switch]$UseTcp,
    [string]$SaveProfiles = "",      # one per instance: cleared,fresh,advanced (default cleared)
    [string]$Chaos = "",             # network fault profile: a .json file, or a name in tools\NetChaos\profiles
    [int]$LatencyMs = 0,             # shorthand for a profile that only adds this ROUND TRIP
    [string]$TargetFps = "0",        # 0 = leave the frame rate alone; 144,60 = host 144, all guests 60
    [string]$Languages = "",         # of the game, one per instance: English,Japanese (the last one holds for the rest)
    [string]$Window = "",            # its shape at the start, one per instance: 16:9 (default), 4:3 or 21:9 (the last one holds for the rest)
    [int]$Seed = -1,                 # of the random player (moments-random*): the same number gives the same list and builds; without it 1.
                                     # Of the builds in soak-* and playthrough-earth: without it another one each time, the result names it.
                                     # Of the grid (moments, moments-1 ...): which arcana of each group; 0 = the first of each, without it another one each time
    [string]$MomentList = "",        # moments-shorten: the file with the stretch to make shorter; also plays a saved list with moments-random*
    [Alias("Steps")][string]$Cells = "",   # only these steps, by the names of their PASS and FAIL lines: "guest-misses-ChaosBeam-*,host-misses-ChaosBeam-*".
                                     # Verdict PARTIAL (exit code 5 = good), which never counts for the test. Which tests can: docs\BUILDING.md.
                                     # Of the grid (moments): its cells, ten times each: "shot.strike.blow.*,leap*" (names: AutoTest\MomentTable.cs)
    [ValidateRange(1, 50)][int]$Times = 1,   # with -Cells: each of these steps so often in one run (suite word times=5), to see what comes by chance. steps.txt has the sums
    [string]$NoCompare = "",         # why the screens are not compared (suite word nocompare=<reason>)
    [switch]$ThenWithoutMod,         # afterwards the same games start once more on the same saves, without the mod (scripts\without-mod.ps1)
    [switch]$Exclusive,              # run while no other lane is running (timing scenarios)
    [ValidateRange(0, 64)][int]$LaneThreads = 0,   # this lane's games run on so many logical processors of its own; 0 = on all
    [ValidateSet("BelowNormal", "Normal", "AboveNormal")][string]$Priority = "Normal",   # of the games
    [ValidateRange(0, 30)][double]$LaunchGapSec = 0,   # so long after the one before each game of the run starts; 0 = together
    [switch]$CompareLast,            # the comparison after the run gives way to games of other lanes
    [switch]$DryRun,
    [switch]$SelfTest,
    [switch]$SelfTestRegistry,       # with -SelfTest: also writes to and reads from a registry key of its own, and deletes it
    [string]$SelfTestRuns = ""       # folder with saved runs (default: autotest-runs)
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "lane-common.ps1")
. (Join-Path $PSScriptRoot "without-mod.ps1")

function Write-Step($msg) { Write-Host "[harness] $msg" }

# --- Self-test of the verdict rules -----------------------------------------

# The way back to games one after the other, for all lanes at once and without a new version: a number of seconds in this file (8 as until 30 December 2026).
# No file, or no number from 0 to 30: together. The host puts its patches in fast either way.
function Read-LaunchGap([string]$path) {
    $gap = 0.0
    $line = "$(Get-Content -LiteralPath $path -TotalCount 1 -ErrorAction SilentlyContinue)".Trim()
    if ([double]::TryParse($line, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$gap) -and $gap -ge 0 -and $gap -le 30) { return $gap }
    return 0.0
}

function Invoke-SelfTest {
    $script:selfTestBad = 0
    function Test-Verdict([string]$name, [string]$expected, [object[]]$instances, [bool]$needSaveProof, [string]$reason = "") {
        $stuck = ""
        foreach ($i in $instances) {
            if (-not $stuck -and -not (Test-HasResult $i.Lines)) { $stuck = Get-StuckLine $i.Lines }
        }
        $v = Get-RunVerdict $instances $stuck $needSaveProof
        $mark = "    "
        if ($expected) {
            if ($v.Verdict -eq $expected -and $v.Reason.StartsWith($reason)) { $mark = "ok  " } else { $mark = "BAD "; $script:selfTestBad++ }
        }
        Write-Host ("{0}{1,-42} {2,-10} {3}" -f $mark, $name, $v.Verdict, $v.Reason.Substring(0, [Math]::Min(150, $v.Reason.Length)))
    }
    function New-Fake([string]$role, [string[]]$lines) { [pscustomobject]@{ Role = $role; Lines = $lines } }

    $good = "[AUTOTEST] PASS a b", "[AUTOTEST-RESULT] scenario=x role=r passed=1 failed=0"
    $tag = "[AUTOTEST-COVERAGE] role=r tag=T.one"
    Test-Verdict "both good" "PASS" @((New-Fake host $good), (New-Fake client2 $good))
    Test-Verdict "client checked nothing" "INCOMPLETE" @((New-Fake host $good), (New-Fake client2 "[AUTOTEST-RESULT] scenario=x role=r passed=0 failed=0"))
    Test-Verdict "client never reported" "INCOMPLETE" @((New-Fake host $good), (New-Fake client2 "[AUTOTEST] PASS a b"))
    Test-Verdict "a silent game says where it stood" "INCOMPLETE" @((New-Fake host "[Info] [AUTOTEST] note waits 60 s into the test, last word PASS a; x", "[Info] [AUTOTEST] note waits 90 s into the test, last word PASS a; Play"), (New-Fake client2 $good)) -reason "no result from host; host waits 90 s into the test, last word PASS a; Play"
    function New-Gone([string]$role, [string[]]$lines) { [pscustomobject]@{ Role = $role; Lines = $lines; Gone = "the game of $role has gone" } }
    Test-Verdict "a game closed by itself" "FAIL" @((New-Fake host "[AUTOTEST] PASS a b"), (New-Gone client2 "[AUTOTEST] PASS a b")) -reason "the game of client2 has gone; no result from host, client2"
    Test-Verdict "a game closed, the host is stuck" "FAIL" @((New-Fake host (@("[AUTOTEST] load") * 12)), (New-Gone client2 "[AUTOTEST] PASS a b")) -reason "the game of client2 has gone"
    Test-Verdict "a game that reported may close" "PASS" @((New-Fake host $good), (New-Gone client2 $good))
    Test-Verdict "client log empty" "INCOMPLETE" @((New-Fake host $good), (New-Fake client2 @()))
    Test-Verdict "failed check" "FAIL" @((New-Fake host $good), (New-Fake client2 "[AUTOTEST] FAIL a b", "[AUTOTEST-RESULT] scenario=x role=r passed=1 failed=1"))
    Test-Verdict "FAIL line but failed=0" "FAIL" @((New-Fake host $good), (New-Fake client2 (@("[AUTOTEST] FAIL a b") + $good)))
    Test-Verdict "failed=1 but no FAIL line" "FAIL" @((New-Fake host $good), (New-Fake client2 "[AUTOTEST-RESULT] scenario=x role=r passed=1 failed=1"))
    Test-Verdict "pooled tag fired by the host" "PASS" @((New-Fake host ($good + $tag)), (New-Fake client2 ($good + "[AUTOTEST] required-tags T.one")))
    Test-Verdict "a tag with a plus counts whole" "PASS" @((New-Fake host ($good + "[AUTOTEST-COVERAGE] role=r tag=T.A+B.c")), (New-Fake client2 ($good + "[AUTOTEST] required-tags T.A+B.c")))
    $late = "[AUTOTEST] FAIL save-untouched GameData.gd was changed"
    Test-Verdict "save FAIL after the result line" "FAIL" @((New-Fake host $good), (New-Fake client2 ($good + $late)))
    Test-Verdict "save FAIL beats a silent instance" "FAIL" @((New-Fake host "[AUTOTEST] FAIL save-sandbox x", "[AUTOTEST-RESULT] scenario=x role=r passed=0 failed=1"), (New-Fake client2 @()))
    Test-Verdict "save proof does not count as a check" "INCOMPLETE" @((New-Fake host $good), (New-Fake client2 "[AUTOTEST] PASS save-untouched 5", "[AUTOTEST-RESULT] scenario=x role=r passed=0 failed=0"))
    Test-Verdict "save proof missing" "FAIL" @((New-Fake host ($good + "[AUTOTEST] PASS save-untouched 5")), (New-Fake client2 $good)) $true
    Test-Verdict "client tag fired only by the host" "FAIL" @((New-Fake host ($good + $tag)), (New-Fake client2 ($good + "[AUTOTEST] required-tags-client T.one")))
    Test-Verdict "client tag fired by one of two clients" "FAIL" @((New-Fake host ($good + "[AUTOTEST] required-tags-client T.one")), (New-Fake client2 ($good + $tag)), (New-Fake client3 $good))
    Test-Verdict "host tag fired by the host" "PASS" @((New-Fake host ($good + $tag)), (New-Fake client2 ($good + "[AUTOTEST] required-tags-host T.one")))
    Test-Verdict "missing tag is declared residue" "PASS" @((New-Fake host ($good + "[AUTOTEST] required-tags T.one" + "[AUTOTEST] residue-tags T.one")), (New-Fake client2 $good))
    Test-Verdict "same line 12 times" "STUCK" @((New-Fake host $good), (New-Fake client2 (@("[AUTOTEST] load") * 12)))
    $threw = "[Error  :Wol Multiplayer] [AUTOTEST] FAIL exception ArgumentException: x at Answer", "[AUTOTEST-RESULT] scenario=x role=client passed=2 failed=1"
    Test-Verdict "a guest threw, the host ended too" "FAIL" @((New-Fake host "[AUTOTEST] FAIL other-game client: exception ArgumentException: x", "[AUTOTEST-RESULT] scenario=x role=r passed=1 failed=1"), (New-Fake client2 $threw)) -reason "client2 ended with an error: exception ArgumentException: x"
    Test-Verdict "a guest threw, the host never ended" "FAIL" @((New-Fake host "[AUTOTEST] PASS a b"), (New-Fake client2 $threw)) -reason "client2 ended with an error: exception ArgumentException: x"
    Test-Verdict "a guest threw, the host is stuck" "FAIL" @((New-Fake host (@("[AUTOTEST] load") * 12)), (New-Fake client2 $threw)) -reason "client2 ended with an error: exception ArgumentException: x"
    $lost = "[Error  :Wol Multiplayer] [AUTOTEST] FAIL goes-on not reached within 60 s: the exit", "[Error  :Wol Multiplayer] [AUTOTEST] FAIL moment-came goes-on", "[AUTOTEST-RESULT] scenario=x role=host passed=14 failed=2"
    $waits = "[AUTOTEST] PASS a b", "[Info   :Wol Multiplayer] [AUTOTEST] note waits 428 s into the test, last word PASS a; x"
    Test-Verdict "the host failed, a guest waits on" "FAIL" @((New-Fake host $lost), (New-Fake client2 $waits)) -reason "host failed: goes-on not reached within 60 s: the exit; host: 2 failed"
    Test-Verdict "the host failed, one of two guests waits on" "FAIL" @((New-Fake host $lost), (New-Fake client2 $good), (New-Fake client3 $waits)) -reason "host failed: goes-on"
    Test-Verdict "the host failed, a guest was closed" "FAIL" @((New-Fake host $lost), (New-Gone client2 $waits)) -reason "host failed: goes-on"
    Test-Verdict "the host failed, a guest ended well" "FAIL" @((New-Fake host $lost), (New-Fake client2 $good)) -reason "host: 2 failed"
    Test-Verdict "the host is content, a guest waits on" "INCOMPLETE" @((New-Fake host $good), (New-Fake client2 $waits)) -reason "no result from client2"
    Test-Verdict "a guest failed, the host waits on" "INCOMPLETE" @((New-Fake host $waits), (New-Fake client2 $lost)) -reason "no result from host"
    foreach ($case in @(@("a failed result", $lost, $true), @("a good one", $good, $false), @("failed, but no result yet", $lost[0..1], $false), @("ten failed", @("[AUTOTEST-RESULT] scenario=x role=host passed=1 failed=10"), $true), @("nothing", @(), $false))) {
        $right = [bool](Get-HostFailed $case[1]) -eq $case[2]
        if (-not $right) { $script:selfTestBad++ }
        Write-Host ("{0}ends the wait for the others: {1}" -f $(if ($right) { "ok  " } else { "BAD " }), $case[0])
    }
    Test-Verdict "a check with exception in its name" "FAIL" @((New-Fake host $good), (New-Fake client2 "[AUTOTEST] FAIL exceptions x", "[AUTOTEST-RESULT] scenario=x role=r passed=1 failed=1")) -reason "client2: 1 failed"
    Test-Verdict "same note 12 times" "PASS" @((New-Fake host $good), (New-Fake client2 ((@("[AUTOTEST] note FAIL-safe wait") * 12) + $good)))

    function Test-Compare([string]$name, [string]$expected, [string]$before, [string]$status) {
        $v = [pscustomobject]@{ Verdict = $before; ExitCode = 0; Reason = "checks" }
        $v = Add-CompareResult $v $status "At 1.0 s it differs"
        $mark = "ok  "
        if ($v.Verdict -ne $expected -or (($status -eq "MISMATCH" -or $status -eq "BAD" -or ($status -eq "FULL" -and $before -eq "PASS")) -and $v.Reason -notmatch 'At 1\.0 s')) {
            $mark = "BAD "; $script:selfTestBad++
        }
        Write-Host ("{0}{1,-42} {2,-10} {3}" -f $mark, $name, $v.Verdict, $v.Reason)
    }
    Test-Compare "screens match" "PASS" "PASS" "MATCH"
    Test-Compare "no recordings" "PASS" "PASS" "NONE"
    Test-Compare "one guest not compared" "PASS" "PASS" "PARTIAL"
    Test-Compare "screens differ" "FAIL" "PASS" "MISMATCH"
    Test-Compare "recordings unusable" "FAIL" "PASS" "BAD"
    Test-Compare "screens differ in a stuck run" "STUCK" "STUCK" "MISMATCH"
    Test-Compare "too full a computer" "INCOMPLETE" "PASS" "FULL"
    Test-Compare "a failed check on a full computer" "FAIL" "FAIL" "FULL"

    $looks = @{}
    1..3 | ForEach-Object { Add-SharedLook $looks @("Its Game", "Other") { param($n) $n -eq "Its Game" } }
    Add-SharedLook $looks @("Its Game", "Other") { param($n) $n -eq "Other" }
    $folder = Join-Path ([IO.Path]::GetTempPath()) ("wol-beside-" + [Guid]::NewGuid().ToString("N")); [void](New-Item -ItemType Directory $folder)
    try {
        $none = "$(@(Get-SharedNames $folder).Count)$(Get-SharedText $folder)"
        Set-Content -LiteralPath (Join-Path $folder "beside.txt") -Value @(Get-SharedLines $looks) -Encoding ascii
        Set-Content -LiteralPath (Join-Path $folder "shares-computer.txt") -Value "Its Game", "", "C:\x*" -Encoding ascii
        $got = "$none; $(Get-SharedText $folder); $(@(Get-SharedNames $folder) -join '/')"
    }
    finally { Remove-Item -LiteralPath $folder -Recurse -Force -Confirm:$false }
    $right = $got -eq "0; Its Game 75 %; Its Game"
    if (-not $right) { $script:selfTestBad++ }
    Write-Host ("{0}{1,-42} {2}" -f $(if ($right) { "ok  " } else { "BAD " }), "what the owner played beside a run", $got)

    function Test-Part([string]$name, [string]$expected, [string]$before, [int]$code, [string]$cells, [string]$why = "checks") {
        $v = Get-PartVerdict ([pscustomobject]@{ Verdict = $before; ExitCode = $code; Reason = $why }) $cells
        $is = "$($v.Verdict) $($v.ExitCode)"
        $mark = "ok  "
        if ($cells -and $v.Verdict -eq "PARTIAL" -and "VERDICT: $($v.Verdict) ($($v.Reason))" -cmatch 'PASS') { $is += " but says PASS" }
        if ($is -ne $expected -or $v.Reason -notmatch $why) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2,-10} {3}" -f $mark, $name, $is, $v.Reason)
    }
    Test-Part "the whole test" "PASS 0" "PASS" 0 ""
    Test-Part "some steps that are good" "PARTIAL 5" "PASS" 0 "a-*"
    Test-Part "some steps, one failed" "PARTIAL 1" "FAIL" 1 "a-*"
    $some = Get-PartVerdict ([pscustomobject]@{ Verdict = "FAIL"; ExitCode = 1; Reason = "checks" }) "a-*" @("a-1 passed 3 of 5", "a-2 passed 5 of 5")
    if ($some.Reason -notmatch '\(2 steps; a-1 passed 3 of 5\): checks$') { Write-Host "BAD  the step that passed 3 times of 5: $($some.Reason)"; $script:selfTestBad++ }
    function Test-Steps([string]$name, [string]$scenario, [bool]$can) {
        $text = Get-StepsFault $scenario (Join-Path $RepoRoot "WolMultiplayer\AutoTest")
        $mark = "ok  "
        if ([bool]$text -eq $can) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    Test-Steps "a test with steps to choose from" "ground-aims" $true
    Test-Steps "the first of two classes in one file" "spells-fire" $true
    Test-Steps "the second one, which has none" "outfits" $false
    Test-Steps "a test without any" "coop-move-smoke" $false
    $sum = @(Get-StepSums "[Info   :Wol Multiplayer] [AUTOTEST-STEP] a-1 passed 3 of 5", "[Info   :Wol Multiplayer] [AUTOTEST] PASS a-1 x")
    if ($sum.Count -ne 1 -or $sum[0] -ne "a-1 passed 3 of 5") { Write-Host "BAD  the sums of the steps: $($sum -join '|')"; $script:selfTestBad++ }
    Test-Part "some steps, a game that hung" "PARTIAL 4" "STUCK" 4 "a-*"
    Test-Part "some steps, the save was changed" "FAIL 1" "FAIL" 1 "a-*" "host: save-untouched x"

    function Test-Fault([string]$name, [bool]$missing, [string]$settings, [string[]]$lines) {
        $text = Get-MissingFault $lines (ConvertFrom-Json $settings)
        $mark = "ok  "
        if ([bool]$text -ne $missing) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    $calm = "9.0 link1 toHost #0 40b deliver +25.0", "9.5 link1 toHost #1 40b deliver +29.0"
    Test-Fault "packets were lost" $false '{"delayMs":25,"lossPct":5}' ($calm + "10.0 link1 toHost #2 40b drop loss")
    Test-Fault "no packet was lost" $true '{"delayMs":25,"lossPct":5}' $calm
    Test-Fault "the narrow line held packets back" $false '{"delayMs":25,"bandwidthKbps":256}' ($calm + "10.0 link1 toHost #2 900b deliver +54.0")
    Test-Fault "the narrow line did nothing" $true '{"delayMs":25,"bandwidthKbps":256}' $calm
    Test-Fault "a fault the game measures itself" $false '{"delayMs":50}' $calm

    function Test-Gaps([string]$name, [string]$expected, [string[]]$lines) {
        $text = Get-RecorderGaps $lines
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    $on = "[Info   :Wol Multiplayer] [Recorder] on (whole session: True, last 30 s: False)"
    Test-Gaps "the recorder found everything" "" $on
    Test-Gaps "enemies were not recorded" "EnemyStateSync.AssignNetId" @("[Warning:Wol Multiplayer] [Recorder] EnemyStateSync.AssignNetId not found; not recorded.", $on)
    Test-Gaps "the disk was full" "a file could not be written" @($on, "[Error  :Wol Multiplayer] [Recorder] Could not write a recording: IOException")
    Test-Gaps "a hook failed" "Arcana.Spawn" @("[Error  :Wol Multiplayer] [Recorder] Arcana.Spawn could not be hooked: x", $on)

    function Test-Lost([string]$name, [string]$expected, [string]$line) {
        $text = Get-LostFeatures @($on, $line)
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    Test-Lost "every feature started" "" "[Info   :Wol Multiplayer] [Feature] 41 found: InputInjector"
    Test-Lost "a patch did not apply" "PropSync" "[Error  :Wol Multiplayer] [Patch] Deferred patch FAILED: PropSync: null"
    function Test-SlowQuit([string]$name, [string]$expected, [string[]]$lines) {
        $text = Get-SlowQuit $lines
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    $quits = "[Info   :Wol Multiplayer] [Quit] The game is closing. After 0 ms. Network threads: WolNet-UDP."
    Test-SlowQuit "the game closed at once" "" @($quits, "[Info   :Wol Multiplayer] [Quit] The mod is done. After 310 ms. Network threads: none.")
    Test-SlowQuit "the patches took long to remove" "21400 ms" @($quits, "[Info   :Wol Multiplayer] [Quit] Patches removed. After 21400 ms. Network threads: none.")
    function Test-ModFault([string]$name, [string]$expected, [string[]]$lines) {
        $text = Get-ModFaults (@($on) + $lines)
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    $mapFault = "[Error  :Wol Multiplayer] [Pump] Stage 'loading map (loop 0 tier 3 stage 1)' failed: System.NullReferenceException"
    $broomFault = "[Error  :Wol Multiplayer] [Pump] Stage 'handler BroomRoam' failed (3 more since the last report): System.NullReferenceException"
    $msgFault = "[Error  :Wol Multiplayer] [Net] Error handling msg 0x01 len=4: EndOfStreamException: x"
    $says = "[Info   :Wol Multiplayer] [AUTOTEST] note provokes loading map"
    Test-ModFault "nothing threw" "" @("[Info   :Wol Multiplayer] [Pump] 40 stages")
    Test-ModFault "a stage threw" "handler BroomRoam" $broomFault
    Test-ModFault "a message threw" "0x01 len=4" $msgFault
    Test-ModFault "a number did not fit its message" "pace of a wave" "[Error  :Wol Multiplayer] [Wire] 'pace of a wave' does not fit: 300 goes out as 255"
    Test-ModFault "the scenario said so before" "" @($says, $mapFault)
    Test-ModFault "the scenario said so too late" "loading map (loop 0 tier 3 stage 1)" @($mapFault, $says)
    Test-ModFault "another one beside an announced one" "handler BroomRoam" @($says, $mapFault, $broomFault)
    # corrupt-fuzz: one announcement for each message type.
    $each = "pvp mode", "handler ShotPlace", "0x01 len=" | ForEach-Object { "[Info   :Wol Multiplayer] [AUTOTEST] note provokes $_" }
    $pvpFault = "[Error  :Wol Multiplayer] [Pump] Stage 'pvp mode' failed: System.IO.InvalidDataException: x"
    Test-ModFault "each type announced its own" "" ($each + $pvpFault + $msgFault + "[Error  :Wol Multiplayer] [Pump] Stage 'handler ShotPlace' failed: x")
    Test-ModFault "a stage that no type announced" "enemy sync, handler BroomRoam" ($each + $pvpFault + $broomFault + "[Error  :Wol Multiplayer] [Pump] Stage 'enemy sync' failed: x")
    Test-ModFault "an empty announcement excuses nothing" "0x01 len=4" @("[Info   :Wol Multiplayer] [AUTOTEST] note provokes ", $msgFault)

    Test-Lost "a feature lost its attribute" "InputInjector" "[Error  :Wol Multiplayer] [Feature] InputInjector has a Patch method but no [ModFeature]."

    function Test-List([string]$name, [string]$expected, [string]$list, [string]$rest) {
        try { $text = @(Expand-PerInstance "frame rate" $list 3 "0" "\d+" $rest) -join ' ' } catch { $text = "refused" }
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    Test-List "one value for all" "120 120 120" "120" ""
    Test-List "the last value holds for the rest" "144 60 60" "144,60" ""
    Test-List "the rest is given" "144 0 0" "144" "0"
    Test-List "no list" "0 0 0" "" ""
    Test-List "too many values" "refused" "1,2,3,4" ""
    Test-List "not a value" "refused" "fast" ""

    function Test-Mask([string]$name, [string]$expected, [int]$lane, [int]$threads, [long[]]$groups) {
        try { $text = "{0:x}" -f (Get-LaneMask $groups $lane $threads) } catch { $text = "refused" }
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    $two = 0xffffL, 0xffff0000L
    Test-Mask "lane 0 is in the first group" "ff" 0 8 $two
    Test-Mask "lane 1 is in the second" "ff0000" 1 8 $two
    Test-Mask "lane 2 is beside lane 0" "ff00" 2 8 $two
    Test-Mask "lane 4 shares with lane 0" "ff" 4 8 $two
    Test-Mask "never across both groups" "3f0000" 1 6 $two
    Test-Mask "what is left of a group is not used" "3f" 4 6 $two
    Test-Mask "more than a group has" "refused" 0 18 $two
    Test-Mask "half a core" "refused" 0 3 $two

    function Test-CpuUse([string]$name, [string]$expected, [datetime]$noted, [datetime]$afterWaiting) {
        $game = [pscustomobject]@{ StartTime = $asked.AddSeconds(-100); ExitTime = $noted; Later = $afterWaiting
            TotalProcessorTime = [TimeSpan]::FromSeconds(50); PrivilegedProcessorTime = [TimeSpan]::FromSeconds(25) }
        $game | Add-Member ScriptMethod WaitForExit { param($ms) $this.ExitTime = $this.Later; $true }
        $text = (Get-CpuUse $game $asked) -replace "`t", " "
        $mark = "ok  "
        if ($text -ne $expected) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    # One clock for all of it: on a busy computer half a second between two readings changed the seconds.
    $asked = Get-Date; $never = [datetime]::FromFileTime(0); $ended = $asked.AddSeconds(-50)
    Test-CpuUse "a game that has ended" "50 1.00 0.50" $ended $ended
    Test-CpuUse "its end is written down a little later" "50 1.00 0.50" $never $ended
    Test-CpuUse "its end is never written down" "100 0.50 0.25" $never $never

    function Test-That([string]$name, [bool]$ok, [string]$text = "") {
        $mark = "ok  "
        if (-not $ok) { $mark = "BAD "; $script:selfTestBad++ }
        Write-Host ("{0}{1,-42} {2}" -f $mark, $name, $text)
    }
    # A real program that closes by itself, and what is said of it.
    $goneLog = Join-Path ([IO.Path]::GetTempPath()) ("wol-gone-" + [Guid]::NewGuid().ToString("N") + ".log")
    try {
        [IO.File]::WriteAllLines($goneLog, @("first", "second", "", "third", "fourth"))
        $short = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList "/c exit 3" -WindowStyle Hidden -PassThru
        [void]$short.Handle
        # A run asks for this only once the game has ended. On a full computer this one took longer for that than the 10 s that are waited there (2026-12-30 21:42).
        [void]$short.WaitForExit(300000)
        $said = Get-GoneText "client2" $short $goneLog
        Test-That "a closed game says when, how and its last lines" ($said -match '^the game of client2 has gone \d+ s after its start, at \d\d:\d\d:\d\d, exit code 3; .*: second \| third \| fourth$') $said
        $deep = [pscustomobject]@{ StartTime = $asked; ExitTime = $asked.AddSeconds(163); ExitCode = -1073741571 }
        $deep | Add-Member ScriptMethod WaitForExit { param($ms) $true }
        $said = Get-GoneText "client3" $deep "$goneLog.none"
        $slow = [pscustomobject]@{ StartTime = $asked; ExitTime = $asked.AddSeconds(9); ExitCode = 0 }
        $slow | Add-Member ScriptMethod WaitForExit { param($ms) $false }
        $stays = Get-GoneText "host" $slow "$goneLog.none"
        Test-That "one that still runs has not gone" ($stays -match '^the game of host was still running after 10 s .*it wrote no log$') $stays
        Test-That "an endless recursion is named" ($said -match '163 s after its start.*exit code 0xC00000FD \(stack overflow.*it wrote no log$') $said
    } finally { if (Test-Path -LiteralPath $goneLog) { Remove-Item -LiteralPath $goneLog -Force } }
    # The games of a run start together: each is watched from the first moment on, whatever the others do.
    $upFolder = Join-Path ([IO.Path]::GetTempPath()) ("wol-up-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $upFolder | Out-Null
    try {
        function Test-Up([string]$name, [string]$expected, [string[]]$logs, [bool[]]$gone, [bool[]]$windows) {
            $script:upClock = [DateTime]::UtcNow; $script:upMuted = 0; $games = @()
            for ($n = 0; $n -lt $logs.Count; $n++) {
                $log = Join-Path $upFolder "$n.log"
                if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force }
                if ($logs[$n]) { [IO.File]::WriteAllText($log, $logs[$n]) }
                $process = [pscustomobject]@{ Id = $n; HasExited = $gone[$n] }
                $process | Add-Member ScriptMethod Refresh { }
                $games += New-Launched $process "L9-i$($n + 1)" "game$n" $log
            }
            $said = "up"
            try { Wait-GamesUp $games 90 { param($id) if ($windows[$id]) { [IntPtr]1 } else { [IntPtr]::Zero } } { $script:upMuted++ } { $script:upClock = $script:upClock.AddSeconds(3); $script:upClock } }
            catch { $said = $_.Exception.Message }
            Test-That $name ($said -eq $expected -and ($expected -ne "up" -or $script:upMuted -eq $games.Count)) $said
        }
        $proof = { param($n) "[Info] [AUTOTEST] sandbox mode=field path=C:/x/$SandboxFolderName/L9-i$n/ profile=cleared realFiles=5" }
        Test-Up "all games up" "up" @((& $proof 1), (& $proof 2), (& $proof 3)) @($false, $false, $false) @($true, $true, $true)
        Test-Up "the second is on another folder" "save-sandbox: L9-i2 wrong sandbox folder: C:/x/$SandboxFolderName/L9-i1/" @((& $proof 1), (& $proof 1)) @($false, $false) @($true, $true)
        Test-Up "the second without proof, the first without window" "save-sandbox: L9-i2 did not log its sandbox in time." @((& $proof 1), "a log") @($false, $false) @($false, $false)
        Test-Up "the second wrote no log at all" "save-sandbox: L9-i2 did not log its sandbox in time." @((& $proof 1), "") @($false, $false) @($true, $false)
        Test-Up "the second has gone" "The game quit while starting (game1). Is Steam running?" @((& $proof 1), "a log") @($false, $true) @($true, $false)
        Test-Up "the second has no window" "No game window after 90s (game1)." @((& $proof 1), (& $proof 2)) @($false, $false) @($true, $false)
        foreach ($name in "wol-L9-stage.txt", "wol-L9-arrived-1.txt", "wol-L91-stage.txt", "wol-L8-stage.txt", "wol-L9-notes.log", "other.txt") { [IO.File]::WriteAllText((Join-Path $upFolder $name), "x") }
        Clear-StageFiles 9 $upFolder
        $kept = @(Get-ChildItem -LiteralPath $upFolder -File | Where-Object { $_.Name -notmatch '^\d\.log$' } | ForEach-Object { $_.Name } | Sort-Object) -join " "
        Test-That "only this lane's files of the run before go" ($kept -eq "other.txt wol-L8-stage.txt wol-L91-stage.txt wol-L9-notes.log") $kept
    } finally { Remove-TreeSafe $upFolder }
    $up = "[Info   :Wol Multiplayer] [AUTOTEST] note window 1344x576", "[AUTOTEST] note window 640x360"
    Test-That "the window has the size asked for" ((Get-WindowFault $up "1344x576") -eq "")
    Test-That "the window has another size" ((Get-WindowFault $up "1280x720") -eq "1344x576 instead of 1280x720")
    Test-That "enough room on the disk" ((Get-DiskFault "C:\" (5GB)) -eq "")
    Test-That "too little room on the disk" ((Get-DiskFault "C:\" (300MB)) -eq "drive C:\ has 300 MB free, a run needs 5 GB")
    $folder = Join-Path ([System.IO.Path]::GetTempPath()) ("wol-secrets-test-" + [Guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $folder | Out-Null
    try {
        function Test-Secret([string]$name, [string]$expected, [string]$text) {
            $file = Join-Path $folder "LogOutput_host.log"
            [System.IO.File]::WriteAllText($file, $text)   # UTF-8, as BepInEx writes it
            $list = "start`trun", "password`tpw-lobby-1", "password`tab", "password`tp$([char]0xE4)ssword", "join-secret`tinvite-77", "session-token`t11473584667167602694"
            $told = Find-Secrets $list @($file)
            Test-That $name ($told -ceq $expected) $told
        }
        Test-Secret "no secret in the log" "" "a guest joined, slot 1, password given: yes, ab, 77"
        Test-Secret "the password" "password in LogOutput_host.log" "x`r`nHello pw-lobby-1x"
        Test-Secret "a password with other signs" "password in LogOutput_host.log" "p$([char]0xE4)ssword"
        Test-Secret "the join secret" "join-secret in LogOutput_host.log" "lobby data invite-77"
        Test-Secret "the token as a number" "session-token in LogOutput_host.log" "token=11473584667167602694"
        Test-Secret "the token as a number below nothing" "session-token in LogOutput_host.log" "token=-6973159406541948922"
        Test-Secret "the token by its bytes" "session-token in LogOutput_host.log" "06-B8-E4-12-77-5C-3A-9F"
        Test-Secret "the token in base 16" "session-token in LogOutput_host.log" "0x9f3a5c7712e4b806"
        Test-Secret "across two blocks" "password in LogOutput_host.log" (("x" * (4MB - 5)) + "pw-lobby-1")
        Test-Secret "two of them" "join-secret in LogOutput_host.log, password in LogOutput_host.log" "invite-77 pw-lobby-1"
    }
    finally { Remove-TreeSafe $folder }

    $line = "[Info   :Wol Multiplayer] [Pvp] round over: slot 1 wins, score 12"
    Test-That "a line in every frame" ((Get-LogGrowthFault (@($line) * 60000) 900) -eq "15.3 MB an hour, at most 5; 60000 times: $($line -replace '\d+', '#')") (Get-LogGrowthFault (@($line) * 60000) 900)
    Test-That "a usual log" ((Get-LogGrowthFault (@($line) * 6000) 900) -eq "")
    Test-That "what only a test writes" ((Get-LogGrowthFault (@("[Info] [AUTOTEST] note $line") * 60000) 900) -eq "")
    Test-That "too short to tell" ((Get-LogGrowthFault (@($line) * 60000) 500) -eq "")
    Test-That "the size was not logged" ((Get-WindowFault @("[AUTOTEST] load") "1280x720") -eq "size not logged")
    $shapes = @((Get-LanePlan "C:\x" 0 3 "" "0" "" "21:9,4:3").Instances | ForEach-Object { $_.Window }) -join ' '
    Test-That "each game its shape" ($shapes -eq "1344x576 1024x768 1024x768") $shapes
    $shapes = @((Get-LanePlan "C:\x" 0 2 "").Instances | ForEach-Object { $_.Window }) -join ' '
    Test-That "16:9 if nothing is said" ($shapes -eq "1280x720 1280x720") $shapes

    # A lane that builds holds up whoever needs the same folder, and nobody else. The other one is a thread of its own, as a lock lets its own thread in again.
    $busy = Join-Path ([System.IO.Path]::GetTempPath()) ("wol-build-" + [Guid]::NewGuid().ToString("N"))
    function Test-BuildLock([string]$dir) {
        $other = [powershell]::Create()
        try {
            [void]$other.AddScript('param($common, $dir) . $common; try { $m = Enter-BuildLock $dir 0; Exit-NamedMutex $m; "free" } catch { "$_" }').AddArgument((Join-Path $PSScriptRoot "lane-common.ps1")).AddArgument($dir)
            return "$($other.Invoke() | Select-Object -Last 1)"
        }
        finally { $other.Dispose() }
    }
    $holds = Enter-BuildLock $busy 0
    try {
        $said = Test-BuildLock $busy
        Test-That "who needs the folder that is being built waits" ($said -like "Timed out*") $said
        $said = Test-BuildLock ($busy.ToUpperInvariant() + "\")
        Test-That "the same folder written in another way" ($said -like "Timed out*") $said
        $said = Test-BuildLock "$busy-2"
        Test-That "a lane with another folder starts meanwhile" ($said -eq "free") $said
    }
    finally { Exit-NamedMutex $holds }
    $said = Test-BuildLock $busy
    Test-That "the folder is free after the build" ($said -eq "free") $said
    $turn = 'Enter-NamedMutex "wol-mp-build"'
    Test-That "builds go one at a time, and copying waits for none in another folder" (${function:Invoke-ModBuild}.ToString().Contains($turn) -and -not ${function:Copy-ModToLane}.ToString().Contains($turn))

    # Runs that come, go and are killed. $key: "" = without the registry, else a key below HKEY_CURRENT_USER.
    function Test-Settings([string]$key) {
        $where = "in memory"
        if ($key) { $where = "in the registry" }
        else {
            $key = "memory"
            $script:fakeSettings = @()
            function Read-GameSettings([string]$key) { $script:fakeSettings }
            function Write-GameSettings([string]$key, [object[]]$values) { $script:fakeSettings = $values }
        }
        $script:fakeGames = @()
        function Get-LaneGames([string]$laneDir) { $script:fakeGames }
        function Test-OwnerPlays { $false }
        function New-Value([string]$name, [string]$kind, $data) { [pscustomobject]@{ Name = $name; Kind = $kind; Data = $data } }
        $own = @((New-Value "Height" "DWord" 1080), (New-Value "Id" "Binary" ([byte[]](1, 2, 0))), (New-Value "Text" "String" "a %PATH% b"), (New-Value "Width" "DWord" 1440))
        $test = @((New-Value "Height" "DWord" 360), (New-Value "New" "DWord" 1), (New-Value "Width" "DWord" 640))
        function Test-Now([string]$name, [object[]]$expected) {
            $now = Get-SettingsText @(Read-GameSettings $key)
            Test-That "$name, $where" ($now -ceq (Get-SettingsText $expected)) $(($now -replace "`n", ' '))
        }
        $folder = Join-Path ([System.IO.Path]::GetTempPath()) ("wol-settings-test-" + [Guid]::NewGuid().ToString("N"))
        $copy = "$folder\game-settings.xml"
        try {
            Write-GameSettings $key $own
            $a = Enter-GameSettings "C:\x" $key $folder $false
            Write-GameSettings $key $test
            $b = Enter-GameSettings "C:\x" $key $folder $false
            Test-That "the first to end leaves them, $where" ((Exit-GameSettings $a) -eq "in-use")
            Test-Now "the second still has the test's" $test
            Test-That "the last one puts them back, $where" ((Exit-GameSettings $b) -eq "done")
            Test-Now "as they were" $own
            Test-That "no copy is left, $where" (-not (Test-Path -LiteralPath $copy))

            $a = Enter-GameSettings "C:\x" $key $folder $false
            Write-GameSettings $key $test
            $a.File.Dispose()   # what Windows does when the run is killed
            $script:fakeGames = @("a game")
            Test-That "not while its games are open, $where" ((Restore-GameSettings "C:\x" $key $folder) -eq "games")
            $b = Enter-GameSettings "C:\x" $key $folder $false
            $script:fakeGames = @()
            Test-That "the next run after a kill does it, $where" ((Exit-GameSettings $b) -eq "done")
            Test-Now "as they were before the kill" $own

            $a = Enter-GameSettings "C:\x" $key $folder $false
            Write-GameSettings $key $test
            $a.File.Dispose()
            Test-That "the watcher after a kill does it, $where" ((Restore-GameSettings "C:\x" $key $folder) -eq "done")
            Test-Now "as they were before that kill" $own
            Test-That "nothing is left to do, $where" ((Restore-GameSettings "C:\x" $key $folder) -eq "none")

            Write-GameSettings $key @()
            $a = Enter-GameSettings "C:\x" $key $folder $false
            Write-GameSettings $key $test
            [void](Exit-GameSettings $a)
            Test-Now "a game that was never started here" @()
        }
        finally { Remove-TreeSafe $folder }
    }
    # The owner's own game beside the tests: made-up games and a made-up save, never theirs.
    function New-Game([string]$path) { [pscustomobject]@{ Path = $path } }
    $own = @("D:\Games\Wizard of Legend", "C:\WoL-P2")
    $lane = New-Game "C:\WoL-Lanes\L0\i1\WizardOfLegend.exe"
    $theirs = New-Game "d:\games\wizard of legend\WizardOfLegend.exe"
    Test-That "the owner's game is known by its place" (@(Get-OwnerGames $own @($lane, $theirs, (New-Game "C:\WoL-P2\WizardOfLegend.exe"))).Count -eq 2)
    Test-That "a lane's game is not theirs, nor one of an unknown place" (@(Get-OwnerGames $own @($lane, (New-Game $null), (New-Game "D:\Games\Wizard of Legend 2\WizardOfLegend.exe"))).Count -eq 0)
    Test-That "nothing runs" (@(Get-OwnerGames $own @()).Count -eq 0)
    Test-That "a path of shares-computer.txt is not a lane's game" (-not (Test-SharedProgram "D:\Games\Wizard of Legend\WizardOfLegend.exe" @($lane)) -and (Test-SharedProgram "D:/Games/Wizard of Legend/WizardOfLegend.exe" @($lane, $theirs)))
    $folder = Join-Path ([System.IO.Path]::GetTempPath()) ("wol-owner-test-" + [Guid]::NewGuid().ToString("N"))
    try {
        $save = "$folder\save"; $game = "$folder\game"
        New-Item -ItemType Directory -Force -Path "$save\153", "$save\$SandboxFolderName\L0-i1", "$game\BepInEx" | Out-Null
        foreach ($name in @("153\GameData.gd", "153\GameVars.gv", "$SandboxFolderName\L0-i1\GameData.gd", "error-1.log")) { Set-Content -LiteralPath "$save\$name" -Value "one" }
        $no = { $false }; $yes = { $true }
        $before = Get-RealSaveHashes $save $no
        Test-That "the save's files, without the tests' own" ((@($before.Keys) -join ' ') -ceq "153\GameData.gd 153\GameVars.gv") (@($before.Keys) -join ' ')
        Test-That "nothing changed" (@(Compare-SaveHashes $before (Get-RealSaveHashes $save $no)).Count -eq 0)
        # Held as the game holds it while it saves: whoever opened it would fail here, and would make the game's saving fail.
        $held = New-Object System.IO.FileStream("$save\153\GameData.gd", 'Open', 'ReadWrite', 'None')
        try {
            $quiet = Get-RealSaveHashes $save $yes
            Test-That "no file is opened while the owner plays" (@($quiet.Values | Where-Object { $_ -notlike "- *" }).Count -eq 0)
            Test-That "a look without hashes still says unchanged" (@(Compare-SaveHashes $before $quiet).Count -eq 0)
            $refused = ""
            try { [void](Copy-RealSave $before "$folder\copy" $save $yes) } catch { $refused = $_.Exception.Message }
            Test-That "no copy of the save while the owner plays" ($refused.StartsWith($OwnerPlaysText) -and -not (Test-Path -LiteralPath "$folder\copy")) $refused
            Test-That "a run goes on without the copy" ((Copy-RealSaveForRun $before "$folder\copy" $save $yes 6>$null) -eq "")
        }
        finally { $held.Dispose() }
        $script:asked = 0
        $comes = { $script:asked++; $script:asked -gt 1 }
        $half = Get-RealSaveHashes $save $comes
        Test-That "asked again before each file" ($half["153\GameData.gd"] -notlike "- *" -and $half["153\GameVars.gv"] -like "- *")
        Test-That "the copy is true" ((Copy-RealSave $before "$folder\copy" $save $no) -eq "$folder\copy" -and @(Compare-SaveHashes $before (Get-RealSaveHashes "$folder\copy" $no)).Count -eq 0)
        $time = (Get-Item -LiteralPath "$save\153\GameData.gd").LastWriteTimeUtc
        Set-Content -LiteralPath "$save\153\GameData.gd" -Value "two"; (Get-Item -LiteralPath "$save\153\GameData.gd").LastWriteTimeUtc = $time
        Test-That "other content at the same time and length is seen" ((@(Compare-SaveHashes $before (Get-RealSaveHashes $save $no)) -join ' ') -ceq "153\GameData.gd")
        (Get-Item -LiteralPath "$save\153\GameData.gd").LastWriteTimeUtc = $time.AddSeconds(1)
        Set-Content -LiteralPath "$save\153\new.txt" -Value "x"
        $changed = @(Compare-SaveHashes $before (Get-RealSaveHashes $save $yes))
        Test-That "a change and a new file are seen without opening" (($changed -join ' ') -ceq "153\GameData.gd 153\new.txt") ($changed -join ' ')

        $idle = { param($f) $false }; $since = [DateTime]::UtcNow.AddMinutes(-1); $log = "$game\BepInEx\LogOutput.log"
        Test-That "the owner never played" (-not (Test-OwnerPlayed $since @($game) $idle @()))
        Set-Content -LiteralPath $log -Value "x"; (Get-Item -LiteralPath $log).LastWriteTimeUtc = $since.AddSeconds(-5)
        Test-That "they played before the run only" (-not (Test-OwnerPlayed $since @($game) $idle @()))
        (Get-Item -LiteralPath $log).LastWriteTimeUtc = $since.AddSeconds(5)
        Test-That "they played and closed it between two looks" (Test-OwnerPlayed $since @($game) $idle)
        Test-That "they play now" (Test-OwnerPlayed ([DateTime]::UtcNow.AddMinutes(1)) @($game) { param($f) $true })
        # With a profile of the mod manager the log lies in the profile.
        (Get-Item -LiteralPath $log).LastWriteTimeUtc = $since.AddSeconds(-5)
        New-Item -ItemType Directory -Force -Path "$folder\profiles\Default\BepInEx", "$folder\profiles\Other" | Out-Null
        $theirProfiles = @(Get-OwnerProfiles "$folder\profiles")
        Test-That "a profile without a log" (-not (Test-OwnerPlayed $since @($game) $idle $theirProfiles))
        Set-Content -LiteralPath "$folder\profiles\Default\BepInEx\LogOutput.log" -Value "x"
        Test-That "they played with a profile and closed it" (Test-OwnerPlayed $since @($game) $idle $theirProfiles)
        Test-That "that was before the run" (-not (Test-OwnerPlayed ([DateTime]::UtcNow.AddMinutes(1)) @($game) $idle $theirProfiles))
        Test-That "no mod manager, no profiles" (@(Get-OwnerProfiles "$folder\nowhere").Count -eq 0)
    }
    finally { Remove-TreeSafe $folder }

    function Test-Judged([string]$name, [string]$fault, [bool]$note, $judged) {
        Test-That $name (($judged.Fault -like $fault) -and ([bool]$judged.Note -eq $note)) "$($judged.Fault) | $($judged.Note)"
    }
    $mine = "153\GameData.gd"; $sure = "L0-i1 ok", "L0-i2 ok"
    Test-Judged "no change: nothing to say" "" $false (Get-SaveJudgement @() $true $sure)
    Test-Judged "a change without the owner's game is a fault" "real-save-changed: 153\GameData.gd" $false (Get-SaveJudgement @($mine) $false $sure)
    Test-Judged "a change beside the owner's game is a note" "" $true (Get-SaveJudgement @($mine, "153\GameSettings.gs", "wol-mp-backup-20270101-120000\GameData.gd") $true $sure)
    Test-Judged "a file that the game does not write is a fault all the same" "real-save-changed: 153\new.txt (*" $false (Get-SaveJudgement @($mine, "153\new.txt") $true $sure)
    Test-Judged "a test game without the proof of its sandbox" "real-save-changed: 153\GameData.gd (*L0-i2 waiting*" $false (Get-SaveJudgement @($mine) $true @("L0-i1 ok", "L0-i2 waiting"))
    Test-Judged "a test game in another folder" "real-save-changed: *wrong sandbox folder*" $false (Get-SaveJudgement @($mine) $true @("L0-i1 wrong sandbox folder: C:/x/"))
    # A run whose games start once more without the mod: each start proves itself by its own log.
    $folder = Join-Path ([IO.Path]::GetTempPath()) "wol-proofs-$PID"; New-Item -ItemType Directory -Path $folder -Force | Out-Null
    try {
        $two = @(foreach ($n in 1, 2) { [pscustomobject]@{ Tag = "L9-i$n"; Role = "r$n"; Process = $true; Log = "$folder\first$n.log" } })
        $line = { param($n) "[Info   :SaveSandbox] [AUTOTEST] sandbox mode=field path=C:/x/$SandboxFolderName/L9-i$n/ profile=kept realFiles=1" }
        foreach ($n in 1, 2) { Set-Content -LiteralPath "$folder\first$n.log" -Value (& $line $n); Set-Content -LiteralPath "$folder\WithoutMod_r$n.log" -Value (& $line $n) }
        $all = { (@(Get-SandboxProofs $two) + @(Get-SandboxProofs $two $folder)) -join ', ' }
        Test-That "both starts of both games name their sandbox" ((& $all) -ceq "L9-i1 ok, L9-i2 ok, L9-i1 without-mod ok, L9-i2 without-mod ok") (& $all)
        Set-Content -LiteralPath "$folder\WithoutMod_r2.log" -Value "a log"
        Test-That "one without the mod does not, its first start did" ((& $all) -ceq "L9-i1 ok, L9-i2 ok, L9-i1 without-mod ok, L9-i2 without-mod waiting") (& $all)
        Remove-Item -LiteralPath "$folder\WithoutMod_r2.log"
        Test-That "one without the mod wrote no log" ((& $all).EndsWith("L9-i2 without-mod waiting")) (& $all)
        Set-Content -LiteralPath "$folder\WithoutMod_r2.log" -Value (& $line 1); Set-Content -LiteralPath "$folder\first1.log" -Value "a log"
        Test-That "the first start does not, and a second one is in another's folder" ((& $all) -ceq "L9-i1 waiting, L9-i2 ok, L9-i1 without-mod ok, L9-i2 without-mod wrong sandbox folder: C:/x/$SandboxFolderName/L9-i1/") (& $all)
        $two[1].Process = $null
        Test-That "a game that was never started is not asked" ((& $all) -ceq "L9-i1 waiting, L9-i1 without-mod ok") (& $all)
    }
    finally { Remove-TreeSafe $folder }
    $words = @(@((Get-SaveJudgement @($mine) $true $sure).Note) -match 'real-save-changed|save-sandbox|save-untouched')
    Test-That "the note is not taken for a fault by a suite" ($words.Count -eq 0)
    $saw = "[Warning:Wol] [AUTOTEST] note save-changed GameData.gd was changed"
    foreach ($case in @(@($false, "FAIL", "client2: save-untouched GameData.gd"), @($true, "PASS", ""))) {
        $v = Get-RunVerdict @((New-Fake host ($good + "[AUTOTEST] PASS save-untouched 5")), (New-Fake client2 ($good + $saw))) "" $true $case[0]
        Test-That "a game saw the save change, the owner played: $($case[0])" ($v.Verdict -eq $case[1] -and $v.Reason.StartsWith($case[2])) "$($v.Verdict) $($v.Reason)"
    }
    $v = Get-RunVerdict @((New-Fake host ($good + $saw)), (New-Fake client2 $good)) "" $true $true
    Test-That "a game that did not look at the save at all, beside the owner's" ($v.Verdict -eq "FAIL") "$($v.Verdict) $($v.Reason)"
    $v = Get-RunVerdict @((New-Fake host ($good + "[AUTOTEST] FAIL save-sandbox x")), (New-Fake client2 ($good + $saw))) "" $true $true
    Test-That "a sandbox that failed counts whoever plays" ($v.Verdict -eq "FAIL" -and $v.Reason -match 'save-sandbox') "$($v.Verdict) $($v.Reason)"

    . (Join-Path $PSScriptRoot "owner-window.ps1")
    $says = @([WolOwnerWindow]::Say(1920, 1080, $false, 1920, 1080), [WolOwnerWindow]::Say(1920, 1080, $true, 1920, 1080), [WolOwnerWindow]::Say(1280, 720, $false, 1920, 1080), [WolOwnerWindow]::Say(0, 0, $true, 1920, 1080)) -join ', '
    Test-That "what a window is" ($says -ceq "1920x1080 1, 1920x1080 0, 1280x720 0, ") $says
    Test-That "a program without a window of the game" ([WolOwnerWindow]::Shape($PID) -ceq "")

    # The window in the registry while the owner plays, on values in memory.
    function Test-OwnerWindow {
        $script:fakeSettings = @(); $script:fakeGames = @(); $script:fakePlays = $false
        function Read-GameSettings([string]$key) { $script:fakeSettings }
        function Write-GameSettings([string]$key, [object[]]$values) { $script:fakeSettings = $values }
        function Get-LaneGames([string]$laneDir) { $script:fakeGames }
        function Test-OwnerPlays { $script:fakePlays }
        function New-Window([int]$w, [int]$h, [int]$full, [string]$other = "a") {
            @(("Screenmanager Resolution Width_h1", $w), ("Screenmanager Resolution Height_h2", $h), ("Screenmanager Is Fullscreen mode_h3", $full) | ForEach-Object { [pscustomobject]@{ Name = $_[0]; Kind = "DWord"; Data = $_[1] } }) +
                @([pscustomobject]@{ Name = "Other"; Kind = "String"; Data = $other })
        }
        function Get-Now { "$(Get-WindowShape $script:fakeSettings) $(($script:fakeSettings | Where-Object { $_.Name -eq 'Other' }).Data)" }
        $folder = Join-Path ([System.IO.Path]::GetTempPath()) ("wol-window-test-" + [Guid]::NewGuid().ToString("N"))
        try {
            $script:fakeSettings = New-Window 1920 1080 0
            $a = Enter-GameSettings "C:\x" "memory" $folder $false
            $script:fakeSettings = New-Window 1280 720 0
            Test-That "a test's window goes back at once" ((Update-OwnerSettings "memory" $folder $false) -eq "back" -and (Get-Now) -eq "1920x1080 0 a") (Get-Now)
            Test-That "and then there is nothing to do" ((Update-OwnerSettings "memory" $folder $false) -eq "")
            # The owner plays: nobody writes, and only what their window shows is taken for theirs.
            $script:fakePlays = $true
            $script:fakeSettings = New-Window 1280 720 0
            Test-That "a test's window beside the owner's game is left alone" ((Update-OwnerSettings "memory" $folder $true @("1920x1080 0")) -eq "" -and (Get-Now) -eq "1280x720 0 a") (Get-Now)
            $script:fakeSettings = New-Window 2560 1440 1 "b"
            Test-That "a size that no window of theirs has is not theirs" ((Update-OwnerSettings "memory" $folder $true @("1920x1080 0", "")) -eq "")
            Test-That "the full screen that they chose is kept" ((Update-OwnerSettings "memory" $folder $true @("", "2560x1440 1")) -eq "kept")
            $script:fakeSettings = New-Window 1344 576 0 "b"
            Test-That "the last run to end writes nothing while they play" ((Exit-GameSettings $a) -eq "owner" -and (Get-Now) -eq "1344x576 0 b") (Get-Now)
            $script:fakePlays = $false
            Test-That "after their game it is put back" ((Restore-GameSettings "C:\x" "memory" $folder) -eq "done" -and (Get-Now) -eq "2560x1440 1 b") (Get-Now)
            # A window of a test that was left there is not taken for the owner's.
            $script:fakeSettings = New-Window 1024 768 0 "c"
            $a = Enter-GameSettings "C:\x" "memory" $folder $false 6>$null
            [void](Exit-GameSettings $a)
            Test-That "a leftover of the tests is not taken for theirs" ((Get-Now) -eq "2560x1440 1 c") (Get-Now)
            $script:fakePlays = $true; $script:fakeSettings = New-Window 2560 1440 1
            $a = Enter-GameSettings "C:\x" "memory" $folder $false
            $script:fakeSettings = New-Window 1280 720 0
            Test-That "a small window that they chose themselves is kept" ((Update-OwnerSettings "memory" $folder $true @("1280x720 0")) -eq "kept")
            $script:fakePlays = $false
            [void](Exit-GameSettings $a)
            $a = Enter-GameSettings "C:\x" "memory" $folder $false 6>$null
            [void](Exit-GameSettings $a)
            Test-That "and stays theirs at the next run" ((Get-Now) -eq "1280x720 0 a") (Get-Now)
        }
        finally { Remove-TreeSafe $folder }
    }
    Test-OwnerWindow

    Test-Settings ""
    if ($SelfTestRegistry) {
        $ownKey = "Software\wol-autotest-selftest-" + [Guid]::NewGuid().ToString("N")
        try { Test-Settings $ownKey }
        finally { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($ownKey, $false) }
    }

    $good = @("mod-is-gone", "file-shape", "save-read", "hub", "loadout", "relic", "platinum", "saved-again", "no-error" | ForEach-Object { "[AUTOTEST] PASS without-mod.$_ x" })
    $end = "[AUTOTEST-RESULT] scenario=without-mod passed=9 failed=0"
    Test-That "without the mod: all is well" ((Get-WithoutModFault ($good + $end)) -eq "")
    Test-That "without the mod: a check that failed" ((Get-WithoutModFault ($good + "[AUTOTEST] FAIL without-mod.hub no" + $end)) -eq "without-mod.hub no")
    Test-That "without the mod: a step that was left out" ((Get-WithoutModFault (@($good | Where-Object { $_ -notmatch 'platinum' }) + $end)) -eq "platinum was not looked at")
    Test-That "without the mod: a game that closed" ((Get-WithoutModFault $good) -eq "no result")
    Test-That "without the mod: a game that said nothing" ((Get-WithoutModFault @()) -eq "no result")
    $gapFile = Join-Path ([IO.Path]::GetTempPath()) "wol-launch-gap-$PID.txt"
    try {
        foreach ($case in @(@("8", 8), @("2.5", 2.5), @("0", 0), @("31", 0), @("eight", 0), @("", 0))) {
            [IO.File]::WriteAllText($gapFile, $case[0])
            Test-That "launch gap, '$($case[0])' in the file" ((Read-LaunchGap $gapFile) -eq $case[1])
        }
    }
    finally { Remove-Item -LiteralPath $gapFile -Force -ErrorAction SilentlyContinue }
    Test-That "launch gap, no file" ((Read-LaunchGap $gapFile) -eq 0)

    # What a stopped test left behind.
    $cfgFile = Join-Path ([IO.Path]::GetTempPath()) ("wol-self-test-" + [Guid]::NewGuid().ToString("N") + ".cfg")
    try {
        $wide = [string][char]0x307E + "W W"
        $file = @("## Settings", "[AutoTest]", "# Default value: ", "Scenario = layout-2", "", "[Network]", "# Default value: true", "UseUDP = false",
            "# Default value: 127.0.0.1", "HostIP = 10.0.0.9", "# Default value: ", "Password = secret", "[Diagnostics]", "# Default value: false", "SyncRecord = true", "# Default value: false",
            "FeelRecorder = true", "[Players]", "# Default value: true", "OffscreenArrows = true", "# Default value: ", "Name = $wide", "[Session]", "Odd = 5", "# Default value: 60", "RejoinGraceSeconds = 6")
        [IO.File]::WriteAllLines($cfgFile, [string[]]$file, [Text.Encoding]::UTF8)
        $said = Reset-PlayerSettings $cfgFile
        $now = @([IO.File]::ReadAllLines($cfgFile, [Text.Encoding]::UTF8))
        Test-That "settings, the player's are back" (@("HostIP = 127.0.0.1", "Password = ", "FeelRecorder = false", "OffscreenArrows = true", "Name = ", "RejoinGraceSeconds = 60" |
            Where-Object { $now -cnotcontains $_ }).Count -eq 0)
        Test-That "settings, the run's own and one without a default stay" (@("Scenario = layout-2", "UseUDP = false", "SyncRecord = true", "Odd = 5" | Where-Object { $now -cnotcontains $_ }).Count -eq 0)
        Test-That "settings, no other line changed" ($now.Count -eq $file.Count)
        Test-That "settings, it says what it found, but no password" ($said -ceq "HostIP = 10.0.0.9; Password; FeelRecorder = true; Name = $wide; RejoinGraceSeconds = 6")
        Test-That "settings, nothing is left the second time" (-not (Reset-PlayerSettings $cfgFile))
        # The end of every run.
        [IO.File]::WriteAllLines($cfgFile, [string[]]$file, [Text.Encoding]::UTF8)
        Reset-InstanceConfig $cfgFile
        $now = @([IO.File]::ReadAllLines($cfgFile, [Text.Encoding]::UTF8))
        Test-That "settings, back at the end of a run" ($now -ccontains "Name = " -and $now -ccontains "UseUDP = true" -and $now -ccontains "Scenario = ")
        # And at its beginning, before the run writes its own: the one before may have been killed.
        $code = [IO.File]::ReadAllText($PSCommandPath)
        $put = $code.IndexOf('$left = Reset-PlayerSettings $inst.Cfg'); $arm = $code.IndexOf('foreach ($key in $keys.Keys) { Set-CfgKey $inst.Cfg')
        Test-That "settings, back at the beginning of a run" ($put -gt 0 -and $arm -gt $put)
    }
    finally { Remove-Item -LiteralPath $cfgFile -Force -ErrorAction SilentlyContinue }

    # Real runs with a known outcome.
    $known = @{
        "2026-12-27_02-21-45" = "FAIL"; "2026-12-27_02-22-16" = "FAIL"; "2026-12-27_02-22-47" = "FAIL"
        "2026-12-27_02-23-28" = "FAIL"; "2026-12-27_02-25-47" = "FAIL"; "2026-12-27_02-20-26" = "PASS"
    }
    $runs = $SelfTestRuns
    if (-not $runs) { $runs = $RunsRoot }
    $seen = 0
    foreach ($dir in @(Get-ChildItem -Path "$runs\2026-12-27_*" -Directory -ErrorAction SilentlyContinue)) {
        $set = @(foreach ($f in @(Get-ChildItem -LiteralPath $dir.FullName -Filter "transcript_*.txt")) {
            New-Fake ($f.BaseName -replace '^transcript_', '') @(Get-Content -LiteralPath $f.FullName)
        })
        if ($set.Count -eq 0) { continue }
        if ($known.ContainsKey($dir.Name)) { $seen++ }
        Test-Verdict $dir.Name $known[$dir.Name] $set
    }
    if ($seen -lt $known.Count) { Write-Host "NOTE: only $seen of $($known.Count) known saved runs found in $runs." }
    Write-Host ("SELF-TEST: " + $(if ($script:selfTestBad -eq 0) { "PASS" } else { "FAIL ($($script:selfTestBad) wrong)" }))
    return
}

if ($SelfTest) {
    Invoke-SelfTest
    exit $(if ($script:selfTestBad -eq 0) { 0 } else { 1 })
}
if ($Times -gt 1 -and -not $Cells.Trim()) { throw "-Times goes only with -Cells: a whole test is repeated with run-suite.ps1 -Repeat" }
if ($Cells.Trim()) {
    # Before a lane is taken and a build made.
    $cannot = Get-StepsFault $Scenario (Join-Path $RepoRoot "WolMultiplayer\AutoTest")
    if ($cannot) { throw $cannot }
}

# --- Network faults ---------------------------------------------------------

# Returns the profile file to use, or "" for none. -LatencyMs writes one into the run folder.
function Resolve-ChaosProfile([string]$runDir) {
    if ($Chaos) {
        foreach ($c in @($Chaos, (Join-Path $RepoRoot "tools\NetChaos\profiles\$Chaos"), (Join-Path $RepoRoot "tools\NetChaos\profiles\$Chaos.json"))) {
            if (Test-Path -LiteralPath $c -PathType Leaf) { return (Resolve-Path -LiteralPath $c).ProviderPath }
        }
        throw "Fault profile not found: $Chaos"
    }
    if ($LatencyMs -le 0) { return "" }
    $file = Join-Path $runDir "latency.json"
    Set-Content -LiteralPath $file -Encoding ASCII -Value ('{{"seed":1,"base":{{"delayMs":{0},"jitterMs":0,"lossPct":0,"dupPct":0,"reorderPct":0,"bandwidthKbps":0}},"rules":[]}}' -f [int]($LatencyMs / 2))
    return $file
}

function Start-Proxy($plan, [string]$profileFile, [string]$runDir) {
    $tool = Join-Path $BuildDir "netchaos\NetChaos.dll"
    if (Test-Path -LiteralPath $tool) {
        $log = Join-Path $runDir "chaos_L$($plan.Lane).log"
        $exe = "dotnet"
        $arguments = "`"$tool`" --listen $($plan.ProxyPort) --target $($plan.HostPort) --control $($plan.ControlPort) --profile `"$profileFile`" --log `"$log`""
    }
    else { throw "The fault proxy (tools\NetChaos) is not built." }
    $proxy = Start-Process $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 2
    if ($proxy.HasExited) { throw "The fault proxy stopped at once." }
    return $proxy
}

function Assert-PortsFree([int[]]$ports) {
    $net = [System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties()
    $used = @($net.GetActiveUdpListeners() + $net.GetActiveTcpListeners() | ForEach-Object { $_.Port })
    foreach ($port in $ports) { if ($used -contains $port) { throw "Port $port is in use by another program." } }
}

# --- Run --------------------------------------------------------------------

function Save-Window($inst, [string]$name) {
    if (-not $inst.Process -or $inst.Process.HasExited) { return $false }
    # When and how long: a picture makes the game's window wait. The recorder's hitchMs can be laid beside it.
    $began = [DateTime]::UtcNow
    try {
        & (Join-Path $PSScriptRoot "capture-window.ps1") -ProcessId $inst.Process.Id -OutPath (Join-Path $runDir "$name.png") -NoFocus | Out-Null
        return $true
    }
    catch { Write-Step "screenshot failed for $($inst.Role): $($_.Exception.Message)"; return $false }
    finally {
        $line = "{0}`t{1:0}`t{2}`t{3}" -f $began.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"), ([DateTime]::UtcNow - $began).TotalMilliseconds, $inst.Role, $name
        try { Add-Content -LiteralPath (Join-Path $runDir "captures.tsv") -Value $line -Encoding ascii } catch { Write-Step "captures.tsv: $($_.Exception.Message)" }
    }
}

# Puts the log of every game into the run folder. Before the comparison, which reads there when a guest's line was cut,
# and once more at the end, when the games are closed for certain.
function Save-Logs {
    New-Item -ItemType Directory -Path "$runDir\rawlogs" -Force | Out-Null
    foreach ($inst in $plan.Instances) {
        if (Test-Path -LiteralPath $inst.Log) { Copy-Item -LiteralPath $inst.Log -Destination "$runDir\rawlogs\LogOutput_$($inst.Role).log" -Force -ErrorAction Continue }
    }
}

# Stops exactly the games this run started.
function Stop-Games {
    foreach ($game in $started) {
        try { if (-not $game.HasExited) { $game.Kill(); [void]$game.WaitForExit(10000) } }
        catch { Write-Step "could not stop process $($game.Id): $($_.Exception.Message)" }
    }
}

function Write-Verdict([string]$verdict, [string]$reason) {
    $line = "VERDICT: $verdict ($($reason -replace '\s+', ' '))"   # one line: run-suite.ps1 parses it
    if ($runDir -and (Test-Path -LiteralPath $runDir)) {
        Set-Content -LiteralPath (Join-Path $runDir "verdict.txt") -Value $line -Encoding UTF8
        Write-Host "Evidence: $runDir"
    }
    Write-Host $line
}

$plan = $null; $gate = $null; $laneLock = $null; $launchLock = $null; $proxy = $null
$runDir = ""; $configured = $false; $firstProofs = $null; $exitCode = 3; $saveBefore = $null; $saveCopy = ""; $saveSince = [DateTime]::MaxValue; $ownerSeen = $false
$started = New-Object System.Collections.ArrayList
$verdict = ""; $reason = ""; $hung = ""; $settings = $null; $desktop = $null

try {
    $LaneRoot = Resolve-LaneRoot $LaneRoot
    $plan = Get-LanePlan $LaneRoot $Lane $Instances $SaveProfiles $TargetFps $Languages $Window
    $faults = [bool]$Chaos -or $LatencyMs -gt 0
    if ($Seed -lt 0) { $Seed = $(if ($Scenario -match '^(moments(-\d|-rooms|-versus)?|soak-(coop-3p(-night)?|versus-4p)|playthrough-earth)$') { Get-Random -Minimum 1 -Maximum 100000 } else { 1 }) }
    if ($Chaos -and $LatencyMs -gt 0) { throw "Use -Chaos or -LatencyMs, not both." }
    if ($faults -and $UseTcp) { throw "Network faults only work with the UDP transport." }
    if ($MomentList) { $MomentList = (Resolve-Path -LiteralPath $MomentList).ProviderPath.Replace('\', '/') }   # the config file reads \ as the start of a sign
    $dialPort = $(if ($faults) { $plan.ProxyPort } else { $plan.HostPort })

    [long]$mask = 0
    if ($LaneThreads) { $mask = Get-LaneMask (Get-ProcessorGroups) $Lane $LaneThreads }

    if ($DryRun) {
        if ($Chaos) { [void](Resolve-ChaosProfile "") }
        Write-Host "Lane L$Lane  scenario=$Scenario  transport=$(if ($UseTcp) { 'TCP' } else { 'UDP' })  timeout=${TimeoutSec}s  exclusive=$Exclusive  fps=$TargetFps  seed=$Seed$(if ($MomentList) { "  list=$MomentList" })"
        Write-Host "  ports: host $($plan.HostPort), proxy $($plan.ProxyPort), control $($plan.ControlPort); clients dial $dialPort"
        if ($faults) { Write-Host "  faults: $(if ($Chaos) { $Chaos } else { "+$LatencyMs ms round trip" })" }
        if ($LaneThreads) { Write-Host ("  processors: {0:x}" -f $mask) }
        Write-Host "  run folder: $RunsRoot\<time>_L${Lane}_$Scenario"
        foreach ($inst in $plan.Instances) {
            $state = $(if (Test-Path -LiteralPath $inst.Exe) { "ready" } else { "not set up" })
            Write-Host ("  {0,-8} tag={1} profile={2,-8} fps={3} language={4} window={5} ({6}) dir={7} ({8})" -f $inst.Role, $inst.Tag, $inst.Profile, $inst.Fps, $inst.Language, $inst.Window, $inst.Shape, $inst.Dir, $state)
        }
        $exitCode = 0
        return
    }

    Assert-LaneReady $plan
    Assert-DiskSpace @($RunsRoot, $LaneRoot, $RealSaveRoot)
    if (-not (Get-Process -Name steam -ErrorAction SilentlyContinue)) { throw "Steam is not running." }
    $laneLock = Lock-Lane $plan
    if (Test-Path -LiteralPath $plan.StopFile) { Remove-Item -LiteralPath $plan.StopFile -Force }

    $runDir = Join-Path $RunsRoot ("{0}_L{1}_{2}" -f (Get-Date -Format "yyyy-MM-dd_HH-mm-ss"), $Lane, ($Scenario + $(if ($Cells.Trim()) { $StepsMark })))
    New-Item -ItemType Directory -Path $runDir -Force | Out-Null
    $profileFile = Resolve-ChaosProfile $runDir

    if (-not $SkipBuild) { Invoke-ModBuild }
    if (-not $SkipDeploy) { Copy-ModToLane $plan }

    $configured = $true
    foreach ($inst in $plan.Instances) {
        $isHost = $inst.Role -eq "host"
        $keys = [ordered]@{
            Scenario = $Scenario
            Role = $(if ($isHost) { "host" } else { "client" })
            ExpectedClients = $Instances - 1
            ListenPort = $(if ($isHost) { $plan.HostPort } else { 0 })
            ConnectPort = $(if ($isHost) { 0 } else { $dialPort })
            InstanceTag = $inst.Tag
            SaveProfile = $inst.Profile
            TargetFps = $inst.Fps
            Cells = $Cells
            Times = $Times
            Language = $inst.Language
            FaultControlPort = $(if ($faults) { $plan.ControlPort } else { 0 })
            Seed = $Seed
            MomentList = $MomentList
        }
        # At the beginning too: the run before may have been stopped before it could.
        $left = Reset-PlayerSettings $inst.Cfg
        if ($left) { Write-Step "$($inst.Tag): settings left by an earlier run put back: $left" }
        foreach ($key in $keys.Keys) { Set-CfgKey $inst.Cfg "AutoTest" $key $keys[$key] }
        Set-CfgKey $inst.Cfg "Network" "UseUDP" $(if ($UseTcp) { "false" } else { "true" })
        Set-CfgKey $inst.Cfg "Diagnostics" "SyncRecord" "true"
        if (Test-Path -LiteralPath $inst.Log) { Remove-Item -LiteralPath $inst.Log -Force }
        Remove-TreeSafe (Join-Path $inst.Dir "BepInEx\wol-recordings")
        $secrets = Join-Path $inst.Dir $SecretsFile
        if (Test-Path -LiteralPath $secrets) { Remove-Item -LiteralPath $secrets -Force }
    }

    $gate = Enter-LaneGate $LaneRoot ([bool]$Exclusive)
    $saveSince = [DateTime]::UtcNow
    $saveBefore = Get-RealSaveHashes
    $saveCopy = Copy-RealSaveForRun $saveBefore (Join-Path $runDir "real-save-copy")
    Assert-PortsFree @($plan.HostPort, $plan.ProxyPort, $plan.ControlPort)
    if ($faults) { $proxy = Start-Proxy $plan $profileFile $runDir }

    $settings = Enter-GameSettings $LaneRoot

    # Before the first game starts, all of them are looked through: a scenario is set, the tag is right, the mod is a test build.
    # launch-instance.ps1 looks at each once more right before its start.
    foreach ($inst in $plan.Instances) { Assert-Sandboxed $inst.Dir $inst.Tag }
    Clear-StageFiles $Lane

    # The launch lock is recursive: holding it here starts this lane's games together, while no other lane launches.
    $launchLock = Enter-NamedMutex "wol-mp-launch" 900
    . (Join-Path $PSScriptRoot "test-desktop.ps1")
    $desktop = [WolDesktop]::Open()   # held until every game is on it: Windows removes a desktop that nobody has open
    if (-not $PSBoundParameters.ContainsKey('LaunchGapSec')) { $LaunchGapSec = Read-LaunchGap (Join-Path $LaneRoot "launch-gap.txt") }
    if ($LaunchGapSec -gt 0) { Write-Step "Games start $LaunchGapSec s apart" }
    $launched = @()
    foreach ($inst in $plan.Instances) {
        if ($launched.Count -gt 0 -and $LaunchGapSec -gt 0) { Start-Sleep -Milliseconds ([int]($LaunchGapSec * 1000)) }
        Write-Step "Launching $($inst.Tag) ($($inst.Role))..."
        $inst.Process = & (Join-Path $PSScriptRoot "launch-instance.ps1") -Exe $inst.Exe -InstanceTag $inst.Tag -Started $started `
            -Window $inst.Window -Mask $mask -Priority $Priority -StartOnly
        [void]$inst.Process.Handle   # without it nobody can say afterwards what it took
        $launched += New-Launched $inst.Process $inst.Tag $inst.Exe $inst.Log
    }
    Wait-GamesUp $launched
    [WolDesktop]::Close($desktop); $desktop = $null
    Exit-NamedMutex $launchLock
    $launchLock = $null

    $threads = @{}
    Write-Step "Watching $Instances instances (timeout ${TimeoutSec}s), run folder:"
    Write-Step "  $runDir"
    $watchedFrom = [DateTime]::UtcNow
    $shared = @{}; $sharedNames = @(Get-SharedNames (Get-LocalProp "LaneRoot" "C:\WoL-Lanes")); $sharedNext = $watchedFrom
    $deadline = $watchedFrom.AddSeconds($TimeoutSec)
    $captures = @{}; $gone = @{}; $ended = @{}
    $stuck = ""; $unsafe = $false; $hostFailed = ""
    while ([DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Seconds 3
        if (Test-Path -LiteralPath $plan.StopFile) { throw "Stopped on request." }
        if ([DateTime]::UtcNow -ge $sharedNext) { Add-SharedLook $shared $sharedNames; $sharedNext = [DateTime]::UtcNow.AddSeconds(30) }
        $waiting = 0
        if (-not $ownerSeen) { $ownerSeen = Test-OwnerPlays }
        foreach ($inst in $plan.Instances) {
            $exited = $inst.Process.HasExited   # read before the log, so a last line is not missed
            if (-not $exited) { $inst.Process.Refresh(); $threads[$inst.Role] = $inst.Process.Threads.Count }
            $lines = @(Get-AutotestLines $inst.Log)

            if (@($lines -match '\[AUTOTEST\] FAIL save-(sandbox|untouched)\b').Count -gt 0) { $unsafe = $true; break }
            if (@($lines -match $SaveChangedLine).Count -gt 0 -and -not $ownerSeen) {
                $ownerSeen = Test-OwnerPlayed $saveSince
                if (-not $ownerSeen) { $unsafe = $true; break }
            }

            # A scenario marks key moments with [AUTOTEST-CAPTURE] label=x.
            $marks = @($lines | Where-Object { $_ -match '\[AUTOTEST-CAPTURE\]' })
            for ($c = [int]$captures[$inst.Role]; $c -lt $marks.Count; $c++) {
                if ($marks[$c] -match 'label=([A-Za-z0-9_\-]+)') { [void](Save-Window $inst "capture_$($Matches[1])_$($inst.Role)") }
            }
            $captures[$inst.Role] = $marks.Count

            # The others end by themselves (RunOver.cs). One that does not is not waited for.
            if (-not $ended[$inst.Role] -and (Get-EarlyEnd $lines)) {
                $ended[$inst.Role] = $true
                Write-Step "$($inst.Role) ended with an error: $(Get-EarlyEnd $lines)"
                if ($deadline -gt [DateTime]::UtcNow.AddSeconds(60)) { $deadline = [DateTime]::UtcNow.AddSeconds(60) }
            }

            # A guest that waits for a host that has failed holds the lane until the time of the run is up (pause-alone 2026-12-30_12-47-44, ended by hand after 4.5 minutes).
            if ($inst.Role -eq "host" -and -not $hostFailed) {
                $hostFailed = Get-HostFailed $lines
                if ($hostFailed) {
                    Write-Step "the host has failed: $hostFailed. The others have $HostFailedSec s."
                    if ($deadline -gt [DateTime]::UtcNow.AddSeconds($HostFailedSec)) { $deadline = [DateTime]::UtcNow.AddSeconds($HostFailedSec) }
                }
            }

            if (Test-HasResult $lines) { continue }
            if ($exited) {
                if (-not $gone[$inst.Role]) {
                    Write-Step "$($inst.Role) closed without a result."
                    $gone[$inst.Role] = $true
                    # The run has failed. The others get a moment to write down that somebody is missing, not the rest of their time.
                    if ($deadline -gt [DateTime]::UtcNow.AddSeconds(10)) { $deadline = [DateTime]::UtcNow.AddSeconds(10) }
                }
                continue
            }
            $waiting++
            $repeat = Get-StuckLine $lines
            if ($repeat) { $stuck = "$($inst.Role): $repeat"; break }
        }
        if ($unsafe -or $stuck -or $waiting -eq 0) { break }
    }

    # Steps are added to a scenario, and its line in the suite stays as it was: said before the time is too short.
    $watched = [int]([DateTime]::UtcNow - $watchedFrom).TotalSeconds
    $tight = $(if ($waiting -eq 0 -and $watched -gt 0.85 * $TimeoutSec) { "took $watched of its $TimeoutSec s, give it more (scripts\suites)" } else { "" })

    # Before the harness ends any game itself: which had closed by itself without a result.
    foreach ($inst in $plan.Instances) {
        if ($inst.Process.HasExited -and -not (Test-HasResult @(Get-AutotestLines $inst.Log))) { $gone[$inst.Role] = Get-GoneText $inst.Role $inst.Process $inst.Log }
    }

    # A game that quit by itself after reporting has no window left; that is fine.
    # No picture of a game that is closing: asking a closing window for one may be what made a game hang once.
    foreach ($inst in $plan.Instances) {
        if (-not ((Get-AutotestLines $inst.Log) -match 'quitting game|AUTOTEST-RESULT')) { [void](Save-Window $inst "window_$($inst.Role)") }
    }
    # After its result each game checks the save once more, then quits by itself.
    if (-not $unsafe -and -not $stuck) {
        $quitBy = [DateTime]::UtcNow.AddSeconds(12)
        while ([DateTime]::UtcNow -lt $quitBy -and @($started | Where-Object { -not $_.HasExited }).Count -gt 0) { Start-Sleep -Milliseconds 500 }
        # A game that said it quits but is still there after half a minute hangs: players would see it freeze.
        $quitBy = $quitBy.AddSeconds(18)
        do {
            $hung = @($plan.Instances | Where-Object { $_.Process -and -not $_.Process.HasExited -and
                (Get-AutotestLines $_.Log) -match 'quitting game' } | ForEach-Object { $_.Role }) -join ", "
            if ($hung) { Start-Sleep -Milliseconds 500 }
        } while ($hung -and [DateTime]::UtcNow -lt $quitBy)
    }
    Stop-Games
    Add-SharedLook $shared $sharedNames
    $beside = @(Get-SharedLines $shared)
    if ($beside.Count -gt 0) { Set-Content -LiteralPath (Join-Path $runDir "beside.txt") -Value $beside -Encoding ascii }
    # What each game took of the processor, from its start to its end.
    $cpu = @("role`tseconds`tprocessors`tkernel`tthreads`tlaneThreads=$LaneThreads priority=$Priority")
    $cpu += @(foreach ($inst in $plan.Instances) {
        if ($inst.Process -and $inst.Process.HasExited) { "$($inst.Role)`t$(Get-CpuUse $inst.Process)`t$($threads[$inst.Role])" }
    })
    Set-Content -LiteralPath (Join-Path $runDir "cpu.tsv") -Value $cpu -Encoding ascii
    if ($CompareLast) { (Get-Process -Id $PID).PriorityClass = "BelowNormal" }   # what it starts from here on gets the same

    $results = @(foreach ($inst in $plan.Instances) {
        $recordings = Join-Path $inst.Dir "BepInEx\wol-recordings"
        if (Test-Path -LiteralPath $recordings) { Copy-Item -LiteralPath $recordings -Destination "$runDir\recordings_$($inst.Role)" -Recurse -Force }
        $lines = @(Get-AutotestLines $inst.Log)
        Set-Content -LiteralPath "$runDir\transcript_$($inst.Role).txt" -Value $lines -Encoding UTF8
        [pscustomobject]@{ Role = $inst.Role; Lines = $lines; Gone = "$($gone[$inst.Role])" }
    })
    if (-not $ownerSeen) { $ownerSeen = Test-OwnerPlayed $saveSince }
    $v = Get-RunVerdict $results $stuck $true $ownerSeen
    if ($faults) {
        $asked = (Get-Content -LiteralPath $profileFile -Raw | ConvertFrom-Json).base
        $missing = Get-MissingFault @(Get-Content -LiteralPath (Join-Path $runDir "chaos_L$Lane.log") -TotalCount 200000) $asked
        if ($missing) {
            $v.Reason = "the network fault was not there: $missing; $($v.Reason)"
            if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
        }
    }
    $logs = @(foreach ($inst in $plan.Instances) { if (Test-Path -LiteralPath $inst.Log) { Get-Content -LiteralPath $inst.Log } })
    if ($hung) {
        $v.Reason = "did not close after quitting: $hung; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    # What a run shows depends on the shape of its window, so that must not be left to chance.
    $odd = @(for ($n = 0; $n -lt $results.Count; $n++) {
        $text = Get-WindowFault $results[$n].Lines $plan.Instances[$n].Window
        if ($text) { "$text ($($results[$n].Role))" }
    }) -join ', '
    if ($odd) {
        $v.Reason = "the window did not start as it should: $odd; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    $slow = @(foreach ($inst in $plan.Instances) {
        if (Test-Path -LiteralPath $inst.Log) {
            $text = Get-SlowQuit @(Get-Content -LiteralPath $inst.Log)
            if ($text) { "$text ($($inst.Role))" }
        }
    }) -join ', '
    if ($slow) {
        $v.Reason = "slow to close: $slow; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    $lost = Get-LostFeatures $logs
    if ($lost) {
        $v.Reason = "part of the mod did not start: $lost; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    $threw = @(foreach ($inst in $plan.Instances) {
        if (Test-Path -LiteralPath $inst.Log) {
            $text = Get-ModFaults @(Get-Content -LiteralPath $inst.Log)
            if ($text) { "$text ($($inst.Role))" }
        }
    }) -join '; '
    if ($threw) {
        $v.Reason = "an error in the mod: $threw; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    $secrets = @(); $silent = @(); $files = @()
    foreach ($inst in $plan.Instances) {
        $file = Join-Path $inst.Dir $SecretsFile
        if (Test-Path -LiteralPath $file) { $secrets += @(Get-Content -LiteralPath $file -Encoding UTF8) } else { $silent += $inst.Role }
        if (Test-Path -LiteralPath $inst.Log) { $files += $inst.Log }
        $files += @(Get-ChildItem -LiteralPath "$runDir\recordings_$($inst.Role)" -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
    }
    $told = Find-Secrets $secrets $files
    if ($silent.Count) { $told = "not looked for, no list from $($silent -join ', ')$(if ($told) { "; $told" })" }
    if ($told) {
        $v.Reason = "secrets in the log or a recording: $told; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    $grew = @(foreach ($inst in $plan.Instances) {
        if (Test-Path -LiteralPath $inst.Log) {
            $text = Get-LogGrowthFault @(Get-Content -LiteralPath $inst.Log) $watched
            if ($text) { "$text ($($inst.Role))" }
        }
    }) -join '; '
    if ($grew) {
        $v.Reason = "the log grows too fast: $grew; $($v.Reason)"
        if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
    }
    if (-not $NoCompare) {
        $gaps = Get-RecorderGaps $logs
        if ($gaps) {
            $v.Reason = "the recorder did not record everything: $gaps; $($v.Reason)"
            if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
        }
    }
    foreach ($r in $results) {
        if ($v.Fired[$r.Role].Count -gt 0) { Set-Content -LiteralPath "$runDir\coverage_$($r.Role).txt" -Value $v.Fired[$r.Role] -Encoding ASCII }
        Write-Host "=== $($r.Role) ==="
        $r.Lines | Where-Object { $_ -notmatch '\[AUTOTEST-COVERAGE\]' } | Write-Host
    }
    if ($NoCompare) { $compare = @("COMPARE: NONE $($NoCompare -replace '-', ' ')") }
    else {
        Save-Logs
        try { $compare = @(& (Join-Path $PSScriptRoot "compare-run.ps1") -Path $runDir -Whole) }
        catch { $compare = @("COMPARE: BAD $($_.Exception.Message)") }
    }
    $compare | Write-Host
    if ($compare[-1] -match '^COMPARE: (\w+) ?(.*)$') { $v = Add-CompareResult $v $Matches[1] $Matches[2] }
    if ($v.ResidueNotFired.Count -gt 0) {
        Set-Content -LiteralPath "$runDir\coverage_residue_justification.txt" -Value $v.ResidueNotFired -Encoding ASCII
    }
    if ($ThenWithoutMod -and $v.Verdict -eq "PASS") {   # else there is a fault to look at first
        Write-Step "The same saves without the mod..."
        $firstProofs = @(Get-SandboxProofs $plan.Instances)   # now: the next games take the place of these logs
        $wrong = Invoke-WithoutMod $plan $runDir $started $mask
        if ($wrong) {
            $v.Reason = "without the mod: $wrong; $($v.Reason)"
            if ($v.Verdict -eq "PASS") { $v.Verdict = "FAIL"; $v.ExitCode = 1 }
        }
    }
    $sums = @()
    if ($Cells.Trim()) {
        $sums = @($results | Where-Object { $_.Role -eq "host" } | ForEach-Object { Get-StepSums $_.Lines })
        Set-Content -LiteralPath "$runDir\steps.txt" -Value $(if ($sums.Count) { $sums } else { "no step was played to its end" }) -Encoding ASCII
    }
    $v = Get-PartVerdict $v $Cells $sums
    $verdict = $v.Verdict; $reason = $v.Reason; $exitCode = $v.ExitCode
    if ($tight) { $reason += "; $tight" }
}
catch {
    $verdict = "ERROR"; $reason = $_.Exception.Message; $exitCode = 3
    if ($reason -like "save-sandbox*") { $verdict = "FAIL"; $exitCode = 1 }
}
finally {
    Stop-Games
    if ($desktop) { [WolDesktop]::Close($desktop) }
    try { if ((Exit-GameSettings $settings) -eq "games") { Write-Step "games of another run are open; the game's own window size is put back when they close" } }
    catch { Write-Step "the game's settings in the registry: $($_.Exception.Message)" }
    # The games' own save check is missing when one is killed or hangs, so look from outside too.
    if ($null -ne $saveBefore) {
        $sandboxes = @(if ($null -ne $firstProofs) { $firstProofs; Get-SandboxProofs $plan.Instances "$runDir\rawlogs" } else { Get-SandboxProofs $plan.Instances })
        try {
            $changed = @(Compare-SaveHashes $saveBefore (Get-RealSaveHashes))
            if (-not $ownerSeen) { $ownerSeen = Test-OwnerPlayed $saveSince }   # after the look: what it changed until then is covered
            $judged = Get-SaveJudgement $changed $ownerSeen $sandboxes
        }
        catch { $judged = [pscustomobject]@{ Fault = "real-save-changed: could not be read: $($_.Exception.Message)"; Note = "" } }
        if ($judged.Fault) { $verdict = "FAIL"; $reason = "$($judged.Fault); $reason"; $exitCode = 1 }
        if ($judged.Note) { Write-Step $judged.Note; Set-Content -LiteralPath (Join-Path $runDir "owner-played.txt") -Value $judged.Note -Encoding ascii }
        # Asked of every run, whoever plays: no result without the proof of every test game.
        $loose = @($sandboxes | Where-Object { $_ -notmatch ' ok$' })
        if ($verdict -eq "PASS" -and $loose.Count -gt 0) { $verdict = "FAIL"; $reason = "save-sandbox: no proof of its own save folder: $($loose -join '; '); $reason"; $exitCode = 1 }
    }
    if ($saveCopy -and $reason -match 'real-save-changed|save-sandbox|save-untouched') {
        $reason += "; copy of the real save from before this run: $saveCopy"
    }
    if ($verdict) { Write-Verdict $verdict $reason }
    if ($proxy -and -not $proxy.HasExited) { try { $proxy.Kill() } catch { } }
    if ($configured) {
        Save-Logs
        foreach ($inst in $plan.Instances) {
            $secrets = Join-Path $inst.Dir $SecretsFile
            if (Test-Path -LiteralPath $secrets) { Remove-Item -LiteralPath $secrets -Force -ErrorAction Continue }
            try { Reset-InstanceConfig $inst.Cfg }
            catch { Write-Step "config reset failed for $($inst.Cfg): $($_.Exception.Message)" }
        }
    }
    if ($launchLock) { Exit-NamedMutex $launchLock }
    if ($gate) { $gate.Dispose() }
    if ($laneLock) { $laneLock.SetLength(0); $laneLock.Dispose() }
}
exit $exitCode
