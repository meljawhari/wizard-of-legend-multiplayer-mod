# Building and contributing

This guide is for people who want to read, modify or contribute to the mod. If you just want to
play, see [README.md](../README.md) - you never need to build anything.

## How the project fits together

- A **BepInEx 5 + HarmonyX** plugin, compiled for **.NET Framework 3.5** (`net35`), because the
  game runs Unity's legacy .NET 3.5 Mono runtime. Libraries built for newer .NET will not load.
- **Host-authoritative networking**: the host simulates the game and streams authoritative
  state; clients run local, input-driven copies corrected by that stream.
- Start with **[AGENTS.md](../AGENTS.md)** for the architecture summary, working rules and the
  gotchas that have bitten this project before. **[PROGRESS.md](PROGRESS.md)** is the full design
  history: why each decision was made and the root cause of every significant bug.

## Repository layout

```
WolMultiplayer/            the mod (a single C# project)
  Network/                 transports (UDP/TCP), session, handshake, messages and state sync
  Diagnostics/             sync recorder and feel measurements
  AutoTest/                automated test scenarios (Debug builds only)
  Assets/WolHud/           HUD icons shipped with the mod
  lib/                     bundled dependencies (LiteNetLib, a small .NET stub + its source)
  *.cs                     Harmony patches and gameplay sync, one file per subsystem
WolMultiplayer.Tests/      unit tests that run without the game
tools/
  SyncCompare/             compares the recordings of host and guests
  PatchCheck/              checks every patch against the game's code, without starting the game
  MonoCheck/               has the game's own Mono compile every method of the mod, without starting the game
  SameProgram/             are two builds of the mod the same program? For changes that should change nothing
  PatchMarks/              marks what each patch does in a test run, and lists those that never did anything
  Catalog/                 what the game has, and which of it tests covered (the coverage gate)
  UnitCoverage/            what the unit tests notice
  NetChaos/                bad-network proxy
  BaselineProbe/           measures two versions of the mod alike, and tries the zip for players
  GifMaker/                makes docs/gameplay.gif from filmed scenes
  WithoutMod/              starts the game without the mod on the save that a session left
coverage/                  lists that the checks read; each line has its reason, each file explains itself at the top
  not-synced, shown-by, cues                          what is left out on purpose; what would fail without a feature; what a player is shown
  dice, nearest, touch, own-save, two-players, moves  code of the game where screens could differ, each with its answer (read by Catalog)
  skipped, waits, never-did                           code of the game that patches skip; the mod's waits; patches that rightly did nothing
scripts/                   Windows PowerShell tooling: test harness, multi-instance setup
docs/                      BUILDING.md (this file), PROGRESS.md (design history), WORKING-METHOD.md (how faults are found, sorted and proven),
                          CHANGES-SINCE-1.1.0.md (for players; made anew at each release, never edited by hand)
local.props.example        template for your machine-specific build settings
```

All commands below are run from the repository root.

## Prerequisites

- **.NET SDK 8 or newer** (https://dotnet.microsoft.com/download) - the SDK builds the `net35`
  target using NuGet reference assemblies, so no old .NET Framework install is needed.
- **Wizard of Legend** installed, with **BepInEx 5.4.x** installed into it (see README.md).
  The build references the game's own assemblies (`Assembly-CSharp.dll`,
  `Assembly-CSharp-firstpass.dll` for Steam, Unity, Rewired) and BepInEx from your install. They are never committed to this repository.

The first build needs network access: the SDK downloads the `net35` reference assemblies once, and one build tool,
`BepInEx.AssemblyPublicizer.MSBuild` (0.9 MB, MIT; it is no part of the mod).

### The game's private members

The mod uses what the game declares private directly: `hazard.hazardTriggered = true`, not reflection with a name in a string. For that the build makes a copy of
the game's `Assembly-CSharp.dll` in which everything is public, in `WolMultiplayer/obj/<configuration>/net35/publicized/`, and compiles against it. That copy is game code: it stays
in `obj/` (git-ignored) and is never shipped; at a player's the mod works with the game's own DLL. New code does it this way. Still by name:

- what a compiler made and C# cannot say (`<ShuffleCards>c__Iterator0`, `$PC`), and members of a type that is known only as the game runs;
- the methods that Harmony patches: it wants a `MethodInfo`, so `AccessTools.DeclaredMethod(typeof(Hazard), nameof(Hazard.OnTriggerEnter2D))`. With `nameof` the compiler knows the name;
- a `readonly` field that is written: C# refuses it.

`coverage/reflected.tsv` has every place that still works by reflection, with its class and reason, and PatchCheck (`Reflected.cs`) looks through the finished mod, both builds, for each of them: a new one
without a line is a fault, a line without its place too, and so is a name that stands as text where `nameof` could say it. Before you write a line there, look whether a lambda for each kind, a `switch` or a
generic method does it: `Of<T>(relic => relic.clock)` instead of a name in a table. A `switch` has to name every kind of the game that can come there: PatchCheck (`Kinds.cs`) compares it with
the game, and a kind that is left out on purpose is a line in `coverage/kinds.tsv`.

Two things to know. **A static field** of the game, named directly, lets old Mono run that class's static part as it compiles the method that names it: at the method's first call, before its first
line, whatever `if` stands around it. So a method that can run before the game has loaded its data names none. **A hidden field:** many states of the game have a private `parent` beside the public one
of their base class. The compiler now takes the nearer one.

Builds are routinely done on Windows. Linux and macOS should work with the .NET SDK (the build
uses NuGet reference assemblies), but are untested.

