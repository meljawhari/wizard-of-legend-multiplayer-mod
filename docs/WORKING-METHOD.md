# How we work: finding, sorting and proving faults

For whoever goes on with this mod, person or AI agent. `AGENTS.md` has the rules, `BUILDING.md` the commands, `PROGRESS.md` the reasons for the
design (search it, do not read it from top to bottom). This file is the method, and what it has taught us. It was written during the work on
protocol 8 (December 2026), in which several agents worked at the same time.

## 1. What counts as done

| State | Means |
|---|---|
| `run` | the step that shows the fault has run in the game with the repair and passed |
| `unit` | a unit test covers it, no game run has |
| `code` | repaired by reading, nothing has shown it yet |
| `partly`, `open` | as the words say |
| `left` | known and kept, with the reason |

- Mark a fault as `run` only if its own step really ran. A step that never met its moment proves nothing: a check has to say so itself
  ("it met nothing, so this shows nothing") and fail.
- **The machine asks for the moment** (`Moments` in `AutoTest/NoneOf.cs`). A step waits for its moment with `Within`. If the time runs out, the next check cannot pass, and the run fails under one more name,
  `moment-came`, which lists the checks that had nothing to judge. Is the check right without it, say why with `orNot:`. A step that tries again calls `Test.Moments.Forget()`; a scenario that counts its tries itself
  says how in `OwnTries`. In words of its own a check says "nothing was tested", "not tested", "no try" or "proves nothing": these are recognised. `ExposureTests` names the waits that can also end by something else
  (the enemy died, the clock ran out); wait for the one thing, or say in `OtherEnds` how the step tells. **`moment-came` alone, or for all red checks: repair the step, not the mod.** The machine cannot know a check that never asks: the next point stays.
- **Which pairs of things are tested** (relic with arcana, relic with relic, outfit, status effect). In this order:
  a) They can touch: one writes a value or raises an event that the other reads. Found from the game's code by kind (flags, numbers, events), never by name. No touch: no test, and that is the reason.
  b) Something goes over the line or rolls dice there, or each screen decides it alone (presses, own prediction, counts, places). What only the host works out cannot differ: one of each group shows that the inputs arrive.
  c) What a player would notice: wrong damage, lost gold, relics or progress, being stuck: always. A detail of look or sound: one of each group.
  d) Two things that are common in a run before a pair that needs a rare shop.
  e) One of each group whose members run through the same code; every member only where each has code of its own in the mod. A fault found in a group means every member, until its guard is there.
  f) The rest at random: a build from a seed, with the seed in the result.
  What is left out stands in a list with its letter and reason. For relics and kinds of arcana: `coverage/relic-kinds.tsv`; PatchCheck reads the pairs from the game, and `open` there means nobody plays it yet
  (none now). A new pair gets a row in `RelicKindsPlan.Rows`: how it is played, and the number by which one sees that the relic did something.
- **A thing that changes a number is tried with and without it.** The step is played once without it first; if the number does not move, the step proves nothing and fails, though both screens agree (`relic-kinds-*`).
- **A target stands where the blow lands, and stays there.** Too near is as bad as too far: `SpellSweepPlan.LandsAt` has the arcana that pass over whoever is close.
- **A step that stops a cast with a blow asks whether the wizard was stunned**, on every screen, and breaks a shield that is there: Aqua Blitz and Water Blast (as signatures), `UseShieldCharge` and `WaterDash` carry one, and a blow that a shield takes
  stuns nobody (`StepsCutProof.Strike`). And it plays the arcana as it is: how many steps it has, and when the game asks for the dash.
- **A sweep has an answer for every single thing it goes through**, checked against the game's own list: which moment shows that a relic works (`RelicSweepPlan.Needs`, or `Elsewhere` with the scenario), which form of an arcana
  hurts nobody and why (`SpellSweepPlan`), what an outfit changes (its own list in the game). "One of its forms worked" is not enough: until 28 December three jumps landed beside their target in nearly every run, unseen.
- Before you hand in a step, read in the game's code and scenes what sets its moment up and what can undo it, and write the answer into the scenario:
  is the thing in that room (no broom in the hub, one in the own room)? Does it carry what the check filters by (the ice boss's shots name no owner)? Is it measured as it is drawn (scenarios run in Pump stage 0, before the news is applied: what a copy does is measured in `Camera.onPreCull` or in a stage from 995 on)? Does the game show or do at all what the check waits for (no number over a likeness of ice: a setting of its prefab,
  `handoff/tools/assets/fields.py`)? Does it act on that one wizard only (`PlayerEnemyStatusImmune` keeps harm from all of them)? Can the number tell right from
  wrong (a potion that rightly heals 200, taken for a faulty 50)? Is somebody at full health, is it too early? Does a second order of the test come late and undo it?
  A recording of an older run often shows the thing already, or that it never comes. If the code says that the fault cannot come about, there is no step: say so.
- A step that sets something up before a level load and looks at it afterwards first finds out in the game's code what the load does to it. The game makes all arcana ready
- The words of a test (files) go faster than those of the mod. A step that asks a guest for a number which the host has to say first waits until that word can be there: stood-clocks asked in the frame in which the host's cooldown began, one frame before the word went out (29 December).
  and empties statistics (`GameController.LoadLevel`, `Player.ResetPlayer`); relics and their clocks stay. The step checks that it still holds the same thing, and fails by name if not.
- A step that takes something away on the host (a ghost, a wizard, an enemy) first finds out what the host tells the guests of it: they follow, and then lack it too (fallen-press `guest-dances`, 29 December). A wait that is repaired in co-op is looked at in versus as well.
- Every repair gets a line that names the step that would show it, on the day it is merged. The local script `handoff/tools/proofs.py` reads these lines
  (`proofs.txt`) and all runs: it names repairs without a line, what waits for which test, and what is proven. Run it after every merge.
- "A whole run passed" (kind C) is the weakest line. Use it only when the comparison of the screens is itself the check. Before that, look for a
  named check of a green run or a unit test: of 47 such rows, 27 had a check and 9 a unit test all along.
  A kind C line says in its sixth field what of the comparison sees the fault (`pic`, `snd`, `prj`, `layout`, `log` ...); `proofs.py` does not
  count one without it.
- A scenario in parts (`X-1`, `X-2`, with `X` in no suite) has passed when every part has, since the repair. A run of some steps only never stands for the whole.
- Before you call a step missing, look what there is: `coverage/shown-by.tsv` by the file of the repair, and `proofs.py steps <scenario> <version>`.
  Of 21 steps that a list called missing, seven were there and had passed: the list had only searched for the words of the fault.
- **Before a fault is noted as left:** show that it can happen at all (which item, state or player brings it about), not only that the code would do it. On 28 December one was noted, and told to the owner, that no relic of the game can bring about.
- A known fault is left only if it is the original game's own, or if the repair costs players more than the fault. "Rare" is no reason. The
  comparison then gets a rule for exactly this case, so that it does not turn tests red by chance.
- A feature is certified when all suites were green twice in a row on ONE frozen version, and the coverage gate ends with exit code 0.

## 2. A test failed: in this order

1. **Which version did it run on?** A run keeps the version it began with. Playthroughs take up to an hour, so repairs may have landed since.
   Look at what was repaired after that version (`git log` and the CHANGELOG) before anybody starts to search. Without this step we found the same faults twice.
