# AGENTS.md - Wizard of Legend Online Multiplayer Mod

> Orientation + operating manual for anyone (human or AI agent) working on this project.
> `docs/PROGRESS.md` is the canonical deep context (architecture, design decisions, message
> protocol, fix logs, hard rules). Read it before making changes. `docs/BUILDING.md` covers
> building and testing, `docs/WORKING-METHOD.md` how to sort a failed test, what to run next, how to work in
> parallel, and what the faults have taught us: read it before you look into a red test.
> This file is the fast entry point and carries the working rules.
> (Below, "PROGRESS.md" always means `docs/PROGRESS.md`.)
>
> Keep this file PURE ASCII (see "Encoding" below). It states what is true now; history belongs
> in PROGRESS.md.

---

## What this project is

A **BepInEx 5.4.x + HarmonyX** mod adding **online co-op and versus (PvP) for up to 4 players**
to *Wizard of Legend* (vanilla = local 2-player only). **Host-authoritative**: the host simulates
and streams authoritative state; clients run input-driven local sims of puppets, corrected by
the stream (own wizard predicted locally, snapped only on gross divergence).

- **Open source (MIT).** The repository is `meljawhari/wizard-of-legend-online-multiplayer` (source, docs, releases). It began as
  a fork of `SlightlyEpic/wizard-of-legend-multiplayer-mod` 1.1.0 and has stood by itself since 2 January 2027: nothing is pushed there.
  Commit hashes quoted in PROGRESS.md may refer to an archived private repository.
- **Version** is in `WolMultiplayer.csproj <Version>` + `Plugin.Version`. Released: 1.1.0, and as
  playtest versions 1.9.0 (1 January 2027, protocol 8), 1.9.2 (2 January, protocol 9) and 1.9.3 (2 January, protocol **10**). Changes since then
  stand in CHANGELOG `[Unreleased]`, never under a version that is out; they have protocol **11**, which is unreleased.
- **Target framework `net35`** - the game runs the legacy **.NET 3.5 Mono** backend (mscorlib
  2.0.0.0). net4.x/netstandard assemblies will NOT load. Hard constraint.
- C# (`LangVersion=latest`, `Nullable=enable`) compiled to net35.
- Dev/test tooling is Windows-oriented. The mod's one Windows-only call outside `#if DEBUG` raises the
  priority of the network threads and does nothing elsewhere (`NetThread.RaisePriority`); Linux (Proton) and macOS are untested - don't claim support without testing.

---

## HOW TO WORK ON THIS PROJECT (standing owner directives)

1. **Verify before fixing - never fix on a hypothesis.** Confirm the actual failing hop first:
   logs, decompiled source, a diagnostic, or a harness run. "Do I know this is the cause, or am
   I guessing?" If guessing, go confirm.
2. **Read the logs FIRST when a bug is reported.** `BepInEx/LogOutput.log` of every involved
   instance (host + clients). Harness runs also preserve per-instance rawlogs, transcripts and
   sync recordings under `autotest-runs/`. Grep for exceptions and feature tags (`[Net]`,
   `[EnemySync]`, `[SpawnSync]`, `[AUTOTEST]`, ...).
3. **Observability baked in.** Every sync/netcode feature ships with throttled diagnostics
   (host-vs-client counts, id assignment, applied-state summaries, mismatch warnings).
4. **Structured, researched changes - not reactive monkey-patching.** Evidence -> research the
   whole subsystem -> design at the right abstraction -> document in PROGRESS.md -> prefer
   replacing a fragile mechanism over stacking guards on it.