## Build

1. Tell the build where the game is. Either copy `local.props.example` to `local.props`
   (git-ignored) and set `GameDir`, or pass it on the command line. If the game is in the
   default Steam location (`C:\Program Files (x86)\Steam\steamapps\common\Wizard of Legend`),
   you can skip this.
2. Build:

```
dotnet build WolMultiplayer/WolMultiplayer.csproj -c Release
dotnet build WolMultiplayer/WolMultiplayer.csproj -c Release -p:GameDir="D:\Games\Wizard of Legend"
```

Output: `WolMultiplayer/bin/Release/net35/WolMultiplayer.dll`. Install it the same way as a
release: copy it, `WolMultiplayer/lib/LiteNetLib.dll`, `WolMultiplayer/lib/System.Runtime.Serialization.dll`
and the `WolMultiplayer/Assets/WolHud` folder into `BepInEx/plugins/`.

| Setting (local.props or `-p:`) | Purpose |
|---|---|
| `GameDir` | Your Wizard of Legend folder (contains `WizardOfLegend.exe`). |
| `GameManagedDir` | Game assemblies folder; defaults to `$(GameDir)\WizardOfLegend_Data\Managed`. Override for a macOS `.app` layout. |
| `BepInExCoreDir` | BepInEx core folder; defaults to `$(GameDir)\BepInEx\core`. |
| `ExtraDeployDirs` | More game folders that Debug builds also deploy to (semicolon-separated). |
| `DeployOnBuild` | `false` stops Debug builds from deploying. |
| `LaneRoot` | Folder for the test harness's game copies (local.props only; default `C:\WoL-Lanes`). |
| `LoaderDir` | Folder with the loader's files (`winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`) for test games (local.props only; default the game folder). |
| `GaleProfiles` | Where the mod manager Gale keeps its profiles of this game (local.props only; default under `%APPDATA%\com.kesomannen.gale`). |

### Debug vs Release

- **Debug** is the development build. It includes the automated test framework
  (`WolMultiplayer/AutoTest/`, all `#if DEBUG`) and, after every build, **copies the mod
  into the game's `BepInEx/plugins`** (and any `ExtraDeployDirs`), replacing whatever was there.
- **Release** is what players get. No test code, no deployment. Always publish Release builds.

To only check that something compiles, without touching the game folder, add
`-p:DeployOnBuild=false`.

## Researching the game

