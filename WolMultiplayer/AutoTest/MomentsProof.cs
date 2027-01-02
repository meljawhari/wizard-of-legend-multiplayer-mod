#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Plays the table of MomentTable.cs, one cell after the other, about 4.5 s each. In a cell:
    //   everybody is whole, free and in its place, the caster wears the arcana, nothing of the cell before is left
    //   the caster presses it, and the host does the thing to it in the frame that the cell names (MomentHooks), or before it looks at the press
    //   the caster presses the next arcana, if the cell has one
    //   a second later every screen says what it has (MomentWatch), then the caster strokes once with its plain arcana, and they say it again
    //   MomentRule compares what the three screens said
    // A cell is played up to TriesEach times until its moment came. One that never came is listed as moment-not-reached and is never passed, and more than
    // one in ten of them fail the run. What a rule finds counts all the same: the rules hold at any moment.
    //   moments             all co-op cells in one go, started by hand
    //   moments-1 ... -4    a quarter each, for four lanes side by side
    //   moments-rooms       the cells that load another room, or cut the connection of the caster
    //   moments-versus      the short list for the arena; nobody dies there, that would end the round
    // Which arcana of its group a cell casts, and which one is next, comes from a seed (run-autotest.ps1 -Seed, by itself another one each time; 0 = the first of
    // each group). Every result names the arcana, and moments-seed the seed.
    // Single cells: run-autotest.ps1 -Cells "shot.strike.blow.*,leap-signature.*" -Seed <n> plays only those, RepeatEach times each.
    // With a round trip of 200 ms (-LatencyMs, latency= in the suite) the same cells come another way: what a guest does reaches the host a tenth of a second after its
    // own screen has gone on, and the host's word the others as much later. Only the waits and the frames of what the host has to hear of are longer then (LineMs).
    // The recording names the cell (kind "apart", key "moment"), and SyncCompare names it with each difference.
    //
    // Which cells find a known fault again when its repair is taken out (read from the code, not run):
    //   StunnedInput.SignatureEndsIt in PlayerStateSync.MeetInput: *-signature.press.blow.guest, the cast is taken back on its player's screen
    //   Outlasts in WizardHitSync.GuestReceive: the same cells, the cast is stopped on both guests
    //   OutlastedBlows.Refused: steps-signature.press.blow.then-refused.guest, the kept blow stuns the wizard on guests only
    //   PlayerStateSync.IceEnds: *.freeze.* only if the host's ice lasts longer than a guest's, which this scenario does not force; ground-aims
    //   (ice-until-the-hosts) does
    [Scenario("moments", 0)]
    [Scenario("moments-1", 1)]
    [Scenario("moments-2", 2)]
    [Scenario("moments-3", 3)]
    [Scenario("moments-4", 4)]
    [Scenario("moments-rooms", MomentTable.Rooms)]
    [Scenario("moments-versus", -1)]
    internal sealed class MomentsProof : SweepSession, IAutoTestScenario
    {
        protected override string OwnTries => "_why says for each cell what did not come about; it is tried again, and then fails";

        private const string RoomScene = "IceBossLevel", OtherRoom = "EarthBossLevel", VersusRoom = "PvP"; // the first as the spell sweep: wide and empty
        private const int BasicSlot = 0, DashSlot = 1, ArcanaSlot = 2, NextSlot = 3, PlainSlot = 4;
        private const int TriesEach = 3, RepeatEach = 10;
        private const float LimitSec = 4f, ArmLimitSec = 12f, QuietLimitSec = 2.5f, SettleSec = 1f, PlainSec = 0.5f;
        private const float AfterSec = 0.1f;     // the phase After: what was made is there
        private const float TapSec = 0.06f;
        private const float SignatureSec = 1f; // the longest leap lands before that
        private const float HoldLimitSec = 0.5f; // a press waits no longer than this: the guest forgets one without an answer after a second
        private const int HeldFrames = 4;        // so long after the caster's screen has begun the cast: the friend's copy has begun it as well
        private const float Apart = 4f, PreyAt = 1.4f;
        private const float CalmSec = 0.35f; // from a look to the next press: the recorder looks at signs every 0.25 s, and MomentRule lets off a number so near to a look
        private const float LookEverySec = 0.1f;
        private const float HelperLimitSec = 14f; // the minion stayed for 10.6 s and the dragon for 9.3 s
        private const string HasIt = "has it", Pressed = "pressed", HasNext = "has next", Done = "done";
        private const string Eraser = "UseChaosEraser", Weapons = "UseChaosWeapons";
        private const int MenuFrames = 5;
        private const float MenuSec = 0.7f, MenuAgainSec = 0.6f; // so long a menu stays open; before the button is tried again
        private const float ArriveSec = 30f, DropSeenSec = 20f, PoisonSec = 10f;
        private const float FollowSec = 0.3f;    // from the next press to its cast on every screen
        private const float LaterSec = 0.5f;     // the screens look a little apart: what only one has of a thing that goes on is looked at once more
        private const int ThingLooks = 6;        // after the plain cast: a shot of the moment that jumps from wall to wall ends by itself, a little later here than there

        private static readonly FieldInfo Queues = AccessTools.Field(typeof(NetManager), "_presses");
        private static readonly FieldInfo FlushedMs = AccessTools.Field(typeof(NetManager), "_flushedMs");
        private static readonly PropertyInfo NowMs = AccessTools.Property(typeof(NetManager), "NowMs");
        private static readonly MethodInfo Emit = AccessTools.Method(typeof(SyncRecorder), "Emit");
        private static MomentsProof? _running;

        // The guest who casts in this cell: either of the two (WhoDoes). The first one if the host casts.
        private static new int Guest => _running?._cell is MomentCell cell && cell.Caster != 0 ? cell.Caster : First;
        private static int Friend => First + Second - Guest;
        private const int First = 1, Second = 2;
        private string GuestSays() => GuestSays(Guest);

        private readonly int _part;
        private readonly List<MomentCell> _all;
        private readonly List<MomentCell> _cells;
        private readonly string _named;
        private readonly int _seed;
        private readonly bool _single;
        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Moments", true, 0);

        // Host.
        private readonly List<string> _missed = new List<string>(), _shielded = new List<string>();
        private int _played, _reachedCells, _foundIn;
        private Vector2 _middle;
        private Enemy? _prey;
        private string _mine = "";
        private MomentPrint? _print;
        private bool _go, _holds, _refuses, _refused, _early, _withItsCast, _wasShielded, _applied, _took; // took: it froze, the lance holds it, the menu is open
        private float _heldAt, _struckAt, _lastTime;
        private int _heldFrames, _beganFrame, _struckFrame, _offset;
        private bool _nextSeen;
        private BossRoomEventHandler? _room;

        // Every screen: the present cell.
        private MomentCell? _cell;
        private bool _warm, _ready, _asked, _seenCast, _did;
        private int _myBegan, _myStruck, _menuDown; // frames; of the caster as this screen shows it
        private float _myStruckAt, _menuAt, _pausedAt;
        private bool _closes;
        private float _armAt, _nextLook;
        private HashSet<int>? _empty;
        private Player? _watched;
        private string _cast = "", _nextCast = "";

        // The finger of the caster.
        private int _press = -1, _down = -1;
        private bool _pressAnyhow;
        private float _pressSec, _releaseAt;
        private byte _placings;

        public MomentsProof(IScenarioHost test, int part) : base(test, part < 0)
        {
            _running = this;
            _part = Math.Max(part, 0);
            var config = Plugin.AutoTestScenario.ConfigFile;
            _seed = config.Bind("AutoTest", "Seed", 0, "DEBUG BUILDS ONLY. Scenario moments: which arcana of each group. run-autotest.ps1 -Seed sets it.").Value;
            _all = MomentTable.Build(Versus, _seed);
            _named = config.Bind("AutoTest", "Cells", "",
                "DEBUG BUILDS ONLY. Scenario moments: only these cells, parted by commas, * for anything. run-autotest.ps1 -Cells sets it.").Value;
            _single = _named.Trim() != "";
            _cells = _single ? MomentTable.Named(_all, _named) : MomentTable.Part(_all, _part);
            foreach (var cell in _cells) test.Wants(cell.Name);
            GuestClaims.BelieveAll = true; // the guest gives itself arcana
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                    prefix: new HarmonyMethod(typeof(MomentsProof), nameof(HoldThePress)));
            InputCapture.SetScriptedProvider(Poll);
        }

        protected override bool MayLoseConnection => _cells.Any(c => c.Thing == MomentThing.Drop);
        protected override bool ComesBack => MayLoseConnection;

        public override Func<IEnumerable<string>> StepNames => () => _all.Select(cell => cell.Name);
        public override string WhyNotOften => $"it plays each cell {RepeatEach} times by itself";

        protected override string? CannotRun => Guests == 2 ? null : "this test needs exactly two guests";

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : RoomScene);
            yield return Settle();
            Test.Note("moments-seed", _seed.ToString());
            CheckArcana();
            if (_cells.Count == 0) Test.Fail("cells-found", $"no cell is called '{_named}'");
            for (int k = 0; k < _cells.Count; k++)
            {
                var cell = _cells[k];
                if (_single) for (int i = 1; i <= RepeatEach; i++) yield return Row(cell, 1, "-" + i);
                else yield return Row(cell, cell.NewFloor ? 1 : TriesEach, "");
            }
            MomentWatch.End();
        }

        // A new arcana, or one with another name, would never be drawn.
        private void CheckArcana()
        {
            var skills = Wizard(0).skillsDict;
            var game = skills.Values.Where(skill => skill.isBasic || SpellSweepProof.IsOffered(skill.skillID)).ToList();
            var wrong = game.Select(skill => skill.skillID).Except(MomentTable.Arcana).Select(id => id + " is in no group")
                .Concat(MomentTable.Arcana.Where(id => !skills.ContainsKey(id)).Select(id => id + " is not in the game"))
                .Concat(game.Where(skill => skill.hasSignatureVariant != MomentTable.Signatures.Contains(skill.skillID)).Select(skill => skill.skillID + " as a signature")).ToArray();
            if (wrong.Length == 0 && game.Count > 0) Test.Pass("every-arcana-has-a-group", $"{game.Count} arcana");
            else Test.Fail("every-arcana-has-a-group", string.Join(", ", wrong));
        }

        // In a new room or a new round: everybody has come and can move, and where the cells are played.
        private IEnumerator Settle()
        {
            if (Versus) yield return Bell();
            yield return Until("wizards-free", ArriveSec, () => Party().All(slot => Wizard(slot) != null && IsFree(Wizard(slot))) && (Versus || _room != null));
            _middle = Versus ? SpellSweepProof.OpenPlace(((Vector2)Wizard(0).transform.position + (Vector2)Wizard(Guest).transform.position) / 2f)
                : SpellSweepProof.OpenPlace((Vector2)_room!.transform.Find("BossSpawnPosition").position);
        }

        // After a new room, a new round or a new connection nothing of before can be compared any more: what each screen has now is the beginning, and all of them
        // have to show the same.
        private IEnumerator Anew(MomentCell cell)
        {
            if (cell.Thing == MomentThing.Drop)
            {
                yield return Until("connection-gone", DropSeenSec, () => !NetManager.IsSlotConnected(Guest));
                yield return Until("came-back", ComeBackLimitSec, () => NetManager.IsSlotConnected(Guest) && Party().Count == 3 && EveryGuest(g => g.CameBack || g.Slot != Guest) && EverybodyIn(SceneManager.GetActiveScene().name));
                Test.Note("sync-from", NetManager.LocalClockMs.ToString()); // read by scripts/compare-run.ps1
            }
            else if (Versus) yield return Until("round-over", ArriveSec, () => !Arena.RoundRunning);
            else yield return Until("other-room", LoadTimeoutSec, () => EverybodyIn(_loads));
            yield return Settle();
            yield return Wait(SettleSec);
            yield return CheckSync();
            Order("anew", cell.Name);
            yield return Until("everybody-anew", ArriveSec, () => All("anew"));
        }

        private string _loads = "";

        private void LoadOther()
        {
            if (Versus)
            {
                foreach (int slot in Party().Where(slot => slot != _cell!.Caster))
                {
                    Wizard(slot).health.CurrentHealthValue = 0;
                    Wizard(slot).fsm.ChangeState("Dead");
                }
                return;
            }
            _loads = SceneManager.GetActiveScene().name == RoomScene ? OtherRoom : RoomScene;
            GameController.LoadLevel(_loads); // once: it queues the level
        }

        // One way, to the guest who is furthest away. On this computer it is next to nothing, with -LatencyMs half of that.
        private static int LineMs => Math.Max(NetManager.LastRttMs, 0) / 2;

        private static bool AnyMenu => Enumerable.Range(0, 3).Any(PauseSync.IsMenuOpen);

        private IEnumerator Row(MomentCell cell, int tries, string number)
        {
            _played++;
            string name = "moment-" + cell.Name + number;
            bool reached = false, shielded = false;
            var found = new List<string>();
            for (int i = 0; i < tries && !reached && found.Count == 0; i++)
            {
                yield return Attempt(cell, found);
                reached = _why == "";
                shielded = _wasShielded;
                if (!reached) Test.Note("moment-again", $"{cell.Name}: {_why}");
            }
            if (reached) _reachedCells++;
            else (shielded ? _shielded : _missed).Add($"{cell.Name} ({cell.Arcana}: {_why})");
            string cast = $"{cell.Arcana}{(cell.Then == MomentThen.Nothing ? "" : ", then " + cell.Next)}: ";
            string moment = cast + (reached ? _early ? "before it came out" : $"{_offset} frames after {cell.Phase.ToString().ToLowerInvariant()}{(cell.Offset < 0 ? ", it comes out as its cast begins" : "")}" : "moment not reached: " + _why);
            if (found.Count > 0)
            {
                _foundIn++;
                Test.Fail(name, $"{moment}; {string.Join("; ", found.ToArray())}");
            }
            else if (reached) Test.Pass(name, moment);
            else if (cell.Named != "" && !shielded) Test.Fail(name, moment); // no draw to blame: it has to come each time
            else Test.Note("moment-not-reached", $"{cell.Name}: {cast}{_why}");
        }

        private float _shotsAt;

        private bool NoShots()
        {
            if (Time.unscaledTime < _shotsAt) return false;
            _shotsAt = Time.unscaledTime + LookEverySec;
            return SceneThings.All<Projectile>().All(ShotTakeBack.IsEnding);
        }

        // In versus these strike the other wizards by themselves, long after their cast. Minion and dragon of a moment did so during the plain cast: "stunned though
        // nobody struck" (moments-versus 2026-12-28_23-31-32, 53.1 and 112.3 s). A shark too, which freezes (2026-12-29_01-33-56, shot.strike.scratch.guest).
        private bool NoHelpers()
        {
            if (!NoShots()) return false;
            // And whatever else goes on by itself once it is made. Lists of kinds were always one short: a Thunder Anchor struck for 4 s and a Shock Lace for 2.5 s
            // (2026-12-29_03-08-54, 31 and 96 s), Churning Earth (11-52-35, 107.8 s), and the caltrops of an Exploding Boulder (12-53-17, 59 s). So all must be gone
            // that Arm wants to be gone, and no poison or burn may be left: the caltrops' struck a wizard every 1.5 s, in this plain cast and in that of the next cell.
            return !Party().Any(slot => Wizard(slot).dotManager is DoTManager dots && dots.ActiveDotCount > 0)
                && !MomentWatch.InScene().Any(one => !(one is Player) && !(one is Knight) && !(_empty != null && _empty.Contains(one.gameObject.GetInstanceID())));
        }

        private string _why = ""; // what the last attempt missed, "" = nothing

        private IEnumerator Attempt(MomentCell cell, List<string> found)
        {
            if (Versus && cell.NewFloor && Arena.Wins().Any(wins => wins > 0))
            {
                // The caster alone is left standing there, and with its second win the match would be over: a new one, begun as players do.
                yield return Load(VersusRoom);
                yield return Load(Arena.Scene);
                yield return Settle();
            }
            if (Versus && !Arena.RoundRunning) yield return Bell();
            yield return Raise();
            // Helpers of the cell before would strike on.
            if (!Versus)
                foreach (var helper in SceneThings.All<Entity>().Where(WizardHelpers.IsOne))
                    if (!WizardHelpers.End(helper) && helper is Enemy) helper.health.TakeDamage(new AttackInfo { skillID = "Moments", damage = 99999 });
            Put(cell);
            GiveRelic(cell);
            _go = _holds = _refuses = _refused = _early = _withItsCast = _wasShielded = _applied = _took = _nextSeen = false;
            _heldAt = _struckAt = _lastTime = 0f;
            _heldFrames = _offset = 0;
            _beganFrame = _struckFrame = -1;
            _mine = "";
            Order("arm", cell.Name);
            yield return Within(ArmLimitSec, () => { Wizard(cell.Caster).OverdriveProgress = cell.FullMeter ? 100f : 0f; return All("ready"); });
            bool ready = All("ready");
            string readiness = $"not ready: host '{_mine}', guest 1 '{GuestSays(First)}', guest 2 '{GuestSays(Second)}'";
            yield return Wait(CalmSec);

            _mine = "";
            _holds = cell.Phase == MomentPhase.Press;
            _heldAt = 0f;
            if (_holds) SyncRecorder.PressHeld(Guest, true);
            _go = ready;
            if (ready)
            {
                Order("go", cell.Name, Say.Placed[cell.Caster].ToString());
                yield return Within(LimitSec, () => _applied && _took && (cell.Then == MomentThen.Nothing || _nextSeen) || _wasShielded);
                if (cell.Then != MomentThen.Nothing) yield return Wait(FollowSec + LineMs / 1000f);
                if (cell.Then == MomentThen.Other && !cell.AtOnce && _nextSeen && !(cell.Caster == 0 ? _nextEntered : GuestSays() == HasNext))
                    found.Add("the next press, with the wizard free, cast nothing on its own screen");
                // What the press began may still run; a leap takes more than a second.
                if (cell.NewFloor && _applied) yield return Anew(cell);
                else yield return Within(LimitSec, () => !AnyMenu && Party().All(slot => IsFree(Wizard(slot)) || Wizard(slot).IsDead));
                // Shots strike the other wizards here. Those of Water Bounce come back from the walls for seconds, and would stun them during the plain cast.
                if (Versus && !cell.NewFloor)
                {
                    yield return Within(LimitSec, NoShots);
                    yield return Within(LimitSec, () => Party().All(slot => IsFree(Wizard(slot)) || Wizard(slot).IsDead));
                }
                if (cell.Thing == MomentThing.Poison) yield return Within(PoisonSec, () => Wizard(cell.Caster).dotManager.ActiveDotCount == 0);
            }
            if (_holds || _refuses) SyncRecorder.PressHeld(Guest, false);
            _go = _holds = _refuses = false;
            _why = !ready ? readiness : _wasShielded ? "the game lets nothing touch the wizard at that moment"
                : !_applied ? _beganFrame < 0 && cell.Phase != MomentPhase.Press ? "the host cast nothing" : "nothing came in between"
                : !_took ? cell.Thing == MomentThing.Grab ? "the lance held nobody" : $"no sign of the {cell.Thing.ToString().ToLowerInvariant()}"
                : !MomentTable.Reached(cell, _offset, _early, LineMs, _withItsCast) ? _early ? "the arcana had not come out yet" : $"it came {_offset} frames after the phase"
                : cell.Then != MomentThen.Nothing && !_nextSeen ? "nobody pressed again" : cell.Then == MomentThen.Refused && !_refused ? "the host did not refuse the next cast" : "";
            if (!ready) yield break;

            yield return Wait(SettleSec + 2 * LineMs / 1000f);
            var end = Wizard(cell.Caster).IsDead ? MomentEnd.Dead : Wizard(cell.Caster).fsm.currentStateName == "Frozen" ? MomentEnd.Frozen : MomentEnd.Free;
            // A meteor comes down after its caster is free again, and strikes the others here.
            // A guest's screen can be a few ms behind with that: it looked 3 ms before its copy was free (moments-versus 2026-12-28_14-11-46).
            if (Versus && !cell.NewFloor && !OthersAreFree(cell))
            {
                yield return Within(LimitSec, () => OthersAreFree(cell));
                yield return Wait(CalmSec + 2 * LineMs / 1000f);
            }
            // In co-op the last blows of a Chaos Cluster fell between the looks of the screens: 5 of 12 were "on guest 1 only", with the meter that they fill (2026-12-30_20-57-11, steps.strike.heal.host).
            if (!Versus) yield return Within(LimitSec, () => MomentWatch.SinceTheLastBlow >= CalmSec + 2 * LineMs / 1000f);
            if (!cell.NewFloor || !_applied) yield return Look("look", cell, end, "", found);
            if (Versus && !cell.NewFloor && !NoHelpers())
            {
                yield return Within(HelperLimitSec, NoHelpers);
                yield return Within(LimitSec, () => Party().All(slot => IsFree(Wizard(slot)) || Wizard(slot).IsDead));
                yield return Wait(CalmSec + 2 * LineMs / 1000f);
                yield return Ask("look-calm", cell, MomentEnd.Free, "", new List<string>()); // the blows until now are not the plain cast's: each print counts from the last
            }
            yield return Raise();
            yield return Within(LimitSec, () => Party().All(slot => IsFree(Wizard(slot))));
            // The stroke has to hit. A Void Shift goes off two seconds after its cast and carries off whom it holds: the dummy had been put back 0.07 s before that, and the stroke
            // went into the air (2026-12-31_23-54-18, shot.strike.menu.host).
            for (int time = 0; time < 3; time++)
            {
                if (ShiftIsOpen())
                {
                    yield return Within(LimitSec, () => !ShiftIsOpen());
                    yield return Wait(CalmSec); // whom it carries off is there by then, and its pillar strikes
                }
                if (!Versus) yield return Within(LimitSec, () => MomentWatch.SinceTheLastBlow >= CalmSec);
                Put(cell);
                yield return Wait(CalmSec);
                if (Versus || !ShiftIsOpen() && Vector2.Distance(_prey!.transform.position, _middle + PreyAt * Vector2.up) < CarriedOff) break;
            }
            Order("plain", cell.Name, Say.Placed[cell.Caster].ToString());
            yield return Within(LimitSec, () => _seenCast && IsFree(Wizard(cell.Caster)));
            yield return Wait(PlainSec);
            yield return Look("look-again", cell, MomentEnd.Free, MomentTable.Plain, found);
        }

        private const float CarriedOff = 1.5f; // the dummy walks a little
        private static readonly AccessTools.FieldRef<VoidShift, bool> HasGoneOff = AccessTools.FieldRefAccess<VoidShift, bool>("detonateQueued");

        private static bool ShiftIsOpen() => SceneThings.All<VoidShift>().Any(shift => shift != null && shift.gameObject.activeInHierarchy && !HasGoneOff(shift));

        private bool OthersAreFree(MomentCell cell) => Party().All(slot => slot == cell.Caster || IsFree(Wizard(slot)) || Wizard(slot).IsDead);

        private IEnumerator Look(string stage, MomentCell cell, MomentEnd end, string plain, List<string> found)
        {
            var wrong = new List<string>();
            yield return Ask(stage, cell, end, plain, wrong);
            var had = wrong.Where(MomentRule.HadOnBoth).Select(About).ToList();
            // A thing that goes on by itself (a ward's shots, a burn that ends) can be there on one screen and not on the other as they look.
            // Later on only of things: a wrong number would run out meanwhile. After a long standstill what stands there strikes a second and more apart on the
            // screens, and what a minion's blow leaves is seen for a second. And while a storm strikes twelve times a second, each look sees another number of blows.
            for (int look = 1; wrong.Count > 0 && wrong.All(MayBeTheTime) && (look == 1 || look <= ThingLooks && wrong.All(one => IsOfAThing(one) && (plain != "" || MomentTable.IsLongStall(cell) || _stood || MomentRule.IsOnlyItsPlayers(one, cell.Caster) || cell.Offset < 0 && MomentRule.IsOnlyTheGuests(one) || MomentRule.IsOneBlow(one) || had.Contains(About(one))))); look++)
            {
                yield return Wait(LaterSec * (look == 1 ? 1f : 1.4f)); // or what comes each second is met at the same edge again and again
                var later = new List<string>();
                // Under a name of its own each time: every screen looks once for each order, and the second was the same as the first.
                yield return Ask(stage + "-later" + (look == 1 ? "" : look.ToString()), cell, end, "", later);
                // Icicles of a blizzard: 1 and 0 at the first look, 2 and 1 at the second (2026-12-29_01-33-56, steps.strike.scratch.host).
                had.AddRange(later.Where(one => MomentRule.HadOnBoth(one) || wrong.Any(before => MomentRule.ChangedSides(before, one))).Select(About));
                wrong = later.Where(one => !MayBeTheTime(one) || wrong.Any(before => About(before) == About(one))).ToList();
                // After a standstill of the whole computer a number was wrong, and kept the pillars beside it from being looked at again: they only went out 0.2 to 0.3 s later there
                // (2026-12-31_23-30-56, steps-signature.strike.stallfriend.guest). The number stays found; the things are looked at once more.
                if (!_stood || !wrong.Any(IsOfAThing) || wrong.All(IsOfAThing) || !wrong.All(MayBeTheTime)) continue;
                foreach (string number in wrong.Where(one => !IsOfAThing(one))) found.Add((plain == "" ? "" : "after the plain cast: ") + number);
                wrong.RemoveAll(one => !IsOfAThing(one));
            }
            foreach (string one in wrong) found.Add((plain == "" ? "" : "after the plain cast: ") + one);
        }

        // Not what is said once only.
        private static bool MayBeTheTime(string problem) => problem.StartsWith("R2 ", StringComparison.Ordinal)
            && !problem.StartsWith("R2 made after the word", StringComparison.Ordinal) && !problem.StartsWith("R2 exception", StringComparison.Ordinal);

        private static bool IsOfAThing(string problem) => problem.StartsWith(MomentRule.Thing, StringComparison.Ordinal);

        private static string About(string problem) => problem.Split(':')[0];

        private bool _stood; // a game stood still by itself during this cell

        // Every screen takes its print once, when it first sees this order.
        private IEnumerator Ask(string stage, MomentCell cell, MomentEnd end, string plain, List<string> wrong)
        {
            _print = null;
            Order(stage, cell.Name);
            yield return Within(LimitSec, () => _print != null && GuestSays(First) != "" && GuestSays(Second) != "");
            string[] says = { _print?.Write() ?? "", GuestSays(First), GuestSays(Second) };
            var prints = says.Select(one => one == "" ? null : MomentPrint.Read(one)).ToArray();
            _stood = MomentRule.StoodStill(prints);
            wrong.AddRange(MomentRule.Judge(prints, cell.Caster, end, plain));
            // The rule counts blows on enemies, and there is none in the arena.
            if (Versus) wrong.RemoveAll(one => one == $"R4 {plain} struck 0 times on the host");
            if (wrong.Count > 0)
                Plugin.Log.LogWarning($"[AUTOTEST] moment {cell.Name}, {stage}, ends {end}. Host: {says[0]}. Guest 1: {says[1]}. Guest 2: {says[2]}");
        }

        private bool All(string word) => _mine == word && GuestSays(First) == word && GuestSays(Second) == word;

        private IEnumerator Raise()
        {
            bool any = Party().Any(slot => Wizard(slot).IsDead);
            foreach (int slot in Party()) MomentHooks.BringBack(slot);
            if (Versus && any)
            {
                yield return Bell();
                yield break;
            }
            yield return Within(LimitSec, () => Party().All(MomentHooks.IsBack));
            if (!any) yield break;
            Order("stand");
            yield return Within(LimitSec, () => All("stand"));
        }

        private void Put(MomentCell cell)
        {
            var places = new[] { _middle, _middle + Apart * Vector2.left, _middle + Apart * Vector2.right };
            if (cell.Thing == MomentThing.Both) places[1] = _middle + PreyAt * Vector2.up + PreyAt * Vector2.left; // beside the enemy
            for (int slot = 0; slot < 3; slot++)
            {
                Vector2 at = places[slot == cell.Caster ? 0 : slot == cell.Other ? 1 : 2];
                at = HostPlaces.PutQuietly(Wizard(slot), at);
                Wizard(slot).lastCheckpoint = at;
                Say.PlacedAt[slot] = at;
                Say.Placed[slot]++;
            }
            if (Versus) return;
            Vector2 before = _middle + PreyAt * Vector2.up;
            if (_prey == null || _prey.fsm.currentStateName == "Dead")
                _prey = Enemy.Spawn("Knight", before, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(_prey);
            var body = _prey.GetComponent<Rigidbody2D>();
            body.position = before;
            body.velocity = Vector2.zero;
            body.constraints = RigidbodyConstraints2D.FreezeAll; // it would walk after the wizard and push it, on the guests' screens a little later
            _prey.transform.position = new Vector3(before.x, before.y, _prey.transform.position.z);
            if (EnemyStateSync.IdOf(_prey.fsm) is EnemyNetId known) SyncRecorder.EnemyPut(known.Id);
            _prey.health.CurrentHealthValue = (int)_prey.health.healthStat.ModifiedValue;
        }

        // The guests hear of it from the host's list of relics.
        private void GiveRelic(MomentCell cell)
        {
            foreach (string relic in _all.Select(c => c.Relic).Where(r => r != "").Distinct())
                foreach (int slot in Party())
                {
                    var carried = Wizard(slot).inventory;
                    bool wanted = slot == cell.Caster && relic == cell.Relic;
                    if (carried.ContainsItem(relic) == wanted) continue;
                    if (wanted) carried.AddItem(relic, false, true);
                    else carried.RemoveItem(relic, false, false);
                }
        }

        internal static void ForgetInput()
        {
            foreach (var input in NetManager.RemoteInputs)
            {
                input.PressedButtons.Clear();
                input.ReleasedButtons.Clear();
            }
            FlushedMs.SetValue(null, (int)NowMs.GetValue(null, null)); // else it would think it had stood still
        }

        // Before the host looks at the guest's press: as refused-sweep and stun-edge do.
        private static bool HoldThePress()
        {
            var test = _running;
            if (test == null || test._cell == null || !(test._holds || test._refuses) || Wizard(Guest) == null) return true;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            if (presses.Count == 0)
            {
                if (test._refuses) return true; // the game goes on: the signature's button has still to come up
                ForgetInput(); // the network's thread could add the press between this look and the game's own
                return false;
            }
            if (presses.NextCast < 0 && !presses.NextPresses) return true;
            if (test._heldAt == 0f) test._heldAt = Time.unscaledTime;
            bool has = test.GuestSays() == (test._refuses ? HasNext : HasIt);
            if (has) test._heldFrames++;
            if (test._heldFrames < HeldFrames && Time.unscaledTime - test._heldAt < HoldLimitSec) return false;
            if (test._refuses)
            {
                presses.AllAreOld();
                test._refused = test._nextSeen = true;
                test._refuses = false;
            }
            else
            {
                test._holds = false;
                test._applied = MomentHooks.Apply(test._cell.Thing, Guest);
                test._wasShielded = !test._applied;
            }
            SyncRecorder.PressHeld(Guest, false);
            return true;
        }

        // A dash does all it does as it begins, and never says that it is executed.
        private static bool IsOut(Player.SkillState arcana) => arcana.skillExecuted || arcana is Player.BaseDashState;

        // Host, every frame after the wizards' own updates.
        private void Watch(Player caster)
        {
            var cell = _cell!;
            if (!_go) return;
            if (_applied && !_took)
            {
                _took = cell.Thing == MomentThing.Freeze ? caster.fsm.currentStateName == "Frozen" : cell.Thing == MomentThing.Grab ? GrabSync.IsHeld(cell.Caster)
                    : cell.Thing == MomentThing.Poison ? caster.dotManager.ActiveDotCount > 0 : cell.Thing != MomentThing.Pause || PauseSync.WorldPaused;
                if (_took && cell.Thing == MomentThing.Grab && _struckFrame >= 0) _offset = Time.frameCount - _struckFrame;
            }
            // From here on, not only when the caster is free here too: its own screen can be a little ahead, and the press would come through.
            if (cell.Then == MomentThen.Refused && _applied && !_refuses && !_refused && _seenCast)
            {
                _heldAt = 0f;
                _heldFrames = 0;
                _refuses = true;
                SyncRecorder.PressHeld(Guest, true);
            }
            if (_applied || _wasShielded || cell.Phase == MomentPhase.Press) return;
            var arcana = caster.skillsDict[cell.Arcana];
            bool casts = ReferenceEquals(caster.fsm.currentState, arcana);
            if (casts && _beganFrame < 0) _beganFrame = Time.frameCount;
            if (_beganFrame < 0) return;
            bool out_ = casts && IsOut(arcana);
            if (out_ && _struckFrame < 0)
            {
                _struckFrame = Time.frameCount;
                _withItsCast = _struckFrame == _beganFrame;
                _struckAt = Time.unscaledTime;
            }
            float at = casts ? caster.anim.GetAnimTime() : 0f, step = Mathf.Max(at - _lastTime, 0f);
            _lastTime = at;
            bool now;
            if (cell.Phase == MomentPhase.Begin) now = Time.frameCount >= _beganFrame + cell.Offset;
            else if (cell.Phase == MomentPhase.After) now = _struckFrame >= 0 && Time.unscaledTime - _struckAt >= AfterSec;
            else if (cell.Offset < 0) now = _struckFrame >= 0 || casts && step > 0f && at + step * -cell.Offset >= arcana.animExecTime; // one frame more and it comes out
            else now = _struckFrame >= 0 && Time.frameCount >= _struckFrame + cell.Offset;
            if (!now) return;
            _early = cell.Phase == MomentPhase.Strike && _struckFrame < 0;
            // After: by the clock, so that it is as long at any frame rate; the frames say how late it was looked at.
            _offset = Time.frameCount - (cell.Phase == MomentPhase.Begin ? _beganFrame : _struckFrame);
            if (cell.Phase == MomentPhase.After || _early) _offset = 0;
            switch (cell.Thing)
            {
                case MomentThing.Nothing: _applied = true; break;
                case MomentThing.StallHost:
                    LaneLink.Nap(MomentTable.StallOf(cell));
                    _applied = true;
                    break;
                case MomentThing.Room:
                    LoadOther();
                    _applied = true;
                    break;
                case MomentThing.Drop: _applied = true; break; // it cannot say so any more: Anew waits until it is gone
                case MomentThing.Both: _applied = Wizard(OtherOf(cell)).fsm.currentState is Player.SkillState; break;
                case MomentThing.Swap:
                case MomentThing.Release:
                case MomentThing.Menu:
                case MomentThing.Pause:
                case MomentThing.StallOwn:
                case MomentThing.StallFriend:
                    _applied = cell.Thing != MomentThing.StallFriend && cell.Caster == 0 ? _did : GuestSays(cell.Thing == MomentThing.StallFriend ? Friend : Guest) == Done;
                    break;
                case MomentThing.Relic: _applied = caster.inventory.RemoveItem(cell.Relic, false, false); break;
                default:
                    _applied = MomentHooks.Apply(cell.Thing, cell.Caster);
                    _wasShielded = !_applied;
                    break;
            }
        }

        // -- Every screen ------------------------------------------------------------------------

        public new void Tick(float now)
        {
            MomentWatch.Frame(Time.unscaledDeltaTime);
            // Nobody walks through the door here, and the boss must not come.
            if (!Versus && _room == null && IsRoom(SceneManager.GetActiveScene().name)) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private static bool IsRoom(string scene) => scene == RoomScene || scene == OtherRoom;

        // The one that strikes the same enemy as the caster.
        private static int OtherOf(MomentCell cell) => cell.Other;

        private void Reply(string[] order, string what)
        {
            if (Test.IsHostRole) _mine = what;
            else Answer(order, what);
        }

        // The host's stands fast (Put). A copy that did not was thrown at the wizard by its own tornado, and pushed it 2.3 units away
        // (moments-1 2026-12-28_13-24-09, 216.3 s; ten times in four runs).
        private static void HoldKnights()
        {
            foreach (var enemy in EnemyStateSync.SnapshotIds().Values)
                if (enemy is Knight && enemy.rigidbody2D != null && enemy.rigidbody2D.constraints != RigidbodyConstraints2D.FreezeAll)
                    enemy.rigidbody2D.constraints = RigidbodyConstraints2D.FreezeAll;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(First) == null || Wizard(Second) == null) return;
            if (!_warm)
            {
                _warm = true;
                MomentWatch.Begin("none"); // its first call takes a long frame, better before the first cell
            }
            if (!Versus) KeepKnightsAlive(_survive, _cell == null || _cell.Arcana != Eraser); // what the eraser holds has to die, or it is held for good
            if (!Versus && !Test.IsHostRole) HoldKnights();
            if (order[1] == "stand")
            {
                if (Enumerable.Range(0, 3).All(slot => IsFree(Wizard(slot)))) Reply(order, "stand");
                return;
            }
            if (isNew)
            {
                _cell = _all.First(c => c.Name == order[2], "the step " + order[2]);
                _press = -1;
                _presser = _cell.Caster;
                _asked = _seenCast = false;
            }
            var cell = _cell!;
            var caster = Wizard(cell.Caster);
            if (_watched != caster)
            {
                if (_watched != null) _watched.skillEnterEventHandlers -= Entered;
                _watched = caster;
                caster.skillEnterEventHandlers += Entered;
            }
            bool mine = InputCapture.LocalSlot == cell.Caster;
            if (_scene != SceneManager.GetActiveScene().name)
            {
                _scene = SceneManager.GetActiveScene().name;
                _empty = null; // another floor has other things
            }
            if (order[1] != "go" && PauseSync.IsMenuOpen(InputCapture.LocalSlot)) TapMenu(now); // one that stayed open would stop all cells after it
            if (order[1].StartsWith("look", StringComparison.Ordinal))
            {
                if (!isNew) return;
                var print = MomentWatch.Take();
                if (Test.IsHostRole) _print = print;
                else Answer(order, print.Write());
                return;
            }
            switch (order[1])
            {
                case "arm":
                    if (isNew)
                    {
                        _ready = _did = false;
                        _myBegan = _myStruck = -1;
                        _menuAt = _pausedAt = 0f;
                        _closes = false;
                        _armAt = now;
                        _nextLook = 0f;
                    }
                    Arm(order, cell, caster, now);
                    break;
                case "go":
                    if (isNew)
                    {
                        _cast = cell.Arcana;
                        _nextCast = cell.Then == MomentThen.Nothing ? "" : cell.Next;
                        _nextEntered = _untilCast = false;
                        _placings = byte.Parse(order[3]);
                        if (mine) Press(SlotOf(caster, cell.Arcana), cell.HoldSec, false);
                    }
                    if (isNew && cell.Thing == MomentThing.Both && InputCapture.LocalSlot == OtherOf(cell))
                    {
                        _presser = OtherOf(cell);
                        Press(BasicSlot, TapSec, true);
                    }
                    if (mine) Go(order, cell, now);
                    if (InputCapture.LocalSlot == (cell.Thing == MomentThing.StallFriend ? Friend : cell.Caster) && cell.OnItsOwnScreen) DoHere(order, cell, caster, now);
                    if (cell.Thing == MomentThing.Menu || cell.Thing == MomentThing.Pause) Menus(cell, now);
                    if (Test.IsHostRole)
                    {
                        Watch(caster);
                        if (cell.Then != MomentThen.Refused) _nextSeen |= mine ? _asked : GuestSays() == Pressed || GuestSays() == HasNext;
                    }
                    break;
                case "anew":
                    if (isNew)
                    {
                        _ready = false;
                        _empty = null; // a screen that came back has the same room, but other things
                    }
                    if (_ready || !Enumerable.Range(0, 3).All(slot => IsFree(Wizard(slot)))) break;
                    _ready = true;
                    MomentWatch.Begin(cell.Name + " anew");
                    Reply(order, "anew");
                    break;
                case "plain":
                    if (!isNew) break;
                    _cast = MomentTable.Plain;
                    _nextCast = "";
                    _placings = byte.Parse(order[3]);
                    if (mine) Press(SlotOf(Own, MomentTable.Plain), TapSec, false);
                    break;
            }
        }

        private bool _nextEntered;
        private bool _untilCast; // the button of the next one is held until that has begun

        private void Entered(Player.SkillState skill)
        {
            if (_seenCast && skill.skillID == _nextCast) _nextEntered = true;
            if (skill.skillID == _cast) _seenCast = true;
        }

        // The caster's own screen, after its press.
        private void Go(string[] order, MomentCell cell, float now)
        {
            if (!_seenCast) return;
            string state = Own.fsm.currentStateName;
            var arcana = Own.skillsDict[cell.Arcana];
            bool casts = ReferenceEquals(Own.fsm.currentState, arcana);
            if (_nextEntered) Reply(order, HasNext);
            else if (cell.OnItsOwnScreen && cell.Thing != MomentThing.StallFriend) { } // DoHere answers
            else Reply(order, _asked ? Pressed : HasIt);
            if (_asked || cell.Then == MomentThen.Nothing) return;
            bool turn = cell.Thing == MomentThing.Nothing ? casts && IsOut(arcana)
                : cell.AtOnce ? !casts && !IsFree(Own) : IsFree(Own) && !casts;
            if (!turn) return;
            _asked = true;
            // The game begins no signature in the air. So the button stays down until it has begun, as a player holds it.
            _untilCast = cell.Then == MomentThen.Signature && !cell.AtOnce; // those are taps in ice or in a stun
            Press(SlotOf(Own, cell.Next), _untilCast ? SignatureSec : TapSec, true);
        }

        private string _scene = "";
        private int _presser;

        // On the caster's screen, or a friend's: the thing at its phase, by what this screen shows.
        private void DoHere(string[] order, MomentCell cell, Player caster, float now)
        {
            if (_did)
            {
                Reply(order, Done);
                return;
            }
            var arcana = caster.skillsDict[cell.Arcana];
            bool casts = ReferenceEquals(caster.fsm.currentState, arcana);
            if (casts && _myBegan < 0) _myBegan = Time.frameCount;
            if (casts && IsOut(arcana) && _myStruck < 0)
            {
                _myStruck = Time.frameCount;
                _myStruckAt = now;
            }
            bool due = cell.Phase == MomentPhase.Begin ? _myBegan >= 0 && Time.frameCount >= _myBegan + cell.Offset
                : cell.Phase == MomentPhase.After ? _myStruck >= 0 && now - _myStruckAt >= AfterSec : _myStruck >= 0 && Time.frameCount >= _myStruck + cell.Offset;
            if (!due) return;
            _did = true;
            switch (cell.Thing)
            {
                case MomentThing.Swap: Equip(cell, true); break;
                case MomentThing.Release: _releaseAt = now; break;
                case MomentThing.StallOwn:
                case MomentThing.StallFriend: LaneLink.Nap(MomentTable.StallOf(cell)); break;
                case MomentThing.Drop:
                    SyncRecorder.EndFile(forGood: false); // cut off, this screen cannot show what the host shows
                    Test.Note("dropped", F4HardDrop.Execute());
                    break;
                default: // the menu
                    _did = PauseSync.IsMenuOpen(cell.Caster);
                    if (!_did) TapMenu(now);
                    break;
            }
            if (_did) Reply(order, Done);
        }

        // Every screen. Menu: the caster's closes again by itself. Pause: when the caster's is open the others open theirs, and all close when time has stood still for a while.
        private void Menus(MomentCell cell, float now)
        {
            int own = InputCapture.LocalSlot;
            bool all = cell.Thing == MomentThing.Pause;
            if (!all && own != cell.Caster) return;
            bool open = PauseSync.IsMenuOpen(own);
            if (_pausedAt == 0f && (all ? PauseSync.WorldPaused : open)) _pausedAt = now;
            if (_pausedAt > 0f && now - _pausedAt >= MenuSec) _closes = true;
            if (_closes ? open : own != cell.Caster && _pausedAt == 0f && !open && PauseSync.IsMenuOpen(cell.Caster)) TapMenu(now);
        }

        private void TapMenu(float now)
        {
            if (_menuDown > 0 || now - _menuAt < MenuAgainSec) return;
            _menuAt = now;
            _menuDown = MenuFrames;
        }

        private void Arm(string[] order, MomentCell cell, Player caster, float now)
        {
            if (_ready || !Enumerable.Range(0, 3).All(slot => IsFree(Wizard(slot)))) return;
            if (now < _nextLook) return;
            _nextLook = now + LookEverySec;
            bool good = Versus || !SpellSweepProof.EndsCharm();
            if (InputCapture.LocalSlot == cell.Caster && !Wears(caster, cell)) Equip(cell, false);
            for (int slot = 0; slot < 3; slot++)
            {
                var wizard = Wizard(slot);
                foreach (var buff in wizard.skillsDict.Values.OfType<Player.UseBuffSkill>().Where(b => b.buffIsActive && b.skillID != Weapons))
                {
                    buff.durationStopwatch.IsRunning = false;
                    good = false;
                }
                good &= !SpellSweepProof.CooldownIsToCome(wizard) && !wizard.skillsDict.Values.OfType<Player.UseBuffSkill>().Any(b => b.buffIsActive); // the weapons go in their own time
                bool full = slot == cell.Caster && cell.FullMeter;
                if (!full && wizard.overdriveReady) wizard.ForceOverdriveExpire();
                good &= wizard.overdriveReady == full;
            }
            good &= Wears(caster, cell) && _all.Select(c => c.Relic).Where(r => r != "").Distinct().All(r => caster.inventory.ContainsItem(r) == (r == cell.Relic));
            if (!good) return;
            if (!Versus && !SceneThings.All<Knight>().Any(k => k.fsm.currentStateName != "Dead")) return; // not here yet
            var there = new HashSet<int>(MomentWatch.InScene().Where(one => !(one is Player) && !(one is Knight)).Select(one => one.gameObject.GetInstanceID()));
            if (_empty == null) _empty = there;
            if ((there.Any(one => !_empty.Contains(one)) || Versus && Enumerable.Range(0, 3).Any(slot => Wizard(slot).dotManager is DoTManager dots && dots.ActiveDotCount > 0))
                && now - _armAt < QuietLimitSec) return;
            if (cell.Relic == OnBasicFireArcItem.staticID) // else by chance, and each screen would roll
                AccessTools.Field(typeof(OnBasicUseItem), "activationChance").SetValue(caster.inventory.GetItem(cell.Relic), 1000f);
            for (int slot = 0; slot < 3; slot++) Wizard(slot).cooldownManager.ResetCooldowns();
            _ready = true;
            MomentWatch.Begin(cell.Name);
            if (SyncRecorder.On) Emit.Invoke(null, new object[] { "apart", "moment", new[] { "0", "1", cell.Name } });
            Reply(order, "ready");
        }

        private static int SlotOf(Player wizard, string id)
        {
            for (int i = 0; i < wizard.assignedSkills.Length; i++)
                if (wizard.assignedSkills[i] != null && wizard.assignedSkills[i].skillID == id) return i;
            return ArcanaSlot;
        }

        // The arcana under test in its slot, the next one beside it; swapped: another one in the place of the first.
        private static RunArcana[] Loadout(Player wizard, MomentCell cell, bool swapped)
        {
            var slots = new RunArcana[PlayerConfig.SkillSlots];
            for (int i = 0; i < slots.Length; i++) slots[i].Id = i == BasicSlot ? MomentTable.Plain : i == DashSlot ? MomentTable.PlainDash : "";
            var skill = wizard.skillsDict[cell.Arcana];
            int at = skill.isBasic ? BasicSlot : skill.isDash ? DashSlot : ArcanaSlot;
            if (at == BasicSlot && cell.Arcana != MomentTable.Plain) slots[PlainSlot].Id = MomentTable.Plain; // for the stroke at the end, which the rule knows
            slots[at] = new RunArcana { Id = swapped ? cell.Next : cell.Arcana, Upgraded = cell.Signature, Signature = cell.Signature };
            bool burst = cell.Then == MomentThen.Signature;
            if (!swapped && cell.Next != cell.Arcana) slots[wizard.skillsDict[cell.Next].isDash ? DashSlot : NextSlot] = new RunArcana { Id = cell.Next, Upgraded = burst, Signature = burst };
            return slots;
        }

        private static bool Wears(Player wizard, MomentCell cell)
        {
            var wanted = Loadout(wizard, cell, false);
            for (int i = 0; i < wanted.Length; i++)
                if (!PlayerConfigSync.Is(wizard.assignedSkills[i], wanted[i])) return false;
            return true;
        }

        private static void Equip(MomentCell cell, bool swapped)
        {
            PlayerConfigSync.GiveArcana(Own, Loadout(Own, cell, swapped), new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        private void Press(int slot, float sec, bool anyhow)
        {
            _press = slot;
            _pressSec = sec;
            _pressAnyhow = anyhow;
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Versus ? Vector2.right : Vector2.up };
            var cell = _cell;
            if (_menuDown > 0)
            {
                if (_menuDown == MenuFrames) state.PressedButtons.Add("Menu");
                (--_menuDown == 0 ? state.ReleasedButtons : state.HeldButtons).Add("Menu");
            }
            if (cell == null || GameController.playerScripts == null || InputCapture.LocalSlot != _presser || Own == null) return state;
            if (_presser != cell.Caster) state.AimVector = Vector2.right; // from beside the enemy
            float now = Time.unscaledTime;
            bool begins = _press >= 0 && (_pressAnyhow || IsFree(Own) && (Test.IsHostRole || PlacedHere == _placings));
            if (_untilCast && _nextEntered && _down >= 0 && _press < 0)
            {
                _untilCast = false;
                _releaseAt = Mathf.Min(_releaseAt, now + TapSec);
            }
            if (_down >= 0 && (now >= _releaseAt || begins))
            {
                state.ReleasedButtons.Add(InputCapture.GameplayActions[_down]);
                _down = -1;
            }
            if (begins)
            {
                _down = _press;
                _press = -1;
                _releaseAt = now + _pressSec;
                state.PressedButtons.Add(InputCapture.GameplayActions[_down]);
            }
            if (_down < 0) return state;
            state.HeldButtons.Add(InputCapture.GameplayActions[_down]);
            if (_down == DashSlot) state.MoveVector = Vector2.right; // a dash goes where the stick points
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guests
            string detail = $"{_reachedCells} of {_played} moments came, {_foundIn} cells with a finding; not touchable then: {List(_shielded)}; not reached: {List(_missed)}";
            if (MomentTable.TooFew(_missed.Count, _played)) Test.Fail("moments-reached", detail);
            else Test.Pass("moments-reached", detail);
        }

        private static string List(List<string> names) => names.Count == 0 ? "none" : names.Count + ": " + string.Join(", ", names.ToArray());
    }
}
#endif
