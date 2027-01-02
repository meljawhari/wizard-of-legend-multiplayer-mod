#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // no-aim          in the wide room of the ice boss
    // no-aim-versus   in the arena
    // Four arcana ask for the aim itself and stay on the spot without one: Thunder Drop, Chaos Drop, Earth Jump and Lightning Sword. A press on the wire says where its wizard
    // looks instead of no aim, for all the others, so these leapt that way on every screen but their player's. The stick of the caster is at rest here.
    //   tap-<id>-<caster>    that wizard casts it with a tap and stays where it stands, on both screens, and ends at one place.
    //                        Without the fix (PressFacing.cs, Patch, without its postfix) the other screen shows 4 to 5.5 units, and it fails.
    //   held-<id>-<caster>   the two drops, whose button goes down in a Fireball and stays down: such a cast tells its way by another line (SwingWays).
    // In all of them the wizard has to look the same way on both screens. Without RolledItsWay in SwingWays.cs (return false) held-* fail, but for one roll in four.
    //   near-<id>-<caster>   with the mouse pointer close to the wizard at the press these four stay on the spot too. It goes far away in the next frame, and the other game stands still
    //                        meanwhile, so that it hears of both at once. Without the fix (NetManager.PointerOf, only its last word) the other screen shows a leap, and it fails.
    //   near-held-<id>-<caster>   the same out of a button that went down in a Fireball. The pointer goes far away as the own cast has begun.
    //   let-go-<id>-<caster>      out of a held button too: with an aim, and the player lets go of the stick as the own cast has begun. The other game stands still then and hears of both
    //                        at once. It leaps on both screens. Before (PressFacing.DidNotAim by the newest aim) the other one stayed on the spot, and a guest was pulled back.
    //   aims-late-<id>-<caster>   the other way round: without an aim, and the player aims as the own cast has begun. It stays on both screens; before, it leapt on the other one.
    //   late-<id>-host    with an aim, out of a button held in a Fireball, and the guest's game stands still over the beginning of the leap. It hears of the cast and of the place that the
    //                        host's wizard has leapt to at once. Its copy is still in the Fireball then, so it is put to that place first and leaps a picture later (no-aim
    //                        2026-12-30_12-36-03, 75.6 s); from rest it leaps in the same picture and is never put on. It still begins and goes down where the host's did. Without LeapPlaces.Begins (return at once) it leaps on from there, 1 to 5 units further.
    //   refused-UseChaosLunge-host   a tap, and the guest's copy refuses it until the mod lets it cast with the host, 0.05 s later. It stays where it is until then and begins, goes and ends as the
    //                        host's. Without the fix (CopiedCast.StandsBy: return false) it is led on by the host's lunge first and ends as much further on.
    //   runs-in-long-pictures-host   the guest's wizard runs, once as usual and once while each picture of the host's game takes 0.11 s. It is as fast on the host's screen. Without the fix
    //                        (EvenRuns.Steps: return at once) it has two thirds of its speed there, for the drag of its body takes away what the game gives it only once a picture.
    //   Two basic arcana, Earth Spike and Wind Slash, in tap-, held- and aimed-: they step forward only with an aim. Without the fix (PressFacing.DidNotStep, return at once) the other screen
    //                        shows a step of up to 1.8 units in tap- and held-, and they fail. Their player has a controller and Lock Aim off: with the mouse there is always an aim, and with
    //                        Lock Aim the strike goes by the stick for walking (MeleeAttackState.MovementCheck).
    //   aimed-<id>-<caster>  the control: with an aim it goes LeastWay units on both screens, or a leap would not be seen here.
    // at-rest-1 to -11, and each with -versus: every arcana that the game offers, once by each of the two wizards, by a plain press of somebody who stands and does not push the stick.
    //   rest-<id>-<caster>   it is cast as often on both screens, goes as far, ends at one place and looks the same way at the end. All other sweeps give an aim with every press.
    //                        Both have a controller. One has Lock Aim off and so no aim at all (the host's in co-op, the guest's in versus), the other has it on, as the game begins:
    //                        its aim is the way that it walked last. Without the fix (PressFacing.DidNotStep, return at once) the basic arcana of the first fail.
    [Scenario("no-aim", 0)]
    [Scenario("no-aim-versus", 0)]
    [Scenario("at-rest-1", 1)]
    [Scenario("at-rest-2", 2)]
    [Scenario("at-rest-3", 3)]
    [Scenario("at-rest-4", 4)]
    [Scenario("at-rest-5", 5)]
    [Scenario("at-rest-6", 6)]
    [Scenario("at-rest-7", 7)]
    [Scenario("at-rest-8", 8)]
    [Scenario("at-rest-9", 9)]
    [Scenario("at-rest-10", 10)]
    [Scenario("at-rest-11", 11)]
    [Scenario("at-rest-1-versus", 1)]
    [Scenario("at-rest-2-versus", 2)]
    [Scenario("at-rest-3-versus", 3)]
    [Scenario("at-rest-4-versus", 4)]
    [Scenario("at-rest-5-versus", 5)]
    [Scenario("at-rest-6-versus", 6)]
    [Scenario("at-rest-7-versus", 7)]
    [Scenario("at-rest-8-versus", 8)]
    [Scenario("at-rest-9-versus", 9)]
    [Scenario("at-rest-10-versus", 10)]
    [Scenario("at-rest-11-versus", 11)]
    internal sealed class NoAimProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel", Tap = "tap", Held = "held", Aimed = "aimed", Near = "near", NearHeld = "near-held", LetGo = "let-go", AimsLate = "aims-late", Late = "late", Again = "again", Refused = "refused", Runs = "runs", RunsLong = "runs-in-long-pictures", Dash = "dash", Ready = "ready", Turn = "turn";
        private const string Rest = "rest";
        private const int Parts = 11, BasicSlot = 0;
        private const float HoldSec = 0.6f; // long enough for what asks again while its button is down
        private readonly int _part; // 0 = no sweep
        private const int Slot = 2, DashSlot = 1, Fireball = 3, Tries = 3; // buttons; everybody has a Fireball there from the start
        private const float ReadySec = 10f, CastSec = 5f, TapSec = 0.1f, TurnSec = 0.12f, RestSec = 0.35f, IntoFireballSec = 0.05f;
        private const float PointerClose = 1f, NapFromSec = 0.25f, NapHeldFromSec = 0.5f;
        private const int NapMs = 250, NapLongMs = 350; // the last: Tele Strike's wizard stands for 0.17 s before it goes, and is there 0.13 s later
        private const float Lane = 8f, LaneRadius = 0.8f, NearEnough = 0.3f, OnTheSpot = 0.5f, LeastWay = 3f, LeastThrust = 0.75f, Stood = 0.2f, LeastStride = 0.4f, SamePlace = 0.15f;

        private static readonly string[] Ids = { "UseThunderDrop", "UseChaosDrop", "UseEarthJump", "UseLightningSword" };
        // A basic arcana strides at a speed of 4 as the game made them, Earth Spike at 32: 0.48 units and 1.8 to 2 (rehearsals 2026-12-30). OnTheSpot does not see the small one;
        // at rest all 32 were exactly 0 on both screens.
        private static float SpotOf(string id) => Basics.Contains(id) ? Stood : OnTheSpot;
        private const string Untested = "nothing was tested", NotOn = Untested + ", the arcana was not on both screens in time";
        private static readonly string[] Basics = { "EarthSpikeBasic", "WindSlashBasic" };
        private static readonly string[][] Kinds = Ids.Select(id => new[] { Tap, id }).Concat(Ids.Take(2).Select(id => new[] { Held, id })).Concat(new[] { new[] { Aimed, Ids[0] } })
            .Concat(Ids.Select(id => new[] { Near, id })).Concat(new[] { Ids[0], Ids[3] }.Select(id => new[] { NearHeld, id }))
            .Concat(new[] { Ids[0], Ids[3] }.SelectMany(id => new[] { new[] { LetGo, id }, new[] { AimsLate, id } }))
            .Concat(Basics.SelectMany(id => new[] { new[] { Tap, id }, new[] { Held, id }, new[] { Aimed, id } })).ToArray();

        // Only the host's: the host does not hear of its place from anybody. Not Water Slam: its wizard stands for 0.47 s before it leaps, longer than the game stands still here.
        private static readonly string[] LateIds = { "UseThunderDrop", "UseChaosDrop", "UseFlameLeap", "TeleStrike", Dash };

        // The second cast from one held button, with a Fireball between the two (HeldCasts.IsToCome): it goes back the way that the first came, so that the lane is long enough.
        private const string AgainId = "UseChaosLunge";
        private const float AgainFireballSec = 0.1f, AgainNapSec = 0.13f, AgainLateSec = 1.5f; // the last: so long after the long picture the copy has its second cast, or never makes it
        private int Wanted => _how == Again ? 2 : OnlyRuns(_how) ? 0 : 1;
        private Vector2 AimNow(int cast) => _how == Again && cast > 1 ? -_aim : _aim;
        private float _shotAt; // of the Fireball between the two

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("NoAim", true, 0);
        private BossRoomEventHandler? _room;
        private RunArcana _arcana;
        private Vector2 _from, _way, _aside, _aim, _start, _last, _began, _heads;
        private string _how = "", _looks = "";
        private int _caster, _casts;
        private bool _ready; // both had the arcana on: without that nothing of a try can be judged, and a second one waits in vain as well
        private bool _plays, _turns, _wasCasting, _held, _napped;
        private float _nappedAt;
        private float _orderedAt, _pressAt, _wasOff, _back, _led;
        private FarthestInCast _went;
        private readonly HashSet<string> _down = new HashSet<string>();

        public NoAimProof(IScenarioHost test, int part) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _part = part;
            GuestClaims.BelieveAll = true; // the guest gives itself another arcana
            InputCapture.SetScriptedProvider(Poll);
            _refuses = "";
            if (part > 0 || test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.SkillState), nameof(Player.SkillState.IsReady)), postfix: new HarmonyMethod(typeof(NoAimProof), nameof(NotYet)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerStateSync), "CastWithPress"), prefix: new HarmonyMethod(typeof(NoAimProof), nameof(NowItMay)));
        }

        // Guest: the copy of the host's wizard refuses this arcana until the mod lets it cast with the host, as at a cooldown that is over a moment later here.
        private static string _refuses = "";

        private static void NotYet(Player.SkillState __instance, ref bool __result)
        {
            if (_refuses != "" && __instance.skillID == _refuses && __instance.parent != null && __instance.parent.playerID == 0) __result = false;
        }

        private static void NowItMay() => _refuses = "";

        private static string NameOfStep(string how, string id, int caster) => how + "-" + id + "-" + NameOf(caster);

        public override Func<IEnumerable<string>> StepNames => () => _part > 0 ? Mine().SelectMany(id => new[] { 0, Guest }.Select(caster => NameOfStep(Rest, id, caster))) : Kinds.SelectMany(kind => new[] { 0, Guest }.Select(caster => NameOfStep(kind[0], kind[1], caster)))
            .Concat(LateIds.Select(id => NameOfStep(Late, id, 0))).Concat(new[] { NameOfStep(Again, AgainId, 0), NameOfStep(Refused, AgainId, 0), RunName });

        private IEnumerable<string> Mine() => Own.skillsDict.Values.Where(skill => SpellSweepProof.IsOffered(skill.skillID)).Select(skill => skill.skillID)
            .OrderBy(id => id, StringComparer.Ordinal).Where((_, index) => index % Parts == _part - 1).ToArray();

        // One of the two has it off, the other as the game begins: on.
        private bool LocksAim(int slot) => slot == 0 == Versus;

        private IEnumerator RestStep(string id, int caster)
        {
            string name = NameOfStep(Rest, id, caster), said = "", wrong = "";
            for (int i = 0; i < Tries; i++)
            {
                // What hunts a wizard must not lose it because the next step puts it elsewhere: a Magma Bomb had met it on the guest already, and on the host not yet
                // (at-rest-1-versus 2026-12-30_21-56-03, 29.0 s). And a wizard that burns is struck in the middle of its cast.
                float asked = Time.unscaledTime;
                yield return Within(BlowsSec, () => !StruckLately && !LeftLately && (Quiet() || Time.unscaledTime - asked >= QuietSec), orNot: "what still flies then, or stays, is no part of the step");
                if (LeftLately) said += $"still there: {_left}; ";
                float lost = LaneLink.HeldUp.Lost;
                yield return Cast(Rest, id, caster);
                string here = Seen(), there = GuestSays();
                string[] host = here.Split(';'), guest = there.Split(';');
                said += $"host {here}, guest {there}; ";
                wrong = !_ready ? NotOn : guest.Length != 5 ? "nothing was tested, the guest did not say that it is over" : host[0] == "0" && guest[0] == "0" ? "nothing was tested, it was cast on no screen"
                    // It looks once in a frame how far the wizard is: a dash that began in one of 0.6 s was over at the next look (at-rest-1 2026-12-30_21-53-36, 20.2 s).
                    : LaneLink.HeldUp.Lost > lost ? "nothing was tested, the host's game stood still"
                    : host[0] != guest[0] ? "it was not cast as often on both screens"
                    : Mathf.Min(Number(host[1]), Number(guest[1])) <= SamePlace && Mathf.Max(Number(host[1]), Number(guest[1])) > Stood ? "it strode on one screen and stood on the other"
                    : Mathf.Abs(Number(host[1]) - Number(guest[1])) > OnTheSpot ? "it went farther on one screen"
                    : Vector2.Distance(Read(host[2]), Read(guest[2])) > OnTheSpot ? "it ended at two places" : host[3] != guest[3] ? "it looked another way at the end" : "";
                // What the friend's step before left behind strikes in versus, and the two screens hear of a blow at two times. The press and the blow of a Water Ward crossed: the host's
                // wizard was struck 20 ms before the press came, and the guest got its cost back, as it should (at-rest-1-versus 2026-12-30_22-42-42, 116.1 s). An Air Trap met a dash that was
                // through already on its player's own screen (at-rest-4-versus 2026-12-31_00-10-38, 17.6 s: 3.11 and 5.01 units, one end), and two Chaos Minions pushed a wizard 1.5 units
                // after the guest had said where it stood (at-rest-3-versus 2026-12-31_00-08-50, 62.4 s). A trap lives for 2.5 s, a minion for 10.
                if (wrong != "" && !wrong.StartsWith(Untested, StringComparison.Ordinal) && _struckAt[caster] >= _orderedAt) wrong = $"{Untested}, it was struck on the host meanwhile, and {wrong}";
                if (!wrong.StartsWith(Untested, StringComparison.Ordinal)) break;
            }
            said += $"Lock Aim {(LocksAim(caster) ? "on" : "off")}; each: casts; farthest from where it began; end; where it looked; how it began";
            if (wrong == "") Test.Pass(name, said);
            else Test.Fail(name, $"{wrong} ({said})");
        }

        // A ward of the step before strikes once a second for 8 s. In co-op nobody strikes a friend.
        private const float QuietSec = 4f, RestReadySec = 4f, BlowsSec = 12f, BetweenBlowsSec = 1.2f;
        private readonly float[] _struckAt = { -99f, -99f }, _hadHealth = new float[2];
        private bool StruckLately => _struckAt.Any(at => Time.unscaledTime - at < BetweenBlowsSec);

        // The next step puts the two where the other one stood, and what still strikes there meets the other on one screen only: the guest's own wizard is there at once, the friend's
        // copy leaves some 0.05 s later. An Electric Aura round its own wizard (at-rest-7-versus 2026-12-31_00-18-27, 71.3 s), the flames of a Flame Shield dash (at-rest-9-versus
        // 00-34-37, 33.7 s), chaos weapons on their way (at-rest-8-versus 00-34-13, 57.8 s). Every attack names its wizard, so none is asked for by its kind.
        private const float AfterLastSec = 0.3f, LookEverySec = 0.1f; // the guest's can last a little longer
        private float _leftAt = -99f, _lookedAt = -99f;
        private string _left = "";

        private bool LeftLately
        {
            get
            {
                if (!Versus) return false;
                float now = Time.unscaledTime;
                if (now - _lookedAt >= LookEverySec)
                {
                    _lookedAt = now;
                    _left = Left();
                    if (_left != "") _leftAt = now;
                }
                return now - _leftAt < AfterLastSec;
            }
        }

        private static string Left()
        {
            string[] ours = { Wizard(0).skillCategory, Wizard(Guest).skillCategory };
            var attacks = SceneThings.All<Attack>().Where(one => one.gameObject.activeInHierarchy && one.atkInfo != null && ours.Contains(one.atkInfo.skillCategory)).Select(one => one.atkInfo.skillID);
            // Between two blows these have no attack.
            var helpers = new Component[][] { SceneThings.All<BasicMinion>(), SceneThings.All<Turret>(), SceneThings.All<Seeker>(), SceneThings.All<Snowman>(), SceneThings.All<Ward>() }
                .SelectMany(all => all).Where(one => one.gameObject.activeInHierarchy).Select(one => one.GetType().Name);
            return string.Join("+", attacks.Concat(helpers).Distinct().ToArray());
        }

        private void LookForBlows()
        {
            for (int i = 0; i < 2; i++)
            {
                float has = Wizard(i * Guest).health.CurrentHealthValue;
                if (has < _hadHealth[i]) _struckAt[i] = Time.unscaledTime;
                _hadHealth[i] = has;
            }
        }

        // Nothing flies on this screen, and nobody burns. In co-op what stays (a ward, a minion) is not waited for; in versus: LeftLately.
        private static bool Quiet() => !SceneThings.All<Projectile>().Any(one => one.gameObject.activeInHierarchy) && !SceneThings.All<MagmaBomb>().Any(one => one.gameObject.activeInHierarchy)
            // The swords of a Chaos Sword Storm fall after its cast is over (at-rest-1-versus 2026-12-30_22-28-05, 92.5 s).
            && !SceneThings.All<ChaosSwordSummon>().Any(one => one.gameObject.activeInHierarchy)
            && new[] { 0, Guest }.All(slot => Wizard(slot).dotManager.ActiveDotCount == 0);

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            yield return Until("wizards-free", 30f, () => AllFree);
            if (!FindLane())
            {
                Test.Fail("lane", "no free ground for a leap");
                yield break;
            }
            if (_part > 0)
            {
                foreach (string one in Mine())
                    foreach (int slot in new[] { 0, Guest })
                    {
                        string id = one;
                        int caster = slot;
                        yield return Only(NameOfStep(Rest, id, caster), () => RestStep(id, caster));
                    }
                yield break;
            }
            yield return ClearThePillars();
            foreach (var kind in Kinds)
                foreach (int slot in new[] { 0, Guest })
                {
                    int caster = slot;
                    string how = kind[0], id = kind[1];
                    yield return Only(NameOfStep(how, id, caster), () => Step(how, id, caster));
                }
            foreach (string one in LateIds)
            {
                string id = one;
                yield return Only(NameOfStep(Late, id, 0), () => LateStep(Late, id));
            }
            yield return Only(NameOfStep(Again, AgainId, 0), () => LateStep(Again, AgainId));
            yield return Only(NameOfStep(Refused, AgainId, 0), () => LateStep(Refused, AgainId));
            yield return Only(RunName, RunStep);
        }

        // The first ball of a run burst at the pillars of ice that stood in its way, and every later one flew through to the wall, for they were broken. When the guest's game stood still
        // over that first ball, the host's word that they had broken was there before its own ball, and this flew through too: 3.5 units further (no-aim 2026-12-30_23-51-11, 34.6 s).
        private IEnumerator ClearThePillars()
        {
            foreach (var pillar in Pillars().ToList())
                pillar.health.TakeDamage(new AttackInfo { skillID = "NoAimTest", damage = 99999, attackerPosition = _from });
            Order(Clear, "0");
            bool gone = false;
            yield return Within(ReadySec, () => gone = !Pillars().Any() && GuestSays() == Ready, orNot: "a pillar that still stands makes the test fail in the next line");
            if (!gone) Test.Fail("pillars", $"{Pillars().Count()} pillars still stand here, the guest says \"{GuestSays()}\"");
            yield return Wait(0.5f); // what broke has flown away
        }

        private const string Clear = "clear";

        private static IEnumerable<Destructible> Pillars() => PropSync.Standing().Where(prop => prop is Icicle);

        private IEnumerator Step(string how, string id, int caster)
        {
            string name = NameOfStep(how, id, caster), said = "", wrong = "";
            for (int i = 0; i < Tries; i++)
            {
                yield return Cast(how, id, caster);
                if (!_ready)
                {
                    wrong = NotOn;
                    break;
                }
                string here = Seen(), there = GuestSays();
                said += $"host {here}, guest {there}; ";
                string[] host = here.Split(';'), guest = there.Split(';');
                string own = caster == 0 ? here : there;
                wrong = guest.Length != 5 ? "nothing was tested, the guest did not say that it is over" : host[0] != "1" || guest[0] != "1" ? "nothing was tested, it was not cast once on both screens"
                    : Holds(how) && !own.EndsWith("held", StringComparison.Ordinal) ? "nothing was tested, it did not wait for the end of the Fireball" : "";
                if (wrong != "") continue;
                float[] far = { Number(host[1]), Number(guest[1]) };
                if ((how == Near || how == NearHeld) && far[caster == 0 ? 0 : 1] > OnTheSpot)
                {
                    wrong = "nothing was tested, the pointer was not close as its player's own wizard asked";
                    continue;
                }
                bool leaps = how == Aimed || how == LetGo;
                float least = id == Basics[1] ? LeastStride : id == Ids[3] || Basics.Contains(id) ? LeastThrust : LeastWay; // Lightning Sword only thrusts: 0.95 to 1.27 units with an aim, none without
                if (leaps && far[caster == 0 ? 0 : 1] < least)
                {
                    wrong = "nothing was tested, with an aim it did not leap on its player's own screen";
                    continue;
                }
                if (leaps && far.Any(f => f < least)) wrong = "with an aim it did not leap on both screens";
                else if (!leaps && far.Any(f => f > SpotOf(id))) wrong = "it did not stay on the spot";
                else if (Vector2.Distance(Read(host[2]), Read(guest[2])) > SpotOf(id)) wrong = "it ended at two places";
                else if (host[3] == "" || host[3] != guest[3]) wrong = "it looked another way";
                break;
            }
            said += "each: casts; farthest from where it began; end; where it looked; begun by a press or a held button";
            if (wrong == "") Test.Pass(name, said);
            else Test.Fail(name, $"{wrong} ({said})");
        }

        private const string RunName = RunsLong + "-host";
        private const float RunSec = 0.9f, RunOverSec = 0.5f, LeastSpeed = 5f, LeastShare = 0.85f, OnItsWay = 0.05f;
        private const int LongPictureMs = 110, LeastPlaces = 4;
        private readonly List<Vector3> _places = new List<Vector3>(); // of the runner in each picture of this game, and when
        private static bool OnlyRuns(string how) => how == Runs || how == RunsLong;

        // The guest's wizard on the host's screen, where nothing corrects it: from the picture in which it is on its way until it stops.
        private float RunSpeed()
        {
            if (_places.Count < LeastPlaces) return 0f;
            Vector3 first = _places[0], last = _places[_places.Count - 1];
            return Vector2.Distance(first, last) / Mathf.Max(last.z - first.z, 0.001f);
        }

        private IEnumerator RunStep()
        {
            string said = "", wrong = "";
            for (int i = 0; i < Tries; i++)
            {
                yield return Cast(Runs, Dash, Guest);
                float even = RunSpeed();
                bool ready = _ready;
                yield return Cast(RunsLong, Dash, Guest);
                float slow = RunSpeed();
                if (!_ready || !ready)
                {
                    wrong = "nothing was tested, the two were not ready in time";
                    break;
                }
                said += $"{even:F2} units a second, {slow:F2} with pictures of {LongPictureMs} ms ({_places.Count} of them); ";
                wrong = even < LeastSpeed || slow <= 0f ? "nothing was tested, it did not run long enough" : "";
                if (wrong != "") continue;
                if (slow < LeastShare * even) wrong = "it ran slower in long pictures";
                break;
            }
            if (wrong == "") Test.Pass(RunName, said);
            else Test.Fail(RunName, $"{wrong} ({said})");
        }

        // Where it began and where it goes down, as the cast begins, on both screens.
        private IEnumerator LateStep(string how, string id)
        {
            string name = NameOfStep(how, id, 0), said = "", wrong = "";
            bool again = how == Again;
            for (int i = 0; i < Tries; i++)
            {
                yield return Cast(how, id, 0);
                string times = Wanted.ToString();
                if (!_ready)
                {
                    wrong = NotOn;
                    break;
                }
                string here = SeenLate(), there = GuestSays();
                said += $"host {here}, guest {there}; ";
                string[] host = here.Split(';'), guest = there.Split(';');
                // The host's second cast came, and so did the guest's long picture: a copy that never makes that cast is the fault itself, not a try that did not come about
                // (rehearsals 2026-12-31_04-10 to 04-26 said that nothing was tested, and so did the counter-proof).
                if (again && guest.Length == 8 && host[0] == times && guest[7] == Napped && guest[0] != times)
                {
                    wrong = $"the copy made {guest[0]} of its {times} casts";
                    break;
                }
                wrong = guest.Length != (again ? 8 : 7) ? "nothing was tested, the guest did not say that it is over"
                    : again && host[0] != times ? $"nothing was tested, the host's own wizard did not cast {times} times"
                    : again && guest[7] != Napped ? "nothing was tested, the guest's long picture did not come"
                    : host[0] != times || guest[0] != times ? $"nothing was tested, it was not cast {times} times on both screens"
                    : "";
                if (wrong != "") continue;
                // First: a copy that begins elsewhere is the fault itself, also if the mod did not see that it had been put on (Chaos Drop, rehearsal 2026-12-30_12-54-10).
                if (Vector2.Distance(Read(host[1]), Read(guest[1])) > OnTheSpot) wrong = "it began at two places";
                else if (Number(guest[3]) <= OnTheSpot)
                {
                    wrong = "nothing was tested, the host's wizard was not under way as the copy's cast began";
                    continue;
                }
                else if (Vector2.Distance(Read(host[2]), Read(guest[2])) > OnTheSpot) wrong = "it went for two places";
                else if (Vector2.Distance(Read(host[4]), Read(guest[4])) > OnTheSpot) wrong = "it ended at two places";
                else if (Number(guest[5]) > OnTheSpot) wrong = "it jumped back on its way";
                else if (Number(guest[6]) > OnTheSpot) wrong = "it was led on before its cast began";
                break;
            }
            said += "each: casts; where it began; where it went for (Thunder Drop: where its field lies); how far on the host's was by then; end; the farthest step back on its way; how far it was led before its cast began";
            if (wrong == "") Test.Pass(name, said);
            else Test.Fail(name, $"{wrong} ({said})");
        }

        private const string Napped = "long picture";
        private string SeenLate() => $"{_casts};{Text(_began)};{Text(_heads)};{Text(_wasOff)};{Text(_last)};{Text(_back)};{Text(_led)}";

        // The dash is the wizard's own: only the arcana is put on for a step.
        private int CastButton => _arcana.Id == Dash ? DashSlot : _part == 0 ? Slot : Known.isBasic ? BasicSlot : Known.isDash ? DashSlot : Slot;
        private Player.SkillState Known => Own.skillsDict[_arcana.Id];
        private bool Wears(Player wizard) => _arcana.Id == Dash || PlayerConfigSync.Is(wizard.assignedSkills[CastButton], _arcana);

        private static bool Holds(string how) => how == Held || how == NearHeld || how == LetGo || how == AimsLate || how == Late || how == Again;
        // Both change something as the own cast begins, while the other game stands still.
        private static bool Naps(string how) => how == Near || Holds(how);

        // All is said as it goes along.
        protected override void Judge(bool isHost) => _plays = false;

        private IEnumerator Cast(string how, string id, int caster)
        {
            yield return Until("wizards-free", 30f, () => AllFree);
            PlaceEverywhere(Wizard(caster), _from);
            PlaceEverywhere(Wizard(Guest - caster), _aside);
            string[] what = { caster.ToString(), Text(_from), Text(_way), Say.Placed[Guest].ToString(), how, id };
            Order("arm", what);
            _ready = false;
            // In versus a last blow can still push a wizard off its place, 3 units (at-rest-1-versus 2026-12-30_22-12-52): the next try puts it there again.
            yield return Within(_part > 0 ? RestReadySec : ReadySec, () => _ready = HostSays(Ready) && GuestSays() == Ready, orNot: "without it the try is not judged, and the step fails if none was ready");
            if (!_ready) yield break;
            // After its turn the player's own wizard can be ahead of the host's and be pulled back while it casts: 0.6 units that no aim had made (no-aim 2026-12-30_11-37-35).
            Order(Turn, what);
            // In the sweep a try that did not come about is no try: RestStep makes another, and fails if none did.
            string orNot = _part > 0 ? "the try is not judged, and the step fails if none came about" : "";
            bool stands = false;
            yield return Within(ReadySec, () => stands = GuestSays() is string at && at != "" && IsFree(Wizard(caster)) && Vector2.Distance(Read(at), Wizard(caster).transform.position) <= SamePlace, orNot);
            if (_part > 0 && !stands)
            {
                _ready = false;
                yield break;
            }
            Order("cast", what);
            yield return Within(CastSec, () => _casts >= Wanted && IsFree(Wizard(caster)) && GuestSays() != "", orNot);
            yield return Wait(0.3f);
        }

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        // Free ground for a leap, along one of the four ways that a wizard can look, and a place for the other wizard beside it.
        private bool FindLane()
        {
            var arena = Versus ? PvpMatchEnd.Controller : null;
            Vector2 middle = arena != null ? 0.5f * (VersusPlaces.Of(arena, 0) + VersusPlaces.Of(arena, Guest))
                : (Vector2)_room!.transform.Find("BossSpawnPosition").position;
            for (float away = 0f; away <= 9f; away += 1.5f)
                for (int from = 0; from < 360; from += 30)
                {
                    _from = middle + Turned(Vector2.right, from) * away;
                    if (!IsFreeWay(middle, _from, 0.1f)) continue;
                    for (int angle = 0; angle < 360; angle += 90)
                    {
                        _way = Turned(Vector2.right, angle);
                        if (!IsFreeWay(_from, _from + Lane * _way, LaneRadius)) continue;
                        for (int behind = 90; behind <= 270; behind += 30)
                        {
                            _aside = _from + 5f * Turned(_way, behind);
                            if (IsFreeWay(_from, _aside, 0.5f)) return true;
                        }
                    }
                }
            return false;
        }

        private static Vector2 Turned(Vector2 way, float degrees) => Quaternion.Euler(0f, 0f, degrees) * way;

        private static bool IsFreeWay(Vector2 from, Vector2 to, float radius) => Physics2D.CircleCast(from, radius, to - from, Vector2.Distance(from, to),
            ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        private static string Text(float number) => number.ToString("0.##", CultureInfo.InvariantCulture);
        private static string Text(Vector2 at) => Text(at.x) + "," + Text(at.y);
        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private static Vector2 Read(string text)
        {
            string[] n = text.Split(',');
            return new Vector2(Number(n[0]), Number(n[1]));
        }

        // The sweep asks for the look at the end: a wizard that spins shows more of it on one screen than on the other.
        private string Looks => _part == 0 ? _looks : _looks.Substring(_looks.LastIndexOf('>') + 1);
        private string Seen() => $"{_casts};{Text(_went.Far)};{Text(_last)};{Looks};{(_held ? "held" : "pressed")}";

        // order: number, stage, slot of the caster, its place, which way it looks, how often the guest's wizard was placed, how, which arcana
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest }) KeepAlive(Wizard(slot).health, _survive, true);
            LookForBlows();
            if (order[1] == Clear)
            {
                if (!Test.IsHostRole && !Pillars().Any()) Answer(order, Ready);
                return;
            }
            if (isNew)
            {
                _caster = int.Parse(order[2]);
                _aim = Read(order[4]);
                _how = order[6];
                _arcana = new RunArcana { Id = order[7] };
                _plays = order[1] == "cast";
                _places.Clear();
                _refuses = _plays && _how == Refused && !Test.IsHostRole ? _arcana.Id : "";
                _turns = order[1] == Turn;
                _wasCasting = _held = _napped = false;
                _casts = 0;
                _looks = "";
                _pressAt = _back = _led = _shotAt = 0f;
                _went = new FarthestInCast();
                _orderedAt = now;
                _down.Clear();
            }
            if (isNew) UseOptionsFor(_arcana.Id);
            var wizard = Wizard(_caster);
            Vector2 at = wizard.transform.position;
            if (_turns)
            {
                if (!Test.IsHostRole && now - _orderedAt >= TurnSec + RestSec && IsFree(wizard)) Answer(order, Text(at));
                return;
            }
            // Where it stands on both screens. As its cast begins it can be under way already: after a standstill the copy is first put where the host's has leapt to (no-aim 2026-12-30_11-43-56).
            if (isNew) _start = at;
            if (order[1] == "arm")
            {
                _last = at;
                if (isNew && _caster == InputCapture.LocalSlot && !Wears(wizard)) Equip();
                if (!Test.IsHostRole && PlacedHere.ToString() != order[5]) return;
                if (!AllFree || !Wears(wizard) || Vector2.Distance(at, Read(order[3])) > NearEnough) return;
                wizard.cooldownManager.ResetCooldowns();
                Answer(order, Ready);
                return;
            }
            if (OnlyRuns(_how))
            {
                float since = now - _orderedAt;
                if (Test.IsHostRole)
                {
                    if (wizard.fsm.currentStateName == "Run" && Vector2.Distance(at, _start) > OnItsWay) _places.Add(new Vector3(at.x, at.y, Time.time));
                    if (_how == RunsLong && since < RestSec + RunSec + RunOverSec) LaneLink.Nap(LongPictureMs);
                }
                else if (since > RestSec + RunSec + RunOverSec && IsFree(wizard)) Answer(order, Text(at));
                return;
            }
            // The press and where the pointer went after it come at once.
            if (_how == Again && _shotAt == 0f && _casts == 1 && PlayerStateSync.CastingSlot(wizard) == Fireball)
            {
                _shotAt = now;
                _start = at;
            }
            if (!_napped && Naps(_how) && _caster != InputCapture.LocalSlot
                && (_how == Again ? _shotAt > 0f && now - _shotAt >= AgainNapSec : now - _orderedAt >= (_how == Near ? NapFromSec : NapHeldFromSec))
                && !(Holds(_how) && LaneLink.HasABallInTheHand(wizard)))
            {
                _napped = true;
                LaneLink.Nap(_how == Late && _arcana.Id == LateIds[3] ? NapLongMs : NapMs);
                _nappedAt = Time.unscaledTime;
            }
            bool casting = PlayerStateSync.CastingSlot(wizard) == CastButton;
            if (!casting && _casts == Wanted - 1 && (_how != Again || _shotAt > 0f)) _led = Mathf.Max(_led, Vector2.Distance(at, _start));
            if (casting && !_wasCasting)
            {
                _casts++;
                if (!Test.IsHostRole && _casts == Wanted) _led = Mathf.Max(_led, LeapPlaces.WasOff[_caster]); // in the very frame in which it began
                _began = LeapPlaces.Began[_caster];
                // By then the host's was so far on. Without WizardCopies.Hear asking HeldCasts.IsToCome the copy had been put there.
                _wasOff = Test.IsHostRole ? 0f : Mathf.Max(LeapPlaces.WasOff[_caster], Vector2.Distance(WizardCopies.HostsPlace(_caster), _began));
                _heads = LeapPlaces.HeadsFor(wizard);
                _held = _pressAt > 0f && now - _pressAt > IntoFireballSec;
            }
            // Not in its first frame: the look is the game's, and a word that comes in that frame is shown in the next.
            else if (casting && !_looks.EndsWith(wizard.facingDirection.ToString(), StringComparison.Ordinal)) _looks += (_looks == "" ? "" : ">") + wizard.facingDirection;
            if (casting && _wasCasting) _back = Mathf.Max(_back, Vector2.Dot(_last - at, AimNow(_casts))); // not in its first frame, in which a copy is put to its beginning
            _wasCasting = casting;
            _went.See(casting, Vector2.Distance(at, _start));
            _last = at;
            bool never = _how == Again && _napped && now - _nappedAt >= AgainLateSec;
            if (!Test.IsHostRole && (_casts >= Wanted || never) && IsFree(wizard))
                Answer(order, _how == Again ? SeenLate() + ";" + (_napped ? Napped : "") : _how == Late || _how == Refused ? SeenLate() : Seen());
        }

        // For this run only, never saved. The others keep the mouse: some of them have the pointer close.
        private void UseOptionsFor(string id)
        {
            bool stick = _part > 0 || Basics.Contains(id);
            ChaosInputDevice.lockControllerAim = _part > 0 ? LocksAim(InputCapture.LocalSlot) : !stick;
            if (Own != null && Own.inputDevice != null)
                Own.inputDevice.inputScheme = stick ? ChaosInputDevice.InputScheme.Gamepad : ChaosInputDevice.InputScheme.Keyboard;
        }

        private void Equip()
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, CastButton, _arcana);
            // The arcana asked for can be the signature of before: then the two change places, and nobody would have one any more. A player always has one, and Dragon Grade
            // throws without it, as in the original game (UseDragonGrade.HandleSkillLoss, at-rest-1 2026-12-30_21-20-20).
            if (_part > 0) arcana[Fireball] = new RunArcana { Id = arcana[Fireball].Id, Upgraded = true, Signature = true };
            PlayerConfigSync.GiveArcana(Own, arcana, new RunArcana { Id = "" });
            PlayerConfigSync.Hurry();
        }

        // The caster turns by a step that way and stands. Then, by the next order, its player presses, with the stick at rest (but for "aimed").
        private InputState Poll()
        {
            var state = new InputState();
            if (!_plays && !_turns || _caster != InputCapture.LocalSlot || Own == null) return state;
            float since = Time.unscaledTime - _orderedAt;
            if (_turns)
            {
                if (since < TurnSec) state.MoveVector = _aim;
                return state;
            }
            if (OnlyRuns(_how))
            {
                if (since >= RestSec && since < RestSec + RunSec) state.MoveVector = _aim;
                return state;
            }
            if (_how == Aimed || _how == Late || _how == Refused || _how == Again || _how == Near || _how == NearHeld || _how == (_casts == 0 ? LetGo : AimsLate)) state.AimVector = AimNow(_casts + 1);
            if (_how == Rest && LocksAim(_caster)) state.AimVector = _aim; // the way that it walked last (ChaosInputDevice.GetAimVector)
            if (_how == Near ? _pressAt == 0f : _how == NearHeld && _casts == 0) state.MouseDistance = PointerClose;
            float press = RestSec;
            bool holds = Holds(_how);
            if (_how == Again)
            {
                Button(state, CastButton, since >= press && _casts < Wanted);
                Button(state, Fireball, since >= press + AgainFireballSec && _shotAt == 0f);
                return state;
            }
            if (holds)
            {
                Button(state, Fireball, since >= press && since < press + TapSec);
                press += IntoFireballSec;
            }
            Button(state, CastButton, since >= press && (holds ? _casts == 0 : since < press + (_how == Rest && !Known.isBasic && !Known.isDash ? HoldSec : TapSec)));
            return state;
        }

        private void Button(InputState state, int skill, bool down)
        {
            string button = InputCapture.GameplayActions[skill];
            if (down)
            {
                state.HeldButtons.Add(button);
                if (!_down.Add(button)) return;
                state.PressedButtons.Add(button);
                if (skill == CastButton) _pressAt = Time.unscaledTime;
            }
            else if (_down.Remove(button)) state.ReleasedButtons.Add(button);
        }

        protected override void EachFrame()
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == Room) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
        }
    }
}
#endif