2. **Did it have enough frames?** `feel` rows ("ran at 35 frames per second") make a run red because its other results cannot be trusted then, and because nobody
   else would notice if the mod itself got slow. The row says whose fault it is: "the test's own script took 675 ms of each second" or "the mod took ..." is never the
   computer's, so repair it at once. "The guest's ran at 58 meanwhile" on the same computer says the same. Only if all games were slow and neither is named, the test waits for a calm computer.
3. **Read `verdict.txt`, then the `[AUTOTEST] FAIL` lines of every instance, then `compare.txt`.** The verdict names only the first difference
   of the first screen; "and 1 more" there counts screens, NOT differences. Count the rows of `compare.txt`.
4. **Mod, test, or comparison?** All three are common. Typical for a test: the same
   step fails in co-op and in versus, or the step never set up its moment.
   **Told apart in a minute, before anybody reads code:**
   - The line says "nothing was tested", "no try", "proves nothing", "the moment never came", or the check is named under `moment-came`: the step's own fault. Do not look at the mod.
   - Play that step alone five times (`-Cells "<step>" -Times 5`). 0 of 5: a real difference, or a step that cannot work; look at the recording. 2 to 4 of 5: chance; look for a long picture (`compare.txt`
     names them) or something left over at the time of the red ones. 5 of 5: it needs what ran before it, so something was left over.
   - `compare.txt` has no row at the time of the red step: what both screens showed was the same, so the step counted or expected something wrong. A row there, but the step is green: the mod, or the comparison.
   - The step was new or changed in this version and was never green: the step, until the opposite is shown. It was green ten times and is red since a merge: the merge.
5. **Pair by the cast, not by the nearest.** Recordings of all screens are in the host's time as they are: do not take each one's own start off. Take the same wizard, arcana and moment, then the attacks by their order,
   and leave out runs whose steps place a wizard or hold back the host's word (arcana-meets): Explosive Charge looked 3 units off for that alone.
6. **Follow it by the recordings, note by note**, until the hop that fails is named. Write "seen" and "inferred" apart.
7. **Compare an old recording again** with today's `tools/SyncCompare` (`scripts/compare-run.ps1`): it shows without a game what the comparison's own
   repairs have taken away.
8. The same check red three times: stop changing things, write the diagnosis into PROGRESS, go on elsewhere.

A new exception in the comparison is bound to its cause on record (both screens had the same blow, the same moment, ...), never to a wider limit,
and its unit test has cases that must still be reported. A rule that leaves something out on one side asks whether the other side has it: the tests of
`tools/SyncCompare` compare sessions with themselves for that, and a recording against itself must give no difference.
It looks only at the time around the event, never through a whole recording for each of them ("How long it takes" in `tools/SyncCompare/README.md`): two such
rules made one guest of a playthrough take 190 to 400 s instead of 20, on the computer that runs the games. A change that shall only make the comparison faster is proven by
the whole output (`--all`) of the old and the new build, byte for byte, over some 200 kept pairs, green, red and playthroughs.

## 3. Which test next

1. Steps that prove a repair just merged: a wrong repair is cheapest while everybody still knows it.
2. Tests that have been red for long although their faults are repaired; until they run, the count of passing tests is too low.
3. Short tests before long ones, as long as faults are still being found.
4. In the rounds that certify, the longest first: that ends soonest with several lanes.
5. Whatever measures frames, feel or memory: alone, with nothing else on the computer.
6. A repair of one step of a long test: first that step alone (`-Cells "<step>" -Times 5`, two or three minutes), then the whole test. A NEW or changed step likewise, before its package is merged. A run of single steps says PARTIAL and counts for nothing.
7. No test longer than about ten minutes if it can be shared out: split its table into parts that run side by side (BUILDING.md, "Tests in parts").
   One that turns red often: parts of about five minutes, as each repair plays the part again.
   **What a failure costs is the length of the smallest thing that can be played again, times the repeats.** On 29 December 3675 of 5151 lane minutes of a day were repeats, attack-meets-1 and -2 alone 419.
   It holds for everything that is done again after a fault, not for tests alone: a check of a version (halve the bundle), a build, a comparison (`compare-run.ps1` on the kept recording), a playthrough
   (begin at the floor). So for each of them ask first how small the part is that can be repeated, and make it smaller before making it faster. `handoff/tools/repeats.py` names the ten tests that cost most.

**The certifying rounds**, with one version that nobody changes until they are over, Steam running and nobody playing:

1. `.\scripts\run-suite.ps1 -Suite full -Lanes 3 -Repeat 1 -TargetFps 60`, then the same with `sweep`, `soak`, `scaling`, `feel` and `feel-rates`.
   A line with `fps=` keeps its own rate. Lines marked `exclusive` run alone by themselves; run `feel` and `feel-rates` with nothing else on the computer. Their limits are in `scripts/suites/feel-limits.json` (its first lines say where they come from).
2. The second round: the same with `-TargetFps 120`. With fewer lanes it only takes longer (four lanes: about 7 hours a round).
3. `.\scripts\update-coverage.ps1 -Since <time of the first run, as in its folder name>` has to end with exit code 0. That includes `tools/PatchMarks` (BUILDING.md): no patch that never did anything without a reason.
4. Every line green in both rounds: certified. A change to the mod means a new version and both rounds again; a line that failed under load may run once more, and the result says so.
5. Write version, rounds and what was red into PROGRESS, "Certification state".

**One list for all lanes, sorted by what a test is good for.** With one list per lane, one ran dry while the other stood for hours, and a third of the time went to
tests that were green and proved nothing new. Sort again whenever results or packages come in:

0. no verdict in its newest run, or none since its own steps last changed (`handoff/tools/unjudged.py`): such a test has told nothing yet;
1. asked for by a merged repair and not run since, shortest first;
2. red or never run, most waiting proofs per minute first;
3. green, but a repair still needs it as proof, or it runs with a bad line;
4. what needs a calm computer.

**Waiting has an end.** A failed test waits for its repair only while that repair is near: it is being played, checked or merged. If nothing of the kind is there and the failure is some hours old, the test is
played again, and an old failure holds nothing back. Why: a repair that was only listed as being worked on kept a test of three players back for two and a half hours, and 24 other repairs needed that test (30 December).

**Green beside its repair is not yet green for the others.** A test that passed while one repair was tried out need not be played again at once for that repair. But it keeps its place as long as other repairs wait
for it, for only a run of the version that holds them all settles those. Why: 26 of the 80 tests that repairs waited for had been put behind some 150 that could settle nothing (30 December).

Green tests that prove nothing new wait in a second list, for idle lanes: the certifying rounds run every test twice anyway. More lanes help until the processors are full
(with 32 threads: four lanes of two to four games beside the builds); beyond that, tests fail for their frame rate alone.

The lanes always take the newest version before a test. A long rehearsal keeps its version; start it again when about ten versions have passed.

## 4. Working in parallel

- One work copy per package, made from a saved version, with its base number in the report. Nobody edits a shared tree, nobody changes a copy that
  has been handed in: later work goes into a new copy.
