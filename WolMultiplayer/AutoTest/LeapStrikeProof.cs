#if DEBUG
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // leap-strike   lancers leap ten units, and the guest's copies come down 0.05 s too early, as in playthrough-earth 2026-12-27_14-10-38, 665.4 s
    //   leaps            every lancer struck on both screens, after a long leap, and the guest's after a shorter one than the host's
    //   strikes-there    in the middle of all tries the lance came up where the host's did
    // A leap takes always as long, so a short one is slow: over 4.5 units a lancer makes 9 units a second, over 9 units 19. With short
    // ones the lance was only 0.5 units off without the fix, and the test passed (2026-12-27_19-15-12). So the lancer leaps past the wizards.
    // They go back to their places before each try: a blow had thrown them to the edge of a pit, and the next lancer woke up over it.
    // At the newest told place, one message old, it was up to 1.3 units off (2026-12-27_19-27-26): it goes by start and goal now.
    // There are no enemies in versus.
    // The bosses are shown 0.25 s late, the most that the mod lets a copy be. With 0.15 s the fire boss was a whole unit off in 3 of 10 tries only: he
    // leaps to 2.5 units before the wizard, so his leaps are short and slow (2026-12-27_21-38-27).
    //
    // Then landings, the guest's copy shown 0.15 s later than its state runs, as one that began late (EnemyNetId.Late). A try counts only if the
    // copy was shown a whole unit or more from the host's place as it landed: without the calculation it would strike there.
    //   super-lancer, earth-boss, fire-boss   their landing is where the host's is; the fire boss's three waves begin there
    //   cut-by-blow, cut-by-death   a lancer's leap ends at three quarters on the host; what the landing leaves is there on the guest's screen too
    //   flies-on         the body of one that died in its leap flies on to the goal of the leap, on the guest's screen too, and lies where the host's lies.
    //                    Without the fix (EnemyStateSync.Die: add "|| leap.ignoreLineLerpPosition" to the second line about leap): 1.0 to 1.5 units apart
    //   leap-held        a frost lancer dies in its leap. The guest's copy waits for the word of the death, and its picture stays at the beginning meanwhile.
    //                    Without the fix (EnemyStateSync.HoldPut: return at once): it ran on for as long as it waited
    //   lands-in-a-long-frame   a frost lancer lands, which puts its picture to the end, and that frame takes 0.1 s on the guest's screen. The copy waits in it, as news may lie
    //                    unread, and its picture stays at the end. Without the fix (EnemyStateSync.HoldPut: remove anim.Update): it is at the beginning again
    //   slam-not-begun-blow, -death   a wind lancer leaps up, hangs there and comes down on somebody. The host's ends while it still hangs, the copy has
    //                    begun to come down already: the wind comes up where the host's lancer was (playthrough-earth 2026-12-28_17-42-27, 673.2 s).
    //                    How far the copy's leap was is worked out from its clock: its body goes by the host's places and hangs with it. The copy comes down more
    //                    slowly here, and the host's is cut later: 34 ms after its take-off the copy had only just jumped, and no try counted (2026-12-28_21-56-55)
    //                    Without the fix: in LeapPlace.At remove the line with HadNotSetOff
    //   glides           no leaper jumps on the guest's screen: from picture to picture no further than its speed allows, until 0.3 s after its landing,
    //                    also one that dies or is struck in the air. The result names the worst picture. Without the fix (EnemyStateSync.BeginsOnTheWay:
    //                    remove the FliesOn part): 2.9 to 3.6 units in the picture in which a blow meets it
    //
    //                    In each leap of the super lancer one picture of the guest takes 0.1 s, so that two messages come at once
    //   second-blow-goes-on   two blows 0.08 s apart throw a lancer: the guest's copy goes on through the second as the host's does, and does not stand still in the middle of its way.
    //                    Without the fix (StrikeHold.FliesOn: only inTheAir): it jumps ahead in one picture and stands for one to three, in every try
    //   pushes-nobody    a lancer that is cut in its leap takes no wizard along on the guest's screen. It comes down between them, and the
    //                    dead body's last way led through the guest's own (3.2 units, 2026-12-27_21-55-51). One that lives did so too after a blow, 0.1 to 1.04 units:
    //                    how deep the first step took it into the wizard was chance (2027-01-02_10-25-52). The limit was 1 and hid that. The result names each try.
    //                    It can be played alone: then it is the five blows of cut-by-blow. Without the fix: in EnemyStateSync.ClientDrive remove   BehindItsBlow(netId, b, now);
    //
    // Without the fix for pushes-nobody: in EnemyStateSync.Die remove   netId.Glides = true;   For the pictures of 0.1 s: in EnemyStream.cs,
    // CatchUp = 1e9f. Then glides fails.
    // Without the fix: in LeapStrike.cs, ToHostsPlace: remove   enemy.transform.position = new Vector3(at.x, at.y, shown.z);
    // Expected then: strikes-there and the five landings fail with about one unit or more, leaps and glides pass.
    // glides does not need that calculation: the body is put right after it in any case, before the picture is drawn. For glides: in
    // EnemyStateSync.cs, ShowBody, let ShownLate be netId.Late at once. It fails then, where the blow ends a leap.
    // Or let EnemyStateSync.Die put the body at the place of the death at once (PutBody): 3.95 units too far in 2026-12-27_21-38-27.
    [Scenario("leap-strike")]
    internal sealed class LeapStrikeProof : SweepSession, IAutoTestScenario
    {
        private const string PushesNobody = "pushes-nobody", PushedByTheBlow = "cut-by-blow", StrikesThere = "strikes-there", LongLanding = "lands-in-a-long-frame", SecondBlow = "second-blow-goes-on";

        // The checks that have tries of their own. The others are asked of what all of these showed, in the whole test only.
        public override System.Func<IEnumerable<string>> StepNames => () => _landings.Select(one => one.Name).Concat(new[] { PushesNobody, LongLanding, SecondBlow, StrikesThere });
        public override string WhyNotOften => "each step has its tries already";

        private bool Plays(Landing one) => Test.Wants(one.Name) || one.Name == PushedByTheBlow && Test.Wants(PushesNobody);

        protected override string OwnTries => "only leaps that struck on both screens are counted, and a fixed number is asked for";

        private const string Scene = "IceBossLevel", Prefab = "Lancer", Leap = "NeutralLancerLeapAttack";
        private const int Tries = 9;
        private const float Early = 0.05f, Away = 8f, Past = 5f, Aside = 1.5f, AwakeSec = 0.5f, LimitSec = 10f, SettleSec = 0.5f;
        private const float Farthest = 0.6f; // such a leap makes one unit in 0.05 s
        private const float FarLeap = 8f, IsEarly = 0.03f; // else a try shows nothing, and is done again
        private const int MostTries = 2 * Tries;

        private sealed class Landing
        {
            public string Name = "", Prefab = "", Room = "";
            public System.Type State = typeof(Lancer.LancerLeapAttackState);
            public bool Kill, Waves;
            public float BodyLate = BodyLateSec;
            public bool BeforeSlam => Prefab == TwoLeaps;
            public bool Cut => Prefab == LeapStrikeProof.Prefab || BeforeSlam || Held;
            public bool Held; // asks for the picture too
            public readonly List<float> Off = new List<float>();
            public readonly List<string> Notes = new List<string>();
        }

        private readonly Landing[] _landings =
        {
            new Landing { Name = "cut-by-blow", Prefab = Prefab },
            new Landing { Name = "cut-by-death", Prefab = Prefab, Kill = true },
            new Landing { Name = "cut-by-death-held", Prefab = "FrostLancer", State = typeof(FrostLancer.FrostLancerIceWaveState), Kill = true, Held = true },
            new Landing { Name = "slam-not-begun-blow", Prefab = TwoLeaps, State = typeof(WindLancer.WindLancerWindSlamState) },
            new Landing { Name = "slam-not-begun-death", Prefab = TwoLeaps, State = typeof(WindLancer.WindLancerWindSlamState), Kill = true },
            new Landing { Name = "super-lancer", Prefab = "SuperLancer", State = typeof(SuperLancer.SuperLancerRainLanceState) },
            new Landing { Name = "earth-boss", Room = "EarthBossLevel", BodyLate = MostLateSec, State = typeof(EarthBoss.EarthBossLeapAttackState) },
            new Landing { Name = "fire-boss", Room = "FireBossLevel", BodyLate = MostLateSec, State = typeof(FireBoss.FireBossHeelDropState), Waves = true },
        };
        private const string TwoLeaps = "WindLancer";
        private const float CutBeforeSlam = 0.25f; // of about 0.6 s in the air: the guest's slam has to be under way
        private const float SlamSec = 0.1f, SlowSlamSec = 0.4f; // the game's, and the copy's: else it is down again before it hears of the blow
        private const int LandingTries = 5, BossWaves = 3;
        private const float BodyLateSec = 0.15f, MostLateSec = 0.25f, CutAt = 0.75f, ShownOff = 1f, IntroSec = 60f, BossAway = 8f, LeastBossAway = 6f;
        private const string Stun = "Hurt";
        // A copy that catches up goes at one and a half times its speed (EnemyStateSync.LateChange), and the places it goes by are up
        // to a physics step too early or too late in every message of 0.05 s.
        private const float Fastest = 1.5f * 1.5f, Slack = 0.5f, WatchSec = 0.3f;

        private static float _bodyLate; // guest: the copy is shown that much later than its state runs
        private static Vector2 _shown; // where the leaper was shown as it landed, or, for two leaps in one, was by its own clock
        private static Vector2? _landed, _wave;
        private static bool _wasCut;
        private static int _shownIn = -1; // the frame of that
        private static int _waves;
        private static ThrownItem? _leaper; // guest: watched
        private const float NapSec = 0.1f, NapAfterSec = 0.2f, MostPushed = 0.1f;
        private static float _napAt = float.PositiveInfinity, _pushed;
        private static readonly Vector2[] _stood = new Vector2[2]; // guest: the wizards as the leaper took off
        private static readonly bool[] _struckDown = new bool[2];  // guest: and who was struck since. The ice wave of a frost lancer throws both on every screen, 5.05 units (2026-12-30_07-02-23)
        private float _mostPushed;
        private int _pushTries;
        private readonly List<string> _pushes = new List<string>();
        private static float _speed, _watchUntil, _drawnTime, _tooFar;
        private static Vector2? _drawn;
        private static string _farthestAt = "", _furthestAt = "";
        private static int _pictures, _frame;
        private int _allPictures;
        private float _furthest = float.NegativeInfinity;

        private static Vector2? _struck; // on this screen
        private static float _begun, _ran; // how long the leap took until then
        private Vector2 _home, _up; // where the host's wizard stands, and the way to the lancer
        private readonly List<float> _off = new List<float>();
        private readonly List<string> _missing = new List<string>(), _useless = new List<string>();

        public LeapStrikeProof(IScenarioHost test) : base(test, false)
        {
            var leap = typeof(Lancer.LancerLeapAttackState);
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(leap, "CreateLanceStrike"), postfix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(Strikes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(leap, "OnEnter"), postfix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(Begins)));
            foreach (var state in _landings.Select(one => one.State).Distinct())
            {
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, "OnLanding"),
                    prefix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(IsShown)) { priority = Priority.First }, // before the mod's
                    postfix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(Lands)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(state, "OnEnter"), postfix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(IsLate)));
            }
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FireBoss.FireBossHeelDropState), "CreateCombustionWave"),
                prefix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(MakesWave)));
            _hurries = !test.IsHostRole;
            if (test.IsHostRole) return;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WindLancer.WindLancerWindSlamState), "Update"), prefix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(SlamsSoon)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), "InitThrow"),
                prefix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(SlamsSlowly)), postfix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(TakesOff)));
            Camera.onPreCull += Draws;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AttackBeats), "AwaitsDeath"), postfix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(Waits)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Lancer.LancerLeapAttackState), "OnExit"), prefix: new HarmonyMethod(typeof(LeapStrikeProof), nameof(Ends)));
        }

        private static bool _hurries;

        private static Transform? _body; // of the last leaper
        private static Vector2 _lay, _hitAt;
        private static int _waited; // guest: frames in which the copy waited for the word of its death
        private static float _ranOnMs; // guest: the picture of the leap by then, beyond one frame
        private readonly List<float> _flew = new List<float>(), _apart = new List<float>();
        private readonly List<string> _held = new List<string>();
        private int _heldLeaps, _ranOn;
        // A frost lancer comes down that far before its goal. That was 0.75 units from the guest's wizard, and the host's game pushed the body out of him by 0.3 to 0.4 units, but the copy passes
        // through wizards (2026-12-30_07-02-23).
        private const float StopsShort = 2.5f;
        // The guest's wizard stands on the other side of the host's then. Behind him, the ice wave struck him in three tries of ten and threw him to 0.02 to 0.07 units from where the lancer
        // came down, and the host's game pushed the body out of him by 0.6 units (2026-12-30_07-18-28).
        private Vector2 GuestsPlace(Landing one) => _home + (one.Held ? Aside : -Aside) * _up;
        private const float FliesOn = 0.5f, LieTogether = 0.3f, MostRanOnMs = 5f;

        private const int ThrowTries = 5, MostStood = 1; // a message that came late can make one stand
        private const float ThrowsAway = 3.5f, Push = 30f, BetweenBlows = 0.08f, StillThrown = 8f, SlideSec = 0.7f, Still = 0.02f, Moves = 0.1f;
        private static Enemy? _thrown; // guest: watched, a lancer that is struck twice
        private static int _blows, _lastBlow;
        private static Vector2 _thrownAt;
        private static readonly List<float> _thrownSteps = new List<float>(); // guest: in each picture since the second blow
        private readonly List<string> _throws = new List<string>();
        private int _thrownTries, _stoodStill;

        // Guest, in every picture.
        private static void WatchesTheThrown()
        {
            if (_thrown == null || !(EnemyStateSync.PuppetOf(_thrown) is EnemyNetId copy)) return;
            Vector2 at = _thrown.transform.position;
            if (_thrown.fsm.currentStateName == Stun)
            {
                if (copy.AppliedSeq != _lastBlow) _blows++;
                _lastBlow = copy.AppliedSeq;
                if (_blows > 1) _thrownSteps.Add(Vector2.Distance(at, _thrownAt));
            }
            _thrownAt = at;
        }

        // In how many pictures it stood and went on after that.
        private static int StoodInTheThrow()
        {
            int last = _thrownSteps.FindLastIndex(step => step > Moves);
            return _thrownSteps.Where((step, i) => i < last && step < Still).Count();
        }

        private static string OfTheThrown => Text(_blows, StoodInTheThrow(), _thrownSteps.Count == 0 ? 0f : _thrownSteps.Max());

        private static bool Stands(Enemy lancer) => lancer != null && lancer.fsm != null && lancer.fsm.currentStateName != "Dead";

        // At the end of a try. One that was cut by its death is dead already, and on a slow computer its body is gone by now (2026-12-30_09-31-43, 67.2 s).
        private static void GetsRidOf(Enemy lancer)
        {
            if (!Stands(lancer)) return;
            lancer.health.invulnerable = false;
            lancer.health.TakeDamage(new AttackInfo { skillID = "LeapStrike", damage = 99999 });
        }

        private IEnumerator TryThrow()
        {
            yield return TakePlaces(_home, _home - Aside * _up, 0f);
            var lancer = Enemy.Spawn(Prefab, (Vector3)(_home + ThrowsAway * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(lancer);
            yield return Wait(AwakeSec);
            Order("watch");
            yield return Until("guest-watches", LimitSec, () => GuestSays() == "watches");
            lancer.health.invulnerable = false;
            var blow = new AttackInfo { skillID = "LeapStrike", damage = 1, canHitStun = true, knockbackVector = Push * _up };
            lancer.health.TakeDamage(new AttackInfo(blow));
            yield return Wait(BetweenBlows);
            if (!Stands(lancer))
            {
                _throws.Add("it was gone before the second blow"); // proves nothing, and is not counted: played again
                yield break;
            }
            float speed = lancer.rigidbody2D.velocity.magnitude;
            lancer.health.TakeDamage(new AttackInfo(blow));
            yield return Wait(SlideSec);
            Order("thrown");
            yield return Until("guest-answers", LimitSec, () => GuestSays() != "");
            string[] says = GuestSays().Split(',');
            _throws.Add(string.Format(CultureInfo.InvariantCulture, "{0:F0} units a second, guest {1}", speed, GuestSays()));
            if (says.Length == 3 && Number(says[0]) == 2f && speed >= StillThrown)
            {
                _thrownTries++;
                if (Number(says[1]) > 0f) _stoodStill++;
            }
            GetsRidOf(lancer);
            yield return Wait(SettleSec);
        }

        protected override void EachFrame()
        {
            if (_body != null) _lay = _body.position;
        }

        private static void Waits(IState? state, bool __result)
        {
            if (__result && state is FrostLancer.FrostLancerIceWaveState leap && LancerJump.Jumped(leap)) _waited = Time.frameCount == _waitedAt ? _waited : _waited + 1;
            if (__result) _waitedAt = Time.frameCount;
        }
        private static int _waitedAt;

        private static void Ends(Lancer.LancerLeapAttackState __instance)
        {
            if (!(__instance is FrostLancer.FrostLancerIceWaveState)) return;
            var shown = __instance.parent.anim.GetCurrentAnimatorStateInfo(0);
            _ranOnMs = 1000f * (shown.normalizedTime * shown.length - Mathf.Max(Time.deltaTime, EnemyStateSync.FrameBefore));
        }

        // Both bodies half a second after the death: SettleSec has passed.
        private IEnumerator NoteBodies(Landing one)
        {
            float flew = Vector2.Distance(_lay, _hitAt);
            var here = _lay;
            Order("lies");
            yield return Until("guest-says-where-it-lies", LimitSec, () => GuestSays() != "");
            var there = GuestSays().Split(',').Select(Number).ToArray();
            if (there.Length != 4) yield break;
            _flew.Add(flew);
            _apart.Add(Vector2.Distance(here, new Vector2(there[0], there[1])));
            if (!one.Held || there[2] < 1f) yield break;
            _heldLeaps++;
            if (there[3] > MostRanOnMs) _ranOn++;
            _held.Add(string.Format(CultureInfo.InvariantCulture, "{0:F0} ms in {1:F0} frames", there[3], there[2]));
        }

        // Guest: the copy comes down at once, while the host's hangs in the air for 0.6 s.
        private static void SlamsSoon(WindLancer.WindLancerWindSlamState __instance)
        {
            if (!LancerJump.Jumped(__instance)) return;
            Diagnostics.SyncRecorder.StepApart("the lancer comes down at once");
            __instance.parent.GetComponent<ThrownItem>().isFalling = true;
        }

        // The state sets the time anew for each of its two leaps.
        private static void SlamsSlowly(ThrownItem __instance, ref float ___baseFlightTime)
        {
            var lancer = __instance.GetComponent<WindLancer>();
            if (lancer != null && lancer.fsm?.currentState is WindLancer.WindLancerWindSlamState && ___baseFlightTime == SlamSec)
            {
                Diagnostics.SyncRecorder.StepApart("the lancer comes down slowly");
                ___baseFlightTime = SlowSlamSec;
            }
        }

        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> LeapsFrom = AccessTools.FieldRefAccess<ThrownItem, Vector2>("startPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> LeapsTo = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private static readonly AccessTools.FieldRef<ThrownItem, float> LeapDone = AccessTools.FieldRefAccess<ThrownItem, float>("percentComplete");

        private static void IsLate(Enemy.SkillState __instance)
        {
            if (!(_bodyLate > 0f && EnemyStateSync.PuppetOf(__instance.parent) is EnemyNetId copy)) return;
            copy.Late = _bodyLate;
            // At once it goes back by 0.6 units as its wind-up begins, and ten leaps in 15 s were 40 steps back a minute for the comparison (rehearsal 2027-01-02_10-46-24). A lancer
            // winds up for 0.6 s, in which the mod itself lets it fall behind (EnemyStateSync.LateChange). The others take off sooner.
            if (__instance.parent.GetType() != typeof(Lancer)) copy.ShownLate = _bodyLate;
        }

        // A frost lancer's landing calls that of all lancers, and by then the mod has put the body right: that place counted, and "shows nothing" was said of tries in which the copy was
        // shown 2.6 units and more off (2026-12-30_07-02-23). So the first of a frame. A leap that a death cuts lands as the dead state begins, and the mod puts the body right before that:
        // of a cut leap the last picture says where the copy was shown (2026-12-30_07-18-28: 0.00 in every try).
        private static void IsShown(Enemy.SkillState __instance)
        {
            if (_shownIn == Time.frameCount) return;
            _shownIn = Time.frameCount;
            var leap = __instance.parent.GetComponent<ThrownItem>();
            _wasCut = !leap.throwComplete;
            _shown = __instance is WindLancer.WindLancerWindSlamState ? Vector2.Lerp(LeapsFrom(leap), LeapsTo(leap), LeapDone(leap))
                : _wasCut && _leaper == leap && _drawn is Vector2 pictured ? pictured : (Vector2)__instance.parent.transform.position;
        }

        // The mod has put the body where the landing is to be; it is moved back after this.
        private static void Lands(Enemy.SkillState __instance)
        {
            _landed = __instance.parent.transform.position;
            _watchUntil = Time.unscaledTime + WatchSec;
            if (!_napsAsItLands || !(__instance is FrostLancer.FrostLancerIceWaveState)) return;
            _napsAsItLands = false;
            _longFrame = Time.frameCount;
            _landsIn = __instance.parent.anim;
            LaneLink.Nap((int)(1000f * NapSec));
        }

        private const int LongLandings = 3;
        private const float AtItsEnd = 0.99f;
        private static bool _napsAsItLands, _waitedInIt; // guest
        private static int _longFrame = -1;
        private static Animator? _landsIn;
        private static float _pictureInIt;
        private readonly List<string> _longLandings = new List<string>();
        private int _longOnes, _setBack;

        // Guest: the picture that is drawn in the frame of the landing. The animators have run by then.
        private static void NotesTheLongLanding()
        {
            if (_longFrame != Time.frameCount || _landsIn == null) return;
            _waitedInIt = _waitedAt == Time.frameCount;
            _pictureInIt = _landsIn.GetCurrentAnimatorStateInfo(0).normalizedTime;
        }

        private IEnumerator TryLongLanding()
        {
            yield return TakePlaces(_home, _home + Aside * _up, 0f);
            Order("long-landing");
            yield return Until("guest-is-ready-for-a-long-landing", LimitSec, () => GuestSays() == "ready");
            var lancer = Enemy.Spawn("FrostLancer", (Vector3)(_home + Away * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(lancer);
            yield return Wait(AwakeSec);
            var target = lancer.UpdateTargetInfo(-1f, false);
            if (target == null) _longLandings.Add("it saw nobody");
            else
            {
                Vector2 goal = _home - (Past + StopsShort) * _up;
                target.position = new Vector3(goal.x, goal.y, target.position.z);
                Forget();
                lancer.fsm.ChangeState(AttackMeetsProof.StateOf(lancer, typeof(FrostLancer.FrostLancerIceWaveState)), true);
                yield return Within(LimitSec, () => _landed != null);
                yield return Wait(SettleSec);
                Order("long-landed");
                yield return Until("guest-answers", LimitSec, () => GuestSays() != "");
                string[] says = GuestSays().Split(',');
                if (says.Length != 2) _longLandings.Add("it did not land on the guest's screen");
                else if (Number(says[0]) != 1f) _longLandings.Add("shows nothing: the copy did not wait");
                else
                {
                    _longOnes++;
                    if (Number(says[1]) < AtItsEnd) _setBack++;
                    _longLandings.Add(says[1]);
                }
            }
            GetsRidOf(lancer);
            yield return Wait(SettleSec);
        }

        private static void MakesWave(Vector2 __0)
        {
            _wave = __0;
            _waves++;
        }

        private static void TakesOff(ThrownItem __instance, Vector2 ___startPosition, Vector2 ___targetPosition, float ___calcFlightTime)
        {
            var enemy = __instance.GetComponent<Enemy>();
            if (enemy == null || EnemyStateSync.PuppetOf(enemy) == null || ___calcFlightTime <= 0f) return;
            _leaper = __instance;
            _body = __instance.transform;
            _speed = Vector2.Distance(___startPosition, ___targetPosition) / ___calcFlightTime;
            _drawn = null;
            _watchUntil = float.PositiveInfinity;
            _napAt = enemy is SuperLancer ? Time.unscaledTime + NapAfterSec : float.PositiveInfinity;
            for (int slot = 0; slot < _stood.Length; slot++)
            {
                _stood[slot] = GameController.playerScripts[slot].transform.position;
                _struckDown[slot] = false;
            }
        }

        // Guest: what this picture shows. There are several cameras.
        private static void Draws(Camera camera)
        {
            if (_frame == Time.frameCount) return;
            _frame = Time.frameCount;
            WatchesTheThrown();
            NotesTheLongLanding();
            if (_leaper == null || Time.unscaledTime > _watchUntil) return;
            for (int slot = 0; slot < _stood.Length; slot++)
                if (GameController.playerScripts[slot] is Player wizard && wizard != null && !(_struckDown[slot] |= !IsFree(wizard)))
                    _pushed = Mathf.Max(_pushed, Vector2.Distance(_stood[slot], wizard.transform.position));
            Vector2 at = _leaper.transform.position;
            if (_drawn is Vector2 before)
            {
                float went = Vector2.Distance(before, at), sec = Time.unscaledTime - _drawnTime, more = went - Fastest * _speed * sec;
                if (more > _tooFar)
                {
                    _tooFar = more;
                    var enemy = _leaper.GetComponent<Enemy>();
                    _farthestAt = string.Format(CultureInfo.InvariantCulture, "{0} in {1} at {2:F1} s; {3:F2} units in {4:F3} s; from {5:F1} {6:F1}",
                        EnemyStateSync.KeyOf(enemy), enemy.fsm.currentStateName, SyncRecorder.HostMs() / 1000f, went, sec, before.x, before.y);
                    if (more > Slack) Plugin.Log.LogWarning($"[LeapStrike] A leaper jumped: {_farthestAt}");
                }
                _pictures++;
            }
            _drawn = at;
            _drawnTime = Time.unscaledTime;
            if (Time.unscaledTime < _napAt) return;
            _napAt = float.PositiveInfinity;
            LaneLink.Nap((int)(1000f * NapSec));
        }

        private static string Text(params float[] all) => string.Join(",", all.Select(x => x.ToString("F3", CultureInfo.InvariantCulture)).ToArray());

        private static string Landed => _landed is Vector2 at
            ? Text(at.x, at.y, _shown.x, _shown.y, _wasCut ? 1f : 0f, _waves, _wave?.x ?? 0f, _wave?.y ?? 0f) : "none";

        private static void Begins(Lancer.LancerLeapAttackState __instance)
        {
            _begun = Time.time;
            if (_hurries && _bodyLate == 0f) ChaosStopwatch.ReduceTimeRemaining(__instance.windupStopwatchID, Early);
        }

        private static void Strikes(LanceStrike ___currentLS)
        {
            _struck = ___currentLS.transform.position;
            _ran = Time.time - _begun;
        }

        private static string Where => _struck is Vector2 at ? string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2:F3}", at.x, at.y, _ran) : "none";

        // Free ground for the lancer, and behind the host's wizard to land on.
        private bool FindRoom()
        {
            for (int angle = 90; angle < 450; angle += 15)
            {
                _up = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                if (IsFreeWay(_up, Away) && IsFreeWay(-_up, Past)) return true;
            }
            return false;
        }

        private bool IsFreeWay(Vector2 way, float far) =>
            Physics2D.CircleCast(_home, 1f, way, far, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (isNew && order[1] == "arm")
            {
                Forget();
                _bodyLate = Test.IsHostRole || order[2] == "" ? 0f : Number(order[2]);
                _tooFar = float.NegativeInfinity;
                _pictures = 0;
                _pushed = 0f;
            }
            // Also later, until it is found: it can appear on a slow screen after the order is here.
            if (order[1] == "watch" && (isNew || _thrown == null))
            {
                _thrown = EnemyStateSync.Puppets.Where(copy => copy != null).Select(copy => copy.Entity).OfType<Enemy>().FirstOrDefault(enemy => enemy.fsm?.currentStateName != "Dead");
                _blows = 0;
                _lastBlow = -1;
                _thrownSteps.Clear();
            }
            if (isNew && order[1] == "long-landing")
            {
                _napsAsItLands = true;
                _longFrame = -1;
                _pictureInIt = 0f;
                _waitedInIt = false;
            }
            Answer(order, order[1] == "long-landing" ? "ready" : order[1] == "long-landed" ? _longFrame < 0 ? "none" : Text(_waitedInIt ? 1f : 0f, _pictureInIt) : order[1] == "watch" ? _thrown != null ? "watches" : "" : order[1] == "thrown" ? OfTheThrown : order[1] == "landing" ? Landed : order[1] == "lies" ? Text(_lay.x, _lay.y, _waited, _ranOnMs) : order[1] == "drawn" ? Text(_pictures, _pictures > 0 ? _tooFar : 0f, _pushed) + "," + _farthestAt : Where);
        }

        private static void Forget()
        {
            _struck = _landed = _wave = null;
            _waited = 0;
            _ranOnMs = 0f;
            _waves = 0;
        }

        private IEnumerator NotePictures(string cut = "")
        {
            Order("drawn");
            yield return Until("guest-counts-pictures", LimitSec, () => GuestSays() != "");
            string[] says = GuestSays().Split(',');
            if (says.Length != 4 || Number(says[0]) < 1f) yield break;
            if (cut != "")
            {
                _pushTries++;
                _pushes.Add($"{cut} {says[2]}");
                _mostPushed = Mathf.Max(_mostPushed, Number(says[2]));
            }
            _allPictures += (int)Number(says[0]);
            if (Number(says[1]) <= _furthest) yield break;
            _furthest = Number(says[1]);
            _furthestAt = says[3];
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Scene);
            yield return Until("wizards-free", 30f, () => Wizard(0).fsm.currentStateName != "Paused");
            _home = Wizard(0).transform.position;
            if (!FindRoom())
            {
                _missing.Add($"no free ground around {_home}");
                yield break;
            }
            for (int i = 0; i < MostTries && _off.Count < Tries && Test.Wants(StrikesThere); i++)
            {
                yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                for (int slot = 0; slot <= Guests; slot++) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                HostPlaces.Put(Wizard(0), _home);
                HostPlaces.Put(Wizard(Guest), _home - Aside * _up);
                Order("arm");
                yield return Until("guest-ready", LimitSec, () => GuestSays() == "none");
                var lancer = Enemy.Spawn(Prefab, (Vector3)(_home + Away * _up), Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(lancer); // it does not strike by itself
                yield return Wait(AwakeSec); // both screens show it
                lancer.UpdateTargetInfo(-1f, false);
                var target = lancer.closestTargetInfo;
                if (target == null)
                {
                    _missing.Add($"try {i + 1}: the lancer saw nobody");
                    yield break;
                }
                Vector2 from = lancer.transform.position, goal = _home - Past * _up;
                target.position = new Vector3(goal.x, goal.y, target.position.z);
                _struck = null;
                lancer.fsm.ChangeState(Leap, true);
                yield return Within(LimitSec, () => _struck != null);
                yield return Wait(SettleSec);
                Order("where");
                yield return Until("guest-answers", LimitSec, () => GuestSays() != "");
                string[] there = GuestSays().Split(',');
                if (!(_struck is Vector2 here) || there.Length != 3) _missing.Add($"try {i + 1}: host {Where}, guest {GuestSays()}");
                else
                {
                    float leapt = Vector2.Distance(from, here), early = _ran - Number(there[2]);
                    if (leapt >= FarLeap && early >= IsEarly) _off.Add(Vector2.Distance(here, new Vector2(Number(there[0]), Number(there[1]))));
                    else _useless.Add(string.Format(CultureInfo.InvariantCulture, "try {0}: {1:F1} units, {2:F3} s early", i + 1, leapt, early));
                }
                yield return NotePictures();
                GetsRidOf(lancer);
                yield return Wait(SettleSec);
            }
            foreach (var one in _landings)
                if (one.Room == "" && Plays(one))
                    for (int i = 0; i < 2 * LandingTries && one.Off.Count < LandingTries; i++) yield return TryLancer(one);
            for (int i = 0; i < 2 * LongLandings && _longOnes < LongLandings && Test.Wants(LongLanding); i++) yield return TryLongLanding();
            for (int i = 0; i < 2 * ThrowTries && _thrownTries < ThrowTries && Test.Wants(SecondBlow); i++) yield return TryThrow();
            foreach (var one in _landings)
                if (one.Room != "" && Plays(one)) yield return TryBoss(one);
        }

        private IEnumerator TryLancer(Landing one)
        {
            yield return TakePlaces(_home, GuestsPlace(one), one.BodyLate);
            var lancer = Enemy.Spawn(one.Prefab, (Vector3)(_home + Away * _up), Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(lancer);
            yield return Wait(AwakeSec);
            var target = lancer.UpdateTargetInfo(-1f, false);
            if (target == null) one.Notes.Add("it saw nobody");
            else
            {
                Vector2 goal = _home - (one.Held ? Past + StopsShort : Past) * _up;
                if (one.Cut) target.position = new Vector3(goal.x, goal.y, target.position.z); // the super lancer leaps past the wizards by itself
                yield return Leaps(one, lancer);
            }
            GetsRidOf(lancer);
            yield return Wait(SettleSec);
        }

        private IEnumerator TryBoss(Landing one)
        {
            yield return Load(one.Room);
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            var room = SceneThings.One<BossRoomEventHandler>();
            if (room == null)
            {
                one.Notes.Add("no boss room");
                yield break;
            }
            // Beside the middle: something round stands there. The game calls the guest's wizard in.
            HostPlaces.PutQuietly(Wizard(0), (Vector2)room.GetComponent<Collider2D>().bounds.center + 2f * Vector2.right);
            Boss? boss = null;
            yield return Within(IntroSec, () => (boss = AttackMeetsProof.FightingBoss()) != null);
            for (int i = 0; i < 2 * LandingTries && one.Off.Count < LandingTries; i++)
            {
                if (boss == null)
                {
                    one.Notes.Add("no boss fights");
                    yield break;
                }
                Vector2? place = PlaceFor(boss.transform.position, out Vector2 way);
                if (place == null)
                {
                    one.Notes.Add($"no free way from {boss.transform.position}");
                    yield return Wait(1f); // it walks
                    continue;
                }
                yield return TakePlaces(place.Value, place.Value - Aside * way, one.BodyLate);
                if (boss.UpdateTargetInfo(-1f, false) == null) one.Notes.Add("the boss saw nobody");
                else yield return Leaps(one, boss);
            }
        }

        // As far from the boss as there is room, at least LeastBossAway.
        private static Vector2? PlaceFor(Vector2 boss, out Vector2 way)
        {
            way = Vector2.zero;
            for (float far = BossAway; far >= LeastBossAway; far--)
                for (int angle = 0; angle < 360; angle += 15)
                {
                    way = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                    if (Physics2D.CircleCast(boss, 1f, way, far, ChaosCollisions.layerAllWallAndObst | ChaosCollisions.layerPit).collider == null) return boss + far * way;
                }
            return null;
        }

        private IEnumerator TakePlaces(Vector2 host, Vector2 guest, float bodyLate)
        {
            yield return Until("wizards-free", LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            for (int slot = 0; slot <= Guests; slot++) Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
            HostPlaces.Put(Wizard(0), host);
            HostPlaces.Put(Wizard(Guest), guest);
            Order("arm", Text(bodyLate));
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "none");
        }

        private IEnumerator Leaps(Landing one, Enemy leaper)
        {
            Forget();
            _body = leaper.transform;
            leaper.fsm.ChangeState(AttackMeetsProof.StateOf(leaper, one.State), true);
            var leap = leaper.GetComponent<ThrownItem>();
            var done = AccessTools.Field(typeof(ThrownItem), "percentComplete");
            bool isCut = false;
            yield return Within(LimitSec, () =>
            {
                if (one.Cut && !isCut && (one.BeforeSlam || one.Held || _struck != null) && (float)done.GetValue(leap) >= (one.BeforeSlam ? CutBeforeSlam : CutAt))
                {
                    isCut = true;
                    _hitAt = leaper.transform.position;
                    leaper.health.invulnerable = false;
                    if (one.Kill) leaper.health.TakeDamage(new AttackInfo { skillID = "LeapStrike", damage = 99999 });
                    else leaper.fsm.ChangeState(Stun, true);
                }
                return _landed != null;
            });
            string own = Landed;
            yield return Wait(SettleSec);
            Order("landing");
            yield return Until("guest-answers", LimitSec, () => GuestSays() != "");
            string says = GuestSays();
            if (one.Kill && !one.BeforeSlam) yield return NoteBodies(one);
            yield return NotePictures(one.Cut && !one.BeforeSlam ? one.Name : "");
            float[] here = Numbers(own), there = Numbers(says);
            if (here.Length != 8 || there.Length != 8)
            {
                one.Notes.Add($"host {own}, guest {says}");
                yield break;
            }
            Vector2 at = new Vector2(here[0], here[1]);
            float off = Vector2.Distance(at, new Vector2(there[0], there[1])), shownOff = Vector2.Distance(at, new Vector2(there[2], there[3]));
            if (one.Waves)
            {
                if (here[5] != BossWaves || there[5] != BossWaves) one.Notes.Add($"waves: {here[5]} on the host, {there[5]} on the guest");
                off = Mathf.Max(off, Vector2.Distance(new Vector2(here[6], here[7]), new Vector2(there[6], there[7])));
            }
            // A slow picture can let the copy land by itself before it hears of the blow.
            if (shownOff >= ShownOff && (here[4] == 1f) == one.Cut && (there[4] == 1f) == one.Cut) one.Off.Add(off);
            else one.Notes.Add(string.Format(CultureInfo.InvariantCulture, "shows nothing: the copy was shown {0:F2} from there, cut {1} on the host and {2} on the guest",
                shownOff, here[4], there[4]));
        }

        private static float[] Numbers(string text) => text.Split(',').Length == 8 ? text.Split(',').Select(Number).ToArray() : new float[0];

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            foreach (var one in _landings)
                if (Test.Wants(one.Name)) JudgeLanding(one);
            if (Test.Wants(PushesNobody)) JudgePushes();
            if (Test.Wants(LongLanding)) JudgeLongLandings();
            if (Test.Wants(SecondBlow)) JudgeThrows();
            if (Test.Wants(StrikesThere)) JudgeStrikes();
            if (!Test.OnlySome) JudgeAll();
        }

        // Of all leaps together.
        private void JudgeAll()
        {
            string lie = string.Format(CultureInfo.InvariantCulture, "{0} died in their leap; the host's flew on by {1}; apart by {2}", _apart.Count, List(_flew), List(_apart));
            int flown = _flew.Count(far => far >= FliesOn);
            if (flown >= LandingTries && _apart.All(far => far <= LieTogether)) Test.Pass("flies-on", lie);
            else Test.Fail("flies-on", lie + (flown >= LandingTries ? "" : "; too few flew on, so nothing was tested"));
            string held = $"{_heldLeaps} copies waited in the air, {_ranOn} pictures ran on: {string.Join(", ", _held.ToArray())}";
            if (_heldLeaps > 0 && _ranOn == 0) Test.Pass("leap-held", held);
            else Test.Fail("leap-held", held + (_heldLeaps > 0 ? "" : "nothing was tested"));
            string pictures = string.Format(CultureInfo.InvariantCulture, "{0} pictures, at most {1:F2} units more than the speed allows (up to {2}): {3}", _allPictures, _furthest, Slack, _furthestAt);
            if (_allPictures > 0 && _furthest <= Slack) Test.Pass("glides", pictures);
            else Test.Fail("glides", pictures);
        }

        private void JudgeLongLandings()
        {
            string longOnes = $"{_longOnes} landed in a long frame in which the copy waited, {_setBack} pictures went back to their beginning; how far they were: {string.Join(", ", _longLandings.ToArray())}";
            if (_longOnes == LongLandings && _setBack == 0) Test.Pass(LongLanding, longOnes);
            else Test.Fail(LongLanding, longOnes);
        }

        private void JudgeThrows()
        {
            string thrown = $"{_thrownTries} lancers struck again as they were thrown, {_stoodStill} stood still in between on the guest's screen (up to {MostStood}); blows, pictures, furthest step: {string.Join("; ", _throws.ToArray())}";
            if (_thrownTries == ThrowTries && _stoodStill <= MostStood) Test.Pass(SecondBlow, thrown);
            else Test.Fail(SecondBlow, thrown);
        }

        private void JudgePushes()
        {
            string pushed = string.Format(CultureInfo.InvariantCulture, "{0} leaps cut, at most {1:F2} units (up to {2}): {3}", _pushTries, _mostPushed, MostPushed, string.Join(", ", _pushes.ToArray()));
            if (_pushTries >= (Test.OnlySome ? 1 : 2) * LandingTries && _mostPushed <= MostPushed) Test.Pass(PushesNobody, pushed);
            else Test.Fail(PushesNobody, pushed);
        }

        private void JudgeStrikes()
        {
            if (_missing.Count == 0 && _off.Count == Tries) Test.Pass("leaps", $"{Tries} lancers struck on both screens");
            else Test.Fail("leaps", $"{_off.Count} of {Tries}; " + string.Join("; ", _missing.Concat(_useless).ToArray()));
            if (_off.Count == 0) return;
            float middle = _off.OrderBy(x => x).ElementAt(_off.Count / 2);
            string all = string.Join(", ", _off.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)).ToArray());
            if (middle <= Farthest) Test.Pass(StrikesThere, $"apart by {all}");
            else Test.Fail(StrikesThere, $"apart by {all}, more than {Farthest} in the middle");
        }

        private static string List(List<float> all) => string.Join(", ", all.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private void JudgeLanding(Landing one)
        {
            string all = "apart by " + string.Join(", ", one.Off.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)).ToArray())
                + (one.Notes.Count == 0 ? "" : "; " + string.Join("; ", one.Notes.ToArray()));
            bool waves = !one.Notes.Any(note => note.StartsWith("waves", System.StringComparison.Ordinal));
            if (one.Off.Count == LandingTries && waves && one.Off.OrderBy(x => x).ElementAt(LandingTries / 2) <= Farthest) Test.Pass(one.Name, all);
            else Test.Fail(one.Name, all);
        }
    }
}
#endif