The mod patches game classes with Harmony, so you will need to read the game's code. Decompile
`Assembly-CSharp.dll` from your own install with [ILSpy](https://github.com/icsharpcode/ILSpy)
(or `ilspycmd`) into a local `decompiled/` folder at the repo root - it is git-ignored. **Never
commit decompiled game code**; it is the game developer's copyrighted work.

## Testing

### Unit tests (no game needed)

```
.\scripts\run-unit-tests.ps1                  # everything
.\scripts\run-unit-tests.ps1 TcpTransport     # tests whose name contains the word
```

They need only the .NET SDK and cover the parts of the mod that have no game types: message rules,
wire formats, transports (Steam over a stand-in), settings, the frame pump, and whole sessions with a stand-in for the game. They open loopback ports. The tools have their
own tests: `dotnet run --project tools/SyncCompare/tests`, `tools/Catalog/tests` and `tools/NetChaos/Tests`.
`run-unit-tests.ps1` without a word also runs those of `tools/Catalog`: they share files with the tests of SyncCompare, and a change there can break them.

**Several processes at once.** The runner (`Program.cs`, `Workers.cs`) starts itself again as workers and hands them the tests one by one. Each process has its own static fields
and runs one test at a time, so no two tests ever share a static field at once: nothing has to be marked for that, and a new test needs nothing. A test must not count on another
one having run before it in the same process; if it fails, the runner names those that did. What is shared by all processes: ports (let the system give one, `Session.Host`, `TcpTransportTests.Listen`)
and files (a name of its own, `Guid.NewGuid()`). Two marks save time only: `[Test(Waits = true)]` for a test that sits in a timeout and touches nothing static
(those run all at once in one process of their own),
and a class whose tests start other programs has `[StartsPrograms]`: they run one after the other, for a full computer takes long to start one (`RunnerTests` names a class without it),
`[Test(Parts = n)]` for one that computes for more than some two seconds: it begins early, and one that takes much longer than ten runs as n tests at once, each with its share of the
orders (`Orders.AllAreWell` alone knows how to share; any other test takes 1).
A test that fails, throws, hangs for a minute without a check or ends its process is a `FAIL`, and the others still run (`RunnerTests`).
A minute in which the process got no processor is no hang (`Silence.cs`): the test goes on, and a note says for how long. One that waits for what never comes, or computes without end, is still red.
`DOTNET_PROCESSOR_COUNT=4` limits the threads and with them the workers (eight at most), `UNIT_WORKERS=1` sets the workers alone, `UNIT_TIMES=<file>` writes the time, computing, checks and
process of every test: look there first when the set gets slow.
`tools/SyncCompare/tests` and `tools/Catalog/tests` use the same runner (`TestRunner.cs`, `Workers.cs`); a long test there is marked `[Test(Long = true)]`. As threads of one process they
took nearly twice as long for the same computing (they make garbage without end, and all threads stand still whenever it is collected).

**Tests and time.** A test must give the same answer on a busy computer. Wait for the event itself (`Session.Until`, `Wait.Until`,
`Wait.Take` in `Patience.cs`), never for a while (`Thread.Sleep`) and then look. In a session the clock stands still from
`Session.Clear` on, with which every test of a session begins. `Session.Until` runs a frame between two looks: what the next frame takes away
again is waited for with `Wait.Until`, which runs none. `Session.Pass` and `Session.GoOn` move the clock, `TcpTransportTests.HoldClock` holds a transport's. New code of the mod
that asks for the time in `NetManager` uses `NowMs`, which a test can hold, not `Environment.TickCount`.
In the game a scenario looks for things through `SceneThings.All` and `One`, never with `FindObjectsOfType` (PatchCheck says so). A script yields `Wait`, `Within`, `Until`, another script or null, never Unity's own waits (PatchCheck says so). `Wait` and `Within` last longer by
what one of the games stood still meanwhile (`HeldUp`); to stand still on purpose, use `LaneLink.Nap`, which also says so in the recording: a standstill of a second or more that no test announced is a fault as soon as anything differs in it. Where an event can be waited for, still use `Within`, not `Wait`.
A script (`InputCapture.SetScriptedProvider`) is asked at the end of a frame and is from then on a device like any other: the wizard meets the press in the next frame, a menu can use it up, and the other games
hear of it at that frame's end with what it did. Nothing in the mod treats it otherwise. A relic is given with `FoundRelic.Give`, which shows it on every screen, and dropped on the floor with `FoundRelic.Drop`, which is heard on every one. An enemy that is to strike nobody gets `HarmlessEnemy.Make`: with `attackRadius = 0` alone it still strikes whom it can walk into. An attack that a
test orders from it (`ChangeState`) looks for its target as far as ever, and it uses no special attack by itself (Debug patches in that class). To take a relic away and give it again use `FoundRelic.Only`. A scripted guest's Interact acts on its own screen only where a
player's does (people, menus, platinum), so a step in which a guest uses something in the world waits for the host. PatchCheck (`Scripted.cs`) says so if not. A harmless small boss never opens its armor either: a step whose blows are to make it flinch calls `AllowHurtState(true, false, false)` first (hit-count).

`dotnet run --project tools/UnitCoverage` lists the statements and conditions of the linked mod files that no test goes
through (1 minute). `dotnet run --project tools/UnitCoverage -- changes [file]` flips comparisons and moves numbers by one,
one at a time, and lists the changes that no test notices (5 minutes for all files). Neither changes a source file. It cannot
judge values that are read only once, when the program starts, and it leaves out the transports.

If `local.props` names a game folder with BepInEx, the script then runs `tools/PatchCheck` (a few seconds): it applies every patch of the
Debug build to the game's assembly, without the game, and names those that do not fit: a method that is not there or is there twice, a
parameter with another name or of another type (`Fits.cs`), a transpiler that does not find its place. Patches that a scenario puts on as it begins are read out of the code (`Direct.cs`);
one that cannot be read needs a line there. It also names a patched method of under 20 bytes of code
whose caller may be compiled before the patch: Mono has written it in there, and the patch never runs (`Inlining.cs`). A new search of the
whole scene needs a line in `Searching.cs` (when it runs) or a `SharedSearch`; a field of the game that the mod changes needs one in
`Borrowed.cs` (who puts it back after the session); an enemy's attack that lets something off outside of `ExecuteSkill` needs one in `EnemyStateSync.SetOffBy` or, with a reason, in `SettingOff.cs`; a new wait needs one in `coverage/waits.tsv` (the constant that ends it, or `-` and why it surely ends); a use of what
`Health.TakeDamage` returns, or a relic taken away without a word on cursed ones, needs one in `Results.cs`. A method of the game that has
`LootManager` pick a random relic or arcana needs one in `Asking.cs` (what makes the pick the same on every screen). Whatever asks for a wizard's buttons outside that wizard's own update has to be behind the own pause menu too (`Pressing.cs`). A new static
that changes and that the end of a session neither writes nor empties needs that, or its reason in `AutoTest/SessionResidue.cs` or
`Outliving.cs` (the test build only). It reads the game folder and writes nothing there. `SceneEnemySync`
and `StoreStockSync` call Unity while they patch and can only be checked in the game; any other one that fails is a fault. With a word after the script's name it is left out.

Then `tools/MonoCheck` loads the game's own `mono.dll` (no game, no Unity, no save) and has it compile every method of both builds that are there: whether the mod may use a private member is
decided by that runtime as it compiles, and by no compiler before. It allows it because of `AllowUnsafeBlocks` (the word `SkipVerification` in the DLL); the last line of each build shows that without
it methods would be refused. `private-access` tries one case of each kind in the running game.

`tools/SameProgram` is for a change that should change nothing, as lookups by name that become direct access: `dotnet run --project tools/SameProgram -- before.dll after.dll`, started in the repository's
folder, for the Debug and the Release build. It goes through each method of both and names every one that reads, writes, calls or jumps otherwise, and every static part of the game that is set off now and was
not before (with the class that loads something in it, and whether that is as the mod starts). `blind` puts wrong members into the methods that were converted and says whether each is seen. What it names is
looked at one by one and played. **It cannot see time:** how fast something is, and when the runtime puts a method together. Its own tests (`tools/SameProgram/Tests`) are part of the unit tests.

`dotnet run --project tools/PatchCheck -c Release` does the same with the build that players get. The lists are the same for both: what only the test build has
(`#if DEBUG`) begins its reason with `Debug only: `, and the players' build must not have it (`Builds.cs`).

### Manual (two or more players)

The easiest way is two computers, each with the game and the mod. Testing on one PC needs a
second copy of the game that can run alongside the first:

- `scripts/setup-p2-folder-steam.ps1` creates a lightweight second game folder that links to your
  install's data and uses the game's own Steam files.
- `scripts/setup-p2-folder.ps1` does the same with the
  [Goldberg Steam Emulator](https://gitlab.com/Mr_Goldberg/goldberg_emulator). You still need to
  own the game.
- `scripts/launch-second-instance.ps1` starts the second copy, next to the first one if that runs. It
  touches no other running game.

Pass the paths as parameters; the scripts' defaults are only examples. Both copies share one save
folder, so back it up first.

### Automated harness (Windows)

The harness builds Debug, copies it into its own game copies ("lanes"), starts 1-4 games in the
background, watches their logs for `[AUTOTEST] PASS|FAIL`, takes window screenshots, compares what
host and guests saw and prints a verdict (exit code 0 PASS, 1 FAIL, 2 INCOMPLETE, 3 ERROR,
4 STUCK). Steam must be running. A game that closes by itself before its result makes the run FAIL after some ten seconds, and the verdict says when, with which
exit code and the last lines of its log.

A scenario that says nothing for 30 s notes where it stands (`note waits`), and one that gives up a wait notes for what it waited
(`note gave-up`). The next check then fails, and `FAIL moment-came` at the end lists the checks that had nothing to judge: a fault of the step, not of the mod. INCOMPLETE quotes the last `waits` line of each game without a result. INCOMPLETE with "the computer was too full, play it again": everything passed, and the screens differ in nothing but a frame rate that fell for want of a processor. The same is said if a program that you named in `shares-computer.txt` of the lane folder (one name a line, without .exe: a game that you play yourself) ran beside at least half of the test; `beside.txt` in the run folder then has its name and the percent of the time, and nothing else about your programs is written down. That is no pass: play it again. The third such run in a row counts as red. "took 380 of its 420 s" in a verdict: Once the host has given a failed result, the other games have 330 s; if one is still silent then, the run is FAIL with the host's first failed check in front, not INCOMPLETE.
raise `timeout=` in `scripts/suites`. `FAIL right-number-of-games`: the run was started with more or fewer games than the scenario is for; the number after its name in
`scripts/suites` says how many (none: two). A test on `SweepSession` may give the same order twice: each has a number of its own, and only its own answer counts (`OrderWords.cs`). All waits of a scenario together must fit in it (unit test `SuiteTests`).

```
.\scripts\setup-lane.ps1 -Lane 0                                  # once; -Remove deletes a lane
.\scripts\run-autotest.ps1 -Scenario udp-validate
.\scripts\run-autotest.ps1 -Scenario versus-duel-4p -Instances 4
.\scripts\run-autotest.ps1 -Scenario tcp-regression -UseTcp
.\scripts\run-autotest.ps1 -Scenario coop-move-smoke -Chaos wan-200
.\scripts\run-suite.ps1 -Lanes 3 -Suite default -Repeat 2
.\scripts\run-suite.ps1 -Calibrate                                # how many lanes this PC can run
```

**Lanes.** A lane is `<LaneRoot>\L<k>\i1..i4`: small copies of the game with a link to the real
game data and their own BepInEx. Each lane has its own ports and lock, so several runs can overlap.
The harness stops only games it started. It never deploys into your real install.

**The loader must fit.** `winhttp.dll` of version 3 cannot start BepInEx 5.4.23 (no `Main` in its preloader), version 4 cannot start 5.4.21: the game
then runs without any mod, on the real save. Gale puts version 3 into the game folder at its start. So `setup-lane.ps1` takes the loader from
`LoaderDir`, and no lane and no second copy is set up, and no test game started, beside a pair that does not fit (`Get-LoaderFault` in
`lane-common.ps1`). If you use Gale on the game folder that the lanes are made from, keep a copy of its three files first and name it as `LoaderDir`.

**Secrets and size of the log.** At the end of a run the harness looks in the log and the recordings of every game for the password, the join
secret and the session token of that run, and fails the run if one is there. The test build writes the values into `BepInEx/wol-run-secrets.txt`
of the lane's copy; the file is deleted after the run and never copied, and only the kind of secret is named. A run in which the games played for
ten minutes or longer (the soaks, the playthroughs) also fails if a log grows by more than 5 MB an hour, lines of the test itself left out.

**Save sandbox.** A test build with a scenario set keeps its save in
`wol-autotest-sandbox/<lane>-<instance>/` inside the game's data folder, blocks achievements, and
checks that the real save files did not change. The harness checks the same from outside and stops
at once if they did. A save profile per instance (`-SaveProfiles cleared,fresh,advanced`) sets the
starting state, `-Languages English,Japanese` the game's language, `-TargetFps 144,60` the frame rate: the host's first,
then the guests'; the last language and frame rate hold for the rest. **A lane's game started by hand is normal play on your real save** - don't. Don't.

**Playing your own game while tests run.** Your own games are those in `GameDir` and `ExtraDeployDirs` of `local.props`, known by the
place of their exe; start the exe itself, as Steam takes the lanes' games for the same game and shows it as running. Then:
- A game started with a Gale profile writes its log into the profile; the harness looks there too (`Test-OwnerPlayed`). A start without any
  mod writes no log: a run during which you started and closed one fails as if the tests had changed the save.
- No test game signs in to Steam by itself (`AutoTest/SteamAway.cs`), so none has a lobby, an invite or a packet of yours. The harness starts no game whose
  plugin is without it. Steam still counts the process, because the game's exe speaks to Steam before the mod runs.
- A save that changed during a run is a note (`owner-played.txt` in the run's folder), no fault, if your game ran during it, only files that the
  game writes changed, and every test game named its own save folder in its log. Without your game it fails the run as before.
- While your game runs nobody opens a file of the real save: the game saves with `File.Create`, which fails while somebody reads the file. The
  harness goes by time and length then, and makes no copy. A test game never opens them.
- The window in the registry: `put-back-settings.ps1 -Wait` puts yours back about a second after a test has written its own. While you play
  nothing is written; a size that your own window shows is kept as yours. A full screen in fewer points than your screen has is not recognised.
- To have fewer tests play beside it, put the exe's whole path into `shares-computer.txt` of the lane folder.

**Size of the window.** Every game starts in a window of 1280x720, or with `-Window 4:3` in 1024x768, with `-Window 21:9` in
1344x576 (one per instance, as with the languages; `window=` in a suite). It is on the game's command line, and a run fails if a
game says it started in another (`[AUTOTEST] note window 1344x576`). Unity keeps the size, full screen or not, and the monitor in
the registry under the game's name (`HKCU\Software\Contingent99\Wizard of Legend`), so your real game and all lanes share them. The first run
copies them to `%LOCALAPPDATA%\wol-autotest`, the last one to end puts them back. After a kill a hidden watcher does it once the
test games are gone, or else the next run, or you with `scripts/put-back-settings.ps1`. `run-autotest.ps1 -SelfTest -SelfTestRegistry`
tries it on a registry key of its own; the unit tests do so without the registry.

The mod's own options in a lane (name, rejoin time and so on) go back to their defaults at the beginning and at the end of every run
(`Reset-PlayerSettings` in `scripts/lane-common.ps1`). A scenario that needs another value sets it itself.

**Some steps alone.** `-Cells` (or `-Steps`) runs only the steps with these names, as in their `[AUTOTEST] PASS` and `FAIL` lines; `*` stands for anything, a comma separates several:
`.\scripts\run-autotest.ps1 -Scenario arcana-meets-1 -Cells "guest-misses-ChaosBeam-*,host-misses-ChaosBeam-*"`. Two minutes instead of ten. `-Times 5` plays each chosen step five times in that run, so that chance shows: a step that passes four of five is not repaired. The host's log ends with one line a step
(`[AUTOTEST-STEP] late-FlameMage passed 4 of 5`), also in `steps.txt` of the run folder. The screens are compared as always.
In a suite line it is `cells=late-FlameMage+rush-IceBoss times=5` (`steps=` is the same word; `+` or a comma between the names). No suite in `scripts/suites/` has such a line, a unit test sees to it: it would never count for its test.
- Can: `floor-places` (only `pinata-taunts`), `moments*` with cells, `arcana-meets-*`, `attack-meets-*`, `waves-meet`, `shots-meet`, `caught`, `rebound-*`, `helpers-*`, `boss-stars`, `boss-entrance`, `last-shots-*`, `relic-kinds-*`, `ground-aims`, `steps-cut*`, `stood-clocks`, `landing-cut`, `cut-place`, `ward-blows`, `coffin-blocks`,
  `crossing`, `step-ways`, `wall-places`, `throws-land`, `stopped-ball`, `knight-ice`, `dying-status*`, `whirl-behind`, `evade-dice`, `boomerang-home`, `shots-apart`, `crate-shot`, `fresh-drill`, `no-aim`, `own-kicks`, `swap-press*` (`swapped-`, `late-`, `struck-` and `held-`), `dead-bodies`, `both-at-once` (not its exits), `refused-sweep-*`, `rooms-*`, `spells-*` (`spell-<id>-<slot>`), each with its `-versus` form if it has one. It is `StepNames` in the scenario's class that says so.
- Not with `-Times`: `moments*` (each cell runs ten times anyway), `last-shots-*` (its steps try again by themselves), `rooms-*` (a room is loaded once).
- Cannot: tests of one scene or one table without names: `hit-count`, `moved-aside`, `tap-edge*`, `stun-edge*`, `moment-edge*`, `swing-turn*`, `landing-press*`, `fallen-press*`, `cut-cast*`, `held-casts*`, `slam-lands*`, `host-counts*`,
  `join-state`, `relics-*`, `enemies-*`, `outfits`, `moments-random*`, playthroughs, soaks, menus and everything of the network. Most of them are short, or one step needs the one before it.

For a test in parts any part will do, the names are looked for in the whole table. Not every line is a step: the summary lines (`all-met`, `few-replays`) are always there.
Such a run names all steps that the test has in its log (`note step-names`).
The verdict is **PARTIAL** (exit code 5: the steps are good; else as usual) and the folder ends with `+steps`. Such a run is never the result of the test: neither the coverage nor a suite counts it. A name that no step has ends the run before its first step (`steps-named`), also beside right ones, and names steps that sound alike. A test that has no steps to choose from is refused before anything is built.
In a new test with a table override `StepNames` with the names of its lines, and play each step with `Only(name, () => Step())`, or ask `Test.Wants(name)` before it and use `EachTime`. Count only the steps that are wanted. `StepNamesTests` fails if a step is asked for and `StepNames` does not have its name; a name in a variable needs a row there.
A step that asks and is not in `StepNames` fails such a run; a unit test compares the two.

**A step that has to meet a short moment** ("just before it lands", "before the next message") is played with `yield return UntilMet(name, attempt => Step(attempt))` (`AutoTest/MomentStep.cs`), at most six times.
Each try sets itself up anew: it takes away what is left of the one before, calls `yield return AllQuiet(attempt)` (on every screen no wizard is busy, no enemy attacks and no shot flies) and ends if `attempt.Missed` is not null.
If the moment went by it says `attempt.Miss("why")` and ends without a verdict. A red verdict that a long picture may have made: `if (attempt.Again("why")) yield break;`, and the last try is judged as it is.
If no try met its moment the step fails by its name: "nothing was tested: the moment never came in 6 tries. Look at the step first, not at the mod." PatchCheck (`InTime.cs`) lists the older loops that are left, with the reason for each.

**Tests in parts.** One that takes longer than about ten minutes holds a lane, and one red step means all of it again. Share its table out (`AutoTest/StepParts.cs`): a scenario for each part, `Deal` for the shares, a unit test that each row is in exactly one (`StepPartsTests`).
For a test that has run as a whole, the test holds the parts against the names of the steps in its log (`SplitStepsTests`): none lost, none twice. Where the list is made of the game's data, put its order and shares into a file without game types (`HelpersPlan.cs`, `ReboundPlan.cs`).
Ask of each step what it takes over from the one before it (a boss still there, a mode still on), and of each check at the end whether every part has something for it to judge.
A host that is alone counts and numbers nothing that is only for guests (`NetManager.IsConnected` is false on it): a step that needs such a number, like that of a blow, must make it while a guest is there. What lasts is kept all the same (`NetManager.HostsSession`).

**Network faults.** `-LatencyMs 200` adds round-trip delay; `-Chaos <profile>` adds loss, jitter
and dropouts through `tools/NetChaos` (UDP only). In a suite line these are `latency=200` and `chaos=<profile>`, one or the other.

**Comparing screens.** Every instance records what it shows, and `tools/SyncCompare` compares host and guest.
The verdict names the first difference, `<run>/compare.txt` lists them all. See `tools/SyncCompare/README.md`.

**After the session, without the mod.** With `-ThenWithoutMod` (suite word `then-without-mod`: `save-isolation`, `roles`) a run that passed
starts its games once more on the same sandbox saves, with nothing beside them but `tools/WithoutMod`: the save must load, the first room
appear, and loadout, relic, unlocks and platinum be the same. The lines are in `without-mod_<role>.txt`; a fault turns PASS into FAIL.

**Without a session.** `alone` and `alone-couch` (two players at one computer) play the same short run three times: fresh from the start,
after hosting, and with the mod's patches taken out. What the three saw must be alike, line by line. A line that may differ, or a patch that
may step in, stands in `AutoTest/AloneSheet.cs` with its reason. `roles` goes through host, guest, alone and host again in one start of the game.
`alone-refused`: one guard of the save cannot be laid (`SessionLoadout.FailsAt`); online play is refused as host and as guest, and the game alone is as without the mod.
What each pass saw is in the log as `note sheet-<pass>`, also when a later one fails.

**Results.** Each run is a folder under `autotest-runs/` (git-ignored) with logs, recordings and
screenshots. A suite writes `summary.txt`; `history.txt` keeps the last verdicts per line.
`scripts/review-pack.ps1` puts the screenshots side by side.

**How many games fit.** The processor is the limit, not the graphics card or the frame rate: the engine makes one worker
thread per logical processor but one and wakes them all many times a frame; more than half of their time goes to the kernel. `scripts/measure-cpu.ps1`
shows it for running games; `cpu.tsv` in each run folder says what each game took from start to end. Options of
`run-autotest.ps1` and `run-suite.ps1`, all off by default and not yet measured with the game:

| Option | Effect |
|---|---|
| `-LaneThreads 8` | the lane's games stay on 8 logical processors of their own, never across two level 3 caches |
| `-Priority BelowNormal` | priority of the games |
| `-CompareLast` | the comparison after the run gives way to other lanes' games |

**Coverage gate.** After the suites (`sweep` has the `catalog-dump` scenario, which writes the ids of the running game):
`.\scripts\update-coverage.ps1 -Since 2026-12-27_10-00`, with the first run of the version as the time.
It lists everything the game and the mod have (enemies, arcana, relics, people, rooms, numbers, dice,
settings, messages, ...) and ends with exit code 1 and the names of what is not tested, most important
first. "Tested" means a run since then that passed, or whose recordings show no difference, with the thing on
the host and on a guest. It also names what was only seen in co-op or only in versus, or by one side.
A new kind of record of the recorder needs a line in `coverage/aspects.tsv` (whether, how many, when, how long, where ...): a unit test fails without.
To close a gap, test the thing, or write why not: `coverage/not-synced.tsv` for things, `coverage/dice.tsv`
for a method of the game that rolls dice, and for one that makes a thing whose own set-up rolls (`Type::Method makes Thing`)
outside the table of `AttackDice.cs`, `coverage/nearest.tsv` for one that picks whoever is near, `coverage/by-place.tsv` for a line of the mod itself that matches a thing of the two screens by nearness (a unit test, not this script), `coverage/by-player.tsv` for a list of the mod with a place for each player (a unit test too), `coverage/own-save.tsv` for one that asks the own save, `coverage/touch.tsv` for one that an attack calls once it has touched somebody, `coverage/moves.tsv` for one that moves its wizard, `coverage/aims.tsv` for one that takes the aim after its beginning or asks whether a wall is in the way, `coverage/strikes.tsv` for one that lets something hurt without new attack data, `coverage/lasting.tsv` for a field of a cast that a touch changes for good, `coverage/late.tsv` for an arcana that strikes long after it counts as cast. A feature of the mod needs a line in `coverage/shown-by.tsv`: the check, record,
tag or unit test that would fail without it. One without a line still counts as soon as a test names it. `-Look` prints the same and always ends with exit code 0.
The list is written to `autotest-runs/coverage/checklist.md`.

**The part that needs no run** (a quarter of a minute): `dotnet run --project tools/Catalog`, then `dotnet run --project tools/Catalog --no-build -- coverage --code`.
Exit code 1 and the names of what the game rolls, makes, aims, touches, moves ... without an answer in `coverage/`. The merge check and the hand-in of every package run it,
so a new line in `AttackDice.cs` that makes another thing "one that rolls" is answered in the same package. Its list: `autotest-runs/coverage/checklist-code.md`.

**Patches that never did anything.** Every test build marks what each patch does (`tools/PatchMarks`), and each game leaves `patch-marks.txt` with its
recordings. `update-coverage.ps1` ends with `dotnet run --project tools/PatchMarks -- list autotest-runs <first run>` (a minute for 2700 games). It names the patches that were never
called, never changed a result, never held the game's method back or never came past their conditions. Look at each: the condition may be wrong,
or no test goes there. If it is right, write why in `coverage/never-did.tsv`: a patch without a reason there stops the gate (exit code 1). A reason that begins with `no test: ` says what can happen though no test makes it; the gate names those each time. The lists of the builds are in `autotest-runs/build/marks`: keep them with the runs.
Methods that `tools/PatchMarks/also.txt` names are marked too (kind `also`), whether they are patches or not: for the question which test went through a method that was changed. Nothing there stops a gate.

**Steam.** The `steam-*` scenarios use a stand-in and never call Steam. Real invites can only be
tested by hand, with two accounts on two computers and the same Release build.

**Suites** are in `scripts/suites/`. `default` is the everyday set; `full` includes it
and everything else that has to be green (`-DryRun` lists the runs of a suite); `sweep` goes through everything the game has: arcana,
outfits, enemies, relics, rooms, whole runs and matches (from a few minutes to 50 each, on as many lanes as you like); `feel`, `feel-rates`, `soak`, `scaling`, `growth` (does the memory in use grow without the recorder, and without a session) and `moments`
(casts crossed with what comes in between; `run-autotest.ps1 -Scenario moments -Instances 3 -Cells "<name>" -Seed <n>` repeats one cell ten times; the seed says which arcana of each group are cast and is in the result `moments-seed`, 0 = the first ones, none = others each time) are started on
their own, and so is `moments-random` (the random player with fixed seeds; new seeds and the shortening of what they find: `.\scripts\run-moments.ps1 -From 1000 -Count 12`; `-Form refused`: the host holds back the press of an arcana that works step by step and strikes that wizard before it looks at it, so every such cast is refused; the checks `refused-in-time` and `came-up` say whether that was so; `-Form menus` and `-Form menus-versus`: menus, talks, the wheel, leaving and coming back while the level changes). Every random wizard has a build from the seed: an outfit, three to six relics (two cursed ones at most), a hand; another one in each round. The notes `build-<n>` name them, a failed step says them again, and the comparison prints which build a difference belongs to. `soak-coop-3p`, `soak-versus-4p` and `playthrough-earth` draw a seed each time and print it: `-Seed <n>` plays the same builds again. A run also fails if part of the mod did not start, or if a frame stage or a message handler of the mod threw. A scenario that brings such an error about logs `[AUTOTEST] note provokes <start of its name>` before. Entries with `exclusive` run alone. The `feel` scenarios only
catch things getting worse; whether it feels good is decided by people playing.

## Contributing

How failures are sorted, which test comes next and what the faults so far have taught us: [WORKING-METHOD.md](WORKING-METHOD.md).

- **Explain the why.** Changes should come with evidence (logs, a failing scenario, decompiled
  source) and fix the root cause rather than stacking guards. Record significant decisions and
  root causes in PROGRESS.md.
- **Network protocol changes**: a new message needs a number in `Network/MsgType.cs`, a rule in
  `Network/MsgPolicy.cs`, a row in the table of `WolMultiplayer.Tests/tests/MsgPolicyTests.cs` and one in PROGRESS.md. Once a protocol version has been released,
  bump `NetManager.ProtocolVersion` on any wire change. Mismatched versions are refused.
- **net35 constraints**: no direct 2-argument `Monitor.Enter` (the `lock` keyword is fine), no
  `Span<T>`, `IReadOnlyList<T>` or `ValueTuple`.
- **Patching game types**: types whose static initializers need game data (`Player`, `Enemy`,
  `Health`, ...) must be patched deferred (`Patch` of a `[ModFeature]`, or an `AddDeferredPatch` line in
  `Plugin.ListDeferredPatches`; `PatchQueue.cs` applies them, there is nothing to call), not with
  attributes - otherwise Harmony's PatchAll fails and every patch is lost. See AGENTS.md
  "Critical gotchas".
- **Keep `.ps1` scripts pure ASCII** (Windows PowerShell 5.1 misreads UTF-8 without a BOM).
- Pull requests go from a branch of your fork to `main` of
  [meljawhari/wizard-of-legend-online-multiplayer](https://github.com/meljawhari/wizard-of-legend-online-multiplayer).
- Releases: `scripts/make-release.ps1`, see "Publishing a release" in AGENTS.md.

By contributing you agree that your contributions are licensed under the project's
[MIT License](../LICENSE).

## Measuring two versions against each other

`scripts/measure-baseline.ps1 -Theirs <source folder> -Ours <source folder>` builds both as Release, plays the
same session with each in turn (lane L8, 2 and 4 players, three times) and writes `table.md` with medians and
spread: frame times, CPU, managed memory, traffic, age of a guest's input on the host, loading times. It needs
the PC for itself, Steam running, and about 40 minutes. `-DryRun` builds and checks only, `-SelfTest` checks the
table, `-Table <run folder>` writes a table again.

`-Phases "fight90-free fight90-free-parts fight90-120-look"` plays only these situations, to find out where time goes: `-parts` gives the
time of each part of a frame, of some of the game's methods and of our own stages, `-look` counts what is on the screen (a version that shows
less is faster by that). Both cost time themselves and give no frame rate. The end of the table lists the slowest frames with their
time, so that something that comes again and again is seen. `-Still "Knight,Rogue"` adds a third version: ours, with these enemies not acting on
a guest's screen, as in 1.1.0.

The same plugin (`tools/BaselineProbe`) lies beside both versions. It redirects the save before anything else,
switches Steam invites off, presses the buttons and measures. Neither version is changed.

## Making the GIF of the README

`docs/gameplay.gif` is made from play that the scenarios `gameplay-coop`, `gameplay-versus` (four games each) and `gameplay-duel` (two) stage and film:
`AutoTest/GameplayClips.cs` holds the scenes, names, outfits and arcana. They test nothing and are in no suite. Nothing in the pictures is retouched.

1. Play a scenario with `scripts/run-autotest.ps1 -Scenario gameplay-coop -Instances 4 -TimeoutSec 600 -TargetFps 120,60 -NoCompare pictures-for-the-README` (the duel: `-Instances 2`; starts games: only with the owner's go-ahead). The pictures are in the run's `recordings_<role>/`, as
   `clip-<scene>-s<screen>-<number>-<ms>.png`. Collect them in one folder.
2. `dotnet run --project tools/GifMaker -c Release -- sheet <folder> clip-boss-s0 0 9500 4x4 out.png` lays pictures of a scene side by side, to choose the seconds.
3. Write a list, one line a scene: `<folder>|clip-boss-s0|4050|6900` (from and to in ms).
4. `dotnet run --project tools/GifMaker -c Release -- <list> docs/gameplay.gif loss=2000 keep=400 colors=36 wide=640 parts=<folder>` makes the GIF and one of each scene.
   Fewer colors make it smaller and keep the floor clean; a high `loss` smears the floor into stripes. `-- frames <gif> 10 <folder>` takes single pictures out again: look at them.
   `-- check` is the tool's own test.

## Trying the file that players get

`scripts/make-release.ps1 -Trial` builds the zip from work in progress (without `-Trial` it is the release itself).
`scripts/measure-baseline.ps1 -Zip <zip>` unpacks it into two clean copies of the game (lane L8), which play one session: first
room, a floor, a fight. The last line is `ZIP: PASS` or `ZIP: FAIL (why)`. About 3 minutes, Steam running; other lanes may run meanwhile.
Both scripts have a `-SelfTest` that starts no game.

## Publishing for mod managers

`scripts/make-release.ps1` also writes `for-Thunderstore-only.zip`: the same build as a package for Thunderstore, from which the mod managers take it. Its
page, manifest and icon are in `thunderstore/` (the icon is drawn by `scripts/draw-icon.ps1`). In `README.md` and `manifest.json` there, `<VERSION>` and
`<REPOSITORY>` are filled in; the repository is `origin`, or `-Repository https://github.com/<owner>/<name>` in a folder without git.

- **Uploading goes by itself:** attach the file to the release under exactly this name, and name its SHA-256 in the text of the release. As the release is
  published, `.github/workflows/thunderstore.yml` checks the package once more and uploads it. A release without that file uploads nothing.
- **Made with AI:** the rules of Thunderstore ask that the page and the DLL say so. The section "Made with AI" of `thunderstore/README.md` and the lines `AssemblyMetadata` in
  `WolMultiplayer.csproj` do; `make-release.ps1`, `thunderstore.py`, `ReadmeTests` and PatchCheck (`Disclosed.cs`) refuse a package without them. If the game's community there ever gets a
  category "AI Generated", the upload takes it by itself; the last line of the run says what became of it.
- **Needed once** in the repository: Actions switched on, the secret `THUNDERSTORE_TOKEN` (the key of a service account of the team on Thunderstore) and
  `THUNDERSTORE_TEAM` (the team's name), as a variable or as a secret too; a secret stands as `***` in the log. The key is never printed.
- **It went wrong?** The last line of the run says why and what to do. A version on Thunderstore can never be changed: a mistake needs the next number.
- **Trying it in the game:** `scripts/measure-baseline.ps1 -Zip <for-Thunderstore-only.zip> -Loader <folder>`, with the unpacked BepInExPack_of_Legend (the
  loader that the package asks for, version 5.4.21; not in this repository). It installs and starts both as a manager does, in lane L10.
- **The guide for players** has its part about mod managers in comments (`<!-- THUNDERSTORE ... THUNDERSTORE -->`, in `docs/INSTALL.md` and `README.md`). Take
  out the lines with the marks once the package is really there. `ReadmeTests` checks both, with and without them.