- **Work is followed by the number of its item, never by the name of its package.** A package may change its name. So the text with which it is merged names the number of every item that it settles, and without
  one (or a reason why there is none) it is not merged. What it settles only in part is booked anew, under a number of its own. Whoever takes an item over leaves a mark that others can see, before reading into it.
  Why: a repair was handed in under another name than its item had. The item went on counting as being worked on although nobody was, and that is what held the test in section 3 back ("Waiting has an end").
- **Bundle repairs, never wait for a bundle.** The check of a version is what takes time, not the joining. Whenever the merge queue is free, everything that is ready goes in
  as ONE version (at most ten packages); one that is ready alone goes alone at once.
  - Before: each package is green by itself and has 0 faults in PatchCheck on the newest version. It is joined three ways (base, package, newest); one that needs a hand is
    left out of the bundle, and its author puts it on the newest version.
  - Alone: what we may want to take back by itself (a new way of doing something, not a repair). Its text in the list begins with `ALONE`.
  - Red: the bundle is halved until the one at fault is alone; that one is set aside and the others go on. With ten packages and one fault that is about 6 checks, not 11.
  - After: each test that any of them needs runs ONCE, on the bundle, red and short ones first. Never run a test again for a package while another one that changes it is
    about to come in. Each package keeps its own rows and its own tests by name, so a red step still says whose it is.
- **A new or changed step is played before its package is merged.** Of 236 tests that first ran since 28 December only 118 passed, most of the others for a fault of their own, and each was found hours after the merge,
  inside a scenario of 4 to 12 minutes that every later version then played again. So the author names the new and changed steps in the hand-in (`handoff/queue/trial-<package>.txt`, lines `scenario|step+step`, or
  `scenario|whole` if its steps cannot be chosen), and whoever merges plays them from the package's folder: `bash handoff/tools/trial.sh <package> <lane>`, five times each, 3 to 5 minutes with the build.
  5 of 5: merge. Less: back to the author with the result file. A trial never counts for the test itself.
- **Many packages wait for a trial: join them into bundles** (first done on 2026-12-29: 28 waited, and many played the same tests, each with its own build and start). Put together those that play the same tests, about seven each.
  Join them one after the other onto the newest saved version with `handoff/tools/rebase.py`. Join by hand what it names, and read each such place for its meaning: in the first three bundles one was right line by line but asked a counter that another package had taken out.
  Then look that every line a package added is still there. A bundle gets a trial list with one line per test (all steps, the highest `times`), one file of rows, one merge line with all O numbers, and its own builds, PatchCheck and unit classes: they also find the rows for lists that a package lacked.
  The ready files of the single packages go to `handoff/queue/bundled/`, so that no lane takes them, and their folders stay. If the trial is red by one step, the bundle is entered without the package that the step belongs to.
- Save a version only if both builds have no warning and the unit tests, the tests of all tools and PatchCheck, on the test build and the players' build, are green. A package
  that is not green goes back; it is not "fixed later".
- Whoever puts files back, or copies them into a folder that was built before, gives them a new time (`touch`, `tar -m`, `copyfile`, not `copy2`):
  the build takes older files for done, and the check then tests an outdated build.
- New unit tests, scenarios and `coverage/` rows come in the package that needs them.
- The unit tests run beside each other in several processes (BUILDING.md, "Several processes at once"). Everybody waits for them, so their time is looked at like that of a long
  test game: `UNIT_TIMES=<file>` names the slow ones. Less waiting and less waste, never fewer orders, rounds or checks.
- **A loop asks the shell first, then a program.** On 31 December the loops started 78 new processes a second, for a day, and nobody had noticed: a `find` and a `grep` for each of 700 lists every few seconds.
  One `find` for all files; `[ a -nt b ]`, `read` and `${x%.txt}` start nothing; one look whose answer the others read, thrown away as soon as the queue changes; no pause under 15 s where nothing needs seconds.
  `handoff/tools/starts.py` names the scripts that start the most, and health.py warns when a quarter of an hour averages 60 a second or more. It saves only a little: most of the kernel's time goes to the engine's own
  workers (PROGRESS, TESTCPU). Measure a saving where it will be used: a pause without a program was cheap alone and took 1.5 processors in shells that were split off from one loop.
- A report says: what was seen, cause, repair, **the kind of fault, where else it was looked for and what was found there, what stops it from coming back**, what was verified
  and how, what was NOT, what to run next. Without the bold part the package goes back.
- Ask an agent for one thing with an end, and give the run folder and what is already known. A second opinion comes from somebody who did not write it.
- Builds and long unit tests run at the lowest priority and at most two at a time; comparing many recordings counts as one of them. Ten workers at once took the whole computer,
  a merge then took 8 minutes instead of 3, and a game ran at 13 frames a second. Short builds must not wait behind long tests.
- A rehearsal or a queue is stopped by its stop file or its own task id. Never close games or programs you did not start.

## 5. Look for kinds of faults, not only for faults

**Three steps after every repair**, for the mod, the tests and the tools alike:

1. **Name the kind.** Not "Wind Slam lands short" but "a place correction takes a step away from a flight that goes by the clock".
2. **Look at all of that kind** and repair them in the same work. From one row in one playthrough came nine enemy attacks; from Wind Slam 97 ways in which a wizard moves;
   from one test that took "it killed" for "it hit" a look at every result of the game that we use.
3. **Guard it.** Best is one rule in the code that needs no names, then a check that fails for a new place without an answer, then a test. Show once that the guard fails
   without the repair. If a guard costs more than the fault, write that down instead.

After some 1000 faults we sorted them by cause and asked for each kind whether the next one would be found today. This is what searches for them:

| Kind | What finds the next one |
|---|---|
| Two moments meet: a press beside a blow, a stun, death, a new room, a swap | suites `moments` (every cast crossed with what comes in between) and `moments-random`; scenario `both-at-once` (two players, one thing) |
| A menu, a talk, the wheel, a guest that leaves or comes back, just as the level changes, a boss falls or a round ends | scenarios `moments-random-menus` and `-menus-versus`, by the seed |
| Something that only shows with a certain relic, outfit or two of them | every random player has a build from the seed (`moments-random`, `soak-coop-3p`, `soak-versus-4p`, `playthrough-earth`); SyncCompare says which build a difference belongs to |
| Messages lost, late, in another order | unit tests `OrdersTests` (a small model of three screens, every order) |
| A press in the tail of a cast: another arcana can follow already, the wizard does not stand yet | `OrdersTests` plays every moment with and without a tail (`SmallWizard.Tail`); a rule that gives a press to a wizard once more asks `PlayerStateSync.CanBegin`, not `IsFree` |
| Each screen judges by its own picture (near, touched, target) | `coverage/nearest.tsv`, `coverage/touch.tsv` |
| A thing of a cast goes off without its wizard from some moment on, and the number of things that the cast has made says nothing of that moment | PatchCheck `SwungOut.cs` (`Asked`): every end of a cast that asks its thing whether it may still stop it |
| The mod matches a thing of one screen to one of the other by place, which can move with its wizard | `coverage/by-place.tsv`, unit test `ByPlaceTests` |
| A guest counts for itself what the host's number already has in it | for the signature meter: PatchCheck `Meters.cs` |
| Own dice | `coverage/dice.tsv`; one answer for a method that many call hides who calls it: for random relics and arcana PatchCheck `Asking.cs`; the `OnEnter` of a state needs its own line, for a guest's copy runs it too |
| An attack goes on differently after any touch, a crate too, and each screen's crates are gone at another moment | PatchCheck `Touching.cs` |
| The recorder writes down an effect before it is at its place | PatchCheck `Placing.cs` |
| A test asks for one or two sides of a thing (that it comes) and not for the others (where, how long, how loud, whose, that it goes) | `coverage/aspects.tsv`, unit test `AspectsTests`; a new step asks for the end too |
| The same thing at the same moment in another place | `tools/SyncCompare/Places.cs`; what is still open: `openPlaces`, PROGRESS "package BYSPOT" |
| Several alike at once, and each screen lets another one count | the word names which one (`TargetCaught.Thing`); the log line `[Meets] another one of` shows where a guest took another; in the comparison an excuse is asked of the whole series, not of the one left over |
| A thing the mod keeps the game from doing on guests, and with it what it shows | `coverage/skipped.tsv` |
| What a taken-back shot or thing of a cast had already made goes with it | `CastLedger.MadeBy` for all of them, by who made it; unit tests `CastLedgerTests`, scenarios `cast-back-flak`, `moments-random-refused`; what its end makes as it is taken back: `cast-back-flak-early` |
| A step takes back what had ended by itself, and passes | `in-flight` in `CastBackProof`: the thing was there up to the blow; the blow waits for the guest's throw (`StageFile`), not for a time |
| The comparison takes one screen's record away before it pairs, for a reason that a later repair of the mod makes untrue | `DroppedShots.cs`, `DroppedShotTests`; take away only what the other screen has not, or judge what is left over |
| A press from which the host began nothing: neither a cast nor a refusal, so nobody takes the cast back on its player's screen | `StunnedInput.StunBegins`; unit tests `OrdersTests` (a blow as a held arcana was to begin) |
| A word about one button of an input, read for all its buttons (two go down at once, one casts) | `StunnedInput.Refuses` wants the button; unit tests `OrdersTests`, the orders with two buttons at once, also with a blow and in a stun |
| The own save or settings used for others, an achievement for a friend's deed | `coverage/own-save.tsv` (every place that gives an achievement needs its own line), check `achievements-own` in every run |
| A password or token in a log or recording, a log that grows without end | `Find-Secrets` and `Get-LogGrowthFault` in `scripts/lane-common.ps1`, in every run |
| Left over from the last floor or session | `WhatIsLeftTests`, `AutoTest/SessionResidue.cs`, PatchCheck `Outliving.cs`, `Afterwards.cs` (written again after the end), `Borrowed.cs`, `Growing.cs`, `Scratch.cs`, `Memory.cs` |
| A blow or a death right after an attack has set off, before the game marks it as begun: guests see nothing of it | PatchCheck `SettingOff.cs` |
| Waits without an end | `coverage/waits.tsv` |
| A thing that waits for the host's word with its blow on, and touches somebody on this screen alone | `coverage/waiting-blows.tsv`, PatchCheck `WaitingBlows.cs`; `HostsWord.StopBlow` |
| A wait that a stutter at the press outlasts, or whose length nobody gave a reason for | `coverage/patience.tsv`, PatchCheck `Patient.cs`; take `AwaitWord.Patience` |
| The mod uses a private member of the game and the game's old runtime refuses it, which no compiler says | `tools/MonoCheck`, scenario `private-access` |
| A change of the whole code that should change nothing changes something at one place | `tools/SameProgram`, before against after, Debug and Release; play what it names |
| A wait by the clock that is wrong for it in the slow motion of a death or a signature | `coverage/wait-clocks.tsv`, PatchCheck `WaitClocks.cs`. For what the other game does, take the time of the game: it is slowed down too |
| A press refused on the player's own screen for something that has already ended on the host | `coverage/refusals.tsv`, PatchCheck `Refusals.cs`. One rule keeps every such press: `OwnPresses.MetRefusal` |
| What a method of the game returns, taken for something else | PatchCheck `Results.cs` (only the two methods that misled us) |
| A test that goes another way than a player: a press that the mod guesses about, a relic without its notice | PatchCheck `Scripted.cs` |
| A test's script, asked in every picture from the title on, takes a wizard before there is one, or its arcana before its `Start`: ask first whether it is the step's turn | PatchCheck `TooEarly.cs` |
| An enemy that is to strike nobody and has only lost its reach: it strikes whom it can walk into | `AutoTest/HarmlessEnemy.cs`, PatchCheck `Scripted.cs` |
| A value that a test changes for one purpose, and the game reads for another too: with next to no reach an enemy strikes nobody, and its ordered attacks see nobody either | PatchCheck `Scripted.cs` (`GoesByReach`): every place of the game that reads the reach has a row |
| A scripted guest that acts in the world by itself, where a player's press goes to the host: five tests had put it right, each for itself, and the sixth had not | `InputInjector.ScriptIsHeard` for all; PatchCheck `Scripted.cs` |
| A list of names that must hold everything of a kind, and the next one does not get into it: with the mod at rest nobody asked for a script's presses, and `alone` stood still | `Pump.KeepOnly` refuses unknown names; `PumpTests.AScriptIsStillHeardWithTheModAtRest` plays the real stages with the list; PatchCheck: a row for each field of the tests' script |
| A method or field looked up by a name that the game does not have, or has twice | PatchCheck `Lookups.cs`; not where type or name come from a variable |
| A patch that asks for an argument, a field or a result of another type, in the mod or in a test | PatchCheck `Fits.cs`; patches that a test puts on: `Direct.cs`, which lists the 20 calls that it cannot read |
| A lookup by name or by reflection where the source could name the member, so that a wrong name shows only in the game | PatchCheck `Reflected.cs` with `coverage/reflected.tsv`, in both builds |
| "Any object that has a part of this name" becomes a list of kinds, and one kind is forgotten: it throws or gets nothing, and only where somebody meets it | PatchCheck `Kinds.cs` with `coverage/kinds.tsv`: every list is held against all classes of the game; not a single cast, which names the one kind that it means |
| An attack that asks on which side of a line the enemy itself stands: a copy a little beside the host's does the other thing | PatchCheck `OwnSide.cs`: every state of the game that compares one part of a place has a row; not a distance or a sum |
| An attack that asks how far a wizard is: a copy begins later, at the host's next place, and an own wizard is ahead of the host's | PatchCheck `Distances.cs`: every state of the game that asks it has a row in `coverage/distances.tsv` with why the screens agree |
| An attack that moves its owner off as it lets something off: a late copy begins elsewhere, at the start of a dash or at its end | PatchCheck `Kicking.cs`: every such attack holds the copy or has a reason, and each that is held says what it lets off later |
| A choice of whoever is near, whose word tells the target but not that there is none | PatchCheck `Nobody.cs`: every handled row of `coverage/nearest.tsv` ends with the method that carries "nobody", or with why none is needed |
| A value of the game that the mod takes once, before the game has set it, or that the game replaces later | PatchCheck `TakenOnce.cs`: what a static constructor of the mod reads out of a static field of the game, nothing but that field's own class constructor may write |
| An answer in a list of `coverage/` that was once right in general and wrong for one row: "its body goes where the host's does", and yet the attack makes something where the copy aims | PatchCheck `OwnBody.cs`: such a row of `aims.tsv` names whatever its state makes; whether the reason is right, a person reads |
| Something recorded while it is still being turned, so the moment of the look decides | `StillAims` in `Diagnostics/TurnRecorder.cs`, for the lances of the ice boss; no check finds the next one |
| A test step that begins where a boss happens to stand: in a corner the case does not come, and the step fails or proves nothing | `StandAt` in `AutoTest/AttackMeetsProof.cs`, while he is kept still; no check finds a step without it |
| Searches of the whole scene in each frame | PatchCheck `Searching.cs`, for the mod and for the tests, which look through `AutoTest/SceneThings.cs`; the `feel` row and the notes `harness-slow` and `searched-often` |
| A fixed wait that is over while the other game still stands still | `Wait` and `Within` of a scenario get longer by that (`AutoTest/HeldUp.cs`); a test sleeps through `LaneLink.Nap` (`HeldUpTests`) |
| A standstill that the test makes itself is judged as a fault | `LaneLink.Nap` writes it into the recording, and the comparison takes only that frame as wanted (`OnlyTheHoleThatTheTestMadeIsLeftOut`) |
| A frame rate that fell because the computer was full is judged as a fault | The comparison says `COMPUTER TOO FULL` when nothing else is red and the mod's own time was as usual; the run counts for nothing and is played again, at most twice in a row (`FullComputer.cs`, `handoff/tools/items.py`) |
| Made for two players | `coverage/two-players.tsv` |
| A place correction in the middle of a move that goes by the clock | `coverage/moves.tsv` |
| A repair that leaves one form of an arcana out (the signature, a relic's, one of several at once): "handled" in a list says nothing of it | read each `isUltimate` in the mod's own code: the reason stands beside it, or the form is numbered too (`ShotPlace.OfSignature`) |
| An unanswered question that the game fills from the screen's own state: no stick, so where the wizard looks | the sender fills it in (`InputCapture`: a press says where the own wizard looks) |
| A test with several stages that judges them all at the end: one that hangs hides the others, and a wait in vain is blamed on the first check | judge each stage as it ends (`TapEdgeProof`) |
| A test that waits for a number of the game to reach 0 that never does (the signature's meter stops at 0.01) | ask the game's own flag (`overdriveReady`) or `OwnActionPrediction.HasSignature` |
| A test that waits for a mark which the frame that it runs itself uses up | wait without frames, or for what comes of it (`WholeSessionTests.ACutLine*`) |
| A cast that makes one thing after another and is cut in the middle: too many or too few on the other screen | a row in `StepShots.cs`, or a reason in `tools/PatchCheck/Stepping.cs`, which fails without either; what the end of the cast makes is no step (`StepShots.MakeAsTheyEnd`, the same guard); scenario `steps-cut` |
| The aim taken again in the middle of a cast, or a place that a wall may take away | `coverage/aims.tsv`; scenarios `step-ways`, `wall-places`. Where the game also turned the wizard by that aim, turn it to the told way too (`ways-ShootFireball-*`) |
| A word that is news only if it differs from the last one: the same twice in a row is lost (the second Hammer Throw) | end the word when its cast ends or the next begins; a unit test says the same word in two casts (`ShotAimsTests`); `step-ways` checks `each-step-told` |
| A test that puts an arcana into one slot while the wizard has it in another: the game knows one of each | `Wardrobe.Put` |
| An enemy that works out a way, place or number at the end of a move from its own picture | `coverage/aims.tsv`; scenarios `ground-aims`, `attack-meets-2`, `-4` |
| A way between two places that lie close together: told a place, the copy still works out the way from its own body. Tell the way, or both ends | `coverage/aims.tsv`; `attack-meets/FinalBoss-stones-aim`, `moved-aside` |
| Something that hurts and is in no recording | `coverage/strikes.tsv`; record `again` |
| Something that a touch changes in a cast and no later cast sets anew | `coverage/lasting.tsv` |
| A static list that holds shots, enemies, casts or other things of the game | `coverage/held.tsv` (`GoneThings.Sweep`, or what lets go of each) |
| An arcana that strikes long after it counts as cast: a blow that is heard first ends the copy before its strike | `coverage/late.tsv`; `LateStrikes.cs`, `tools/PatchCheck/InOneCall.cs` (who needs several calls for it); scenario `landing-cut`. The log says `cast-owed` where a cast could not be made up for |
| A thing that a test lets only the host do, or always the same guest | ask `AutoTest/WhoDoes.cs` whose turn it is; `TurnsTests` prints and judges the table by deed and wizard |
| A patch that never does anything | `tools/PatchMarks`, `coverage/never-did.tsv` |
| A test whose enemy or wizard stands near a pit | look with `ChaosCollisions.layerAll` along the whole way, not only at the spot (`OpenGround`, `RelicSweepProof.KnightPlace`); the test says when a target fell before its blow, and a sweep shows the rest in the next life |
| A test that reads the sources knows one way of writing a name, `"Play"` or `nameof(ParticleEffect.Play)`, and finds nothing once it is written the other way | `NameInSource.Said` in the pattern; unit test `NameInSource.NoTestKnowsOnlyTheQuotes` |
| A test that waits for what never comes | every wait says for what (`Within`, note `waits` in the log and in the verdict), `SuiteTests` adds up its waits against its time in the suite |
| A status or a buff that somebody who joins is never told of | PatchCheck `Statuses.cs` |
| Something that stands around a wizard or on the floor, or a relic that works or rests, that somebody who joins is never told of | PatchCheck `Standing.cs`; join-state `standing-things` for the swords |
| An answer of the other game to an older order, taken for the answer to this one | `AutoTest/OrderWords.cs` numbers each order of a `SweepSession`; `OrderWordsTests` |
| A test that listens on both screens from one moment on, and hears on the guest what the host's enemy had begun before | the copy is some frames behind: note the number of the state (`EnemyStateSync.StateNumber`, `AutoTest/NumberedWords.cs`) and count only what comes after the host's. Send a boss off only when `EnemyKept.Rests` |
| The host's word is there before the guest's own touch, and what the touched thing does is left out; or a test takes that thing away in the frame in which the host's was touched | shots-meet `ring-*`; the line "no blade or shield is there on this screen" in the guest's log. Not in PatchCheck: it is a matter of time |
| A test that orders an attack while the enemy is in another, or from a state in which the game never begins it | `HarmlessEnemy.Make`, or wait until it is in no `Enemy.SkillState`; look with `iltool refs` which states lead there, and do first what they do (`EnemyKindsProof.ComeOutOfHiding`). No guard: the comparison of the screens shows it |
| A test listens to the game (patch, event, pump stage) from `Play()`, which only the host runs, so the guest's count stays 0 | PatchCheck `HostsScript.cs`: in the constructor, or the reason why the host alone is meant |
| A test for something that the game never makes, or with too many games | PatchCheck `Unmade.cs` (arcana), `Ungenerated.cs` (what only a generated floor has); `SuiteTests.ALineStartsAsManyGamesAsItsScenarioIsFor`, and `right-number-of-games` in the run |
| The mod asks a field of the game that the game itself never reads or writes, so the answer is always the same | PatchCheck `Untouched.cs` |
| A check knows one way in which the code says something, and goes blind without a word when the code says it in another | a self-test with a sample of each way (`FindsFaults`), and a smallest number below which the check itself fails (`StartsTheGame.FewestMethods`) |
| An arcana throws its own wizard, and nothing ends that flight when the host refused the cast | PatchCheck `Leaping.cs`; the refused sweeps ask where the wizard stands |
| An arcana makes something, and nothing takes it back when the host refused the cast; it need not strike anybody | PatchCheck `Leftover.cs`: a row in `RefusedThings` or the reason |
| The mod itself makes something in the game, and nothing ends it: it stays until the floor is left | PatchCheck `Made.cs`: a row in `coverage/made.tsv` with who ends it, held against the code of the game |
| A thing is moved by so much through its transform and then through its body, so twice as far; or a step takes what the mod says it did for where the thing is | PatchCheck `TwiceMoved.cs`, `BodyMoves.By`; a step asks the thing itself (`SetDownStep.Look`) |
| What an attack made is looked for under the parent of whoever made it, and a thing of a wizard often has none; a series of words leaves out its last part | PatchCheck `Beside.cs`; ask each thing whose it is; a step looks at the last part too (`knights-last-*`) |
| What an arcana leaves as it ends stands where its wizard is on each screen, and a list of such arcana misses those that ask for the place in what they call | PatchCheck `Leaving.cs` reads every OnExit four calls deep: a row in `DashEndPlace.Leave` or a reason; and that a cast lets go of what it holds only in its steps, where the host keeps the place; scenario `cut-place` |
| A state draws the wizard on another layer, and a blow ends it before it puts that right | PatchCheck `Leaping.cs` (Layers) |
| An arcana that flies is missing in a list that somebody wrote down by reading, so its wizard is led home later than every other one | PatchCheck `Leaping.cs` (Standing): whatever moves its wizard by the clock is in `WizardFlights.Stands` or `GoOn` |
| A thing is written down after two looks, and what meets it in between changes it on one screen only: "went on turning on the guest" of shots that flew alike | `TurnRecorder.Turning` keeps the way until then; PatchCheck `Turning.cs`: every method that turns a shot is hooked or has its reason in `coverage/turning.tsv` |
| A state of the game changes something of its body and takes it back only in a later part of itself; the host's word ends the state in between, on one screen | PatchCheck `Paces.cs` for the pace of the pictures, `Leaping.cs` for the layer; the comparison tells of an enemy whose pictures go at another pace for a second (`PaceOfPictures.cs`) |
| The host tells a value only after its own has changed, so a guest whose value changed alone stays wrong until then | The host says it again from time to time, and a guest takes that only for a value it left alone (`Network/PurseWord.cs`; many values of one kind: `ToldAgain` in `Network/RelicCount.cs`), or the guest keeps to the last word by itself (`RunRestore.KeepToTheList`, `PlayerConfigSync`), which costs nothing on the wire. PatchCheck `Collecting.cs`: every message has its answer in `coverage/told.tsv`, every relic that collects something is in `RelicMemory` or `coverage/relic-counts.tsv`; `Invariants` reports what stays apart |
| An exception made because the host moves a wizard (it passes through a body, its place is not compared) is used by the wizard's own legs too | Its own walk, dash or lunge is stopped where the host's is, or ends the exception; each one has a line in `coverage/passes.tsv` (PatchCheck `Passing.cs`) |
| A state of the game keeps a shot for a later frame and uses it without asking whether it is there; the host's word may have ended it | PatchCheck `Hanging.cs`: every such place with its answer |
| The host's word is given to a thing that is still there but over: it takes nothing any more and what should come does not | arcana-meets `guest-misses-*`, with a word later than the thing lives (`WordSec`); no check finds a thing without it |
| A thing that was stopped to wait gets back only a part of its movement: speed of the body, drag, clocks | `HostsWord.FlightOf` and `GoOn` for shots, not single fields; crate-shot `enemy-alone-*` and `bubble-alone-*` |
| A blow that a test makes by hand lacks what the game always gives, so one screen draws something at the middle of nowhere | `AutoTest/TestBlows.cs` fills in whom it struck for every blow of a test; parry `blow-names-the-struck` |
| Things that cover each other on the screen | `AutoTest/LayoutWatch.cs`, in every run |
| A step goes by what the mod says it did (its own counter, its own note of a place) and is green while the player sees something else | the step asks the thing itself: transform, health, source of the sound. PatchCheck `Believed.cs`: every value that the mod only writes and only tests read has a row in `coverage/believed.tsv`; "open" there means that nobody has looked. A value behind a method or a property is not found |
| A guest works out from places how the host's wizard came there ("it did not move, so nothing happened"): two causes can end at one place | read in the game's code which value stands for "nothing" (here a pick of exactly 0,0); `ArrivalsTests.AWizardCameThroughAPortalUnlessTheGamePickedZero` |
| A thing that the mod moves goes on from the place that it noted as it began (a cloud lets its meteors fall there), so it stands right and acts wrong | PatchCheck `Keeping.cs`: every such note, also one worked out from another, has a row in `coverage/keeps.tsv` that says who sets it. In a step, look at what the thing does, not only at where it stands |
| A step played three times is good or red for another reason from lap 2 on, as something of lap 1 is still there: the boss fights already, the dice are the same, a count goes on | a lap sets back what it reads or takes its value before; work left out for want of something is said (`DoesNotCount`); `laps.py`, at the end of each trial, names a step whose lap 1 differs from all later ones |
| A cast in a step changes where the next one begins (a kick takes its wizard to the wall), and there nothing can go wrong any more: 9 of 10 green casts proved nothing, and the fault looked like chance | put everybody back before each cast, and let the step fail if its cause did not come about (`reach-UseShatterStone`, " right 0") |
| "Sometimes red" is taken for a matter of timing | lay all casts side by side first, green and red, and ask what the green ones had in common: here every cast in which the word changed anything was red |
| A step counts how often the host's word put something right, and a quick word leaves nothing to put right | count both: put right afterwards, and there in time; the sum is fixed (wall-places `was-wrong`) |
| A comparison leaves out a stretch of time, on each screen by its own clock: what lies on its edge has lost its partner | pair first, then leave out only what has no partner (`tools/SyncCompare/ToldLies.cs`); `CompareTests.StrikesAtTheEndOfAToldLieHavePartners` |
| A step takes the end of a fall for the landing: the wizard still flies back for 0.2 s (`TeleToLoc`) and is over the pit in the first frame of it | `OwnLanding.IsOnItsWay`; unit test `HarnessTests.NoStepTakesTheEndOfAFallForTheLanding` |
| A list of things is moved by as much, and one hangs on another: it is moved twice | `Network/Carried.cs`; `CarriedTests` |
| A step looks at where a fast thing was last seen: that is a picture's way apart on two screens (a boulder 1 unit) | look at it before it flies, or at what it leaves where it ends |
| A step expects an exact number of faults that it makes itself, but its two lies work on each other | ask that every cast was wrong at least once, and let the other checks say that it is right in the end |
| A repair that no game run has shown | `handoff/tools/proofs.py`; a step that passes though nothing happened: `ExposureTests`, `moment-came` in every run, and `Moments.NeverCame` (`AutoTest/NoneOf.cs`) for "the same on both screens" |
| An effect that hangs on a wizard or enemy, compared by its place in the world while that body is on its way | the recording says whom it hangs on and where; `PlacesTests.WhatHangsOnABodyIsComparedByItsPlaceOnIt` |
| The comparison takes a sound for the thing that makes it, and other things sound the same ("Teleport": portal, Chaos Lunge, Chaos Dash) | read the record that the thing itself writes (its picture, or "hid" where that was left out); `CompareTests.ASoundOfTeleportingIsNoPortal` |
| A limit per frame in the recorder or a test: slow motion and other frame rates change what it means | say it per second of game time; `LaunchWayTests.InSlowMotionACirclingSwordStillTurns` |
| Something that changes faster than it is sampled: the samples of two screens fall on different halves | ask the list of every change (`pic`, `wst`), as `Facing.HostPlayedIt` does |
| A picture put right only if it is the one of the state: in the frame of a change it is still the last one | `CopyFacing.ShowsAnOldSide` looks again |
| A guest who means harm | `MsgPolicy`, fuzz tests, `HostileGuestProof.cs` |

`coverage/README.md` names every list and plan, what fills it and which check fails for a missing row; a new list gets its row there.
A row does not disappear when it is tested: it names its step. A pair of things that is left out stands in `coverage/left-out.tsv` with its
reason. `coverage/waits.tsv` wants "late; twice; never" for a wait, and for one with a time limit the test that plays "late";
`coverage/shared.tsv` wants, for a relic that acts on something shared, the step with two pressers and with two carriers.
What meets and belongs to no other list is a row of `coverage/crossings.tsv`: its step, or "open:" and what is missing. A finding or an idea
about what could cross is written there, not in a page of its own.

A list in `coverage/` holds every place in the game's code of that kind with an answer; the check fails for a place without one. When a fault is
found by chance, ask which kind it is, and whether the search should have found it. If not, widen the search before you go on.

## 6. What the faults have taught us

**The five ways in which our tests were wrong** (387 of 1014 repairs in 36 hours were in tests, the comparison or tools). Ask these of each new step before it is handed in:

1. **It missed its moment.** A window shorter than a few pictures and one try: one long picture swallows it. Play the step with `UntilMet` (`AutoTest/MomentStep.cs`), say `attempt.Miss(why)` if the moment went by.
   PatchCheck (`InTime.cs`) names a step that waits for less than 100 ms with one try.
2. **It did not begin at rest.** An attack that an enemy made by itself, a shield, a shot or a cooldown of the step before. Take away what is left, then `AllQuiet(attempt)`: no attack of any kind, no shot, on every screen.
   Keep an enemy still with `EnemyKept.Still` only.
3. **It took a stranger's thing for its own**: by the nearest, by a count of all, by the first of a kind. Ask for owner, number and cast.
4. **It expected what the game or the mod does not do**: other times in versus, a reach, a state that does not exist, a number from the head instead of the mod's own constant. Look it up in the game's code.
5. **It compared two screens at two times**: the guest is asked in the frame in which the host's word leaves, or the comparison pairs records of different things. Wait for the answer, pair by what they have in common.

- **The own wizard acts at once, everything else is the host's.** Nearly every difference is a place where one of the two was forgotten.
- **Two messages of one frame are handled in the order of the pump stages, not in the order they were sent.** What an enemy did must be shown before its
  next state (`NetManager.HandleAhead`).
- **What a recording compares must not hang on the last cast.** The level of a basic arcana is the step of its combo, and a guest who comes back has seen no stroke: read a relic's effect at a fixed level.
- **A thing is told of only once its own `Start` has run, or with what that will choose.** A ghost told of in the frame it was made followed nobody at first (spectate-3p).
- **What a test moves on the host goes as fast as play moves it, or says so.** A soul that leapt 10 units burst beside the ghost on the guests' screens.
- **A state can be shorter than a message.** A copy then never enters it: say what happened, not only what is.
- **A place correction in the middle of a fast flight costs its last steps.** Exempt the flight, correct afterwards.
- **Say where, which one and in which direction**, not only that: copies stand a few hundredths apart, and that is enough for another answer.
- **A count of everything of one kind counts strangers too.** landing-press-versus counted portals and met the one of an arena arcana. Leave out by its cause what is not the test's own, never by a looser number.
- **Meter and health are the host's in a test too.** Set on a guest as well, the news before that empties them again, and the comparison names a fault of the mod that is none (O831). PatchCheck `SetApart.cs` names each place; it is mended, or has its reason in `coverage/set-apart.tsv`.
- **A step that sets something apart on one screen says so in the recording.** `SyncRecorder.WizardPut`, `RelicsApart` and their like where the comparison has to leave something out, else `StepApart("what")`, which excuses nothing and only names the step beside a difference. If the step makes sounds, sparks or flashes more or fewer on that screen, it says them by name (`StepApart(what, more: "snd/ImpactAir")` and `StepOver(what)` at its end) instead of a rule of its own in the comparison. If it makes a shot that no other screen gets, it says so for that one shot, right after making it (`MadeHere(shot, why)`): only that shot, its strike and its own end are left out, by their numbers. A word of the host that a test makes up for a guest is such a step too, and the test then asks itself for what the word brings about. PatchCheck (`SetApart.cs`) names a step without a word; `coverage/set-apart.tsv` has those that need none.
- **The game itself has other times in versus.** moment-edge-versus expected a wizard's ice to last as in co-op; the game gives it 0.375 of that. Before a test expects a time
  of a wizard (ice, shock, roots, tendrils), look in the game's code whether it asks for versus (`GameController.pvpOn`).
- **How long a test waits for the mod comes from the mod's own rule**, not from a number in the test (`CopyPath.SecToComeBack`): a look at 0.7 s at something that takes a second on purpose can never pass.
- **A test that shows one screen a false world does so only around the one look that it is about**, and says in the recording (`apart`) what it makes differ besides. Two wizards swapped for all of a wave's step hunted the right one and bent to the wrong place.
- **A test moves an enemy with `EnemyPlaces.Put`, as a wizard with `HostPlaces.Put`** (both in AutoTest/F4HarnessSupport.cs). It says so in the recording. A knight that was put 6 units on without a word made its copy look uneven, 129 % beside 93.
- **A step that needs somebody to run, jump or fly first makes the room for it before every try.** A boss's own attacks bring him close, and then he strikes without a step: six tries came to nothing.
- **A wait for the host's word that ends in something no word can undo lasts until the word is here**, with a generous limit, not a round trip and a bit: one slow picture of the host's makes the word later (phantom orbs, `SharedRun.OrbStays`).
- **Clocks stand still when a game stands still.** Waits, casts owed and cooldowns must not run out, or lag, over one long frame.
- **A refused or cut cast has to be taken back whole:** movement, shots, sound, cooldown, relic counts, and only that cast, not the next one.
- **A repair can move the fault to another place.** Our own dice repair left the practice dummies without any status on guests. Ask who else relied on
  the old way.
- **A stun is never made longer to make screens agree.** The player pays for it. Accept 0.1 s on a copy instead.
- **A watcher has to know whose thing it counts.** One that counted every blast near a refused cast blamed the mod for other wizards' meteors, in the good version and
  in the broken one alike. Ask for the owner and the cast; and count each thing once, not once a frame.
- **A finding of the good version is no noise until its cause is known.** Of four kinds, one was the watcher's and three were true faults of the mod.
- **Slow motion turns milliseconds into half a second.** When a signature starts 15 ms apart on two screens, what was due just then comes 0.5 s apart. Ask first whether
  the times differ only because the clocks did; the comparison excuses that by its cause (`PutOffBySlowMotion`), never by a longer limit.
- **Look at what a new rule excuses.** The first version of that one also matched the wrong wave of a Water Blast, and hid a true fault: a blast 4 units off. Run the new
  rule over old recordings, and account for every line that went away.
- **Whose turn it is must not be fixed by habit.** Only the host paused in the random player, only the first guest was refused, only the last guest bought and fell in the soak,
  and every pause menu in the middle of a cast was the host's. The news goes another way for each of them. A list deals its deeds out, and a test counts them.
- **How many, and in which order, must not hang on a place.** A wall that one screen just misses changed the count, and with it every roll of dice after it. Number each
  thing by what it is, not by how many came before.
- **Read a method to its end before you patch a call in it.** Hammer Throw asks for the aim in every step to steer, and throws with the last answer.
- **One number, one meaning.** A byte that was a count to the sender and a yes to the reader was right as long as the count was 1 (an earth mage's last rock). And count only what goes on in the same order everywhere:
  a line that blinks goes by the clock.
- **Never trust that a test tests:** give it a run without the repair (it must fail) at least once.
- **What is counted before the test's own moment is not the test's.** An enemy also acts by itself: an orb rushed once before the test hit it, and that rush made two cases
  green. Begin to count, on every screen, when what it did by itself is over. A test that keeps a copy back, or the host's boss still, writes that into the recording (`SyncRecorder.HeldBack`, `KeptStill`).
- **Look at what a green number is made of.** A push of 3.6 units was a wizard carried back out of a pit, in every run on record. A step that puts a wizard or an enemy somewhere asks for floor there, fails if it falls (the note `over-a-pit` in the log); for a wizard `HostPlaces.Put` does so by itself since 30 December (`Ground.cs`, note `set-on-ground`), so a step that measures from a place uses the one that Put returns, and puts
  an enemy back that walked up while the step waited.
- **First let the enemy finish, then tell the guest what to hold back.** A new enemy attacks as it wakes, and `PreventSkills` does not stop its ordinary attack; `HarmlessEnemy.Make` does. A guest that held back too early hid that attack.
- **A step that waits for something to end must know what ended it.** Give the thing more time of its own than the step takes, and log its age and its state as it ends: a ball lightning lives for 0.5 s, the step asked after 1.2, and "ended by the host's word" was green for every ball that nobody had ended. A shot that a test makes gets its number with `AttackDice.Renumber`, not `Give`, if the host's word is to find it (shots-meet 2026-12-29_04-15-39).
- **An enemy's plain blow is an attack too**, and no `Enemy.SkillState`. Ask `EnemyKept.Attacks` before a test keeps an enemy still, orders an attack or kills it: what is cut on the host alone goes on in the copy.
  Also before it sends an enemy off into another state: `Enemy.PreventSkills` does not stop the plain blow. PatchCheck fails for a state of an enemy that is in neither list.
- **On a guest the host's word of a deed can be there before the copy does it**, by a frame or two. A control "nothing happened before" ends there with the host's word, not with the copy (`AutoTest/StoodStill.cs`).
- **A test that keeps the game from something does it at the root, and counts how often it was asked.** One that refused a single method was passed by as soon as the mod went another way
  (up-by-souls-no-portal: `TeleportToArea` refused, `SetDownBeside` in between). At 0 the step says "nothing was tested".
- **A moment shorter than a frame gets missed.** A step that waits for the last 25 ms before something tries again when a long frame swallows them (`MostTries`).
- **A step whose moment never comes tests nothing.** "no try" in every try of a new step is a fault of the step, not bad luck. Look up what the game asks for (a difficulty, a state that lasts one frame) before it runs again.
- **A second way to repair something can make a test red for good, or leave a green one that is out of date.** A step must judge what is on the screens, and prove its moment by what the test itself did, not by a counter of one way in the mod (missile-cloud, `Added`). Whoever adds a second way looks for the counters of the first one in `AutoTest/` and names those tests for the next run.
- **For everything that two wizards can use at once, ask when the game looks and when it acts.** Whatever lies between the two (a line of a talk, an animation) is time in which a friend can change it: look again as it acts, or let the host decide.
- **A step that needs an order of two things (first the own touch, then the host's word) makes that order itself.** Left to the clock it came the other way round whenever a copy cast a tenth of a second late (guest-elsewhere-VacuumFlame, `ArcanaMeets.AfterTouch`).
- **Count on both screens only once nothing more can come.** A step that compared numbers while a minion went on striking every 0.43 s was red whenever it looked between the host's strike and the guest's answer (pushed-UseFireMinion).
- **A test that moves a body does it before the update of its state, not inside it.** The game reads a place once and uses it several times; moved in between, one screen has half of it (WaterHitEffect).
- **An enemy that has done its part in a step stands still from then on** (`KeepStill`, after its attack). It walks through the wizards and pushes them, and a guest's own is pushed less far on its own screen (EarthMage-wave-way: 0.4 units, and the wave hunted him there).
- **Ask where a thing is, not how far it was moved.** Two screens need not begin at the same place: after a slow picture a friend's arrows began 1.5 units further on, and the right repair was 1.5 units and not 3 (`AutoTest/WordPlaces.cs`).
- **A percentage over a whole run can be one second.** Before a red one is believed, list the seconds that make it up (`move` rows of both recordings). One with five teleports weighed more than all steps of the run; leave such a second out by its cause, on both screens, and never widen the limit.
- **A recorder hook that names a missing method made every run red**; a unit test now checks every hook. Check the tools like the mod.

## 7. Decisions of the owner

The reasons for the design are in PROGRESS, in four places: "Major design decisions", "DECISION LOG - V1.0 SCOPE", the "DECISION LOG" inside
"OVERNIGHT AGENTIC LOOP PROTOCOL" (August 2026), and "### DECISION LOG" (protocol 8, the newest; it wins). Single ones in later sections: search for `DECISION:`. What the owner has decided for players:

- Everybody has the same information on the screen, 2 to 4 players, co-op and versus: the own wizard on the left with spells and cooldowns, the others at the
  top right with name, health and signature charge. Nobody sees another player's cooldowns.
- Damage numbers never mislead: the number shown is the host's.
- In versus, arrows and health bars of opponents show what couch versus would show.
- Who joins on the last floor gets the full win and the unlocks. The relic that turns platinum into gold holds for the whole group, as on the couch.
- Friends invited through Steam need no password. Saves stay everybody's own.
- When everybody pauses, the game pauses; one player's pause menu does not stop the others.
- Left out on purpose: text and voice chat, handing the host over, public matchmaking. A dedicated server is a later milestone.

## 8. Going on from here

The state of the version is in PROGRESS, "Certification state". What only a person can test (real Steam invites, controllers, how it feels over a real
line) stays open until a person has done it. Moments that no test makes are in `coverage/never-did.tsv` (`no test: `). Commits stay local until the owner says "push"; the same goes for releases and pull requests.
