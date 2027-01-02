#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Every arcana, except the basic ones, is pressed by the first guest, and the host refuses the press as stun-edge does: it
    // keeps the press back until the guest's screen has made something of the cast, then hits that wizard. For each arcana, and
    // again as the signature where it can be one:
    //   the host casts nothing and holds nothing of it
    //   0.5 s later the guest's screen and the other guest's hold nothing of it (what strikes, what flies, what stands, and the
    //   types of RefusedThings)
    //   and that wizard stands where the host's does. Without the UseHeroicLeap of RefusedCasts.cs, Flights: refused-UseHeroicLeap fails
    //   a second later the numbers of that wizard are as before on every screen, and no exception was logged
    //   a signature is pressed during a cooldown of the same arcana, and that one still runs afterwards. Without the fix (CastCosts.cs, GiveBack: only
    //   cooldown.Reset()) those rows fail whose guest has paid by then: "the cooldown from before the signature is gone"
    //   nothing of the cast is made on a guest's screen once it knows of the refusal (RefusedThings.AfterTheWord): what comes and is taken
    //   back at once was heard and seen all the same (Meteor Strike, for a second)
    //   the next press casts on all three screens, nothing of it is taken back, and where the host's made something, the guests' did too
    // Only a refused cast that had made something shows anything about taking things back. So the press is held for as long as a guest
    // still takes a cast back at all (LongestHoldSec), and a row that made nothing is tried again when all is calm. Then it fails as "proves
    // nothing", but for those of Unseen, each with its reason, whose next cast shows on the guest that the reason holds.
    // Without the fix: in CastMakers.cs, begin StopSteps with "return;". Expected then: refused-SummonMeteorStrike-signature fails with "after
    // the word". Without the fix: in ShotTargetSync.cs, CloudGoesOn, leave out the part with _cloudStep. Expected then:
    // refused-SummonHomingMissiles-signature fails with "made nothing".
    // Without the fix: in ShotTakeBack.cs, MayBlast, return true: refused-FlameBuster fails with "a fire blast". In CastMakers.cs, do not
    // patch CreateMeteorRain with RainMade: refused-SummonMeteorStrike-signature says that MeteorRain holds.
    // In CastThings.cs, End, do not switch it off, or in RefusedThings.cs leave out the Maker row of StopVortexEffects:
    // refused-UseRisingDragon-signature fails with "a fire blast 0.00 s". Leave out the patch of PlaySpawnEffect: refused-UseFireMinion
    // can fail the same way, when the word falls between the minion's start and its burst (not in every run).
    // one-look-finds-all: the quick look for what is there finds the same as one for each kind (MomentWatch.InScene).
    //   refused-sweep-<element>   3 games
    //   refused-after-stand       3 games: a thing that counts already stands, and the next press is refused (RefusedAfterStand.cs)
    [Scenario("refused-sweep-fire", (int)ElementType.Fire)]
    [Scenario("refused-sweep-water", (int)ElementType.Water)]
    [Scenario("refused-sweep-air", (int)ElementType.Air)]
    [Scenario("refused-sweep-lightning", (int)ElementType.Lightning)]
    [Scenario("refused-sweep-earth", (int)ElementType.Earth)]
    [Scenario("refused-sweep-chaos", (int)ElementType.Chaos)]
    [Scenario("refused-after-stand", -1)]
    internal sealed partial class RefusedSweepProof : SweepSession, IAutoTestScenario
    {
        // Whose press the host refuses: another guest in each row (WhoDoes).
        private static new int Guest = 1;
        private static int Friend => 3 - Guest;
        private string GuestSays() => GuestSays(Guest);
        private static void Turn(string id, bool ultimate) => Guest = WhoDoes.GuestFor(id + (ultimate ? "-signature" : ""));

        private const string RoomScene = "IceBossLevel"; // as the spell sweep: wide and empty
        private const string Basic = "WindSlashBasic", Dash = "Dash";
        private const int BasicSlot = 0, DashSlot = 1, ArcanaSlot = 2;
        private const float ArmLimitSec = 45f, QuietLimitSec = 2f, LimitSec = 3f;
        // After another arcana: what it left still makes things (a ward its strikes, a ball where it ends) and changes numbers. Nothing
        // new for this long, and the usual speed, before the next case; SettleLimitSec at the most. Not between an arcana and its
        // signature: the second follows the first closely, as a player's can.
        private const float SettledSec = 3f, SettleLimitSec = 30f;
        private const float LookEverySec = 0.1f; // while a screen gets ready
        private const string Speed = "Movement.moveSpeedStat";
        // Except where the plain cast's things stand on into the signature's row and cannot be told from its own, also on the host.
        private const string Lingers = "UseChaosCluster"; // its pillars
        // The guest forgets a press that has no answer after 60 inputs, and the host's word goes back 32 of them.
        private const float HoldLimitSec = 0.5f; // refused-after-stand
        // The sweep holds longer: the first thing of a signature comes 0.58 to 0.88 s after its press (measured on guests, versions 424 to
        // 464). MetByHost sees to the 32. The 60 are the guest's own limit, so nothing is taken back on a line slower than that.
        private const float LongestHoldSec = 54f / 60f, TooLateSec = 57f / 60f;
        private const float LongCold = 60f; // for longer than a row
        private const int CatchUp = 2; // inputs in a frame
        private const float CatchUpSec = 1.2f;
        // A shot that goes out plays its end (Chaos Eraser's takes 1 s): harmless then, and gone by the second look.
        private const float PressSec = 0.3f, ThingsAfterSec = 0.5f, StatsAfterSec = 1.6f, AgainSec = 0.8f, Apart = 4f;

        // What no refused cast can have made, and why. from: the first thing comes no sooner than this after the press (s); Never: none does.
        // The guest looks at its next cast, which nobody refuses, and the row fails if something comes sooner.
        private const float Never = float.MaxValue;
        private struct Reason
        {
            internal float From;
            internal string Why;
        }

        private static readonly Dictionary<string, Reason> Unseen = new Dictionary<string, Reason>
        {
            { "ChaosDash", new Reason { From = Never, Why = "it makes only two portals, pictures of a pool that play to their end (ChaosDashState.SpawnTeleportEffect)" } },
            { "UseEarthJump-signature", new Reason { From = 1f, Why = "its first blow comes as it lands, 1.12 s after the press, and a guest takes nothing back after 1 s" } },
            { "UseChaosSwordStorm-signature", new Reason { From = 1f, Why = "its first sword strikes 1.01 s after the press, and a guest takes nothing back after 1 s" } },
            // Too near to that second to be sure of. When they do make something in time, the row proves it as all others.
            { "UseChaosEraser-signature", new Reason { From = 0.8f, Why = "its beam comes 0.86 to 0.88 s after the press, just before the second after which a guest takes nothing back" } },
            { "UseHammerThrow-signature", new Reason { From = 0.8f, Why = "its hammer comes 0.86 to 0.88 s after the press, just before the second after which a guest takes nothing back" } },
        };

        // At the end of its flight it just reaches the wall behind the middle, or just not: a frame decides whether its spark is there (refused-sweep-air
        // 2026-12-29_00-55-36, 105.7 s, and 2026-12-28_10-13-25, 101.0 s). So this one is cast from further away.
        private const string JustAtTheWall = "SwordThrow";
        private const float Further = 1.5f;

        private const string Grasping = "UseGraspingEarth"; // makes nothing without somebody in its reach
        private const float PreyFar = 2.5f;                 // it reaches 3

        private static readonly FieldInfo Queues = AccessTools.Field(typeof(NetManager), "_presses");
        private static readonly FieldInfo FlushedMs = AccessTools.Field(typeof(NetManager), "_flushedMs");
        private static readonly PropertyInfo NowMs = AccessTools.Property(typeof(NetManager), "NowMs");
        private static RefusedSweepProof? _running;

        private readonly ElementType _element;
        private int _rows, _expected, _forced;

        // Host
        private bool _holding, _madeAtStrike;
        private float _heldAt;
        private bool _lags;       // the host's word goes over the inputs that came during the hold, see MetByHost
        private ushort _lagMet;
        private int _lagFrame;
        private float _lagUntil, _answeredAfter;
        private string _saidNoCast = "";
        private List<string> _problems = new List<string>();
        private bool _struck, _made;
        private Enemy? _prey;
        private Vector2 _middle;
        private bool _coolsDown; // every screen: a cooldown runs already as the signature is pressed
        private BossRoomEventHandler? _room;
        private string _mine = "";

        // Every screen: the present step.
        private string _id = "";
        private readonly HashSet<string> _earlier = new HashSet<string>(); // arcana of the cases before
        private bool _ultimate;
        private Player? _watched;
        private int _entered, _takenBefore;
        private float _armAt, _changedAt, _nextLook;
        private bool _afterAnother, _calm;
        private int _goneBefore;            // what this screen had taken back before the press
        private float _castAt, _firstAfter; // of the next press: when it cast, and how long after that the first thing was there
        private readonly HashSet<int> _known = new HashSet<int>();
        private string? _usualSpeed;
        private bool _ready, _madeHere, _flew;
        // It strikes as it sets off and jumps only at the end of its dash. Refused before that, its flight was never tried.
        private const string LeapsLate = "UseHeroicLeap";
        private const float StandsOff = 1f;
        private bool _madeAgain;                  // of the press after the refused one
        private float _askedAt;
        private const float FollowsSec = 0.4f;    // a guest makes the same a moment later than the host
        private HashSet<int>? _empty;             // what was there before the first cast
        private HashSet<int> _before = new HashSet<int>();
        private HashSet<string> _namesBefore = new HashSet<string>();
        private Dictionary<string, string> _numbers = new Dictionary<string, string>();
        private readonly List<string> _errors = new List<string>();

        // The finger of the first guest.
        private bool _press, _down;
        private float _releaseAt;
        private byte _placings;

        public RefusedSweepProof(IScenarioHost test, int element) : base(test, false)
        {
            _element = (ElementType)element;
            _running = this;
            _standing = element < 0;
            if (_standing) WatchStanding();
            GuestClaims.BelieveAll = true; // the guest gives itself arcana
            Application.logMessageReceived += Logged;
            if (test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                    prefix: new HarmonyMethod(typeof(RefusedSweepProof), nameof(HoldThePress)));
                if (!_standing)
                    F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.MetInput)),
                        postfix: new HarmonyMethod(typeof(RefusedSweepProof), nameof(MetByHost)));
            }
            InputCapture.SetScriptedProvider(Poll);
        }

        protected override string? CannotRun => Guests == 2 ? null : "this test needs exactly two guests";

        private void Logged(string condition, string trace, LogType type)
        {
            if (type == LogType.Exception) _errors.Add(condition);
        }

        // -- Host --------------------------------------------------------------------------------

        // The press is not looked at until the guest has something to lose, then the wizard is hit just before its turn.
        private static bool HoldThePress()
        {
            var test = _running;
            if (test == null || !test._holding || Wizard(Guest) == null) return true;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            // The network's thread adds the press. One that comes between this look and the game's own a moment later would not be held, and
            // the host would cast. So while none is here the game does not look at all.
            if (presses.Count == 0)
            {
                foreach (var input in NetManager.RemoteInputs) // as it does first
                {
                    input.PressedButtons.Clear();
                    input.ReleasedButtons.Clear();
                }
                FlushedMs.SetValue(null, (int)NowMs.GetValue(null, null)); // else it would think it had stood still, and leave the press out
                return false;
            }
            // A signature can begin frames after its press, from the held button: the press then says of no cast, went through, and the
            // host cast (ShockDragon and AquaBeam, refused-sweep on combined-444). Any other press is held as well, whatever it says: the host was seen
            // to cast with one that was not (UseVoidShift, refused-sweep-chaos 2026-12-28_06-25-21).
            if (presses.NextCast < 0 && !presses.NextPresses) return true;
            if (presses.NextCast < 0) test._saidNoCast = $" (press {presses.NextSeq} said it was no cast)";
            if (test._heldAt == 0f) test._heldAt = Time.unscaledTime;
            bool made = test.GuestSays() == "made";
            if (!made && Time.unscaledTime - test._heldAt < (test._standing ? HoldLimitSec : LongestHoldSec)) return false;
            test._madeAtStrike = made;
            test._holding = false;
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            bool invulnerable = wizard.health.invulnerable;
            wizard.health.invulnerable = false;
            // No blow stops a signature: the game starts it out of a stun while the button is down. So the meter here has run out as well.
            if (test._ultimate) wizard.ForceOverdriveExpire();
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "RefusedSweep", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
            wizard.health.invulnerable = invulnerable;
            SyncRecorder.PressHeld(Guest, false);
            test._lagMet = presses.NextSeq; // met in this frame
            test._lagFrame = Time.frameCount;
            test._lagUntil = Time.unscaledTime + CatchUpSec;
            test._lags = !test._standing;
            return true;
        }

        // Host: on a slow line the inputs after a late press come late as well, one after the other. Here they have come long ago, and the
        // host would go from the press to the newest in one step: over more than 32 its word about the press was gone, and the guest kept
        // the cast. So it meets them one after the other, a little faster than they are made.
        private static void MetByHost(int __0, ref ushort __result)
        {
            var test = _running;
            if (test == null || !test._lags || __0 != Guest) return;
            if (Time.unscaledTime > test._lagUntil)
            {
                test._lags = false;
                return;
            }
            if (Time.frameCount == test._lagFrame) // every one who asks in a frame hears the same
            {
                __result = test._lagMet;
                return;
            }
            if (test._answeredAfter < 0f) test._answeredAfter = Time.unscaledTime - test._heldAt;
            int ahead = (short)(__result - test._lagMet);
            int step = CatchUp * (Time.frameCount - test._lagFrame);
            test._lagFrame = Time.frameCount;
            __result = test._lagMet = (ushort)(test._lagMet + Math.Max(0, Math.Min(ahead, Math.Min(step, 16))));
        }

        private bool IsMine(Player.SkillState skill) => _element == ElementType.Chaos
            ? !new[] { ElementType.Fire, ElementType.Water, ElementType.Air, ElementType.Lightning, ElementType.Earth }.Contains(skill.element)
            : skill.element == _element;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => Party().All(slot => IsFree(Wizard(slot))));
            _middle = SpellSweepProof.OpenPlace((Vector2)_room!.transform.Find("BossSpawnPosition").position);
            if (_standing)
            {
                yield return PlayStanding();
                yield break;
            }

            foreach (var row in AllRows().ToList())
            {
                string name = NameOfRow(row.Key, row.Value);
                if (Test.Wants(name)) _expected += Test.Times;
                yield return Only(name, () => Row(row.Key, row.Value));
            }
        }

        // The arcana, and whether as the signature. A basic one is never taken back (LateShots).
        private IEnumerable<KeyValuePair<string, bool>> AllRows() => Wizard(0).skillsDict.Values.Where(IsMine).OrderBy(s => s.skillID, StringComparer.Ordinal)
            .Where(skill => !skill.isBasic && SpellSweepProof.IsOffered(skill.skillID))
            .SelectMany(skill => (skill.hasSignatureVariant ? new[] { false, true } : new[] { false }).Select(signature => new KeyValuePair<string, bool>(skill.skillID, signature)));

        private static string NameOfRow(string id, bool signature) => "refused-" + id + (signature ? "-signature" : "");

        public override Func<IEnumerable<string>>? StepNames => _standing ? null : () => AllRows().Select(row => NameOfRow(row.Key, row.Value));

        private readonly HashSet<string> _playedRows = new HashSet<string>();

        private IEnumerator Row(string id, bool ultimate)
        {
            string name = id + (ultimate ? "-signature" : "");
            bool unseen = Unseen.TryGetValue(name, out var reason);
            name = NameOfRow(id, ultimate);
            bool proven = false, late = false;
            // Played once more in the same run, what its own last cast left carries the same name and cannot be told from what the refused one made: the clones
            // of a clone dash dashed a third time 0.3 to 0.5 s after the next blow (refused-sweep-chaos 2026-12-31_16-34-37, 28.5 s).
            bool again = !_playedRows.Add(name);
            // At once after the row before, as a player can, and then, if that shows nothing, when all of it has gone.
            for (int attempt = 1; attempt <= 2 && !proven; attempt++)
            {
                yield return Attempt(id, ultimate, attempt == 2 || again, unseen);
                late = _struck && _answeredAfter > TooLateSec;
                if (late)
                {
                    // The guest had forgotten the press by then, as it does on a line that slow: no fault, and no proof either.
                    Test.Note("not-forced", $"{name}: the host's answer took {_answeredAfter:F2} s; {(_problems.Count == 0 ? "no problems" : string.Join("; ", _problems.ToArray()))}");
                    continue;
                }
                if (_problems.Count > 0) break;
                proven = _struck && _made;
                if (!proven) Test.Note("not-forced", name + (_struck ? ": nothing was made before the blow" : ": no press of the guest came") + _saidNoCast);
                if (!proven && _struck && unseen)
                {
                    _rows++;
                    Test.Pass(name, "refused, and nothing to take back: " + reason.Why);
                    yield break;
                }
            }
            _rows++;
            if (proven)
            {
                _forced++;
                Test.Pass(name, "refused with something made");
            }
            else if (late) Test.Fail(name, "proves nothing: the host's answer came too late for the guest");
            else Test.Fail(name, _problems.Count > 0 ? string.Join("; ", _problems.ToArray()) : _struck ? "proves nothing: twice nothing was made before the blow" : "proves nothing: no press of the guest came");
        }

        private IEnumerator Attempt(string id, bool ultimate, bool calm, bool unseen)
        {
            Test.Moments.Forget();
            string[] what = { id, ultimate ? "1" : "0" };
            // Not while the last case's cast still moves its wizard: put back in the middle of a signature's leap (Freezing Lunge lasts 1.7 s),
            // the guest's own one stood at the start for a frame and struck there (refused-sweep-water 2026-12-28_08-12-59, 42.4 s).
            yield return Within(LimitSec, () => Enumerable.Range(0, 3).All(slot => IsFree(Wizard(slot))));
            Turn(id, ultimate);
            PlaceWizards(id);
            if (id == Grasping)
            {
                _prey = Enemy.Spawn("Knight", _middle + PreyFar * Vector2.up, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(_prey);
            }
            Order("arm", what[0], what[1], calm ? "1" : "0");
            yield return Within(ArmLimitSec, () => { FillMeter(ultimate); return AllSay(s => s == "ready"); });
            // The recorder looks at signs every 0.25 s: pressed at once, a guest's charged meter was never written and the host's was (a
            // difference in the comparison that no screen showed).
            if (ultimate) yield return Wait(0.35f);
            var problems = _problems = new List<string>();
            if (!AllSay(s => s == "ready")) problems.Add($"not ready: host '{_mine}', guest '{GuestSays()}', other guest '{GuestSays(Friend)}'");

            _holding = true;
            _madeAtStrike = false;
            _heldAt = 0f;
            _answeredAfter = -1f;
            _saidNoCast = "";
            SyncRecorder.PressHeld(Guest, true);
            Order("cast", what[0], what[1], Say.Placed[Guest].ToString());
            yield return Within(LimitSec, () => !_holding);
            _struck = !_holding;
            if (_holding)
            {
                _holding = false;
                SyncRecorder.PressHeld(Guest, false);
            }
            yield return Wait(ThingsAfterSec);
            // Also what it made while the news of the blow was on its way, or later and was taken back at once (a storm of swords).
            _made = _struck && (_madeAtStrike || GuestSays() == "made");
            yield return Ask("things", what, problems, "holds");
            yield return Wait(StatsAfterSec - ThingsAfterSec);
            yield return Ask("stats", what, problems, "changed");
            foreach (int slot in Party()) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;

            Order("again", what);
            // Not once the host's wizard has cast: filled again then, its signature was ready again, the guests heard so and their wizard wore
            // its trail through the whole leap (Chaos Drop, a difference in the comparison that only the test made).
            yield return Within(LimitSec, () => { if (_entered == 0) FillMeter(ultimate); return _entered > 0 && GuestSays() == "cast"; });
            yield return Wait(unseen ? CatchUpSec : AgainSec);
            yield return Ask("result", new[] { what[0], what[1], _madeAgain ? "1" : "0" }, problems, "next press");
            if (_prey != null) _prey.health.TakeDamage(new AttackInfo { skillID = "RefusedSweep", damage = 99999 });
            _prey = null;
            yield return Within(LimitSec, () => SceneThings.One<Knight>() == null);
        }

        private void PlaceWizards(string id)
        {
            for (int slot = 0; slot < 3; slot++)
            {
                Vector2 at = _middle + (id == JustAtTheWall ? Further * Vector2.down : Vector2.zero) + Apart * (slot == 0 ? Vector2.left : slot == Guest ? Vector2.zero : Vector2.right);
                at = HostPlaces.PutQuietly(Wizard(slot), at);
                Wizard(slot).lastCheckpoint = at;
                Say.PlacedAt[slot] = at;
                Say.Placed[slot]++;
            }
        }

        private void FillMeter(bool full)
        {
            Wizard(Guest).OverdriveProgress = full ? 100f : 0f;
            Wizard(Friend).OverdriveProgress = 0f; // full from the row before
        }

        private bool AllSay(Func<string, bool> right) => right(_mine) && right(GuestSays()) && right(GuestSays(Friend));

        // Every screen answers "ok" or what is wrong there.
        private IEnumerator Ask(string stage, string[] what, List<string> problems, string of)
        {
            Order(stage, what);
            yield return Within(LimitSec, () => AllSay(s => s != ""));
            foreach (var screen in new[] { new[] { "host", _mine }, new[] { "guest", GuestSays() }, new[] { "other guest", GuestSays(Friend) } })
                if (screen[1] != "ok") problems.Add($"{of} on the {screen[0]}'s screen: {(screen[1] == "" ? "no answer" : screen[1])}");
        }

        // -- Every screen ------------------------------------------------------------------------

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            base.Tick(now);
        }

        private void Reply(string[] order, string what)
        {
            what = what.Replace('|', '/');
            if (Test.IsHostRole) _mine = what;
            else Answer(order, what);
        }

        private void Entered(Player.SkillState skill)
        {
            if (skill.skillID != _id) return;
            if (_entered++ == 0) _castAt = Time.unscaledTime;
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (isNew) Turn(order[2], order[3] == "1");
            var wizard = Wizard(Guest);
            if (wizard == null || Wizard(0) == null || Wizard(Friend) == null) return;
            if (_watched != wizard)
            {
                if (_watched != null) _watched.skillEnterEventHandlers -= Entered;
                _watched = wizard;
                wizard.skillEnterEventHandlers += Entered;
            }
            bool mine = InputCapture.LocalSlot == Guest;
            if (isNew)
            {
                _mine = "";
                if (order[1] == "arm") _afterAnother = _id.Length > 0 && (_id != order[2] || _id == Lingers);
                if (_id.Length > 0) _earlier.Add(_id);
                _id = order[2];
                _ultimate = order[3] == "1";
                if (order[1] == "arm")
                {
                    _calm = order.Length > 5 && order[4] == "1";
                    _firstAfter = -1f;
                    _armAt = _changedAt = now;
                    _nextLook = 0f;
                    _known.Clear();
                    _ready = _madeHere = _flew = false;
                    _errors.Clear();
                    RefusedThings.AfterTheWord.Clear();
                    _entered = 0;
                    ForgetStanding();
                }
                if (order[1] == "cast")
                {
                    _goneBefore = AllTakenBack();
                    _placings = byte.Parse(order[4]);
                    _press = mine;
                    if (_standing) SecondBegins();
                }
                else if (order[1] == "first")
                {
                    _placings = byte.Parse(order[4]);
                    _press = mine;
                }
                else if (order[1] == "again")
                {
                    _press = mine;
                    _madeAgain = false;
                    _nextLook = 0f;
                }
                else _press = false;
            }
            switch (order[1])
            {
                case "arm":
                    Arm(order, now);
                    break;
                case "first":
                    Reply(order, Stands());
                    break;
                case "kept":
                    if (isNew) Reply(order, Kept());
                    break;
                case "cast":
                    // Of a ward or a sentry that stands, only one more of its kind counts: its own strikes are new all the time.
                    _flew |= RefusedCasts.FlightOf(wizard.skillsDict[_id]) != null;
                    _madeHere = _madeHere || (_standing ? Those().Any(one => !_first.Contains(one.GetInstanceID())) : New().Count > 0 || BuffOn(wizard) || AllTakenBack() != _goneBefore);
                    Reply(order, _madeHere && (_id != LeapsLate || _flew) ? "made" : "no");
                    break;
                case "things":
                    if (!isNew) break;
                    var left = New(false);
                    left.RemoveAll(one => one.StartsWith("VinePull", StringComparison.Ordinal)); // draws itself in; it must have gone by the second look
                    if (BuffOn(wizard)) left.Add("its buff");
                    // The blow does not push. A flight that went on held the wizard three units away.
                    float off = Test.IsHostRole ? 0f : Vector2.Distance(wizard.transform.position, PlayerStateSync.LastStreamPos[Guest]);
                    if (off > StandsOff) left.Add($"its way: the wizard stands {off:F1} units from the host's");
                    Reply(order, left.Count == 0 && (!Test.IsHostRole || _entered == 0) ? "ok"
                        : $"{(Test.IsHostRole && _entered > 0 ? "it cast, " : "")}{string.Join(", ", left.ToArray())}");
                    break;
                case "stats":
                    if (!isNew) break;
                    var now2 = MomentWatch.Numbers(wizard);
                    var still = New(true);
                    if (BuffOn(wizard)) still.Add("its buff");
                    var changed = _numbers.Keys.Union(now2.Keys)
                        .Where(k => !_numbers.ContainsKey(k) || !now2.ContainsKey(k) || _numbers[k] != now2[k])
                        .Select(k => $"{k} {(_numbers.ContainsKey(k) ? _numbers[k] : "-")} to {(now2.ContainsKey(k) ? now2[k] : "-")}")
                        .Concat(still.Select(t => "still there " + t))
                        .Concat(RefusedThings.AfterTheWord.Select(one => "made after the word: " + one))
                        .Concat(StoredBoxes.Wrong() is string box && box != "" ? new[] { box } : new string[0])
                        .Concat(_errors).ToList();
                    if (_coolsDown && wizard.skillsDict[_id].cooldownRef.Ready) changed.Add("the cooldown from before the signature is gone");
                    Reply(order, changed.Count == 0 ? "ok" : string.Join(", ", changed.ToArray()));
                    // Counted from here, not from the order to press again: the press can be here before that order is.
                    _entered = 0;
                    _takenBefore = TakenBack();
                    break;
                case "again":
                    LookAgain(wizard, now);
                    if (mine && _entered > 0)
                    {
                        Reply(order, "cast");
                        if (_firstAfter < 0f && Unseen.ContainsKey(RowName) && New().Count > 0) _firstAfter = now - _castAt;
                    }
                    break;
                case "result":
                    if (isNew)
                    {
                        _askedAt = now;
                        _answered = false;
                    }
                    if (_answered) break;
                    // Not where something of the same name lay there before: it does not count as new, so nothing is known.
                    bool nothing = !Test.IsHostRole && order[4] == "1" && _entered > 0 && _namesBefore.Count == 0 && !_madeAgain;
                    if (nothing)
                    {
                        LookAgain(wizard, now);
                        if (!_madeAgain && now - _askedAt < FollowsSec) break;
                        nothing = !_madeAgain;
                    }
                    _answered = true;
                    var wrong = new List<string>(_errors);
                    if (nothing) wrong.Add("it made nothing, and the host's did");
                    if (_entered == 0) wrong.Add("no cast");
                    if (_firstAfter >= 0f && Unseen.TryGetValue(RowName, out var reason) && _firstAfter < reason.From)
                        wrong.Add($"it made something {_firstAfter:F2} s after the press, but the test says of it: {reason.Why}");
                    if (TakenBack() != _takenBefore) wrong.Add("some of it was taken back");
                    Reply(order, wrong.Count == 0 ? "ok" : string.Join(", ", wrong.ToArray()));
                    if (Test.IsHostRole) CompareLooks();
                    break;
            }
        }

        private bool _answered;

        // A guest looks in every frame, for a blow can be there for a few only; the host now and then, so that the look holds up nothing.
        private void LookAgain(Player wizard, float now)
        {
            if (_madeAgain || _standing || _entered == 0 || now < _nextLook) return;
            _nextLook = Test.IsHostRole ? now + LookEverySec : 0f;
            _madeAgain = New().Count > 0 || BuffOn(wizard);
        }

        private string RowName => _id + (_ultimate ? "-signature" : "");

        private bool BuffOn(Player wizard) => wizard.skillsDict[_id] is Player.UseBuffSkill buff && buff.buffIsActive;

        private static int AllTakenBack() => TakenBack() + RefusedAttacks.Gone.Count;

        private static int TakenBack() => LateShots.TakenBack[Guest] + LateShots.ThingsTakenBack[Guest] + RefusedThings.TakenBack[Guest];

        private void Arm(string[] order, float now)
        {
            if (_ready) { Reply(order, "ready"); return; }
            if (!Enumerable.Range(0, 3).All(slot => IsFree(Wizard(slot)))) return;
            var wizard = Wizard(Guest);
            if (InputCapture.LocalSlot == Guest && !Wears(wizard))
            {
                PlayerConfigSync.GiveArcana(Own, Loadout(Own), new RunArcana { Id = "" });
                PlayerConfigSync.Hurry();
            }
            bool buffed = false;
            foreach (var buff in wizard.skillsDict.Values.OfType<Player.UseBuffSkill>().Where(b => b.buffIsActive))
            {
                buff.durationStopwatch.IsRunning = false;
                buffed = true;
            }
            if (!_ultimate && wizard.overdriveReady) wizard.ForceOverdriveExpire();
            if (_id == Grasping && SceneThings.One<Knight>() == null) return;
            if (!Wears(wizard) || buffed || wizard.overdriveReady != _ultimate || SpellSweepProof.HasOrbitals(wizard)) return;
            if (now < _nextLook) return;
            _nextLook = now + LookEverySec;
            // What the last casts left lies there a while. What stays longer is left out by its name.
            var there = Things();
            if (_empty == null) _empty = new HashSet<int>(there.Keys);
            if (there.Keys.Any(k => !_empty.Contains(k)) && now - _armAt < (_calm ? SettleLimitSec : QuietLimitSec)) return;
            // Chaos weapons hang for 10 s and burst as they end, which would be counted to this case (refused-sweep on 456). Also to the next row of the same arcana
            // or a quiet one: Dragon Grade held a burst of the weapons before it (refused-sweep-chaos 2026-12-28_22-31-04).
            if (there.Values.Any(name => name.Contains("ChaosWeapon")) && now - _armAt < SettleLimitSec) return;
            if (_afterAnother || _calm)
            {
                foreach (int one in there.Keys)
                    if (_known.Add(one)) _changedAt = now;
                MomentWatch.Numbers(wizard).TryGetValue(Speed, out string speed);
                // Shots of fire blast as they end, and Things leaves out what an earlier arcana made: ten Homing Missiles went out 0.36 s after the word of Meteor
                // Strike's refusal, on the host as well, and were counted to it (refused-sweep-fire 2026-12-28_11-27-35, 96.6 s).
                bool blasts = _element == ElementType.Fire && SceneThings.All<Projectile>().Any(shot => !_empty.Contains(shot.gameObject.GetInstanceID()));
                if ((now - _changedAt < SettledSec || blasts || _usualSpeed != null && speed != _usualSpeed) && now - _armAt < SettleLimitSec) return;
            }
            wizard.cooldownManager.ResetCooldowns();
            var arcana = wizard.skillsDict[_id];
            _coolsDown = _ultimate && !arcana.isChargeSkill && arcana.cooldownRef != null;
            if (_coolsDown) wizard.cooldownManager.StartCooldownTimer(_id, LongCold);
            _before = new HashSet<int>(there.Keys);
            _namesBefore = new HashSet<string>(there.Where(p => !_empty.Contains(p.Key)).Select(p => p.Value));
            _numbers = MomentWatch.Numbers(wizard);
            if (_usualSpeed == null) _numbers.TryGetValue(Speed, out _usualSpeed);
            _ready = true;
            // Of these a new one does not count: a row that made only such has to be tried again.
            if (_namesBefore.Count > 0) Plugin.Log.LogInfo($"[AUTOTEST] {RowName}: still there from before: {string.Join(", ", _namesBefore.ToArray())}");
            Reply(order, "ready");
        }

        private RunArcana[] Loadout(Player wizard)
        {
            var slots = new RunArcana[PlayerConfig.SkillSlots];
            for (int i = 0; i < slots.Length; i++) slots[i].Id = i == BasicSlot ? Basic : i == DashSlot ? Dash : "";
            var skill = wizard.skillsDict[_id];
            slots[SlotOf(skill)] = new RunArcana { Id = _id, Upgraded = _ultimate, Signature = _ultimate };
            return slots;
        }

        private static int SlotOf(Player.SkillState skill) => skill.isDash ? DashSlot : ArcanaSlot;

        private bool Wears(Player wizard)
        {
            var wanted = Loadout(wizard);
            for (int i = 0; i < wanted.Length; i++)
                if (!PlayerConfigSync.Is(wizard.assignedSkills[i], wanted[i])) return false;
            return true;
        }

        // What strikes, flies or stands in the scene now, that the arcana under test can have made. ending: also a shot that was taken
        // back and plays its end.
        private Dictionary<int, string> Things(bool ending = true) => NamesOf(MomentWatch.InScene(), ending);

        // All that FindObjectsOfType would give for each of the kinds, in one look at all components. A look for each kind held the host for 0.1 to
        // 0.6 s in the middle of the cast that followed: its wizard stood while the guests' leapt on and was set back, shots and charges differed
        // (refused-sweep-water 2026-12-28_07-27-46, 36.2 s: a frame of 382 ms, and Freezing Lunge 6.5 units elsewhere on the caster's screen).
        private static IEnumerable<Component> KindByKind() =>
            SceneThings.All<Component>().Where(one => one != null && MomentWatch.IsOfAKind(one) && !MomentWatch.IsKept(one));

        // Host, once in each row, when nothing is waited for: the quick look finds what the slow one does.
        private void CompareLooks()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var quick = NamesOf(MomentWatch.InScene(), true);
            var slow = NamesOf(KindByKind(), true);
            _slowestLookMs = Math.Max(_slowestLookMs, (int)clock.ElapsedMilliseconds);
            _compared += slow.Count;
            foreach (int one in quick.Keys.Union(slow.Keys))
                if (!quick.ContainsKey(one) || !slow.ContainsKey(one)) _missed.Add($"{_id}: {(slow.ContainsKey(one) ? slow[one] : "not " + quick[one])}");
        }

        private int _compared, _slowestLookMs;
        private readonly List<string> _missed = new List<string>();

        private Dictionary<int, string> NamesOf(IEnumerable<Component> those, bool ending)
        {
            var all = new Dictionary<int, string>();
            foreach (Component one in those)
            {
                if (one is Player || one.GetType() == typeof(Knight)) continue; // the knight is there to be caught
                var go = one.gameObject;
                // A case before may still be at work: what carries the name of its arcana is not of this one.
                var attack = go.GetComponentInChildren<Attack>();
                string? of = attack != null ? attack.atkInfo?.skillID : null;
                if (!string.IsNullOrEmpty(of) && of != _id && _earlier.Contains(of!)) continue;
                var shot = go.GetComponentInParent<Projectile>();
                if (!ending && shot != null && ShotTakeBack.IsEnding(shot)) continue;
                all[go.GetInstanceID()] = MomentWatch.NameOf(go);
            }
            return all;
        }

        private List<string> New(bool ending = true) => Things(ending).Where(p => !_before.Contains(p.Key) && !_namesBefore.Contains(p.Value)).Select(p => p.Value).Distinct().ToList();

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.up };
            float now = Time.unscaledTime;
            if (string.IsNullOrEmpty(_id) || GameController.playerScripts == null) return state; // asked from the title screen on
            Player? wizard = Wizard(Guest);
            if (wizard == null || wizard.skillsDict == null || !wizard.skillsDict.ContainsKey(_id)) return state;
            var skill = wizard.skillsDict[_id];
            string button = InputCapture.GameplayActions[SlotOf(skill)];
            if (skill.isDash && (_press || _down)) state.MoveVector = Vector2.up;
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
            }
            else if (_press && IsFree(Own) && PlacedHere == _placings && (!_ultimate || Own.overdriveReady))
            {
                _press = false;
                _down = true;
                _releaseAt = now + PressSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guests
            if (_standing)
            {
                JudgeStanding();
                return;
            }
            // What goes back to a pool is never destroyed.
            var pools = (Dictionary<Type, string>)AccessTools.Field(typeof(PoolManager), "typeToPoolName").GetValue(null);
            var pooled = RefusedThings.Kinds.Where(k => pools.ContainsKey(k) && !RefusedThings.GoesBack(k)).Select(k => k.Name).ToArray();
            Test.None("pooled-kinds", pooled.Length, RefusedThings.Kinds.Count(pools.ContainsKey),
                "kinds of the game's pools would be destroyed when taken back" + (pooled.Length == 0 ? "" : ": " + string.Join(", ", pooled)));
            string looks = $"{_compared} things in {_rows} rows, found otherwise by a look for each kind (the two looks took up to {_slowestLookMs} ms): {(_missed.Count == 0 ? "none" : string.Join(", ", _missed.ToArray()))}";
            if (Test.OnlySome && _compared == 0) Test.Note("one-look-finds-all", looks); // the chosen ones may make nothing
            else if (_compared > 0 && _missed.Count == 0) Test.Pass("one-look-finds-all", looks);
            else Test.Fail("one-look-finds-all", looks);
            string detail = $"{_rows} of {_expected} arcana of {_element} refused, {_forced} of them with something made, {_rows - _forced} without";
            if (_expected > 0 && _rows == _expected && (_forced > 0 || Test.OnlySome)) Test.Pass("all-refused", detail);
            else Test.Fail("all-refused", detail);
        }
    }
}
#endif