5. **Quality bar for any feature claim:** green in the automated harness across consecutive runs
   (GREENx2). Never weaken an assertion to pass - fix the code. Document honestly anything that
   cannot be verified autonomously. If the same check fails 3 consecutive runs, stop mutating,
   write the diagnosis in PROGRESS.md, move on.
   **Every change ships with its tests** (owner's rule): logic without the game gets a unit test, behaviour
   in the game a scenario that fails without the change, in co-op and in versus if both have it. New content or a new
   message is not done until the sweeps, the full playthrough and `scripts/update-coverage.ps1` include it.
   A version is certified only if `update-coverage.ps1 -Since <its first run>` ends with exit code 0. A gap is closed by a
   test, or by a checked reason in `coverage/`, never by a guess.
   A check that something never happened also says how often it could have (`AutoTest/NoneOf.cs`); at 0 it fails. What a test looks for it names: `First(which, "what")` (`AutoTest/NamedOnes.cs`).
   How much later another screen may show something is a limit of named parts, no bare number: `AutoTest/TimeLimit.cs`. The same goes
   for "not more than" and "all of them". `ExposureTests` finds those that pass on nothing; its list `Fine` holds the reasoned exceptions.
   A step that only means something once a moment has come (a kill, a heal, a cast) counts it in `Moments` (`NoneOf.cs`), says what it tried,
   and fails if the moment never came. For relics the table is `RelicSweepPlan.Needs`:
   every relic of the game is in it or in `Elsewhere`. For arcana that hurt nobody it is `SpellSweepPlan`.
   What no test covers (a skill, relic, enemy, room, screen) is listed by name with the reason, never left out
   silently. Tests that only a person can do go on a written list.
6. **Goal over roadmap** (PROGRESS "PRIME DIRECTIVE"): the goal is an excellent, robust, bug-free
   multiplayer mod; the roadmap is a means. Deviations are allowed but each consequential one
   gets a DECISION LOG entry in PROGRESS.md (what changed, why, what was rejected).
7. **Keep PROGRESS.md current** - it is the shared memory across sessions and contributors.
   Fix-logs are kept on purpose; do not strip them.
8. **From the one fault to its kind** (owner's rule). A repair is done only when three questions are answered, in the report and in
   PROGRESS: (a) what kind of fault is it? (b) where else can it be: every spell, relic, enemy, screen or test of that kind, looked at
   and repaired in the same work; (c) what stops it from coming back: a unit test, a rule in PatchCheck, a list in `coverage/` that
   fails for a new entry without an answer, or a rule in the code that covers all of them without naming any. This holds for faults
   of tests and tools as well. If nothing can guard it at a fair price, say so and why. WORKING-METHOD section 5 has the kinds.
9. **Documents change with the work** (owner's rule). Whoever changes how we work (order of tests, lanes, merging, rules, tools, a
   decision) updates WORKING-METHOD, BUILDING or this file in the same change, without being asked. A lesson goes into
   WORKING-METHOD section 6, a new kind of fault into section 5.

---

## Build, deploy, test (details in docs/BUILDING.md)

- Machine-specific paths go in the git-ignored `local.props` (copy `local.props.example`):
  `GameDir`, optional `ExtraDeployDirs`, `DeployOnBuild`, `LaneRoot`.
- **Debug** (`dotnet build WolMultiplayer/WolMultiplayer.csproj -c Debug`) = dev build: includes
  `WolMultiplayer/AutoTest/` and **deploys** into every configured game folder's
  `BepInEx/plugins`, overwriting any release install. For a compile check only, pass
  `-p:DeployOnBuild=false`.
- **Release** (`-c Release`) = what players get: no AutoTest code, never deploys. A change must
  not add Release warnings.
- **Unit tests** (no game needed): `.\scripts\run-unit-tests.ps1`. It ends with `tools/PatchCheck`: every patch of the mod is put
  together with the game's code, without the game, if `local.props` names a game folder. Tools under `tools/` carry
  their own tests (`dotnet run --project tools/<name>/tests` or `Tests`).
- **Automated harness** (starts the game - only with the owner's go-ahead, Steam running):
  - One-time per lane: `.\scripts\setup-lane.ps1 -Lane 0`. A loader (`winhttp.dll`) that does not fit the BepInEx beside it starts the game
    without the mod, on the real save: lanes take it from `LoaderDir` (local.props), and the scripts refuse a pair that does not fit.
  - One scenario: `.\scripts\run-autotest.ps1 -Scenario <name> [-Instances 1..4] [-Lane n]
    [-UseTcp] [-Chaos <profile>] [-LatencyMs 200] [-TargetFps 144,60] [-Languages English,Japanese] [-Window 21:9]`.
    Some steps of a long test: `-Cells "guest-misses-ChaosBeam-*" [-Times 5]`. Verdict PARTIAL (exit 5 = good): it never counts for the test. First the
    step alone, then the whole test.
  - A suite over several lanes: `.\scripts\run-suite.ps1 -Lanes 3 [-Suite default] [-Repeat 2]`.
    Suites are in `scripts/suites/`: `default` (everyday), `full` (includes default, polish,
    security and faults), `sweep` (every arcana, outfit, enemy, relic and room), `feel`, `feel-rates`, `soak`, `scaling`, `growth` (memory),
    `moments` (a cast crossed with what comes in between, frame by frame; other arcana with each `-Seed`), `moments-random` (random player, fixed seeds;
    new seeds: `scripts/run-moments.ps1`). A scenario in none of them never runs.
  - Verdicts: exit 0 PASS, 1 FAIL, 2 INCOMPLETE, 3 ERROR, 4 STUCK, 5 PARTIAL. Every run with two or more
    games also compares the screens (`tools/SyncCompare`); a difference turns PASS into FAIL.
  - Test games run on a Windows desktop of their own (`scripts/test-desktop.ps1`), so they never take the keyboard,
    and are muted in the volume mixer (`scripts/mute-games.ps1`; never mute inside the game: sounds are compared). Their
    windows are not on the screen: look at the pictures in the run's folder.
  - A test game never signs in to Steam by itself (`AutoTest/SteamAway.cs`; check `steam-away` in every run). Steam must run all the same, and shows the
    game as running: the exe speaks to Steam before the mod runs. Never touch that wrapper.
  - A lane is a set of game copies with its own folders, ports and lock. The harness stops only
    games it started.
  - **Save safety:** test builds with a scenario set use a sandbox save folder, and the harness
    checks that the real save is unchanged. A Debug build with an empty `Scenario` is normal play
    on the real save: never start a lane's exe by hand. Playing your own game beside
    a suite: docs/BUILDING.md says what that needs.
  - **Window:** a game starts at 1280x720, or as `window=4:3|21:9` in the suite says, never as the last one ended. The window
    settings in the registry are the real game's too: the harness puts them back (`put-back-settings.ps1`).
  - A test takes nothing from the PC: mouse, keys, controllers and region are shut out in one place (`AutoTest/OwnWorld.cs`).
    New input is asked there, never of `UnityEngine.Input` by a scenario.
  - Scenarios are the `[Scenario("...")]` classes in `AutoTest/` plus the list in
    `AutoTestRunner.cs`. Add new ones with the attribute, not in the runner.
- **Researching the game:** keep an ILSpy decompile in a local `decompiled/` folder
  (git-ignored). **Never commit decompiled game code.**

### Publishing a release (players never build from source; one zip serves every platform)
1. Bump `<Version>` (csproj) + `Plugin.Version` together; give what stands under `[Unreleased]` in
   `CHANGELOG.md` (player-facing, newest first) the version as its heading.
2. `.\scripts\make-release.ps1` builds **Release** and writes `autotest-runs/release/WolMultiplayer-vX.Y.Z.zip`. It refuses if
   one of the three files names another version, and looks into the zip: nothing missing, nothing too many, both licence files, no test code,
   forward slashes in the names. It prints the SHA-256. Never zip by hand, never ship Debug.
   Before that, at any time: `-Trial` does the same with unreleased work.
   Beside it lies `for-Thunderstore-only.zip`, the package for mod managers (`-Repository` where there is no git): BUILDING, "Publishing for mod managers".
3. `.\scripts\measure-baseline.ps1 -Zip <that zip>` unpacks it into clean copies of the game and plays a session of two with it
   (starts games: only with the owner's go-ahead). Only publish what ended with `ZIP: PASS`.
4. `gh release create vX.Y.Z WolMultiplayer-vX.Y.Z.zip for-Thunderstore-only.zip --title vX.Y.Z --notes-file <notes>`
   (the second file is what `.github/workflows/thunderstore.yml` uploads to Thunderstore: leave it out and nothing is uploaded; include the SHA-256 of both in the notes, and an absolute link to docs/INSTALL.md at this tag: the steps stand only there, and a relative link is dead on a release page). Binaries live only in GitHub Releases, never in the repo.
CI builds are not possible: compiling needs the game's own DLLs, which can't be uploaded.

---

## Architecture (summary - detail in PROGRESS.md)

- **Slots 0..3** = network player ids = `playerScripts` indices. Slot 0 = host.
  `GameController.maxPlayerCount` is forced to 4; vanilla duo-shaped structures are widened by
  patches. `MaxPlayers` (2..4) only limits how many players a host admits.
- **Join:** guest `Hello` (protocol, mod version, password, join target, session token) -> host
  `Welcome` [slot] or `Reject` [protocol | full | password | not allowed | flood | wait | other mod version]. Mid-level joiners get a
  world-replay bundle (`Network/WorldReplay.cs`). The session token lets a dropped guest reclaim
  its slot and wizard (`Departures.cs`); the guest dials again by itself (`ReconnectFlow.cs`) and
  is sent the run as it is (`RunRestore.cs`).
- **Title screen:** `TitleScreenPatch.cs` (Host / Join), then one window for connecting, lobby,
  reconnecting and messages (`LobbyScreen.cs`). Other features add lines through its `Extras`.
- **Steam invites:** a private lobby only says where the game is; lobby members may connect. The
  host serves address and Steam guests at once (`HostTransports`). Scenarios and unit tests use
  `LoopbackSteam`: they make no Steam call. With real Steam the owner has tried it once: see "Open items".
- **Transport seam (`Network/ITransport.cs`):** multi-peer, per-connection `connId`.
  `UdpTransport` (LiteNetLib, **default**) and `TcpTransport` (fallback). The join target is a
  `JoinTarget`, not a bare address. `NetManager` owns everything above the seam: state, slots,
  dispatch, queues, liveness, RTT, host clock offset.
- **Wire:** `[1-byte MsgType][payload]` (TCP adds a 4-byte length frame). Numbers are in
  `Network/MsgType.cs` (table in PROGRESS "Message protocol"). `Network/MsgPolicy.cs` says who
  may send what: a new type needs a row there or it is refused, and one in the table of
  `WolMultiplayer.Tests/tests/MsgPolicyTests.cs` or the unit tests fail. The host replaces the slot byte of
  guest messages with the sender's slot. Readers cap sizes and reject bad input.
- **Adding a feature** without editing shared files: a static class marked `[ModFeature]`
  (`ModFeature.cs`) with `Init` / `Patch` / session hooks; per-frame work via `Pump.Add(order, ...)`
  (`Pump.cs`, built-in stages in `PluginPump.cs`); messages via `NetManager.Handle` and
  `SendMsg`/`SendTo*`; options via one `Settings.Register` (ids are wire ids, never reused; the
  taken ones are listed in `Settings.cs`).
- **Input:** each instance captures its own player and sends `InputState` (bit masks, sequence
  number) at 60 Hz, at once on a press, release, start or stop. The host applies it per slot and forwards it,
  without Interact/Confirm, to the other guests. Edges are replayed one per frame. It carries the
  sender's aim options, which apply while that wizard updates. It is unreliable: presses and
  releases are repeated until confirmed (`InputStreams.cs`).
- **Guest's own wizard:** acts at once; position is compared with what it was at the input the
  host names (`OwnActionPrediction.cs`), spark, sound and flash of own hits show at once (`HitEffects.cs`), the number when the host says it (`HitNumbers.cs`). Hits on wizards
  are decided by the host and replayed (`WizardHitSync.cs`).
- **World sync is record-on-host / replay-on-client** (layout, spawns, terrain, props, chests,
  shop shelves), never seed sharing (Unity RNG/physics/coroutines are non-deterministic).
- **Enemies:** host ids, state stream (pos/HP/max HP/facing/FSM state/target; only what changed, see
  `EnemyStream.cs`), reliable spawn/death. Guests run the current state for attacks and animations; only the host changes it.
- **Economy:** `LootEvent` relays RESULTS. Gold purchases run on the host; platinum purchases run
  on the buyer's instance and use the buyer's save. Only the host drops loot; guests show the
  host's drops (`FloorLootSync.cs`).
- **Saves:** a session writes only the own loadout (`SessionLoadout.cs`); if its patches do not
  apply, online play is refused. The file always has the game's two loadouts, never four (`SaveShape.cs`).
- **Without a session** the mod changes nothing: scenarios `alone`, `alone-couch`. What it does on purpose is a row of
  `AutoTest/AloneSheet.cs` with its reason. A new patch asks `NetManager.SessionActive` before it keeps the game from something.
- **Fairness:** `OwnSnapThreshold`, `InputDelayEqualization`. Rollback is out of scope.

---

## Open items

- Not yet certified GREENx2 as a whole; several features have never been tried by a person.
  PROGRESS "Certification state" says what is proven.
- Enemy animation parity on guests: needs GREENx2 and a human look before the README limitation
  goes.
- Steam invites with real Steam: joining by one worked, and so did accepting one in Steam's friends window (the owner, 2027-01-01). Not tried there: our own
  window on the title screen, and an invite to a closed game.
- The game has a slot machine prefab but never creates one, so the mod has no code for it.
- Whole runs from the first floor to the ending are tested by the `playthrough*` scenarios (suite `sweep`).
  None has been green twice on one version yet.
- Feel limits and lane count need measuring runs on the test computer.

---

## Critical gotchas (each from a real regression - full list in PROGRESS "HARD RULES")

- **net35:** never call the 2-argument `Monitor.Enter` directly (it does not exist). The `lock`
  keyword is fine: against net35 references the compiler emits the 1-argument form. No `Span<T>`,
  `IReadOnlyList<T>`, `ValueTuple`, netstandard. Bundled DLLs must be net35 builds.
- **LiteNetLib 0.9.5.2** is the last net35 build. Its `NetManager` ctor needs
  `System.Runtime.Serialization` (absent from the game) - we ship our own net35 stub
  (`lib/SrsStub/`). Never use `LiteNetLib.NetSerializer`. Alias `LiteNetLib.NetManager`.
  A lost acknowledgement can block its reliable channel for good: keep the `KeepAlive` message.
- **Deferred-patch / PatchAll trap:** gameplay types whose static initializers need game data
  (`Player`, `Enemy`, `Health`, `Entity`, `LootManager`, PvP/UI types, ...) must be patched
  deferred (`Patch` of a `[ModFeature]`, or an `AddDeferredPatch` line in `Plugin.ListDeferredPatches`;
  `PatchQueue.cs` applies them, there is nothing to call), not by attribute at Awake -
  otherwise PatchAll throws and EVERY patch dies (white menu).
- **The game's private members are used directly** (a public copy of its DLL is made in `obj/` at each build, never shipped): no `FieldRefAccess`, `GetValue` or
  `Invoke` for what C# can name; patch targets with `nameof`. Naming a static field of the game runs that class's static part at the first call of the method, whatever
  `if` is around it: none in what can run before the game has its data. BUILDING, "The game's private members", which also says what still goes by name.
- **HarmonyX prefix parameter names must match compiled names**, or PatchAll throws.
- **One `__state` per class and patched method:** Harmony shares it between all patches of a class on the
  same method, whatever their types. Two pairs on one method need two classes (`PatchGuard.cs` logs it and
  the harness fails the run).
- **Short methods may be inlined by Mono:** do not rely on patching a tiny getter or coroutine
  factory; patch the caller or the `MoveNext`.
- **`GameController.LoadLevel` is two-phase** (queue, then Update re-calls). Gates must allow
  the deferred re-call; call it ONCE from scenarios.
- **The first title screen reports scene `InitialLoad`:** do not use the scene name as the
  readiness test.
- **Correct the channel that owns a value:** players are Rigidbody2D-driven - set
  `rigidbody2D.position` (+ zero velocity). Never put a wizard that walks
  by itself on the host's place with every message, neither the own one nor a copy: the place is older than where it is.
  Compare it with where it was at the input that the host names (`OwnActionPrediction.cs`, `WizardCopies.cs`). Host-owned
  state must be corrected in BOTH directions.
- **Death state is exactly `"Dead"`** - never `Contains("Dead")`.
- **Protocol:** 8 went out with 1.9.0, 9 with 1.9.2, 10 with 1.9.3. 11 is unreleased: further wire changes go into it, with its entry in `WireFormats.cs`, which also lists
  the values of the byte enums in `Network/`. Once it is released, the next change bumps `Handshake.Protocol` (`NetManager.ProtocolVersion`) to 12 (`coverage/released-wire.tsv` guards it).
- **Deterministic gates (flags) over frame-timing guards** for cross-instance coordination.
- **0 is "none"** for every number of an input, a blow or a cast: count with `Network/Numbers.cs`, which leaves it out as the number starts
  over, and keep an old one with `KeptNear`. A unit test looks for numbers counted by hand.
- **Record the RESULT, not the input** for anything the game randomizes internally.
- **The game owns Steam** (`SteamManager` runs the callbacks): never initialise, pump or shut it
  down.
- **A class with `Init`, `Patch` or `PatchParts` needs `[ModFeature]`**, or it is never called. The mod logs it
  and the harness fails the run (also for a patch that did not apply).
- **A static that names a wizard, a cast or a shot** keeps it in memory after its floor, with all that hangs on it.
  Let go of it in a `ForgetGone()` hook (`ModFeature.cs`). The playthroughs fail if a wizard is kept.
- **A static that changes** and could be read by the next session is emptied in `OnSessionEnd` (cleared, or set to nothing, 0,
  -1 or a new object: a note or one more in a list is not emptied). PatchCheck (`Outliving.cs`) names
  every one that the end of a session neither writes nor empties: name it in `AutoTest/SessionResidue.cs` with why the next session
  is none the worse if it may differ at the title screen, or in `Outliving.cs` if it is at rest there all the same.
- **Prefab scripts that roll dice when they appear** differ per screen: add them to
  `SharedDice.cs`. Attacks that roll where or when they strike: the table in `AttackDice.cs`.
- **Survival room waves are told apart by room index**; a wave's order only counts inside its
  own room.
- **What runs in every frame makes no garbage:** collecting it stops the game for about 0.1 s. A method with a capturing lambda
  makes some as soon as it is entered, so the lambda goes into a method of its own behind the early return.
- **The mod's stages run in `LateUpdate` (`Pump.cs`):** what a stage lets begin has its first `Update` in the next
  frame, and there an animator still shows the picture from before. Whoever asks a picture whether it is over
  waits one frame more (`CardWait.MayAskPicture`, `EnemyNetId.AppliedFrame + 1`).
- **Recorder hooks:** none that asks for `__instance` on a static method.
- **The game's Quit kills the process:** `OnApplicationQuit` does not run then, so cleanup also
  goes in a `GameController.Quit` prefix. Closing the window ends the same way, after the mod's
  `OnDestroy`: the engine's own shutdown sometimes hangs. No long work there: a closing game does not take its patches back.

## Encoding

- PowerShell 5.1 parses BOM-less `.ps1` as ANSI: keep every `.ps1` PURE ASCII and validate with
  `[System.Management.Automation.Language.Parser]::ParseFile` before use.
- When editing files programmatically, read/write explicit UTF-8 (or bytes); prefer ASCII
  punctuation in new text.

## Git

- `main` is the integration branch; use feature branches for larger work. Commit at green points.
- Ignored: `**/bin/`, `**/obj/`, `local.props`, `decompiled/`, `autotest-runs/`, personal tool
  config. Runtime deps (`WolMultiplayer/lib/*.dll`) are tracked; release binaries are not.

---

## File map

```
WolMultiplayer/
  Plugin.cs, PluginPump.cs, Pump.cs, ModFeature.cs   entry, config, per-frame stages, features
  Settings.cs, SettingsMenu.cs, PauseMenuSettingsPatch.cs, HostSettingsSync.cs   options
  TitleScreenPatch.cs        "Online" in the title menu, below Versus
  LobbyScreen.cs, Lobby.cs, ReconnectFlow.cs, HostLeftNotice.cs, RunOverWait.cs,
  SteamInvites.cs                                    lobby, reconnect, leaving, invites
  SteamStart.cs              copies a mod manager's loader arguments for Steam's launch options, so that an invite starts the mod too (Network/LaunchLine.cs)
  OwnActionPrediction.cs, HitEffects.cs, WizardHitSync.cs     guest feel and hits
  HitNumbers.cs              every number over a hit or a healed wizard is the host's (Network/HitNumbersWire.cs); those of one frame go above each other (NumberRows.cs)
  CardOpening.cs             a guest's card opens at the latest when its enemy is hit or up on the host (Network/CardWait.cs)
  QuitLog.cs                 names each step of closing the game
  LineThreads.cs             the network library's threads run above the game's priority
  GrabSync.cs, EvadePushSync.cs, MenuStance.cs       grabs, evades and pushes, menu stance (Network/MenuWord.cs)
  PullEnds.cs                the speed that a vortex or gravity field leaves a wizard with is the host's (Network/PullWord.cs)
  BodyShoves.cs              a wizard, own or a friend's, glides along when a boss that dashes takes it with him on the host (Network/Shove.cs)
  BodyOverlaps.cs            guest: the own wizard and an enemy on top of each other pass through each other, and so do a wizard and a dead body on its last way, or one that lies there while the wizard is stunned or led back (Network/Overlap.cs), and, while it goes with the host's, through every solid thing that moves (coverage/solids.tsv); also while the own one is led back; two wizards while one of them is
  RisingPillars.cs           guest: a wizard passes through the pillars that rise by it; the host says where it goes (Network/Overlap.cs)
  RefusedThings.cs           what a cast that the host refused left on a guest goes: dashes, and arcana things that no field names
  CastMakers.cs              what a sentry, minion, ward, clone or ball makes is of that thing's cast
  UnthrownBalls.cs           balls of a refused Aqua Blitz that were not thrown go quietly
  RogueTurns.cs              the phantom rogues of a wizard strike the way that the host's do (HeldTarget.cs: whom an arcana holds; Network/RogueWays.cs)
  LateShots.cs               shots of a wizard that had already fallen, or whose cast a hit or a pit ended, on the host go out (Network/UnfiredShots.cs, UncastBasics.cs)
  RefusedCounts.cs           the one count of the casts of a press; a cast that the host never made leaves it, and the next one gets its number (Network/PressCasts.cs, ReleaseCounts.cs)
  RefusedSounds.cs           the sounds of a cast that the host refused, or that a hit stopped there before its work, are cut off on guests; also what a thing that it made sounds later (Works)
  RefusedLooks.cs            the portal, burst or flash with which a thing came goes when the thing is taken back
                             (also what goes on until somebody stops it, and the sparks of blows of a thing that is taken back)
  LateStrikes.cs             what an arcana strikes long after its cast (a leap as it lands) is seen by guests also when a blow comes right after it
  DragonBreaths.cs           the blast of a Dragon Breath comes without its wizard from some moment on: on every screen or on none (Network/GoesOffAlone.cs)
  LandingsOwed.cs            the same on every screen when the next cast of its player comes right after it (Network/CutStrikes.cs)
  RunOuts.cs                 the copies of a wizard run out of the end of the same cast as the player's own (Network/RunOut.cs)
  CutBefore.cs               ... and what the other arcana made, if the blow came before the host's wizard did its work
  CastThings.cs              thrown axes, waves and traps, which go out like the shots of such a cast
  CircleVortex.cs            the vortex of a Circle Strike that was one too many goes while it runs
  HealRoll.cs                a healing orb or potion is doubled where the host's was
  SignatureBonusSync.cs      the relics that grow with each signature or dash go by the host's count (Network/SignatureBonus.cs)
  RelicCounts.cs             what relics and the outfit collect is said again from time to time (Network/RelicCount.cs); the lists of relics: RunRestore.KeepToTheList
  LastGuard.cs               a used-up Limited Guard goes on guests when the host's does (Network/HostsEnd.cs; test: AutoTest/LastGuardProof.cs)
  Network/ToldSignature.cs   a signature pressed in a dash begins after it on every screen or on none
  SeekerSync.cs              a seeker goes off at whom it hunts where the host's does, and hurries when that one does, and rolls as it does
  KnockWallSync.cs           the earth boss's flying walls fly, are struck back, meet somebody and burst where the host's do (Network/KnockWallWire.cs)
  EnemyRecovers.cs           an enemy shows that its stun is over, and its ice breaks, when the host's does; a wizard's stars go with its stun (Network/StunRecoverWire.cs)
  BossStars.cs               the stars over a stunned boss, small boss, pinata or boss dummy go by the host's clock (Network/StunClock.cs; test: AutoTest/BossStarsProof.cs)
  PinataSync.cs              a pinata gets up again when the host's does
  GreeterSync.cs             Tomi, Mimi and Ward of the hub come out on every screen when they do on one (Network/Greeters.cs)
  MimicBite.cs               a mimic that is hit right after its bite has bitten on every screen
  PictureTwice.cs            what the mod made in place of an enemy's picture that picture does not make again (Network/PictureOnce.cs)
  MimicShake.cs              a mimic that waits as a chest shakes when the host's does
  StateMemory.cs             enemy attacks in parts: which part begins now; the super coffin's landing
  StormTurns.cs              an older storm of chaos swords stands back for a newer one, with which it shares its clocks (Network/NewestSteps.cs)
  StormPace.cs               a storm of chaos swords goes by the clock, however long the pictures are (Network/OverdueSteps.cs)
  SummonedHealth.cs          an enemy that another one calls has the host's health on guests from the start
  SummonerOrbs.cs            the super summoner's waves on guests go by the orbs that the host called
  RoamWays.cs                whether an enemy that roams, flees or changes its place finds a way is the host's to say
  LaserOrbs.cs               the laser orbs of the last boss's ultimate charge as long on guests as on the host; none charges after its death
  OwnStatusBar.cs, OwnHud.cs, EveryoneSummary.cs     own bars (on the left for everybody), summaries for every player (Network/LabelFit.cs, NameFit.cs, RowPlaces.cs)
  FriendBars.cs              the others at the top right: name, health, signature charge (places: FriendRows.cs)
  ConnectionHud.cs           ping display
  TrainingDummies.cs         practice dummies are the host's enemies, and wizards walk through them (Network/DummyWay.cs)
  GuestClaims.cs             host: what a guest says it has must be possible (Network/LoadoutClaim.cs, BankerTrade.cs)
  OwnOutfit.cs               every wizard wears its own copy of an outfit, for the one that levels up, with the powers that its player's save gives it (Network/OutfitPowers.cs)
  RunNumbersSync.cs          clocks (they stand together), potions, enemy counter, map, shops found and merchants met are the host's (Network/RunNumbersWire.cs, RunDeeds.cs)
  FloorLootSync.cs (also the mana orb of the own room and the hub; test: AutoTest/ManaOrbProof.cs), RunRestore.cs, RelicMemory.cs (Network/NumberPair.cs), PlayerNotices.cs   floor loot, run for joiners
  TileSetsAhead.cs           the decorations of all kinds of floor are built behind the loading screen, not as a friend puts on a relic that asks for them
  RelicSteps.cs              the log names each relic of a friend that takes over 30 ms to put on or take off
  HeadgearAhead.cs           masks and caps of relics are read behind the loading screen, not as a friend puts one on (Network/ReadAhead.cs)
  RunChoiceSync.cs, RandomBuildSync.cs   boss rush, harder run, random builds, first area, jeweler, looping, mirror (Network/RunChoiceWire.cs, OwedBuilds.cs)
  ShortBonuses.cs            a relic's bonus of a few seconds goes with the relic, and what EmpowerBasicItem left
  RelicChance.cs, RelicStrikes.cs, CardShuffleSync.cs, BuyerPlatinum.cs, CursedRelicSale.cs   random relics, shops (Network/SaleTurn.cs, UnseenGoods.cs, PurchaseDepth.cs)
                             whatever a guest gets for its own platinum in the host's game goes through one account (BuyerPlatinum.Charge, Network/PlatinumAccount.cs);
                             what the party finds while it loads goes into its save at once (BuyerPlatinum.Receive, Network/LatePlatinum.cs)
  BroomSync.cs               the brooms of the hub sweep the same way on every screen
  IdlePoses.cs               the spell book, the wardrobe and the relic chest move alike on every screen (Network/SharedMoments.cs)
  RoomKeepers.cs             they, the loadout stand, the jukebox, the mirror and the bosses at the ending move for whoever uses them on every screen (Network/KeeperUse.cs, GreetingFirst.cs)
  NpcCompany.cs              people turn to every wizard, and the mirror shows its face to every one, not only to the own
  MuseumSync.cs              the epilogue's museum shows the host's notes of the run on every screen (Network/RunRecordWire.cs)
  OwnAchievements.cs         an achievement for what one wizard does goes only to the player of that wizard (Network/DeedOwner.cs)
  HitCountSync.cs            the number of blows in a row on a stunned boss, and whether it breaks out of the stun, are the host's on every screen (Network/HitCountWire.cs)
  ChestsAtRest.cs            a chest lies still at once for who comes into a world that the host's pause holds
  ExitsAtRest.cs             the exit of a won floor or boss room is there at once for who joins later
  ArcBursts.cs               an enemy's arc of fire bursts once at each wizard on a guest; at a thing that the host's word broke before it was there: Network/OwedBursts.cs
  PropSync.cs, GrassSync.cs, Network/RestingPlace.cs (where a pushed barrel lies), Network/SisterShots.cs (two alike shots, another of which hit on the host), Network/BarrelSlide.cs (the way of a broken one until it explodes)  broken crates, pots, barrels, chests, and the shot that ended on one or on a wizard (Network/ShotEnd.cs); cut grass
  StageParts.cs              what the stage "lost time" spent its time on, in the log
  DecorationPrefabs.cs       which object each floor decoration placed
  SceneLook.cs               one look through the scene for all that is told to who joins (Network/OneLook.cs)
  SharedDice.cs              props that roll their own look or place roll the same everywhere
  GhostEmotes.cs             an emote of a ghost is shown when its own player's screen shows it (Network/GhostEmoteWire.cs, ToldDances.cs)
  SignatureZone.cs           the arena's zone that charges the signature: four wizards, charged by the host
  MeterFills.cs              relics that fill or empty the signature meter do so on the host only; a guest has the host's number
  SharedRelics.cs            relics for the whole group work while two wizards carry them
  MeterHeal.cs               a heal with a full meter in a stun is heard and seen by friends too (Network/ShownOnce.cs)
  DashLine.cs                the line of a Lightning Dash stops growing with its dash, also in a long frame
  LungeWays.cs               a Freezing Lunge has its whole way also when a long frame comes right before its stroke (Network/LungeWay.cs)
  BlowOwner.cs               the blows of the third and fourth wizard belong to them (Network/WizardCategory.cs)
  CodeSearch.cs              finds what in the game calls something, from the raw code (Network/CodeTokens.cs)
  PatchGuard.cs              finds two patch pairs that would share one __state
  PatchMemory.cs             lets go of what Harmony keeps of each patched method; long garbage collections came from it
  AttackMemory.cs            the game's list of past hits, which it never empties, forgets after a minute (Network/Forgetting.cs)
  PatchQueue.cs              the deferred patches, a few each frame at the title screen: 8 ms of it on a host, 10 while a guest waits, 25 after six seconds; its log line says what they cost. A guest dials only after the last one (NetManager.AllowDialing; test: AutoTest/PatchStopCheck.cs)
  PatchOnce.cs               features write their patches down first, then each method is put together once with all of them, without MonoMod's copies for other mods' hooks (tools/PatchCheck/Once.cs)
  WallContacts.cs            a shot that touches two walls at once ends only once
  LastWalls.cs               a shot whose flight is over just as it comes to a wall shows spark and sound where the host's did (Network/WallsAtTheEnd.cs)
  RoomForStroke.cs           a chaos shot that has come to a stand strikes once more where the host's had room for it (word: Network/ReboundWire.cs, BallAtWall.cs)
  Network/DiedFirst.cs       a wizard that dies over a pit falls first: its cast ends as by a death all the same
  Network/NeverCast.cs       later casts of a refused press go once the host's wizard did not make them
  AttackDice.cs              attacks roll the same places and directions on every screen
  EvadeDice.cs               whether a blow is evaded is the same roll on every screen (Network/EvadeRolls.cs)
PoolUses.cs                each use of a shot from a boss's pool has its own number; what was kept of the use before is dropped
StoredShots.cs             a shot of a boss that the host's word ended has its speed again for its next use
WallReach.cs               how far a way to a wall reached is the host's: where arcana put their things (Network/ReachBook.cs)
  SetDowns.cs                mines, wards, traps, chess pieces and more that a wizard in motion sets down stand where the host's do (Network/SetDownShift.cs)
  OrbitalFlights.cs          Vortex Orbitals fly off and come to rest where the host's do, by the same words
  BodyMoves.cs               moves something together with its body, once: a body asked after its transform was written says the new place already
  HazardRoomSync.cs          groups of traps that a switch or a fight turns on, in the host's round (Network/TrapNews.cs, HazardRoomWire.cs)
  StruckSync.cs              the host's blows count on elemental chests and candles, and what is heard of a critical one that a prop outlasts; leaves of struck trees (Network/StruckWire.cs)
  ContactTraps.cs            traps that go off at a step do so where the host's do (Network/TrapSprungWire.cs)
  TrapClockSync.cs, LevelSummarySync.cs, ExitPortalSync.cs           floor traps, summary, exits
  TrapsUnderWay.cs           traps that are striking as somebody joins do so on the joiner's screen too (Network/TrapClock.cs)
  EndingSync.cs              after a won run: ending, credits, epilogue, winner (Network/RunEnd.cs)
  InputCapture.cs, InputInjector.cs                  input capture and per-slot routing
  SetDownBeside.cs           who joins, is called into a boss room or gets up again, and everybody as a level begins, is set down on a free place, never inside another wizard
  P2JoinPatch.cs, PlayerActiveSetPatch.cs, SlotEntries.cs, PlayerRoomUIPatch.cs,
  HudShapePatch.cs, LoadLevelSafetyPatch.cs          four-player widening and guards
  SessionLoadout.cs, SaveBackup.cs, SaveCopy.cs      save protection and backup
  SaveShape.cs               the save file keeps the game's own shape, so nothing of the mod stays when it is removed
  LayoutSyncPatch.cs, SpawnSyncPatch.cs, TerrainSyncPatch.cs, ChestSyncPatch.cs,
  StoreStockSyncPatch.cs, RoomTransitionPatch.cs, ArriveTogether.cs, BiomeOrderPatch.cs, RunProgress.cs   world sync
  EnemySyncPatch.cs, LastBossPuppet.cs, SceneEnemySyncPatch.cs, EntitySpawnSyncPatch.cs (+Hooks),
  SurvivalRoomSyncPatch.cs, EnemyScaling.cs          enemies
  GroupBalance.cs            what three or four wizards get more of: health, enemies, rooms, loot, gold, shorter boss stuns; the host alone uses it (every number: Network/BalanceTable.cs;
                             tests: AutoTest/GroupBalanceProof.cs, BalanceMenuProof.cs, measured by FloorBuildProof.cs (judged by FloorRule.cs), CrowdCostProof.cs, BossFightProof.cs)
  EnemyStatusSync.cs         enemies burn, are slowed, shocked, poisoned or rooted on guests too; who joins is told of all that run, and when they end early (Network/EnemyStatusWire.cs)
  WavePieces.cs              a wave that a blow stops has come up as far on every screen
  BlobSplitSync.cs           the parts of a blob that splits come from the host (Network/CopyPairs.cs: enemies both sides create)
  PickupSyncPatch.cs, NpcOwnershipPatch.cs           loot, economy, interaction ownership; what a clone takes is its wizard's (Network/LootTaker.cs; test: AutoTest/CloneCoinProof.cs)
  LoopSounds.cs              a sound that goes on is heard also when its source was given to another one
  FriendSounds.cs            sounds without a place (heals, coins, emotes) of the other wizards go by the distance
  ShopSounds.cs, FreePurchase.cs, PotionBack.cs   what a shop says to a guest: words, a no, a purchase that a relic paid, a new potion's sparkles
  HurtRelics.cs              the relics that a blow sets off and that rest then go off where the host's do (Network/SetOffRelics.cs; test: AutoTest/HurtRelicsProof.cs)
  StandingThings.cs, TimedRelics.cs   who joins or comes back is told what stands on the floor or around somebody, and which relics work or rest (Network/StandingThingsWire.cs)
  OwnKicks.cs                attacks that move their owner off as they let something off: a guest's copy stays where the host's stood until it has (LetOffNews.cs, Network/StrikeHold.cs)
  LateCooldowns.cs           the arcana whose cooldown begins only as what they made is gone
  ArcanaRest.cs              who comes back or joins late is told which arcana still rest and which buffs run (Network/ArcanaRestWire.cs)
  LostTimeSync.cs            clocks that each screen counts itself, after a frame too long for the game to count; what began in that frame after the standstill lost nothing (Network/LostTime.cs)
  LastingThings.cs           the clocks of what somebody set up, for LostTimeSync; coverage/clocks.tsv has every other kind with a clock and why not
  MusicSync.cs               who joins late gets the host's music (Network/MusicFollower.cs)
  PvpModePatch.cs, PvpRoundSyncPatch.cs, VersusRound.cs, BossDuelPatch.cs   versus and boss duel
                             the host decides each round (Network/RoundFollower.cs, VersusNews.cs), and the
                             countdown goes by its clock (Network/RoundCountdown.cs; duel after a boss: TitleWait.cs)
  VersusPlaces.cs            evenly spread start places in versus (Network/FairPlaces.cs)
  CanvasPlace.cs             where a part of a canvas is on the screen: the one way to ask, never by way of the camera (CanvasShare.cs)
  VersusScore.cs             the rounds won in versus stand beside the health bar of whoever won them, on every screen (ScorePlaces.cs; test: AutoTest/ScoreCheck.cs)
  VersusScreen.cs            the score rows and match-end buttons that names, arrows, expressions and marks stay off
  OwnPrompts.cs              button prompts and item descriptions for the own wizard only
  BossFightJoin.cs           joining in the middle of a boss fight; boss speeches end with the host's, a late intro is cut; the host says whether the room is won (Network/BossForms.cs, WaitLine.cs; test: AutoTest/BossSpeechProof.cs)
  BossRoomGathering.cs       the host alone moves the other wizards into a boss room; the ending starts once
  OutfitUpgrade.cs           an outfit that the tailor made stronger is so on every screen
  OutfitAlteration.cs        the same for one that the outfit merchant in the hub altered
  GoldBalance.cs             the shared purse and the loan's debt settle on the host's amounts
                             (said again from time to time: Network/PurseWord.cs)
  EvenRuns.cs                a wizard runs as far in long pictures as in short ones, on every screen (Network/EvenRun.cs)
  PitReturn.cs               a wizard never comes back over a pit after a fall, and always where the host says (Network/HostsPlace.cs); its portal opens when the host's did (Network/CameDown.cs); one that was hit or only stands there (Network/KnownToStand.cs), and a friend's copy, falls when the host's does; its portal also opens when a blow meets it as it lands
  AimAhead.cs                bosses that aim ahead of a wizard do so the same way everywhere (Network/Heading.cs)
  EnemyShots.cs              the copy of an enemy, or of a wizard's fire or water minion, fires as often as the host's, also when the next state or its death comes first
  EnemyArmor.cs              the armor of large and small bosses is on or off as the host's, and breaks if they die at that moment (Network/ArmorWatch.cs)
  EnemyHeals.cs              a super rogue or summoner that heals itself does so as often on every screen: number and sound are the host's, with HitNumbers
  EnemyStrikes.cs            waves, traps, lances, blasts and orbs of an enemy that the host's never made go out, with their dust and sound
  FreshStrikes.cs            an attack that a guest makes strikes nothing before its first picture is there (Network/FirstPicture.cs)
  MageVolley.cs              a mage that a blow stops has made as many fireballs on every screen
  ArcherVolley.cs            an archer that is stopped has made as many arrows on every screen
  LastBossLamps.cs           the third form of the last boss is there for all if the host's room has the lamps
  VortexSync.cs              the air boss's vortex stops the dash of whom the host's stops; the ball of his rest bursts where the host's does
  LeapStrike.cs              what a leaping lancer or boss strikes with comes up where the host's does (Network/LeapPlace.cs)
  FallenBodies.cs            the body of a dead enemy comes to lie where the host's does (Network/DeadBodyWire.cs)
  DeathPictures.cs           what the picture of a death lets off (a water minion's burst) comes from where the host's died (Network/DeathPlace.cs; the other pictures: tools/PatchCheck/PictureCalls.cs)
  AttackBeats.cs             a boss or enemy that dies in an attack has made as many parts of it on every screen (Network/BeatCount.cs, ToldBlows.cs)
  ArcherAim.cs               an archer, a frost archer or a super archer shoots where the host's holds its bow
  GroundAims.cs              blasts, pillars, arrows from above, thrown bombs, boulders and blobs, leaps of lancers, a thunder rogue's lightning and the blast of a burrowing rogue come down where the host's enemy aimed; the copy waits for that place (Network/AimWait.cs)
  BossAimPlaces.cs           a boss that aims at where a wizard stands aims at the host's place for it, and begins his slide and makes his fan, his burst and his flares where the host's stood
  AimsAnew.cs                an attack of a boss that aims anew at each beat waits a moment for the host's word on a guest (Network/WordWait.cs)
  IceDashEnd.cs              the last straight ice of the ice boss's dash ends where the host's does (Network/StraightEnd.cs)
  OtherTargets.cs            an ordinary enemy aims the way it does on the host, at whomever
  AsksDistance.cs            a thunder rogue stabs again as often as the host's, whatever the distance is here (Network/AskedDistance.cs)
  SlashAims.cs               a rogue's or lancer's slash and a poison plant's shot go the way of the host's; a lightning minion strikes when and where the host's does
  SuperArcherStrafe.cs       a super archer strafes the way the host's does
  KnightBarrier.cs           a guest that joins later sees the ice before a frost knight too
  MetalOrbs.cs               the lightning boss's metal orbs carry their damage data on guests too
  DashToPlace.cs             the lightning boss dashes to his drum, chains or orbs only where the host's does, and the statue breaks as he goes on
  LeapPlaces.cs              every leap lands where the host's does (Network/LeapGlide.cs)
  WizardMoves.cs             the own wizard follows at once when the host moves it (Network/HostMoves.cs); a flight out of a pit ends with its portal first (Network/FlightHome.cs)
  FamiliarCharge.cs          the familiar of a relic charges when the host's does, has no blow left as it flies back, and shows no line of a charge that never comes
  WizardHelpers.cs           minions, turrets, seekers, snowmen and familiars of a wizard follow the host's (Network/MinionPairs.cs)
  MinionLasers.cs            the big chaos minion fires where the host's does (Network/MinionLasersWire.cs, HeldForId.cs)
  MinionStrikes.cs           lightning, water and fire minions strike from where the host's do
  RunSlide.cs                a running wizard gets fast, and slides on when let go, where its player's own does, and the same way: the stop says which way it ran last (Network/SlideRule.cs, InputState.StopWay)
  CastHands.cs               another player's wizard strikes with the hand that its player sees (Network/ToldHands.cs)
  EnemySwings.cs             an enemy that begins an attack turns the way the host's did
  EntrancePace.cs            the air boss keeps nothing of the quicker pace of his laugh when his entrance ends in it (tools/PatchCheck/Paces.cs)
  EnemyPictures.cs           each picture of an enemy's attack looks to the side of the host's (Network/PictureSides.cs; one that walks: WalkTurn.cs)
  SwingWays.cs               each swing of a held basic arcana goes the way its player saw it go (Network/ToldSwings.cs)
  PressFacing.cs             what goes by the stick for walking goes, with that at rest, to where the wizard looks on its player's screen, at the press and later (Network/PressLook.cs); how close the mouse pointer was then (Network/PointerNear.cs)
  WaveWays.cs                waves that steer (earth mage, ice, earth and air boss, the signature of Ice Wave) and the straight ones of wizards come up where the host's do, and so do the trails that enemies lay as they dash (Network/WaveWayWire.cs, TrailPlaces.cs)
  WeaponsGo.cs               Chaos Weapons whose time is up fly the way the host's do (Network/KeptWays.cs)
  WeaponRing.cs              while they hover, their ring stands for the same way as the host's (Network/RingWords.cs)
  WeaponsBack.cs             one that a cast let go here only, as the host's was cut or refused, comes back (Network/WeaponsLetGo.cs)
  StepWays.cs                great tornadoes, the second great fireball, rows of Earth Cascade, the second dash of an Earth Drill, lunges of the great Freezing Lunge, the last spin of a Chaos Scythe and the burst of a Shield Charge (Network/DashWindow.cs), a thrown hammer and chaos weapons go the way their player's screen told
  MeteorPool.cs              a great meteor that still falls is not used for the next one: the game has 18, a storm uses 19 (Network/PoolRoom.cs)
  WallPlaces.cs              the host says at which places of a meteor storm, Flame Trap or Throw Boulder a wall is in the way (Network/StormOrder.cs)
  VolleyShots.cs             a volley that a cast cuts short has fired as often on every screen (Network/VolleyCount.cs)
  CutCasts.cs                a cast that the signature or a dash cuts short after it had done its work on its player's screen does it on every screen
  ShotTakeBack.cs            the one way in which a shot that the host never had goes out, also in the middle of its beginning (ShotStage in Network/ShotBooks.cs)
  HostsWord.cs               a guest's shot stands still at its end until the host says where it ends; shots that the host's cast never had go out (Network/HostsCount.cs);
                             what it holds flies again in its next use, and keeps time given before its Start (Network/EarlyTime.cs)
                             news for a shot or an enemy that is not here yet waits in Network/EarlyNews.cs: use it, make no list of your own
  HunterSync.cs              bombs of Magma Bomb Dash and dragons go for whom the host's go for (Network/HunterNumbers.cs)
  DragonFlights.cs           dragons of a wizard fly where the host's fly, also without anybody to go for (Network/DragonFlight.cs)
  ShotTargetSync.cs          phantom knights and homing missiles go for whom the host's go for; a cloud has as many missiles as the host's (Network/ShotTargetWire.cs, CloudCount.cs)
  EarthWaves.cs              the earth waves of an earth mage and of the earth boss hunt whom the host's hunt (Network/HuntStory.cs)
  PhantomTargetSync.cs       the same for phantom lancers, archers and orbs, for each of their picks, an orb also from where and which way; one that finds nobody waits for the word (Network/ArcherRange.cs)
  PhantomMages.cs            the two mages of the Phantom Mage dash stand and shoot where the host's do
  CloneDashes.cs             the clones of the Chaos Clone Dash begin and dash from where and where to the host's do, stop where those stop (Network/CloneStops.cs), and do not dash along with a dash that the host refused (Network/CloneBefore.cs; test: AutoTest/CloneCornerProof.cs, CloneLateProof.cs, CloneCutStep.cs)
  GoneThings.cs              lets go of destroyed things that the mod's lists still name while a level goes on (Network/GoneSweep.cs)
  FrostWings.cs              the shards of a Frost Wing Dash fly off from where the wizard is
  HeldCasts.cs               every cast that begins from a held button out of another one waits a moment for its player's word (Network/HeldCast.cs); the button of a refused press counts as up
  BallNeedles.cs             the Chaos Ball gets and shoots as many needles as on its player's own screen (Network/HeldBeats.cs)
  HoldTells.cs               an arcana that charges is held and let go as by its player's own wizard, and never for good (Network/HoldRule.cs); who joins in the middle of a held one sees it too
  HeldWays.cs                a held arcana flies the way in which its player's own went off, also if the button was up before the arm was
  SecondPresses.cs           the second press that sets off a claymore or the stuck chaos swords counts where its player made it (Network/SecondPress.cs)
  BoomSteering.cs            Sonic Booms turn after the aim until the last one is out, as fast at any frame rate; each throw and the end go the way their player's screen told (Network/BoomTurn.cs, AimTrail.cs, SteeredAim.cs)
  ChargedSwings.cs           the last swing of a basic arcana that charges is charged where its player's own was (Network/ChargeRule.cs)
  FanShots.cs                the ball of Thunder Fan's ultimate shoots as many bolts as the host's (Network/FanCount.cs)
  FanLightning.cs            the bolts of the plain enhanced Thunder Fan send lightning back to their wizard where the host's did
  KnightRuns.cs              phantom knights dash on from where the host's do and strike to the same side, and run on the same way (Network/SharedRun.cs, StrikeSides.cs), catch up (CatchUp.cs), and go after a target that is thrown away (FleeingTarget.cs)
  UpgradeWaits.cs            Aqua Prison's short wait after an upgrade refuses no cast that its player's own screen showed
  AimReadSync.cs             a leap of Earth Jump, and a second dash of Earth Drill whose word came too late (StepWays.cs), take the way the host's took (Network/AimReadWire.cs)
  SpeedPerRest.cs            the speed that a relic gives with each cast is as before after a cast that never was (Network/BonusBefore.cs)
  StatusesBack.cs            poison, fire, shock and slowness that a cast washed off go on if the host's wizard never made it (Network/WashedOff.cs)
  CastRestSync.cs            the relic for the first arcana after a rest goes off with the cast that it went off with on the host (Network/CastRest.cs)
  WardShots.cs               a Chaos Ward throws where the host's does (Network/WardShotWire.cs)
  StepShots.cs               an arcana that makes one thing after another and is cut has made as many on every screen (tools/PatchCheck/Stepping.cs)
  HeldShots.cs               a shot that the host's wizard dropped from its hand as it was hit is not told as made: the guest's goes out
  HandBursts.cs              a hammer that ends in the hand bursts where the host's head of it was; the news of the blow, fall or death says where
  WizardCopies.cs            the other players' wizards walk by their inputs; what is really off from the host's place is taken back bit by bit (Network/CopyPath.cs)
  WizardFacing.cs            which way a wizard looks: a hit turns it as on the host, one that stands or is stunned follows, exact diagonals look sideways (Network/CopyFacing.cs)
  Diagnostics/TurnClock.cs   all rows of one look of the recorder have one time
  Network/MotionMeter.cs, Diagnostics/LookWatch.cs   how evenly each wizard and enemy moves and which picture it shows, for the recorder
  Diagnostics/LandingLog.cs  test build: what is solid around a wizard that slides on after a leap ([Landing] in the log)
  HitLooks.cs                a hit on an enemy that a guest did not see itself looks as on the host
  LateBlows.cs               a blow shown by the host's word is not shown again if the own copy lands it later in slow motion
  HealthReturns.cs           glow, sounds and end of the health that the outfit Fall gives back are the host's (Network/HealthReturnWire.cs)
  LateTurns.cs               whom a blow (or, on a guest, the host's word) turned is mirrored in the same frame, on the host only wizards, but not before its picture changes too (Network/LateMirror.cs)
  BlowBursts.cs              the small fire of a fire orb or a fire arc where only the host's struck (Network/BlowBurst.cs, BurstBook.cs)
  LungeMarks.cs              marks of a Chaos Lunge that a guest did not see, one for each enemy (Network/UnseenLunge.cs, MetOnce.cs)
  ShotPlaceSync.cs           stuck chaos swords go off, orbs of the ice boss and lances of wind lancers burst, streams of thunder lancers follow, where the host's do (Network/ShotPlaceWire.cs; Electric Aura strikes only at its word: AuraBlows.cs)
  RefusedAttacks.cs          and whatever it made that strikes, known by the arcana's name on its attack (Network/CastLedger.cs)
  WizardFlights.cs           a wizard in a leap, a slam or another flight by the clock is not moved to the host's place; it goes there by itself (Network/Flight.cs, FlightInputs.cs)
  DashEndPlace.cs            what a dash or a cast leaves where a blow, a fall or a pull ends it stands where the host's does
                             the ball of the own Water Dash, which flies on from there, is put where the host's is at that age (Network/BallAhead.cs; test: AutoTest/DashBallProof.cs)
  BeginPlaces.cs             ice and the flight of a wizard begin where the host's did (Network/BeginsAt.cs)
  LeapLayer.cs               a wizard whose leap a blow ended is no longer drawn above everything
  DashGlow.cs                the outline of a wind rogue that is hit after its Blast Dash goes out
  OldAxes.cs                 the axes from before come back when the host refuses the signature of Whirling Axe
  SignatureSlowMo.cs         the slow motion of a signature that the host refused ends with its word (Network/FreezeOwner.cs); one that begins during another is a whole one
  CritStops.cs               the relic of the very strong critical blows holds the time on every screen, with the host's number (Network/HitNumbersWire.cs)
  SignatureRest.cs           the signature's arcana has no cooldown while the meter is full (Network/SignatureStart.cs)
  SignatureGivenBack.cs      a signature that the host never used comes back on guests without the sparks and sound of a new one (Network/SpentMeter.cs)
  ArcanaMemory.cs            what an arcana remembers from one cast to the next: without the casts that the host refused or never began, and for joiners (Network/CastMemory.cs; coverage/kept-from-before.tsv)
  DragonGrades.cs            the dragons that a Dragon Grade has taken in go with the loadout, and to whoever comes back (Network/DragonNames.cs)
  CastCosts.cs               a refused cast gives back its own cooldown, and not what was left of the one before (Network/ColdBefore.cs)
  RefusedPresses.cs          host: a cast of a guest that its wizard here never made, for whatever reason, is told (Network/UnansweredPress.cs)
  ColdDashes.cs              a dash during its cooldown is a plain one on every screen (Network/PlainDash.cs)
  RefusedCasts.cs            ends what a cast that the host refused leaves running on a guest (buffs, seekers, its cooldown); lets a buff go on for who joins
  GripSync.cs                the rock of Grasping Earth is around whom the host's holds
  SwordTouchSync.cs          the flying chaos swords stick to what the host's stuck to (Network/SwordTouchWire.cs)
  TargetCaughtSync.cs        a wizard's Chaos Eraser, Aqua Prison and Ball Lightning catch whom the host's caught (Network/TargetCaughtWire.cs)
  HeldTarget.cs              an arcana that holds on to one (Blazing Blitz, Heroic Leap ...) goes over to the one that the host's holds
  ArcanaMeets.cs             arcana that go on in another way once they met somebody go by whom the host's met (Network/MeetingBook.cs, CastEnds.cs, Closest.cs); a guest's own Frost Surf also ends where its player's screen met somebody (Network/OwnTouch.cs)
  TouchUndo.cs               takes back what followed when only the guest's met somebody: a ball flies on, a bomb or a whirl goes out
  LateMeets.cs               what follows and hurts comes also when that word is here only after the cast has ended (Network/LaterList.cs)
  PropSync.cs also tells each blow of the frame in which a crate breaks (Network/DyingBlows.cs), each shot that ended on a crate together with another one (Network/EndsOnProps.cs), and gives a lance that waits for the host no snow yet (Network/HeldLances.cs)
  LateBursts.cs              what follows the touch of a flying arcana that met somebody on the host as it was over here (Network/SpentShots.cs)
  WardHealth.cs              a ward has as much health left as the host's, and falls when it does (Network/WardHealthWire.cs)
  ThingHits.cs               the number and the look of a blow at a ward or a likeness of ice come from the host (Network/BlowsWire.cs)
  IceDecoys.cs               likenesses of ice (Ice Dash, shark bait, frost rogue) break where the host's do (Network/DecoyFellWire.cs)
  DrillSync.cs               drills of earth touch and end where the host's do (Network/DrillWire.cs)
  EnemyThrows.cs             what enemies throw and is no projectile is counted with their shots: as many on every screen
  WindShurikens.cs           a wind rogue's shuriken ends, or turns and comes back, where the host's does
  ArrowBalls.cs              a ball of wind of the air boss bursts where the host's does (Network/ShotMetWire.cs)
  FriendShots.cs             a friend's or an enemy's plain shot ends at somebody where the host's does (Network/FriendTouch.cs); the own one ends at once, or waits too if it has just met another shot
  OwnClocks.cs               a shot that waits for that word has its own clocks wait with it: how it bends, gets faster, smokes (Network/StandingClocks.cs; tools/PatchCheck/HeldClocks.cs; test: AutoTest/LateTouchesProof.cs)
  ShotStarts.cs              a friend's shot begins at the host's hand, also while its copy stands beside it (Network/ShotStart.cs)
  ShotsMeet.cs               shots that end each other, or are taken away or thrown back, where the host's are, own shots too (Network/ShotMetWire.cs); whoever ends a shot by the host's word says by what: a touch, a wall, a blade, nothing (Network/EndedBy.cs)
  OwnTakes.cs                what the own blade or shield took away or threw back on a guest flies on if the host's missed it
  WavesMeet.cs               waves of rocks, ice and fire that hit somebody, a shield or a stronger wave end where the host's do (Network/WaveNumbers.cs)
  InReach.cs                 Tele Strike, the Ice Wave signature, Vine Pull Dash and Grasping Earth go for whom the host's found in reach, or for nobody (Network/ReachWords.cs, StrikeRows.cs)
  ShieldCount.cs             a shield that throws shots back breaks when the host's does
  BoltLines.cs               a thunder archer's bolt draws its lightning to those whom the host's struck (Network/BoltTouches.cs)
  VacuumLanes.cs             which of several vacuum shots side by side carries somebody along
  ReboundSync.cs             boomerangs turn, and shots go on to the next target, where the host's do (Network/ReboundWire.cs, FlightLog.cs; what a friend's water shot shows waits for the word: HeldLooks.cs); a water shot ends there too (FlightEnd.cs)
  FarBursts.cs               a shot that bursts as its flight ends does so where the host's ended, also if the guest's had met somebody before (Network/FarEnds.cs)
  CarriedByFists.cs          the thrown fist of a Blazing Combo flies past whom it has carried along, as the host's does
  SentryShots.cs             an Air Sentry of a guest shoots and ends when the host says so, at whom the host's did (Network/SentryWords.cs)
  Nameless.cs                targets that no message can name, as each boulder of a shield in versus: told apart by the way to them
  FalconTurns.cs             a Wind Falcon turns for its next dive where the host's does (Network/HeldTurn.cs)
  ShotStops.cs               a slow picture carries no shot past the place where it ends, turns or stands still (Network/LastSteps.cs)
  MinionFall.cs              the rock of an earth minion never goes under the ground as it falls out of its leap
  MissilesPast.cs            a homing missile sets off at the host's word, flies on along the way of the host's and ends where that ended (Network/MissileEnd.cs)
  AxeLanding.cs              an earth axe comes down, both times, where the host's does (Network/LeapTurn.cs)
  CaltropLanding.cs          the caltrops of an earth rogue lie where the host's do
  AxeSticks.cs               a whirling axe that a wall holds is held where the host's is (Network/AxeStand.cs)
  AnchorBeats.cs             the anchors of a thunder archer that has died have sent their lightning as often as the host's; one of a wizard that gets up as it lands strikes on its own screen too
  ThrowLanding.cs            everything else that is thrown and stops at what is in its way (anchors, bombs, caltrops of a boulder, balls of a flame lancer, orbs of the lightning boss) comes down where the host's does, with its circle on the ground
  AxeWalls.cs                the thrown axe of the charged Earth Axe basic ends at the same wall on every screen
  WallGaps.cs                orbs, shots and pieces that a row leaves out for a wall are left out where the host's are (coverage/wall-checks.tsv)
  WaveGaps.cs                pieces that a wave leaves out for a crate are those that the host's leaves out (coverage/wall-checks.tsv)
  WhipLashes.cs              the slam of a Shock Whip lashes at each one as often as the host's (Network/LashBook.cs)
  RailBursts.cs              the last blow of Bolt Rail bursts where the host's did, and only if the host's did (Network/RailWord.cs)
  BoulderRing.cs             a boulder that bursts throws as many caltrops as the host's, to the same places of its ring
  ClapPlace.cs               the earth boss's crater and stones are put where his hand strikes, also after a long frame
  CoffinBlocks.cs            the hopping blocks of a super coffin come down, and end, where the host's do
  FallDust.cs                a wizard that falls on a guest's screen raises its dust as its knees and its body reach the floor, not before
  QuietEnds.cs               an arcana that a guest takes back goes without the burst, pop or clang of its end
  AttackTouchSync.cs         the last boss's attacks, the air boss's fan of arrows and enemy attacks that go on differently
  ArrowEnds.cs               an arrow of the air boss's fan that a wizard's shot or blade meets ends when the host's does
                             after a touch touch a wizard when the host says so
  StandingStill.cs           a game that stands still: the others are told, its wizard stops (Network/Standstill.cs, ITransport.LineIsUp)
  GameVersionNotice.cs       the host reads that a guest's game itself has another version
  LeftLit.cs                 what a wizard or an enemy that the mod takes away had lit goes out with it
  Departures.cs, SpectatePatch.cs, CameraSyncPatch.cs     leaving, ghosts, camera
  VersusWatch.cs             versus: whom the camera counts, and Interact of a fallen player goes round those who live (Network/VersusView.cs, WatchWords.cs)
  MenuQuestion.cs            "Are you sure?" of the pause menu stays when the trophy shelf of the hub closes its list behind it (test: host-quits)
  PauseSyncPatch.cs (when the world stands: Network/PauseRule.cs, and the clock of the world: Network/WorldClock.cs; Network/PausedPace.cs: a slow motion goes on behind the menu), PauseHud.cs, TutorialSyncPatch.cs (Network/LastTalk.cs)
  PlayerNames.cs, OffscreenIndicators.cs, PingEmote.cs    seeing each other
  ActiveScene.cs             the name of the scene without making garbage: use it in what runs every frame
  HoverLine.cs               a menu line takes the focus when the mouse moves on it, not when it lies there
  LineWidth.cs               how wide a line of text is drawn, to give it letters that fit (Network/NameFit.cs)
  NearestPlace.cs            a name or arrow whose place is taken goes to the nearest free one, and an arrow or mark points from where it is drawn (test: AutoTest/ArrowsProof.cs, measured by PointingWatch.cs)
  ClearView.cs               option "Outlines": an edge above all effects around the own wizard, the others and enemies, on the own screen only; its colours and the choice at first
                             stand in one place (who gets which edge: Network/EdgeRules.cs; looked at in every test: AutoTest/EdgeWatch.cs)
  TagStack.cs                expressions go above or below names and bars
  NoticePlace.cs             the game's line of notices goes below a boss's health bar
  ScreenEdge.cs              arrows to friends out of sight stay clear of the game's bars and small map; what fits
  OnScreenKeyboard.cs        typing address, password and name with a controller (its keys: ScreenKeys.cs)
  EquipmentPanel.cs          where the own open equipment is: names, arrows, marks and emotes give way to it
  MapPieces.cs               a piece for everybody on the loading screen's map (whose crown: Network/MapCrowns.cs)
  Diagnostics/               sync recorder, cost of the refused-cast patches: PatchCost.cs, time in sending and logging: SendAndLogTimes.cs (numbers of the run and slow motion: RunRecorder.cs; files are written by BackgroundSave.cs and WrittenBehind.cs, never by the game itself;
                             what one sees on a body: BodySigns.cs; how shots and strikes are turned: TurnRecorder.cs, LaunchWay.cs, when they are gone: EndRecorder.cs, effects that go on: LitEffects.cs, big texts: TitleWatch.cs, TitleTurns.cs), feel metrics, what is played (SoundRecorder.cs),
                             who makes garbage and takes time (GarbageMeter.cs), what stays from lap to lap (GrowthMeter.cs, for AutoTest/GrowthProof.cs), "save problem" key;
                             what goes with an enemy's hand is written a picture later: HandEffects.cs;
                             which big text is on the screen: BigTexts.cs; what recording costs, a line in the log of each recording: RecorderCost.cs (DEBUG);
                             FrameCauses.cs (DEBUG): what happened in a long frame (ComputerLoad.cs: how busy the computer was)
  Network/
    ITransport.cs, UdpTransport.cs (default), TcpTransport.cs, JoinTarget.cs, Handshake.cs
    NetManager.cs, MsgType.cs, MsgPolicy.cs, WorldReplay.cs
    InputState.cs, InputStreams.cs, PressQueue.cs, PressTurn.cs (whether the next press of another player comes now), LoadoutTurn.cs (when a loadout is put on: after the presses made without it), SignatureStart.cs (a signature from a held button tells itself), SpentPresses.cs, InputRelayStats.cs, PlayerStateSync.cs, CopyPlace.cs (a copy of a wizard that is thrown out of its place), StoppedFlight.cs (a leap that a blow cut is over on a guest when the host's wizard stands still), PlayerConfigSync.cs, EnemyStateSync.cs
    OwnAddresses.cs            the host's addresses for the lobby, from this computer only
    SteamTransport.cs, SteamLobby.cs, SteamApi.cs, ISteamApi.cs, HostTransports.cs, InviteList.cs (friends to invite without the overlay), ReceivedInvites.cs, LobbyKeep.cs (how long a guest stays in the lobby)
    *Codec.cs, *Wire.cs (what a message looks like; the feature's file names its own), StickNotes.cs (sticks, for the recorder), SpawnSync.cs, LayoutSync.cs, FallenState.cs, TrapClock.cs,
    Corners.cs (where a dashing body turned, for the recorder), EarlyRests.cs (the host's word of an arcana that is not on this screen yet), SharedSearch.cs (searches the scene once for all that wait), WireBuffers.cs (readers and writers that are kept), PositionHistory.cs, LineSilence.cs, StrikeHold.cs (a thunder rogue strikes from where it stood, a minion that its shot throws back shoots from there),
    BossAims.cs (where a boss aims, told at once), HangWatch.cs, LedBack.cs (own wizard held by a body on one screen only, or off for another reason, glides back), PlayedTime.cs, ShownHits.cs, Numbers.cs (numbers that start over; 0 = none), RepeatedNews.cs, HitNews.cs, LastBlows.cs, EarlyNews.cs, NewsAfterCall.cs (news that waits until a call of the game is over), RecentWords.cs (what was said of a shot by its number, for 6 s: enemy numbers repeat after 256 states), AimWait.cs, LeftBehind.cs (enemies the host no longer has), PortalNews.cs, ArrivalPortal.cs, Arrivals.cs, OwnDeath.cs, OwnLanding.cs, GrabFollow.cs, HeldPush.cs, CastPlace.cs, StreamOrder.cs, LatestNews.cs (news that a picture passed over), NextStepPlace.cs (where a minion that went home will stand), PutBeforeState.cs, StunnedInput.cs, OwnPresses.cs, SpentMeter.cs, UnreadNews.cs, BrokenProps.cs, CopiedCast.cs, ShotAims.cs,
    CastFirst.cs, HeldHits.cs, OutlastedBlows.cs, OwnFall.cs, OwnShield.cs, SkillCharges.cs   when the host's hits, falls, shield and charges count for a wizard here
    LateMakers.cs (methods of a wizard's things that name an attack after their cast; CastMakers watches them),
    PlayerStateWire.cs, EventWire.cs, SlotChoice.cs (which slot a guest gets, host clock offset),
    FloodGuard.cs, AddressProof.cs, FragmentGuard.cs   guests and strangers who mean harm
    GapMeter.cs (Diagnostics/LineHops.cs: which hop a silent line stopped at), NetThread.cs (the line's threads run above the game), EnemyStream.cs, StreamClock.cs (enemies walk evenly on a jittery line), EnemyDeath.cs, ShotBooks.cs, BossForms.cs,
    FewAtATime.cs, RelicRolls.cs, RelicList.cs, ArrivalGate.cs, PlaceSeed.cs, AttackRolls.cs, HeldParts.cs, WireRead.cs   data on the wire and its helpers
    AwaitWord.cs, OnceWait.cs, SwingPatience.cs, LootHold.cs   how long something waits for another screen's word
    Carried.cs, EarlyWork.cs, MeetsWhom.cs, SteadyWalk.cs      small rules without game types; each says at its top what for
  AutoTest/                  DEBUG-only scenarios, save sandbox, proofs; where a test may put a wizard down (floor, no pit, no wall): Ground.cs; every relic: RelicSweepProof.cs, with the arcana that it asks for: RelicKindsProof.cs, RelicKindsPlan.cs; every menu: MenuSweepProof.cs;
                             whether all screens came out of a moment alike, with nothing left over: MomentRule.cs, what each says: MomentWatch.cs
                             our screens with controller, keyboard and mouse: MenuDevicesProof.cs, MenuWindowsProof.cs, MenuInviteProof.cs, MenuInvitedProof.cs, TitleLinesProof.cs, SimulatedInput.cs;
                             shots that something else lets go, for shots-meet: NumberedShots.cs;
                             what a wizard sets down, for helpers: SetDownStep.cs; at which of many alike a sentry shoots: SentryAimStep.cs;
                             a run and versus by the buttons, nothing scripted: ByHandProof.cs, SimulatedHands.cs;
                             who tests each person, shop and sign: InteractionPlan.cs (also whom the game lets nobody talk to)
                             casts crossed with what comes in between: MomentTable.cs (the cells), MomentsProof.cs,
                             MomentHooks.cs (a blow, ice, poison, death, a fall, a grab or a shove at once, for any test);
                             a new arcana goes into one of the groups of MomentTable.cs
                             long tables in parts, and single steps of a test: StepParts.cs (a new table: StepNames, and Only for each step);
                             steps that must meet a short moment: MomentStep.cs (UntilMet, AllQuiet), Attempt.cs;
                             the tables of helpers-* and rebound-*: HelpersPlan.cs, ReboundPlan.cs
                             two players who reach for one thing at the same moment: BothAtOnceProof.cs;
                             what is still heard and runs at the title screen after leaving in the middle of a game, and without the mod: LeaveQuietProof.cs;
                             one start of the game as host, guest and alone in turn: RolesProof.cs; the game without a session, patches in
                             and out: AloneProof.cs, AloneScript.cs, what may differ: AloneSheet.cs; taking the patches out: ModPatches.cs
                             whether a copy turns its Sonic Booms at the right moment: BoomsAside.cs;
                             what one guest strikes, as a third screen sees it: OthersBlowsProof.cs (part of chest-sync; where its barrel stands: LanePlace.cs)
                             what a run may change in a save: SaveLedgerRules.cs
                             which achievement would have come on which screen: AchievementWatch.cs, AchievementProof.cs
                             the password and tokens of a run, for the harness to look for in the logs: RunSecrets.cs
                             what a session leaves in the statics of the mod: TitleTwice.cs, and what may stay: SessionResidue.cs
                             the scenes of docs/gameplay.gif, filmed and not tested: GameplayClips.cs (in no suite; tools/GifMaker joins them)
                             the random player with a seed: MomentsRandomProof.cs, its lists and the shortening: MomentPlan.cs
                             what each of the random players wears and carries: RandomBuild.cs (dealt by the seed), Wardrobe.cs (puts it on)
                             the same players in menus while the level changes: MenuMomentsProof.cs, its lists and its judge: MenuPlan.cs
                             each way to come by an outfit, by name in the recordings: OutfitWays.cs
                             a computer that stands still is not a slow mod: FrameRateWindow.cs, HeldUp.cs
                             whose outline is there and who must have none, in every frame of every run: EdgeWatch.cs; what is rare and what they cost:
                             ClearViewWhoProof.cs, ClearViewCostProof.cs; its line in the menu: ClearViewMenuProof.cs; pictures: ClearViewProof.cs
                             what covers what, goes off the screen or is cut, in every run:
                             LayoutWatch.cs, its rules and allowed pairs in LayoutRules.cs; LayoutProof.cs
                             a game that ends with an error ends the others of the run: RunOver.cs
                             what is in the scene, without a search in each frame: SceneThings.cs (Asked.cs); every test looks through it
                             waits last longer while one of the games stands still: HeldUp.cs; a nap on purpose is LaneLink.Nap
                             for how long a place stands, where a test leaves it and comes back to the same one: HereFor.cs
                             a step that tries again first waits until the attack before is over: LastPart.cs
                             steps back of a wizard on a guest, without those that the host's own made first: StepsBack.cs
                             what went along with a wizard that a test put back: WentAlong.cs; what only flew on by itself: OwnFlight.cs
                             "none of N", for checks that something never happened: NoneOf.cs (ExposureTests finds those without a count);
                             whether what a step waited for came about, check moment-came: Moments in the same file
  lib/                       LiteNetLib.dll (MIT), System.Runtime.Serialization.dll (stub), SrsStub/
  Assets/WolHud/             HUD signal icons
WolMultiplayer.Tests/        unit tests without the game, run in several processes at once (Workers.cs; BUILDING.md); whole sessions over a real connection: Session.cs, with
                             FakeGame.cs in place of the game (a new use of a game type in NetManager needs a line there);
                             one moment in every order in which its messages can arrive: Orders.cs, with PressMoment.cs for
                             presses, blows and the full meter on three screens, and tests/OrdersTests.cs. A new rule about
                             presses in FlushRemoteInput, PlayerStateSync, WizardHitSync or OwnActionPrediction goes there too
tools/SyncCompare/           compares host and guest recordings
tools/NetChaos/              bad-network proxy for tests (UDP, local only)
tools/Catalog/               what the game has, and which of it tests covered
tools/BaselineProbe/         measures two versions of the mod alike, and tries the zip for players; scripts/measure-baseline.ps1
tools/WithoutMod/            starts the game without the mod on the save that a session left; scripts/without-mod.ps1
tools/PatchCheck/            every patch of the mod against the game's code, without the game; also: every method that names an attack is in a list (Naming.cs),
                             who tells of a new floor tells it too as the game builds its rooms anew (ThrownAway.cs, hook OnLayoutAgain),
                             every static list of the mod is emptied somewhere (Growing.cs), and soon enough if it holds things
                             of the game (Scratch.cs), patches leave no memory behind (Memory.cs),
                             what the mod changes for good is put back (Borrowed.cs), searches of the whole scene are rare (Searching.cs),
                             whoever has the game pick a random relic or arcana is known (Asking.cs), whoever asks for a wizard's buttons by itself is behind the pause menu (Pressing.cs), every maker of a wave is known (Waves.cs), and whatever changes the signature meter (Meters.cs), nothing that a list calls unused lies in a scene of the game, and what a scene lays down is told to guests (Scenes.cs),
                             an attack that shows, sounds or hurts before the game's own mark for it tells so with a blow, and one
                             that is no SkillState says at a death how far it was (SettingOff.cs),
                             a clock of an attack that stands once it has touched somebody does not count for how far it was (Touched.cs),
                             nothing of the mod or a test looks into or patches a game class that loads something before the game has started, by name or directly (StartsTheGame.cs),
                             a write by address counts as a write for the rules that ask who writes a field (ByAddress.cs),
                             results of the game that are easy to misread are read right (Results.cs), whatever is looked up by name is there, once (Lookups.cs),
                             a patch asks for what is there, of its type, also a test's own (Fits.cs, Direct.cs),
                             the recorder writes an effect down where it is and not where the pool had it (Placing.cs),
                             every wait has an end (Waiting.cs),
                             a scripted press takes the way of a real one (also a guest's Interact), and a test gives and drops relics through AutoTest/FoundRelic.cs
                             and has enemies that strike nobody through AutoTest/HarmlessEnemy.cs (Scripted.cs),
                             whatever asks on which side of a line it stands has a reason why every screen finds the same (OwnSide.cs),
                             whatever asks how far something is away has a reason why every screen finds the same (Distances.cs, coverage/distances.tsv),
                             an enemy said to hurt only with its own body names what else its attack makes (OwnBody.cs),
                             nothing asks a room that is no generated floor for its container (Ungenerated.cs),
                             every stun of the game that shows stars by a clock of its own is in BossStars (StunStars.cs),
                             nothing that changes outlives a session unnamed (Outliving.cs), or is written again after it (Afterwards.cs)
                             the DLL says that the mod was made with AI, as Thunderstore asks (Disclosed.cs; the attribute for net35: AssemblyMetadataAttribute.cs),
                             the mod loads no code by itself, starts no program, downloads nothing and leaves the registry alone (LoadsNothing.cs),
                             whatever the mod still does by reflection, or by a name as text, has a reason why the source does not name it (Reflected.cs, Flow.cs, ReflectedSamples.cs)
                             a list that tells kinds of the game apart leaves out none that has the same part (Kinds.cs),
tools/MonoCheck/             has the game's own Mono compile every method of the mod, without the game: it alone says whether private members may be used directly
tools/SameProgram/           compares two builds of the mod step by step: is it the same program after lookups by name became direct access?
tools/PatchMarks/            marks in every test build what each patch does; after a round, "list" names those that never did anything
tools/GifMaker/              makes docs/gameplay.gif from the pictures of the scenarios gameplay-* (BUILDING.md)
tools/UnitCoverage/          what of the unit-tested files no test goes through, or notices when changed
coverage/not-synced.tsv      what is left out of the checklist, each with its reason
coverage/helper-places.tsv   what hunts or strikes by itself for a while, and who says its place on a guest (tools/PatchCheck/HelperPlaces.cs)
coverage/put-back.tsv        what of an arcana looks for somebody by itself, and whether the spell sweep waits for it before it puts its targets back (tools/PatchCheck/PutBack.cs)
coverage/silent-host.tsv     which waits of a guest last on while nothing comes from the host, and why the others do not (tools/PatchCheck/WhileSilent.cs)
coverage/shown-by.tsv        what in which scenario would fail without a feature of the mod (tools/Catalog/ShownBy.cs)
coverage/relics.txt          every relic of the game (PatchCheck/Relics.cs compares); each needs its moment in RelicSweepPlan (RelicSweepTests)
coverage/relic-kinds.tsv     which relic asks for which kind of arcana (dash, minion, buff, ...), and where the two are played (PatchCheck/RelicKinds.cs, RelicKindsTests)
coverage/aspects.tsv         every kind of record of the recorder and every side of it: which rule compares it, or why none
coverage/dice.tsv            the game's methods that roll dice, those that make things that roll, and why the screens agree all the same
coverage/button-clocks.tsv   what a player decides by a button while a clock runs, and how the screens agree
coverage/overridden.tsv      methods of the game that never call the patched one above them, and why that is right
coverage/two-players.tsv     the game's code that knows only two players, and what the mod does about it
coverage/clocks.tsv          kinds of the game with a clock that are not set on after a standstill, and why
coverage/reflected.tsv       every place of the mod that still works by reflection, its class and why it cannot be direct, or would be worse (PatchCheck/Reflected.cs)
coverage/kinds.tsv           which classes of the game a list of kinds (npc switch { LoopNpc loop => ... }) leaves out though they have the same part, and why (PatchCheck/Kinds.cs)
coverage/wizard-clocks.tsv   clocks of a wizard that go on after its cast: who moves them after a long frame, or why nobody does
coverage/told.tsv            every message: what puts a guest right again whose own copy went another way, and what a joiner gets (PatchCheck/Collecting.cs)
coverage/relic-clocks.tsv    relics that count time by themselves on every screen, and whose word holds (PatchCheck/RelicClocks.cs)
coverage/relic-counts.tsv    relics that change something of their own and are not in RelicMemory, and why no guest stays wrong
coverage/README.md           every list and plan that says what is tested, and the check that guards each
coverage/shared.tsv          relics that act on something shared: the steps with two wizards
coverage/left-out.tsv        pairs that no test puts together, each with why
coverage/crossings.tsv       things that meet and belong to no other list: the step, or what is missing
coverage/waits.tsv           every wait: until when, and what if the word is late, twice or never
coverage/waiting-blows.tsv   what the blow of a thing does while it waits for the host's word (PatchCheck/WaitingBlows.cs)
coverage/patience.tsv        how long each wait is, what is seen meanwhile, and why so long (PatchCheck/Patient.cs)
coverage/wait-clocks.tsv     by which clock each of them counts, and why that does no harm in slow motion (PatchCheck/WaitClocks.cs)
coverage/refusals.tsv        what each arcana asks for before a cast, and what becomes of a press that meets it on one screen only (PatchCheck/Refusals.cs)
coverage/nearest.tsv         the game's code that picks whoever is near, and why every screen picks the same
coverage/by-place.tsv        the mod's own matches by nearness between two screens, and why each holds (ByPlaceTests)
coverage/by-player.tsv       the mod's lists with a place for each player, and who empties it when somebody else takes the place (ByPlayerTests)
coverage/released-wire.tsv   protocol number and checksum of the messages of each release: the first wire change after a release needs a new number (ReleasedWireTests)
coverage/short-names.tsv     names, numbers and times sent in one or two bytes or as a sum: why no two are taken for one another (ShortNamesTests)
coverage/own-save.tsv        the game's code that asks the own save, and whose save counts in a session
coverage/held.tsv            the mod's lists that hold things of the game, and what lets go of each while a level goes on
coverage/lasting.tsv         what a touch changes in a wizard's cast and no later cast sets anew
coverage/moves.tsv           every way in which an arcana or dash moves its wizard: how fast, and whether a correction can cost it steps
coverage/aims.tsv            arcana and enemies that take the aim after their beginning, enemies that go by where a wizard stands, who asks whether a wall is in the way, and why every screen gets the same answer
coverage/strikes.tsv         what hurts without new attack data (pieces of waves, second strikes), and how the recording has it
coverage/late.tsv            arcana that strike long after they count as cast, or go by how they end, and what a guest sees when a blow ends its copy first
coverage/cast-ends.tsv       what of a cast goes with its wizard after a stun, a death or anything else, as the game asks for it
coverage/taken-along.tsv     what each way of taking a cast back leaves alone, and who puts right what was told as a cast began that never was (PatchCheck/TakenAlong.cs)
coverage/touch.tsv           what an attack of the game does once it has touched somebody, and why that is the same on every screen
coverage/met-other.tsv       what each arcana does when the screens disagree on whom it met: whom it aims at then, and who decides whether its cast is over
coverage/throws.tsv          the game's methods that throw something without a line in AttackDice.Table, and why no guest needs a word about its landing (PatchCheck/Throwing.cs)
coverage/skipped.tsv         the game's methods that a prefix of the mod can skip, and what shows the rest of what they do (PatchCheck/Skipped.cs). In it and in waits.tsv "Debug only: " marks what only the test build has (PatchCheck/Builds.cs)
coverage/gone.tsv            the host names an enemy that has died here already: what the handler does (PatchCheck)
coverage/status-sounds.tsv   what is heard of each burn, slow and so on as it begins and as a blow makes it longer (PatchCheck/StatusSounds.cs, StatusSoundsTests)
coverage/made.tsv            what the mod itself makes in the game, and who ends it when (PatchCheck/Made.cs)
coverage/leads-back.tsv      a patch from which the code leads back to the patched method, and what ends that (PatchCheck)
coverage/passes.tsv          where the mod lets a body through or does not compare its place, and whether its own walk goes through too (PatchCheck/Passing.cs)
coverage/solids.tsv          every solid thing of the game that moves, and whether a wizard that goes with the host's passes through it (PatchCheck/Solids.cs)
coverage/set-apart.tsv       what a step of a test changes on one screen only, and why no word of it is needed (PatchCheck/SetApart.cs)
coverage/goes-out.tsv        what ends each effect that goes on until somebody stops it (PatchCheck/Staying.cs)
coverage/shown-by-casts.tsv  what casts show without RefusedLooks hearing of it, and why nobody has to take it back (PatchCheck/ShownByCasts.cs)
coverage/goes-back.tsv       what a touch changes of a shot, and whether a guest's gets it back when the touch is refused (PatchCheck/GoingBack.cs)
coverage/turning.tsv         what turns a shot without a hook of the recorder, and why that is right (PatchCheck/Turning.cs)
coverage/counts.tsv          every count of the mod, and what names it in a word of another screen (PatchCheck/Counting.cs)
coverage/believed.tsv        every value that the mod only writes and only tests read, and what looks at the thing itself (PatchCheck/Believed.cs)
coverage/keeps.tsv           where a thing of the game stood as it began and which it works from later: who sets that when the thing is moved (PatchCheck/Keeping.cs)
coverage/walls.tsv           every kind of shot, and who shows a guest its spark and sound at a wall (PatchCheck/WallEnds.cs)
coverage/by-frame.tsv        what moves or turns by a fixed share in each picture, and why the screens agree (PatchCheck/ByFrame.cs)
coverage/ends.tsv            every shot that bursts or throws something as its flight ends, and who tells the guests (PatchCheck/EndBursts.cs)
coverage/never-did.tsv       patches that rightly did nothing in a whole round
coverage/cues.tsv            what the game or the mod shows to tell a player something, and how a test shows it
scripts/
  run-autotest.ps1, run-suite.ps1, lane-common.ps1, setup-lane.ps1, launch-instance.ps1, test-desktop.ps1, mute-games.ps1
  compare-run.ps1, review-pack.ps1, update-coverage.ps1, run-unit-tests.ps1, run-moments.ps1, suites/
  capture-window.ps1, start-in-background.ps1, put-back-settings.ps1
  make-release.ps1           builds the zip that players get, and the package for mod managers, and checks what is in them
  draw-icon.ps1              draws thunderstore/icon.png, and docs/icon.png for the README (-Size 512)
  without-mod.ps1            part of run-autotest.ps1 (-ThenWithoutMod): the same saves once more, without the mod
  measure-cpu.ps1            what running games and the computer do with the processor, from outside
  setup-p2-folder.ps1, setup-p2-folder-steam.ps1, launch-second-instance.ps1   manual second copy
docs/
  BUILDING.md, PROGRESS.md, WORKING-METHOD.md
  CHANGES-SINCE-1.1.0.md     for players: everything against 1.1.0, in numbers and sentences; made anew at each release, never edited by hand (ChangesSinceTests)
  TESTING.md                 what is tested and what is not, for players; the package's page on Thunderstore links it. Each "over N" in it is counted by TestingPageTests
  INSTALL.md                 the one installation guide, for people who are not technical; guard: ReadmeTests
thunderstore/                page, manifest and icon of the package for mod managers
.github/                     workflows/thunderstore.yml uploads that package when a release has it; scripts/thunderstore.py does the work
local.props.example          template for machine-specific build settings
README.md / CHANGELOG.md     player-facing docs
LICENSE / THIRD-PARTY-NOTICES.md
```
