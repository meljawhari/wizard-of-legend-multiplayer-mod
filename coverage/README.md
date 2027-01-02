# The lists that say what is tested

There are many lists, each with a guard of its own. This page names them all; `CoverageReadmeTests` fails for a file in
`coverage/` that is not here. A row in a guarded list does not disappear when its thing is tested: it names its step.

"By hand" rows are written by a person or an agent after reading the code; "from the game" means a tool reads the game's
assembly and fails until the list has each thing it finds. `tools/PatchCheck` runs on every package; `tools/Catalog`
(`scripts/update-coverage.ps1`) needs the game and runs at certification.

## Lists in coverage/

| List | Question it answers | A row is | Filled by | Fails if a row is missing |
|---|---|---|---|---|
| `aims.tsv` | Which arcana and enemies aim again after their beginning, which enemies go by where a wizard stands, who asks for a place that a wall may take, and why do the screens agree? | a method | from the game | Catalog (`OwnChoices.cs`) |
| `believed.tsv` | Which values does the mod only write down for the tests, and what looks at the thing itself? | a field of the mod | fields from the mod's code, answers by hand | PatchCheck (`Believed.cs`). "open" = nobody has looked yet |
| `by-place.tsv` | Where does the mod match things on two screens by nearness, and why can that not mistake one for another? | a file of the mod and its number of such lines | by hand; lines counted from the mod's code | `ByPlaceTests` |
| `by-player.tsv` | Which lists of the mod have a place for each player, and who empties it when another player takes the place of one who left for good? | a file of the mod and its lists | by hand; lists found in the mod's code | `ByPlayerTests` |
| `released-wire.tsv` | With which protocol number and which messages did each release go out? | a release | `release-version.py` of whoever makes the release; 1.1.0 by hand | `ReleasedWireTests` (unit tests): no other messages under a released number, no release without a row |
| `short-names.tsv` | Which numbers, names and times are sent in one or two bytes or as a sum and then compared, and why are no two taken for one another? | a file of the mod and its names | by hand; names found in the mod's code by their words, sums by the usual ways to write one | `ShortNamesTests`. "open" = an item stands for it |
| `clocks.tsv` | Which kinds of the game with a clock of their own are not set on after a standstill, and why? | a kind | by hand; the kinds from the game | PatchCheck (`Lasting.cs`): a kind that is neither covered nor here, or has no reason |
| `distances.tsv` | Which attacks ask how far something is away, and why does a guest's copy, which begins later and stands elsewhere, find the same? | a method of a state | from the game | PatchCheck (`Distances.cs`) |
| `wizard-clocks.tsv` | Which clocks of a wizard go on after its cast, and who moves them after a long frame? | a clock | by hand; the clocks from the game | PatchCheck (`WizardClocks.cs`): a clock without a row, a row without a clock |
| `button-clocks.tsv` | What does a player decide with a button while a clock of the game runs, and how do the screens agree? | a method or type | from the game, answers by hand | PatchCheck (`ButtonClocks.cs`) |
| `stronger.tsv` | Where does the game make an attack stronger while it goes on, and who decides that? | a method | from the game, answers by hand | PatchCheck (`Stronger.cs`) |
| `kept-from-before.tsv` | What does an arcana still know of its cast before, and why do the screens agree? | a field of the game's arcana | from the game, answers by hand | PatchCheck (`KeptFromBefore.cs`) |
| `word-numbers.tsv` | Of several things of one arcana, how is the one found that the host's word is about? | a kind of the table in `ArcanaMeets.cs` | the kinds from the mod's code, answers by hand | `WordNumbersTests` |
| `squeezed.tsv` | Which numbers are held in a range on their way out without saying so, and why is nothing lost? | a line of the mod | the lines from the mod's code, reasons by hand | `SqueezedTests` |
| `overridden.tsv` | Which methods of the game override one that the mod patches and never call it, and why is that right? | a method, with the classes whose patches do not run for it | from the game and the mod's patches, reasons by hand | PatchCheck (`Overridden.cs`); also for a line that is no longer needed |
| `told.tsv` | What puts a guest right again whose own copy went another way, and what does somebody who joins get? | a message | messages from the mod's code, answers by hand | PatchCheck (`Collecting.cs`) |
| `relic-counts.tsv` | Which relics change something of their own while they are worn, are not in `RelicMemory`, and why does no guest stay wrong? | a relic, or the class it is made from | relics from the game, answers by hand | PatchCheck (`Collecting.cs`) |
| `relic-clocks.tsv` | Which relics count time by themselves on every screen, and whose word holds as it is over? | a relic, or the class it is made from | relics from the game, answers by hand | PatchCheck (`RelicClocks.cs`) |
| `crossings.tsv` | Which crossings that belong to no other list are played, and which not? | things that meet | by hand | `CoverageReadmeTests` checks that a row names a scenario there is or what is open; a crossing that nobody listed is not found |
| `cues.tsv` | What does the game or mod show to tell a player something? | a thing a player sees | by hand | a unit test of `SuiteTests` and Catalog, for a row without proof. A cue that nobody wrote down is not found |
| `dice.tsv` | Which methods of the game roll dice, and why do the screens agree? | a method or type | from the game | Catalog (`Dice.cs`, `Makers.cs`) |
| `lasting.tsv` | What does a touch change in a cast for good? | cast and field | from the game | Catalog (`OwnChoices.cs`) |
| `late.tsv` | Which arcana strike long after they count as cast, or go by how they end, and what does a guest see when a blow ends its copy first? | a method | from the game | Catalog (`OwnChoices.cs`) |
| `left-out.tsv` | Which pairs of things does no test put together, and why? | a group of pairs, rule letter, reason | by hand | `CoverageReadmeTests` checks the form only: a pair that nobody listed is not found |
| `moves.tsv` | What moves a wizard by itself, and what does the mod do about corrections then? | a method | from the game | Catalog (`OwnChoices.cs`) |
| `nearest.tsv` | Where does the game pick whoever is near? | a method | from the game | Catalog (`OwnChoices.cs`) |
| `counts.tsv` | Every count of the mod: what names it on the other screen, and what if a word about it comes before the thing begins, or after the next one has? | a field that goes up or down by one | counts from the mod's code, answers by hand | PatchCheck (`Counting.cs`) |
| `keeps.tsv` | Where did a thing of the game stand as it began, does the game work from that later, and who sets it when the mod moves the thing? | a field of the game | fields from the game, answers by hand | PatchCheck (`Keeping.cs`) |
| `held.tsv` | Which lists of the mod hold things of the game, and what lets go of each while a level goes on? | `Class.field` | fields from the mod, answers by hand | PatchCheck (`Held.cs`) |
| `never-did.tsv` | Which patches never did anything in a whole round, and why is that right? | a patch method | by hand, from `tools/PatchMarks` | `tools/PatchMarks` lists it as idle |
| `helper-places.tsv` | Whatever hunts or strikes by itself for a while: can it begin or end elsewhere on a guest, and who says its place? | a kind of thing | kinds from the game, answers by hand | PatchCheck (`HelperPlaces.cs`) |
| `put-back.tsv` | Whatever looks for somebody by itself: does the spell sweep wait for it before it puts its targets back? | a kind of thing | kinds from the game, answers by hand | PatchCheck (`PutBack.cs`) |
| `silent-host.tsv` | Whatever a guest lets wait for the host's word: does it last on while nothing comes from the host, and if not, why? | a wait of `patience.tsv` | waits from the code, answers by hand | PatchCheck (`WhileSilent.cs`) |
| `throws.tsv` | Which methods of the game throw something that ThrowLanding does not tell the guests of, and why? | a method | reasons by hand; the methods from the game | PatchCheck (`Throwing.cs`): a method that throws with neither a line in `AttackDice.Table` nor a row, a row for nothing |
| `not-synced.tsv` | What is deliberately not synced, not used by the game, or in no suite? | kind, id, reason | by hand | Catalog (a thing neither tested nor here); `SuiteTests` for scenarios |
| `own-save.tsv` | Where does the game ask this computer's own save? | a method | from the game | Catalog (`OwnChoices.cs`) |
| `shared.tsv` | Relics that act on what the wizards share: which step has two pressers, which two carriers? | a relic | relics from the game, steps by hand | PatchCheck (`Shared.cs`); it also prints how many cells are still open |
| `shown-by.tsv` | Which check would fail without a part of the mod? | kind, id, scenario, proof | by hand | Catalog (`ShownBy.cs`); `SuiteTests` for a scenario or test that is not there |
| `set-apart.tsv` | What does a step of a test change on one screen only without a word in the recording, or on a guest too although it is the host's ("both:", meter and health), and why may it? | a method of a test | methods from the tests' code, reasons by hand | PatchCheck (`SetApart.cs`) |
| `skipped.tsv` | A prefix of the mod skips a method of the game: why is nothing missing? | method and prefix | patches from the mod's code, reasons by hand | PatchCheck (`Skipped.cs`) |
| `strikes.tsv` | What hurts without getting new attack data then, and does the recording have it? | a method, or a field with several attacks | from the game | Catalog (`OwnChoices.cs`, `Program.cs`) |
| `taken-along.tsv` | What does each way of taking a cast back leave alone, and who puts right what the game was told as a cast began that never was? | a way and what goes along; a listener | ways from the mod's code, listeners from the game, reasons by hand | PatchCheck (`TakenAlong.cs`) |
| `touch.tsv` | What does an attack do at a touch, besides damage? | a method | from the game | Catalog (`OwnChoices.cs`) |
| `met-other.tsv` | The screens disagree on whom an arcana met: does it go over to whom the host's met, and what becomes of a touch that only one screen had? | a method | arcana from `touch.tsv` and `ArcanaMeets`, whether it keeps in mind whom it met from the game, answers by hand | PatchCheck (`MetOther.cs`): one without a row, one that keeps whom it met and does not go over, an answer that the mod does not give |
| `gestures.tsv` | The game shows a sign over somebody (a laugh, a no, a question mark): what shows it on the other screens? | a method | methods from the game, answers by hand | PatchCheck (`Gestures.cs`) |
| `goes-out.tsv` | Effects that go on until somebody stops them: what ends each, so that none stays behind on one screen? | a class of the game or the mod | classes from the code, answers by hand | PatchCheck (`Staying.cs`) |
| `shown-by-casts.tsv` | What does a cast show that `RefusedLooks` does not hear of, and why need nobody take it back when the host refuses the cast? | a method of a look that arcana, shots or things of casts call | calls from the code, reasons by hand | PatchCheck (`ShownByCasts.cs`) |
| `goes-back.tsv` | What does the game change of a shot as it touches somebody, and is it given back when the host's never touched that one? | what the game writes or calls there, for each such shot | by hand; the changes from the game | PatchCheck (`GoingBack.cs`): a change without a row, a row without a change, or one said to be given back that is not |
| `turning.tsv` | Which methods of a shot give it another way without a hook of the recorder, and why are its two looks right all the same? | a method | by hand; the methods from the game | PatchCheck (`Turning.cs`): a method that is neither hooked nor here, or a row that turns nothing |
| `two-players.tsv` | Where does the game know only two players, and what becomes of wizards 3 and 4? | a method | from the game | Catalog (`TwoPlayers.cs`) |
| `walls.tsv` | Who shows a guest the spark, burst and sound of a shot at a wall? | a kind of shot | shots from the game, answers by hand | PatchCheck (`WallEnds.cs`) |
| `by-frame.tsv` | What moves or turns by a fixed share in each picture, and why does every screen end at the same? | a method of the game, or a Lerp of the mod | methods from the code, answers by hand | PatchCheck (`ByFrame.cs`) |
| `late-word.tsv` | The host says that an arcana met somebody, and a guest's copy has just ended without a touch: does what follows come there all the same? | a kind that the host names (`Catcher`) | kinds from the mod's code, answers by hand | `LateEndsTests`. "open" = a booked fault |
| `ends.tsv` | How does a guest see what a shot makes as its flight ends, if its own copy was over before? | a kind of shot | shots from the game, answers by hand | PatchCheck (`EndBursts.cs`) |
| `passes.tsv` | Where a body is switched off or a wizard's place is not compared because the host moves it: does its own walk, dash or lunge use that too? | a method of the mod | methods from the mod's code, answers by hand | PatchCheck (`Passing.cs`) |
| `solids.tsv` | What is solid and moves, and does a guest's wizard that goes with the host's (stunned, held, shoved, led back) pass through it? | a thing | things from the game's prefabs, answers by hand | PatchCheck (`Solids.cs`) |
| `leads-back.tsv` | A patch calls the game, and that leads back to the patched method: what ends it? | method and patch | patches and calls from the code, answers by hand | PatchCheck (`LeadsBack.cs`) |
| `gone.tsv` | The host names an enemy that has died here already: what does the handler do, and what does a player see? | a method of the mod | lookups from the code, answers by hand | PatchCheck (`GoneHere.cs`) |
| `status-sounds.tsv` | What is heard of a status (burn, slow, poison ...) as it begins, and as a further blow makes it longer? | a status that the host tells of | by hand, held against the code of the game | PatchCheck (`StatusSounds.cs`), and `StatusSoundsTests` holds the mod against it |
| `made.tsv` | Who ends what the mod itself makes in the game, and when, also if its wizard falls or leaves? | a method of the mod and what it makes | places from the code, answers by hand and held against the code of the game | PatchCheck (`Made.cs`) |
| `ageless.tsv` | A list of the mod knows things by a number and keeps no time: can an old entry be taken for a new thing with the same number? | a list | lists from the mod's code, answers by hand | PatchCheck (`Ageless.cs`) |
| `reused.tsv` | Who puts right what the mod changes on a thing that the game takes from a store and uses again? | a field, or a method of the mod and what it sets | settings from the code, answers by hand; a method that is named has to write it | PatchCheck (`Reused.cs`) |
| `cast-ends.tsv` | What of a cast goes with its wizard after a stun, after a death, after anything else? | a method of a wizard's state | methods and what they ask for from the game, answers by hand | PatchCheck (`InTheHand.cs`) |
| `word-times.tsv` | Which methods ask how late a word came, or for the round trip, before they take one of two ways, and why do the screens agree all the same? | a method of the mod | the methods from the mod's code, answers by hand | PatchCheck (`WhenItCame.cs`). "OPEN" = a booked fault |
| `waits.tsv` | Every wait of the mod: until when, and what if the word is late, twice or never? | a wait | waits from the mod's code, answers by hand | PatchCheck (`Waiting.cs`) |
| `waiting-blows.tsv` | What does the blow of a thing do while it waits for the host's word? | a method that makes something wait | methods from the mod's code, answers by hand | PatchCheck (`WaitingBlows.cs`) |
| `patience.tsv` | How long is each wait, what is seen meanwhile, and why so long? | a length or a method that reckons with the round trip | lengths from the mod's code, answers by hand | PatchCheck (`Patient.cs`) |
| `wall-checks.tsv` | Where does the game ask whether a place is free of walls or pits, and what makes the answer alike on every screen? | a method of the game | methods from the game's code, reasons by hand | PatchCheck (`WallChecks.cs`) |
| `own-ways.tsv` | Which attacks of the game's enemies work out by themselves which way their target lies, and who makes that the host's way on a guest? | a method of the game | methods from the game's code, answers by hand | PatchCheck (`OwnWays.cs`), also if the patch that a row names is not there |
| `wait-clocks.tsv` | By which clock does each of these waits count, and why does that do no harm in the slow motion of a death or a signature? If it is short and goes by the real time: what does a game that stands still for 0.25 s do to it? | a wait of `patience.tsv` | clocks and reasons by hand | PatchCheck (`WaitClocks.cs`), also if the class goes only by the other clock. A row marked `comes with PACKAGE: ` may be about a wait that is not in yet; before a version is frozen no row has the mark (the same in `patience.tsv`) |
| `short-times.tsv` | Which other short times (`...Sec`, at most 0.5 s) are in a class that has a wait, and why are they no wait, or does a standstill do no harm? | a constant of the mod | constants from the mod's code, reasons by hand | PatchCheck (`WaitClocks.cs`) |
| `reflected.tsv` | What of the mod still reads, writes or calls by reflection, and why does the source not simply name it? | a method of the mod and the parts that it uses, with a class (impossible directly, or possible but worse) | places from the finished mod, both builds; classes and reasons by hand | PatchCheck (`Reflected.cs`), also for a line without its place |
| `kinds.tsv` | Which classes of the game does a list of kinds in the mod leave out, though they have the same part? | a method of the mod and the classes, or "any" where the kinds have no class in common | lists and classes from the finished mod and the game, both builds; reasons by hand | PatchCheck (`Kinds.cs`), also for a line that is no longer needed |
| `refusals.tsv` | What does an arcana ask for before a cast, and what becomes of a press that is refused on its player's own screen only? | an `IsReady` of the game's arcana | answers by hand, what it reads from the game | PatchCheck (`Refusals.cs`), also if the mod patches such a method |
| `aspects.tsv` | For every kind of record of the recorder, is each side of it compared? | a kind of record | by hand | `AspectsTests` |
| `begun.tsv` | How does a guest learn, when the host's dies in an attack, whether anything had come of it? | an attack state outside the three classes that say so | states from the game, answers by hand | PatchCheck (`Begun.cs`) |
| `leaves-first.tsv` | What does a guest's copy do that left a state by itself before its sound, if the host's had made it? | a state that can leave before it sounds or shows something | states from the game, answers by hand | PatchCheck (`LeavesFirst.cs`) |
| `unheard.tsv` | How do guests learn of an enemy's state that sounds or shows something and is over before the next message? | a state outside the classes that are told once they ran (read from `EnemyStateSync.ToldOnceItRan`), or a sound with which one begins and that the comparison does not know | states and sounds from the game, answers by hand | PatchCheck (`Unheard.cs`) |
| `relics.txt` | Which relics has the game? | a relic | from the game | PatchCheck (`Relics.cs`); `RelicSweepTests` wants a moment for each |
| `relic-kinds.tsv` (comes with package RELICKINDS) | Which relic meets which kind of arcana, and where are the two played together? | a relic and a kind | pairs from the game, steps by hand | PatchCheck (`RelicKinds.cs`); `RelicKindsTests` lets the open ones only go down |

## Plans in code

| Plan | Question it answers | A row is | Filled by | Fails if a row is missing |
|---|---|---|---|---|
| `AutoTest/MomentTable.cs` | What comes in between a cast, and when? | a moment | by hand | `MomentTableTests` (groups, ranks, known faults) |
| `AutoTest/MomentPlan.cs` | What do the random wizards do? | a deed, from a seed | by chance from a seed | `MomentPlanTests` |
| `AutoTest/ArcanaMeetsProof.cs` | Every arcana that goes on differently once it has met somebody: is it the same on both screens? | an arcana | by hand | `StepPartsTests` for a row in no part; an arcana that nobody listed: `tools/Catalog`, `touch.tsv` |
| `AutoTest/RelicSweepPlan.cs` | Which relic is tried when, and what brings it about? | a relic | relics from the game, moments by hand | `RelicSweepTests` |
| `AutoTest/RoomSweepPlan.cs` | Which room is looked at in which part? | a room | from the game | `RoomSweepTests` |
| `AutoTest/InteractionPlan.cs` | Who tests each person, shop and sign? | an interaction | by hand | `InteractionTests`, Catalog |
| `AutoTest/MenuSweepPlan.cs` | Who can open each menu, and what does it do? | a menu class | by hand | `MenuSweepTests`, Catalog |
| `AutoTest/LayoutRules.cs` | What may cover what on a screen? | an allowed pair | by hand | `LayoutRulesTests` for the rules; anything not allowed is reported in every run |
| `AutoTest/SaveLedgerRules.cs` | What may a run change in a save? | a field of the save | by hand | every run fails for another change; `SaveLedgerTests` |
| `AttackDice.cs`, `SharedDice.cs` | What rolls the same on every screen? | a part of an attack, a prop | by hand | Catalog (`dice.tsv`) |
| `Network/MsgPolicy.cs` | Who may send which message? | a message type | by hand | `MsgPolicyTests` (full table) |
| `tools/SyncCompare/rules.default.json` | What is compared between the screens, and how closely? | a kind of record | by hand | `tools/SyncCompare/tests` and `AspectsTests` |

## The rule for leaving a pair out

A pair of things is tested if, in this order: **(a)** they can touch, one writes a value or raises an event that the other
reads (found by kind, not by name); **(b)** something goes over the line or rolls dice there, or each screen decides it alone;
**(c)** what a player would notice: wrong damage, lost gold, relic or progress, being stuck, always; a detail of look or
sound, one of each group; **(d)** how often it comes up in an ordinary run; **(e)** one of each group whose members run
through the same code; **(f)** the rest at random, from a seed that the result names.

## Lists that say nearly the same

None was joined: each pair below has its own check, which a joined list would lose.

- `waits.tsv` and `skipped.tsv`: the rows of kind `step` in `waits.tsv` name prefixes that `skipped.tsv` has too. One says
  until when the step is skipped, the other why nothing is lost. A change of such a prefix needs both rows looked at.
- `touch.tsv` and `lasting.tsv`: what a touch does, and the part of it that stays. Other keys (method; cast and field).
- `nearest.tsv` and `by-place.tsv`: the game's choices by nearness, and the mod's own.
- `relics.txt`, `shared.tsv`, `RelicSweepPlan.cs`: all relics, those that act on shared things, and what brings each about.
- `not-synced.tsv` and `left-out.tsv`: single things, and pairs of things.
