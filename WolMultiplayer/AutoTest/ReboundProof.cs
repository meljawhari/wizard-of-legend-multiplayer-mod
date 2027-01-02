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
    // rebound (2 instances): arcana that turn in flight (ReboundSync), cast by each wizard at two knights, and with hits between
    // wizards on at the other wizard. On one screen they are made to touch nobody and to fly out for 0.15 seconds longer,
    // as in a long frame. Every one of them must still have turned at the host's place, and have touched whom the host's touched.
    // The guest's frame in which it hears of a turn is a long one too.
    // The water shot must also have bounced off the same walls and icicles. The drills of Drill Fan must have ended where the host's did (DrillSync).
    //   guest-misses-<arcana>-<target>-<caster>, host-misses-<arcana>-<target>-<caster>
    //                                 Where the host's touches nobody, the guest's Volt Splinter must have flown on after the touch that did not count, as the host's circles on for
    //                                 seconds. Without the fix (ReboundSync.GoesBack: ResetProjectile at once) host-misses-UseVoltSplinter-* fails.
    //   host-misses-last-UseVoltSplinter-<target>-<caster>   the same, and the touch that does not count is the last that the guest's splinter has: it must not be
    //                                 over before the host's word, and fly on without it. Without the fix (ReboundSync.MayEnd: return true at once) it fails, "ended on the guest".
    //   guest-over-first-ThunderOrbBasic-knight-<caster>   the upgraded one. The guest's orb is over with its first touch, the host's goes on to the second knight: that word must still
    //                                 make a burst there. Without the fix (ReboundSync.BurstAfterwards: return at once) it fails, "touched others".
    // In every step: a dart whose end was shown and that was taken away unseen shows no second end. Without the fix (ReboundSync.GoesUnseen: EndShown = false) guest-own-over and
    // guest-friend-over fail, "showed its end again".
    //   guest-friend-over-UseShockVolley-<target>-host   the guest's copy of the host's dart is over before the word about its first touch. It must fly on from there.
    //                                 Without the fix (ReboundSync.MayEnd: only the own dart waits) it fails.
    //   guest-time-first-ThunderOrbBasic-<target>-<caster>   the time of the guest's orb is up where the host's touched somebody, just before the word about that: one burst on both screens.
    //                                 Without the fix (FlightEnd.IsThatBurst: return false) it fails, "burst 2 times on the guest".
    //   goes-home-UseVoltSplinter-<target>-<caster>   the host's finds nobody to go on to and goes back to its wizard from each touch, the guest's has a second knight to go on to (in versus too):
    //                                 it must go home as well. Without ReboundSync.GoesAsHosts and WentAsHosts (return at once) it flies straight on and ends far outside of the room.
    //   In all steps of the splinter: 0.1 s after a touch without the host's word the guest's is on its way home, less than 9 units from there. Without ReboundSync.TurnsHome (return at
    //                                 once) it flies on for half a second, 14 units and more: host-misses-UseVoltSplinter-knight-* fails, "while the host's word was late".
    //   host-misses-ThunderOrbBasic-<target>-<caster>, host-misses-plain-ThunderOrbBasic-<target>-<caster>   the upgraded one and the one without the upgrade, which ends at whom it touches.
    //                                 The guest's orb bursts at somebody, the host's flies past until its time is up: that burst must be seen on the guest too, once. Without
    //                                 the fix (ReboundSync.OrbEnds: no TellGone) both fail, "burst 0 times". They have no other step.
    //                                 -host: a friend's orb on the guest. It must fly past too, and burst only where the host's did. Without ReboundSync.AsksFirst (return false) all four fail,
    //                                 "burst 2 times". In guest-over-first-*-host as well: as many bursts as the host's, at its places.
    //   guest-ends-early-UseShockVolley-<target>-host   as host-misses, and the guest's dart has 0.12 s less to fly. One whose touch was refused must be over where the host's is, not where its own time
    //                                 is up. Without the fix (ReboundSync.AwaitsItsEnd: return false at once) it fails, "was over early on the guest", about 3 units apart.
    //   guest-touch-at-its-end-UseShockVolley-<target>-host   as guest-ends-early, and the refused touch was at the very end of the dart's flight, so no time is left as the word is due (one of
    //                                 five in rebound-3 2026-12-30_20-31-15: no wall would have stopped it any more). The log names since when walls did not stop it.
    //   guest-long-frame-UseShockVolley-<target>-host   as guest-ends-early, and the guest's game stands still for 0.2 s after the fourth dart, as in that run.
    //   guest-own-over-UseShockVolley-<target>-guest   the guest's own dart touches nobody and its time is up at once, before the host's touches somebody. The word about that touch must find it: it flies
    //                                 on from there. Without the fix (FlightEnd.WaitsForWord: false) both fail, "touched others on the guest".
    //   In every step: a shot whose touch was refused flies on as fast as before that touch, and walls stop it. Without ReboundSync.IsAsBefore (return at once) host-misses-UseShockVolley-*
    //                                 fails (40 units a second, 28 before), and -UseShockSpear-* and -ThunderOrbBasic-* do if one flew on.
    //   word-first-<arcana>-<target>-<caster>   those that go on from the one they touch: the guest's touches nobody until the host's word is
    //                                 there, and from then on it touches again. The one of that word lies under it, and must not count once more. The spear's
    //                                 must have been touched again, or the case proves nothing: the knight is put
    //                                 under it. Not with wizards: there the host's touches one, and is over with that.
    //   word-passed-<arcana>-knight-<caster>   the same with the two whose attack cannot touch the same one again for 0.1 s. Here the guest's touches again only
    //                                 1.5 units further on, so that its own body never touches the one of the word. It comes back past that one within the 0.1 s,
    //                                 and must not touch it, as the host's does not.
    //   two-at-once-UseShockVolley-<target>-<caster>   the first dart has one contact left. On the host it comes to a thing and to its target in one physics step, on the guest to the thing only, before
    //                                 the host's word. It proves nothing if no word came to a dart that was over with its last contact. Without the rule (ReboundPlan.MetTwoAtOnce: false) all
    //                                 four fail, "touched others on the guest".
    //   springs-aside-UseShockVolley-<target>-guest   no dart finds anybody to go on to, so each springs back by a roll, and the guest's is turned by 14 degrees more at its touch. By the host's word it must
    //                                 end where the host's does. Without the fix (ReboundSync.Touched: Rolled = false) both fail, "ended elsewhere", about 2.4 units apart.
    // What both ask once the flights are over: the host's touches, in its order; no touch of the guest's own within 0.1 s of the last at the same knight (TooSoon); and
    // between two words of the host at most one blow for each of the two knights that it does not have (MostAhead). Not as many blows on both screens: a guest's shot flies ahead
    // of the word, so it can strike once where the host's then flies by (PROGRESS, package REBOUND3).
    // Without the fix (ReboundSync.MayCount: return true at once) word-first-*-knight-* fails, "too soon". word-passed does if a shot comes back within the 0.1 s, which
    // is up to where the knights walk: with the fix the repeats of the guest say whether one did.
    // The spear sparks once for each touch, on both screens. Without the fix (FlightLog.SparksFor: return false at once) *-UseShockSpear-* fails, "sparked".
    // Once the spears are over no glow of one may lie there without it, on either screen. Without the fix (ReboundSync.IsAsBefore: glow.reqFollowTrans left out) *-UseShockSpear-* fail
    // (host-misses, a spear of the host's: its touch is taken back), "glows without its spear".
    // In host-misses-UseShockVolley-*-host and host-misses-UseShockSpear-*-host each must also have ended on the guest where the host's did: they are over long before the word about their touch is missed.
    // Without the fix (ReboundSync.IsStraight: return false at once) these fail, "ended elsewhere".
    // Every one but the water shot whose host's copy met a wall must have shown one on the guest too, by itself or by the host's word. In host-misses-UseShockSpear-* the host's
    // spear flies to the wall and the guest's is over at the target. Without the fix (ReboundSync.EndedAtWall: return at once) these fail, "met a wall on the host only".
    // The earth axe (AxeLanding) leaps on after its first blow. On one screen something breakable stands in its way then, as a tree that is
    // broken on the other already: both must come down at the same place, and that is the host's. axe-obstacle fails if it does not stand there.
    //   axe-guest-blocked-<co-op or versus>-<caster>, axe-host-blocked-...
    //   axe-guest-throw-..., axe-host-throw-...   the same with the way of the first throw: both blows must be where the host's are.
    // Without the fix (AxeLanding.cs, MayLeap: return true at once) all axe-*-throw-* fail as well: the first blow is about 1.5 units apart.
    // Without the fix (AxeLanding.cs, MayLeap: return true at once): axe-guest-blocked-* and axe-host-blocked-* fail, about 3 units apart.
    //   axe-word-at-once-<co-op or versus>-<caster>   the guest's way of the leap is shorter, by something that does not break, and the host's word about it comes in the very frame in which the guest's
    //                                 axe leaps: it lies in wait for that word at the end of its first throw. In flight it must never be beside its way. Without the fix (AxeLanding.Share: Done alone)
    //                                 all four fail, "flew ... units beside its way". It proves nothing if the word did not turn the axe.
    // What the game does as a shot touches a wall, shown by a relic that makes it explode there (ProjectileExplosionOnWall; no player can get it): a friend's water shot has that explosion only where the host's touched a wall.
    //   blast-<co-op or versus>-host   the host's wizard casts Water Bounce along a free lane. On the guest a wall stands three units before it, which the host does not have. The guest's
    //                                 copy must have met it, and all explosions of the guest must be at the host's places, one for each. It proves nothing if no wall was met there.
    //                                 In co-op the wall stands a little further, so that the touch and the bounce do not fall into one step of the physics.
    // Without the repair of the step (ObeyBlast: the wall goes at the first touch, _ownWallMet > 0) blast-co-op-host fails, "exploded where the host's did not".
    // Without the fix (ReboundSync.SparkWaits: in place of "flight.Looks.Add(...)" call StruckWallAt(it, at) at once) blast-* fail, "exploded where the host's did not".
    //   ends-aside-<co-op or versus>-host   the same without that wall. At the last wall of a shot the guest's copy is put 1.7 units aside along it, as one that has flown its own way since
    //                                 the last word: the explosion must be at the host's place all the same, with the splash and its sound. It is played again if the word came before the copy was there.
    //                                 The shot may meet seven walls and flies for 4 s, which is three walls here, so on both screens it may meet two only. The guest's copy flies a little behind the
    //                                 host's, so on its last way it is put 2 units ahead: it is at the wall some 0.09 s earlier, and the word finds what the wall shows waiting.
    // Without the fix (FlightEnd.StruckItself: "waits" left out) ends-aside-* fail, "exploded where the host's did not".
    //   bounces-beside-<co-op or versus>-host   the same, but the copy is ahead and is put aside at its first wall, by less than the unit within which both count as the same bounce. Once the host's word is there it must fly on
    //                                 along the host's line. Without the fix (FlightLog.IsBeside: return false at once) both fail, "flew beside the host's line".
    //   over-early-<co-op or versus>-host   the same, but the copy is over in the open after its first wall, and the host's flies on for longer than a word takes. It must burst at the host's last wall.
    //                                 Without the fix (FlightEnd.WaitsUntil: return answerBy) both fail, "did not explode on the guest".
    // A boulder whose flight is over just as it comes to a wall (LastWalls):
    //   over-before-its-wall-<co-op or versus>-<caster>   the clock of the guest's copy is put to 0.1 s before the wall, the host's to 0.06 s behind it. The guest's must be over without a wall,
    //                                 and one spark and the sound of the blow must still be there, at the host's place. It proves nothing if the host's met no wall or the guest's did.
    // Without the fix (LastWalls.Hear: return at once) all four fail, "no spark at the host's wall".
    //   room-guest-wall-<co-op or versus>-<caster>, room-host-wall-...   a shot of Chaos Basic comes to a stand, and a wall is put there on one screen only. If that is the guest's, its shot must
    //                                 strike once more all the same, as the host's does; if it is the host's, no screen's may.
    // Without the fix (RoomForStroke.Hear: return at once) all eight fail, "the guest's struck".
    // Not here: the drills of Earth Drill's signature, of Vine Dash and of a relic, and those that burst (upgraded), the fire orb basic, the water shot of the relic, the arrow of the signature and the flame archer's
    // boomerang. They go through the same code; the sweeps compare them.
    // Three parts, as the whole table took 13 minutes: each arcana with all its steps, the axe and the blast are in one of them (ReboundPlan).
    [Scenario("rebound-1", 1)]
    [Scenario("rebound-2", 2)]
    [Scenario("rebound-3", 3)]
    internal sealed class ReboundProof : SweepSession, IAutoTestScenario
    {
        private sealed class Arcana
        {
            public string Id = "";
            public Type Type = typeof(Projectile);
            public bool Short => Type == typeof(ShockDart);
            public bool Chain;
            public float HoldSec = 0.1f;
            public float Reach = Away - 1f; // from the middle to the other wizard
            public bool Retreat;            // see Step
            public bool Immune;             // its target, for 0.1 s to the same shot
            public float Back;              // the whole step so far to the left
            public int Slot = ArcanaSlot;
            public bool Upgraded;
            public RunArcana Wanted => new RunArcana { Id = Id, Upgraded = Upgraded };
        }

        private static readonly Arcana[] All =
        {
            new Arcana { Id = "UseShockBoomerang", Type = typeof(ShockBoomerang) },
            new Arcana { Id = "UseIceBoomerang", Type = typeof(IceBoomerang) },
            new Arcana { Id = "UseEarthBoomerang", Type = typeof(EarthBoomerang) },
            new Arcana { Id = "SwordThrow", Type = typeof(SwordThrowProjectile) },
            new Arcana { Id = "UseDrillFan", Type = typeof(EarthDrillProjectile) },
            new Arcana { Id = "UseFlameReturner", Type = typeof(FlameReturner), Retreat = true },
            new Arcana { Id = "UseWaterBounce", Type = typeof(WaterBounceProjectile), Chain = true },
            // A dart flies 11.2 units. The last of its way would lead along the icicles at the wall: one that the host's touched in its
            // last step (18-03-20) is told when the guest's, which touches nobody here, is over. No word can come in time for that.
            // These circle around their wizard, a step away, until somebody comes near. Knights come, a wizard stands still.
            new Arcana { Id = "UseVoltSplinter", Type = typeof(VoltSplinterProjectile), Chain = true, Reach = 0.2f, Immune = true },
            new Arcana { Id = "UseShockSpear", Type = typeof(ShockSpear), Chain = true, HoldSec = 0.8f },
            // From a wizard a dart flies back as far. One came to the icicles behind the casters in its last step, 8 ms after the guest's was over (2026-12-28_09-20-17,
            // 683.9 s). So that wizard stands 1.5 units further off: 11.2 units from there end 0.6 units before them.
            new Arcana { Id = "UseShockVolley", Type = typeof(ShockDart), Chain = true, HoldSec = 0.5f, Back = 2f, Reach = 4.5f, Immune = true },
            new Arcana { Id = "ThunderOrbBasic", Type = typeof(ThunderOrbProjectile), Chain = true, Slot = 0, Upgraded = true },
        };

        private const string RoomScene = "IceBossLevel"; // a wide, empty room
        private const string GuestMisses = ReboundPlan.GuestMisses, HostMisses = ReboundPlan.HostMisses, LastMisses = ReboundPlan.LastMisses, EndsEarly = ReboundPlan.EndsEarly, PlainMisses = ReboundPlan.PlainMisses, WordFirst = ReboundPlan.WordFirst, WordPassed = ReboundPlan.WordPassed, OverFirst = ReboundPlan.OverFirst;
        private const int ArcanaSlot = 2, MostFlights = 12, HitchMs = 60;
        private const float ReadySec = 10f, AppearSec = 8f, FlightSec = 4f, OverSec = 20f, SettleSec = 1.2f, RetrySec = 1.5f, AnswerSec = 0.1f;
        private const float EndsNear = 1.5f, SeesNobody = 0.01f, StaysWithin = 15f, StraysUpTo = 9f; // units
        private const float Away = 4f, Near = 1.5f, Passed = 1.5f, Under = 0.3f, LongerSec = 0.15f, LessSec = 0.12f, SoonSec = 0.03f, RetreatSec = 0.4f, RetreatTo = 9f;

        private readonly BoolVarStatMod _survive = new BoolVarStatMod("Rebound", true, 0);
        private readonly HashSet<int> _before = new HashSet<int>();                       // flights of the steps before
        private readonly SortedDictionary<int, FlightLog> _seen = new SortedDictionary<int, FlightLog>();
        private readonly HashSet<Projectile> _delayed = new HashSet<Projectile>();
        private BossRoomEventHandler? _room;
        private bool _cast, _held;
        private string _skill = "Skill2";
        private float _releaseAt, _pressAt, _answerAt, _holdSec;
        private const int StandstillTries = 3;
        private float _longest; // host: frame since the cast was ordered, in seconds
        private int _done, _passedSteps, _passedAgain, _struckAgain;

        private readonly int _part;

        public ReboundProof(IScenarioHost test, int part) : base(test, false)
        {
            _part = part;
            InputCapture.SetScriptedProvider(Poll);
            GuestClaims.BelieveAll = true;
            _running = this;
            ReboundSync.TouchedByWord = SeesAgain;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxe), "ThrowToTargetVector"),
                prefix: new HarmonyMethod(typeof(ReboundProof), nameof(Blocks)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxe), "OnLanding"),
                prefix: new HarmonyMethod(typeof(ReboundProof), nameof(Lands)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxe), "ThrowToTargetVector"), postfix: new HarmonyMethod(typeof(ReboundProof), nameof(LeapsNow)) { priority = Priority.Last });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthAxe), "FixedUpdate"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(MayLand)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(AxeLanding), "Hear"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(MayHear)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileExplosionOnWall), "OnWallHit"),
                prefix: new HarmonyMethod(typeof(ReboundProof), nameof(Explodes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ProjectileWallDetector), "OnTriggerEnter2D"),
                prefix: new HarmonyMethod(typeof(ReboundProof), nameof(TouchesWall)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ShockDart), "HandleCollision"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(DartComes)),
                postfix: new HarmonyMethod(typeof(ReboundProof), nameof(DartSpringsAside)) { priority = Priority.First }); // before ReboundSync notes the way
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThunderOrbProjectile), "CreateBurst"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(OrbBursts)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ReboundSync), "SparkWaits"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(PutAside)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(HitSparkEmitter), "EmitSingle"), postfix: new HarmonyMethod(typeof(ReboundProof), nameof(SparkAt)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudioWithDistance"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(SoundAt)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Projectile), "HandleWallCollision"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(BoulderAtWall)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBasic), "Shrink"), prefix: new HarmonyMethod(typeof(ReboundProof), nameof(ComesToAStand)) { priority = Priority.First });
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ChaosBasic), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(ReboundProof), nameof(StandsStill)), postfix: new HarmonyMethod(typeof(ReboundProof), nameof(StoodLongEnough)));
        }

        private static bool AllFree => IsFree(Wizard(0)) && IsFree(Wizard(Guest));

        // -- Host --------------------------------------------------------------------------------

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(RoomScene);
            yield return Until("wizards-free", 30f, () => AllFree);
            var all = AllRows();
            foreach (var row in Test.OnlySome ? all : ReboundPlan.Of(all, _part))
            {
                if (row.Versus != GameController.pvpOn)
                {
                    GameController.TogglePvpMode(row.Versus); // the guest follows
                    yield return Wait(1f);
                }
                int before = _done;
                yield return EachTime(() => ReboundPlan.IsAtWalls(row.Who) ? UntilMet(row.Name, attempt => BlastStep(attempt, row.Who, row.Versus)) : row.Who == LastWall ? WallStep(row.Caster, row.Versus) : row.Who == GuestWall || row.Who == HostWall ? RoomStep(row.Who, row.Caster, row.Versus) : row.Index == All.Length ? AxeStep(row.Who, row.Caster, row.Versus) : UntilMet(row.Name, attempt => Step(attempt, row.Who, All[row.Index], row.Caster, row.Versus), StandstillTries));
                if (_done == before && Test.Wants(row.Name)) Test.Fail(row.Name, "was not played");
            }
            GameController.TogglePvpMode(false);
        }

        // -- The earth axe ------------------------------------------------------------------------

        private const string Axe = "UseEarthAxe", AtOnce = ReboundPlan.AxeWordAtOnce, GuestBlocked = ReboundPlan.GuestBlocked, HostBlocked = ReboundPlan.HostBlocked, GuestThrow = ReboundPlan.GuestThrow, HostThrow = ReboundPlan.HostThrow, AxeReady = "axe-ready", AxeGoes = "axe-goes";
        private const float InTheWay = 0.9f, BodyRadius = 0.3f, SameLanding = 0.2f, BesideItsWay = 1f, KeepsLyingSec = 2f, Short = 1.5f, InPlace = 0.1f;
        private static readonly AccessTools.FieldRef<EarthAxe, bool> FirstDrop = AccessTools.FieldRefAccess<EarthAxe, bool>("isFirstDrop");
        private static ReboundProof? _running;
        private bool _blocks;                    // on this screen, in this step
        private GameObject? _obstacle;
        private bool _blocksThrow;               // the first throw, not the leap
        private bool _plain;                     // what stands in its way does not break
        private bool _wordAtOnce;                // guest: the word about the leap is kept until it leaps
        private Rebound? _keptWord;
        private float _landsBy;
        private readonly List<Vector2> _leapPlaces = new List<Vector2>(); // of its leap
        private int _leapsTurned; // guest: by that word, seen by the goal of the axe itself
        private static readonly AccessTools.FieldRef<ThrownItem, Vector2> GoalOf = AccessTools.FieldRefAccess<ThrownItem, Vector2>("targetPosition");
        private int _waitedBefore, _thrownBefore; // AxeLanding.StatWaited and StatThrown at the beginning of this step
        private readonly List<Vector2> _blows = new List<Vector2>(); // of the axe of this step: the first and the big one

        private IEnumerator AxeStep(string who, int caster, bool versus)
        {
            if (!Test.Wants($"{who}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}")) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(caster), AxePlace(_room));
            PlaceEverywhere(Wizard(1 - caster), middle + 7f * Vector2.left);
            string slot = caster.ToString();
            Order(AxeReady, who, "0", slot);
            yield return Within(ReadySec, () => HostSays("ready") && HasAxe(caster) && GuestSays() == "ready");
            bool ready = GuestSays() == "ready";
            Order(AxeGoes, who, "0", slot);
            yield return Within(AppearSec, () => _blows.Count > 1);
            yield return Wait(1f);
            string says = GuestSays(), here = Blows();
            string[] answer = says.Split(';'), host = here.Split('/'), guest = answer[0].Split('/');
            bool isThrow = who == GuestThrow || who == HostThrow;
            string wrong = !ready ? "the guest is not ready"
                : host.Length != 2 || guest.Length != 2 ? "not two blows on both screens"
                : Vector2.Distance(Place(host[1]), Place(guest[1])) > SameLanding ? "the big blow is elsewhere on the guest"
                : isThrow && Vector2.Distance(Place(host[0]), Place(guest[0])) > SameLanding ? "the first blow is elsewhere on the guest"
                : answer.Length != 5 ? "the guest said too little"
                : isThrow && (answer.Length != 5 || answer[2] != "1") ? "the guest's throw did not turn, so the way was the same on both screens"
                : !isThrow && (Vector2.Distance(Place(host[0]), Place(host[1])) < Short) != (who == HostBlocked) ? "the host's went as far as it should not"
                : who == AtOnce && answer[3] != "1" ? "proves nothing: no word turned the guest's axe in the frame of its leap"
                : who == AtOnce && float.Parse(answer[4], CultureInfo.InvariantCulture) > BesideItsWay ? $"the guest's axe flew {answer[4]} units beside its way"
                : who == GuestBlocked && (answer.Length != 5 || answer[1] != "1") ? "the guest's axe did not wait for the host's word, so nothing stood in its way" : "";
            string name = $"{who}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}", detail = $"host {here}; guest {says}";
            if (wrong == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{wrong} ({detail})");
            _done++;
            yield return Wait(1.5f);
        }

        private static Vector2 AxePlace(BossRoomEventHandler room) => (Vector2)room.transform.Find("BossSpawnPosition").position + 4f * Vector2.left;

        private static bool HasAxe(int caster) => AllFree && PlayerConfigSync.Is(Wizard(caster).assignedSkills[ArcanaSlot], new RunArcana { Id = Axe });

        private string Blows() => string.Join("/", _blows.Select(b => Text(new[] { b.x, b.y })).ToArray());

        private void ObeyAxe(string[] order, bool isNew, float now)
        {
            int caster = int.Parse(order[4]);
            if (order[1] == AxeReady)
            {
                if (isNew)
                {
                    _cast = false;
                    _blows.Clear();
                    _waitedBefore = AxeLanding.StatWaited;
                    _thrownBefore = AxeLanding.StatThrown;
                    _leapsTurned = 0;
                    _leapPlaces.Clear();
                    _keptWord = null;
                    _landsBy = 0f;
                    _plain = order[2] == AtOnce;
                    _wordAtOnce = _plain && !Test.IsHostRole;
                    if (_obstacle != null) UnityEngine.Object.Destroy(_obstacle);
                    _blocksThrow = order[2] == GuestThrow || order[2] == HostThrow;
                    _blocks = Test.IsHostRole ? order[2] == HostBlocked || order[2] == HostThrow : order[2] == GuestBlocked || order[2] == GuestThrow || order[2] == AtOnce;
                    if (caster == InputCapture.LocalSlot) Equip(new RunArcana { Id = Axe }, ArcanaSlot);
                }
                // The copy of the host's wizard walks there. The host cast 60 ms after it had been put there, and the guest's axe was thrown from 1 unit further
                // back, so that it turned by 0.8 units instead of 1.65 (2026-12-28_09-20-17).
                if (!HasAxe(caster) || _room == null || Vector2.Distance(Wizard(caster).transform.position, AxePlace(_room)) > InPlace) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            _holdSec = 0.1f;
            // The step before may have pressed another button: the upgraded Thunder Orb, the basic arcana, is the last one in co-op, and
            // the axe steps then cast that and no axe (2026-12-28_10-17-00, all eight of co-op).
            if (!_held) _skill = "Skill" + ArcanaSlot;
            _cast = _blows.Count == 0 && caster == InputCapture.LocalSlot;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Blows() + ";" + (AxeLanding.StatWaited - _waitedBefore) + ";" + (AxeLanding.StatThrown - _thrownBefore)
                + ";" + _leapsTurned + ";" + Beside().ToString("F2", CultureInfo.InvariantCulture));
        }

        // The farthest that the leap was from the line between its two blows.
        private float Beside()
        {
            if (_blows.Count < 2) return 0f;
            Vector2 from = _blows[0], way = _blows[1] - from;
            return _leapPlaces.Select(at => Vector2.Distance(at, from + way * Mathf.Clamp01(Vector2.Dot(at - from, way) / Mathf.Max(way.sqrMagnitude, 0.01f)))).DefaultIfEmpty(0f).Max();
        }

        private static bool MayHear(Rebound word)
        {
            if (_running is not { _wordAtOnce: true } test || !word.IsLeap) return true;
            test._keptWord = word;
            return false;
        }

        // Where it is in its leap. And at the end of its first throw it waits in the air until the word about the leap is here.
        private static bool MayLand(EarthAxe __instance)
        {
            if (_running is not { _wordAtOnce: true } test) return true;
            if (test._blows.Count == 1) test._leapPlaces.Add(__instance.transform.position);
            if (!FirstDrop(__instance) || test._keptWord != null || !AxeLanding.IsAboutToLand(__instance)) return true;
            if (test._landsBy == 0f) test._landsBy = Time.time + KeepsLyingSec;
            return Time.time > test._landsBy;
        }

        // The guest's axe has just set off on its leap, and no step of the physics has moved it yet.
        private static void LeapsNow(EarthAxe __instance)
        {
            if (_running is not { _wordAtOnce: true } test || FirstDrop(__instance) || !(test._keptWord is Rebound word)) return;
            Vector2 before = GoalOf(__instance);
            test._wordAtOnce = false;
            AxeLanding.Hear(word);
            AccessTools.DeclaredMethod(typeof(AxeLanding), "Tick").Invoke(null, null);
            test._wordAtOnce = true;
            test._keptWord = null;
            if (Vector2.Distance(GoalOf(__instance), before) > SameLanding) test._leapsTurned++;
        }

        private static void Lands(EarthAxe __instance)
        {
            if (_running != null && _running._blows.Count < 2) _running._blows.Add(__instance.transform.position);
        }

        // Before the axe looks for what stands in its way.
        private static void Blocks(EarthAxe __instance, Vector2 __0)
        {
            if (_running is not { _blocks: true } || FirstDrop(__instance) != _running._blocksThrow) return;
            _running._blocks = false;
            var icicle = _running._plain ? null : SceneThings.One<Icicle>();
            if (icicle == null && !_running._plain) { _running.Test.Fail("axe-obstacle", "no icicle in this room"); return; }
            Vector2 at = __instance.transform.position;
            Vector2 place = at + InTheWay * (__0 - at).normalized;
            if (icicle != null)
            {
                var copy = UnityEngine.Object.Instantiate(icicle, place, Quaternion.identity);
                copy.health.invulnerable = true; // the other screen has none that could break
                _running._obstacle = copy.gameObject;
            }
            // With a body of its own: the icicle's did not stop the axe on either screen (2026-12-27_22-33-03).
            var body = new GameObject("InTheWay") { layer = LayerMask.NameToLayer("Obstacle") };
            if (icicle == null) _running._obstacle = body;
            else body.transform.parent = _running._obstacle!.transform;
            body.transform.position = place;
            body.AddComponent<CircleCollider2D>().radius = BodyRadius;
            var hit = Physics2D.Linecast(at, __0, ChaosCollisions.layerAllWallAndObst).collider;
            if (hit == null || hit.gameObject != body)
                _running.Test.Fail("axe-obstacle", $"from {at} to {__0} the way is {(hit == null ? "free" : "blocked by " + hit.name)}, with the obstacle at {place}");
        }

        // -- A flight that is over just as it comes to its wall ----------------------------------

        private const string LastWall = ReboundPlan.LastWall, WallReady = "wall-ready", WallGoes = "wall-goes", WallOver = "wall-over", Rock = "UseThrowBoulder", BlowSound = "ExplosionShort";
        private const float GuestBeforeSec = 0.1f, HostBehindSec = 0.06f, SameWall = 1f, FarWall = 50f;
        private static readonly RunArcana Rocks = new RunArcana { Id = Rock };
        private readonly List<Vector2> _wallSparks = new List<Vector2>(), _wallSounds = new List<Vector2>(); // on this screen, in this step
        private readonly HashSet<Projectile> _clocked = new HashSet<Projectile>();
        private int _rocksAtWall;
        private bool _rocks; // this step is on

        private static Vector2 RockPlace(BossRoomEventHandler room) => (Vector2)room.transform.Find("BossSpawnPosition").position + Vector2.left;

        private IEnumerator WallStep(int caster, bool versus)
        {
            string name = $"{LastWall}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}", slot = caster.ToString();
            if (!Test.Wants(name)) yield break;
            PlaceEverywhere(Wizard(caster), RockPlace(_room!));
            PlaceEverywhere(Wizard(1 - caster), RockPlace(_room!) + new Vector2(-1f, -5f)); // beside the lane
            Order(WallReady, LastWall, "0", slot);
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            bool ready = HostSays("ready") && GuestSays() == "ready";
            Order(WallGoes, LastWall, "0", slot);
            yield return Within(AppearSec, () => _rocksAtWall > 0);
            yield return Wait(SettleSec);
            string says = GuestSays(), here = Walls();
            string[] host = here.Split(';'), guest = says.Split(';');
            Vector2? wall = host[0] == "" ? (Vector2?)null : Places(host[0])[0];
            int At(int part) => guest.Length == 4 && wall != null ? Places(guest[part]).Count(at => Vector2.Distance(at, wall.Value) < SameWall) : -1;
            string wrong = !ready ? "the guest is not ready"
                : wall == null || host[3] != "1" ? "proves nothing: the host's boulder met no wall, or not one"
                : guest.Length != 4 || guest[2] != "1" ? "proves nothing: no boulder of the guest's was given less time"
                : guest[3] != "0" ? "proves nothing: the guest's boulder came to the wall"
                : At(0) != 1 ? (At(0) == 0 ? "no spark at the host's wall" : $"{At(0)} sparks at the host's wall")
                : At(1) != 1 ? $"{At(1)} sounds of the blow at the host's wall" : "";
            string detail = $"host {here}; guest {says}";
            if (wrong == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{wrong} ({detail})");
            _done++;
            Order(WallOver, LastWall, "0", slot);
            yield return Within(ReadySec, () => GuestSays() == "over");
            yield return Wait(0.5f);
        }

        // Sparks at walls; sounds; boulders whose clock was put; boulders that met a wall.
        private string Walls()
        {
            string All(List<Vector2> places) => string.Join("/", places.Select(p => Text(new[] { p.x, p.y })).ToArray());
            return All(_wallSparks) + ";" + All(_wallSounds) + ";" + _clocked.Count + ";" + _rocksAtWall;
        }

        private void ObeyWall(string[] order, bool isNew, float now)
        {
            int caster = int.Parse(order[4]);
            if (order[1] == WallOver)
            {
                _cast = _rocks = false;
                foreach (var icicle in _cleared)
                    if (icicle != null) icicle.SetActive(true);
                _cleared.Clear();
                Answer(order, "over");
                return;
            }
            if (order[1] == WallReady)
            {
                if (isNew)
                {
                    _cast = _wordFirst = _wordPassed = false;
                    ReboundSync.LongFrameMs = 0;
                    ReboundSync.TouchesAtTheEnd = false;
                    ReboundSync.TimeIsUpFirst = false;
                    _wallSparks.Clear();
                    _wallSounds.Clear();
                    _clocked.Clear();
                    _rocksAtWall = 0;
                    _rocks = true;
                    if (caster == InputCapture.LocalSlot) Equip(Rocks, ArcanaSlot);
                }
                if (_room == null || !AllFree || !PlayerConfigSync.Is(Wizard(caster).assignedSkills[ArcanaSlot], Rocks)
                    || Vector2.Distance(Wizard(caster).transform.position, RockPlace(_room)) > InPlace) return;
                foreach (var icicle in SceneThings.All<Icicle>())
                    if (icicle.gameObject.activeSelf && Mathf.Abs(icicle.transform.position.y - RockPlace(_room).y) < Lane)
                    {
                        icicle.gameObject.SetActive(false);
                        _cleared.Add(icicle.gameObject);
                    }
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            PutClocks();
            _holdSec = 0.1f;
            if (!_held) _skill = "Skill" + ArcanaSlot;
            _cast = _clocked.Count == 0 && caster == InputCapture.LocalSlot;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Walls());
        }

        // Once it flies: the time that is left to it goes by its way to the wall. It touches nobody on either screen.
        private void PutClocks()
        {
            foreach (Projectile rock in SceneThings.All(typeof(Boulder)))
            {
                float speed = rock.rigidbody2D.velocity.magnitude;
                if (speed < 1f || rock.wallCollider == null || !rock.gameObject.activeInHierarchy || _clocked.Contains(rock)) continue;
                Vector2 from = rock.wallCollider.transform.position, way = rock.rigidbody2D.velocity / speed;
                var wall = Physics2D.Raycast(from, way, FarWall, ChaosCollisions.layerAllWallAndObst);
                if (wall.collider == null) continue;
                if (rock.attackBox != null)
                    foreach (var touch in rock.attackBox.GetComponentsInChildren<Collider2D>()) touch.enabled = false;
                if (!Test.IsHostRole) Diagnostics.SyncRecorder.StepApart("a boulder's flight is over sooner");
                float left = Mathf.Max(0.02f, wall.distance / speed + (Test.IsHostRole ? HostBehindSec : -GuestBeforeSec));
                ChaosStopwatch.AddToRemaingTime(rock.flyStopwatchID, left - ChaosStopwatch.GetRemainingTime(rock.flyStopwatchID));
                _clocked.Add(rock);
            }
        }

        private static void SparkAt(Vector3 __1, Vector3 __2)
        {
            if (_running is { _rocks: true } && __1 == __2) _running._wallSparks.Add(__1);
        }

        private static void SoundAt(string __0, Vector2? __1)
        {
            if (_running is { _rocks: true } && __0 == BlowSound && __1 != null) _running._wallSounds.Add(__1.Value);
        }

        private static void BoulderAtWall(Projectile __instance)
        {
            if (_running is { _rocks: true } && __instance is Boulder) _running._rocksAtWall++;
        }

        // -- Whether a chaos shot that stands still has room to strike once more -----------------

        private const string GuestWall = ReboundPlan.GuestWall, HostWall = ReboundPlan.HostWall, RoomReady = "room-ready", RoomGoes = "room-goes";
        private const float WallSize = 0.2f;
        private static readonly RunArcana Chaos = new RunArcana { Id = "UseChaosBasic" };
        private static readonly AccessTools.FieldRef<ChaosBasic, bool> HasStopped = AccessTools.FieldRefAccess<ChaosBasic, bool>("moveStopped"), HasShrunk = AccessTools.FieldRefAccess<ChaosBasic, bool>("shrinkCompleted");
        private readonly Dictionary<ChaosBasic, GameObject> _wallsPut = new Dictionary<ChaosBasic, GameObject>();
        private int _stood, _stoodOut, _struck, _walled; // shots of this step on this screen
        private bool _asksRoom, _putsWall;               // this step is on; a wall is put on this screen

        private IEnumerator RoomStep(string who, int caster, bool versus)
        {
            string name = $"{who}-{(versus ? "versus" : "co-op")}-{NameOf(caster)}", slot = caster.ToString();
            if (!Test.Wants(name)) yield break;
            PlaceEverywhere(Wizard(caster), RockPlace(_room!));
            PlaceEverywhere(Wizard(1 - caster), RockPlace(_room!) + new Vector2(-1f, -5f));
            Order(RoomReady, who, "0", slot);
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            bool ready = HostSays("ready") && GuestSays() == "ready";
            Order(RoomGoes, who, "0", slot);
            yield return Within(AppearSec, () => _stoodOut > 0);
            yield return Wait(SettleSec);
            string says = GuestSays(), here = Stands();
            string[] host = here.Split(';'), guest = says.Split(';');
            int puts = who == HostWall ? 0 : 1; // which of the two answers must tell of walls
            string wrong = !ready ? "the guest is not ready"
                : host[0] == "0" || host[0] != host[1] ? "proves nothing: no chaos shot of the host's stood still to its end"
                : guest.Length != 4 || guest[0] != host[0] || guest[1] != host[1] ? "proves nothing: not as many shots on both screens"
                : (puts == 0 ? host : guest)[3] != host[0] || (puts == 0 ? guest : host)[3] != "0" ? "proves nothing: the walls are not where they should be"
                : host[2] != (who == HostWall ? "0" : host[0]) ? $"the host's struck {host[2]} times"
                : guest[2] != host[2] ? $"the guest's struck {guest[2]} times, the host's {host[2]}" : "";
            string detail = $"stood, stood to the end, struck, walls: host {here}; guest {says}";
            if (wrong == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{wrong} ({detail})");
            _done++;
            yield return Wait(0.5f);
        }

        private string Stands() => $"{_stood};{_stoodOut};{_struck};{_walled}";

        private void ObeyRoom(string[] order, bool isNew, float now)
        {
            int caster = int.Parse(order[4]);
            if (order[1] == RoomReady)
            {
                if (isNew)
                {
                    _cast = _wordFirst = _wordPassed = false;
                    ReboundSync.LongFrameMs = 0;
                    ReboundSync.TouchesAtTheEnd = false;
                    ReboundSync.TimeIsUpFirst = false;
                    _stood = _stoodOut = _struck = _walled = 0;
                    _asksRoom = true;
                    _putsWall = order[2] == (Test.IsHostRole ? HostWall : GuestWall);
                    if (caster == InputCapture.LocalSlot) Equip(Chaos, 0);
                }
                if (_room == null || !AllFree || !PlayerConfigSync.Is(Wizard(caster).assignedSkills[0], Chaos) || Vector2.Distance(Wizard(caster).transform.position, RockPlace(_room)) > InPlace) return;
                Answer(order, "ready");
                return;
            }
            _holdSec = 0.1f;
            if (!_held) _skill = "Skill0";
            _cast = _stood == 0 && caster == InputCapture.LocalSlot;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Stands());
        }

        // Before the mod asks for room there.
        private static void ComesToAStand(ChaosBasic __instance)
        {
            if (_running is not { _asksRoom: true } test) return;
            test._stood++;
            if (!test._putsWall) return;
            int layer = Enumerable.Range(0, 32).First(i => (ChaosCollisions.layerUpperWall & 1 << i) != 0, "the layer of the walls");
            var wall = new GameObject("InReach") { layer = layer };
            wall.transform.position = __instance.transform.position;
            wall.AddComponent<CircleCollider2D>().radius = WallSize;
            test._wallsPut[__instance] = wall;
            test._walled++;
        }

        private static void StandsStill(ChaosBasic __instance, out bool __state) => __state = HasStopped(__instance) && !HasShrunk(__instance);

        private static void StoodLongEnough(ChaosBasic __instance, bool __state)
        {
            if (_running is not { _asksRoom: true } test || !__state || !HasShrunk(__instance)) return;
            test._stoodOut++;
            if (__instance.moveSpeed > 1f) test._struck++;
            if (!test._wallsPut.TryGetValue(__instance, out var wall)) return;
            test._wallsPut.Remove(__instance);
            wall.SetActive(false); // Destroy waits for the end of the frame, and the shot has its collider back in this very step
            UnityEngine.Object.Destroy(wall);
        }

        // -- The relic's explosion at walls ------------------------------------------------------

        private const string Blast = ReboundPlan.Blast, BlastReady = "blast-ready", BlastGoes = "blast-goes", BlastEnds = "blast-ends";
        private const float WallAhead = 3f, WallHeight = 4f, WallWidth = 0.6f, Lane = 2f;
        private const float FeltEarlier = 0.045f; // the shots that began 0.03 and 0.06 units further back touched the wall one step of the physics before they met it
        private static readonly RunArcana Water = new RunArcana { Id = "UseWaterBounce" };
        private readonly List<Vector2> _explosions = new List<Vector2>(); // of water shots, in this step
        private readonly List<GameObject> _cleared = new List<GameObject>(); // icicles in the lane: they break, and are no wall
        // The game has this relic and never gives it to anybody (LootManager does not know it), so no inventory takes it. What it does hangs on the walls that shots touch,
        // and that is what the step is about: each screen switches it on by itself.
        private ProjectileExplosionOnWall? _relic;
        private GameObject? _ownWall;                                     // guest: one that the host does not have
        private int _ownWallMet;

        private static Arcana WaterShots => All.First(a => a.Type == typeof(WaterBounceProjectile), "the water shot");

        private string _atWalls = ""; // which of the steps about the walls, other than the relic's own
        private bool EndsAside => _atWalls == ReboundPlan.EndsAside;
        // bounces-beside: the guest's copy meets the first wall so far along it, near enough to count as the same bounce. Without the repair (FlightLog.IsBeside: return false) it flies on as far beside the
        // host's line, and the step fails with "flew beside". over-early: the copy is over in the open after that wall, long before the host's. Without the repair (FlightEnd.WaitsUntil: return answerBy) it
        // gives up before the host's has met its last wall, and the step fails with "did not explode on the guest".
        private const float BesideBy = 0.75f, HeardSec = 0.25f, LookSec = 0.2f, FarEnough = 13f; // what the host's still flies for over half a second and a round trip
        private readonly Dictionary<int, float> _bouncedAt = new Dictionary<int, float>(); // guest: when each copy had met its first wall
        private readonly Dictionary<int, Vector2> _ownBounce = new Dictionary<int, Vector2>(); // guest: and where, by itself
        private bool _wasBeside; // guest: the word about that wall found a copy that had bounced by itself, beside the host's line and near enough to count as the same
        private const float IsAside = 0.5f;
        private float _beside = -1f; // guest: the furthest that one flew beside the host's line after that; -1: none was looked at
        private const float Aside = 1.7f, AheadBy = 2f, Clear = 3f, Near2ndWall = 3f;
        private const int FewWalls = 2;
        private readonly HashSet<Projectile> _putAhead = new HashSet<Projectile>();

        // On both screens the second wall is the last. On the guest's the copy is ahead then: only once that wall is near, when the word of the first one has long been here and
        // cannot put it back.
        private void NearItsEnd()
        {
            foreach (Projectile flying in SceneThings.All(typeof(WaterBounceProjectile)))
            {
                flying.ricochetAmount = FewWalls;
                if (Test.IsHostRole || _atWalls == ReboundPlan.OverEarly || Bounced(flying) != (EndsAside ? FewWalls - 1 : 0) || _putAhead.Contains(flying)) continue;
                var way = flying.rigidbody2D.velocity.normalized;
                if (way == Vector2.zero) continue;
                var wall = Physics2D.Raycast(flying.transform.position, way, AheadBy + Clear + Near2ndWall, ChaosCollisions.layerAllWallAndObst);
                if (wall.collider == null || wall.distance < AheadBy + Clear) continue;
                _putAhead.Add(flying);
                Diagnostics.SyncRecorder.StepApart(EndsAside ? "the last wall is met earlier" : "the first wall is met earlier");
                flying.transform.position += (Vector3)(AheadBy * way);
            }
        }

        // Guest. The log has the host's place of a bounce once its word is here.
        private void AfterTheFirstWall()
        {
            float heard = HeardSec + Mathf.Max(0, NetManager.LastRttMs) / 1000f;
            foreach (Projectile flying in SceneThings.All(typeof(WaterBounceProjectile)))
            {
                int id = AttackDice.SeedOf(flying);
                if (!_seen.TryGetValue(id, out var log) || log.Bounces.Length != 1) continue;
                var counted = new Vector2(log.Bounces[0][0], log.Bounces[0][1]);
                if (!_bouncedAt.TryGetValue(id, out float at))
                {
                    _bouncedAt[id] = at = Time.time;
                    _ownBounce[id] = counted;
                }
                float since = Time.time - at;
                var way = flying.rigidbody2D.velocity.normalized;
                var apart = _ownBounce[id] - counted;
                _wasBeside |= apart.magnitude < FlightLog.Near && Mathf.Abs(apart.x * way.y - apart.y * way.x) > IsAside;
                if (since < heard || way == Vector2.zero) continue;
                if (_atWalls == ReboundPlan.BouncesBeside)
                {
                    if (since > heard + LookSec) continue; // later the steps of the way on the wire count too
                    var off = (Vector2)flying.transform.position - counted;
                    _beside = Mathf.Max(_beside, Mathf.Abs(off.x * way.y - off.y * way.x));
                    continue;
                }
                if (_putAhead.Contains(flying)) continue;
                var wall = Physics2D.Raycast(flying.transform.position, way, 50f, ChaosCollisions.layerAllWallAndObst);
                if (wall.collider == null || wall.distance < FarEnough) continue;
                _putAhead.Add(flying);
                Diagnostics.SyncRecorder.StepApart("the copy is over early");
                HostsWord.EndFlight(flying);
                _ownWallMet++;
            }
        }

        // Before the game's own touch of the wall, whose place is the shot's. The counter is the one that the end goes by.
        private static void PutAside(Projectile __0)
        {
            if (_running == null || NetManager.IsHost || !(__0 is WaterBounceProjectile)) return;
            bool first = _running._atWalls == ReboundPlan.BouncesBeside;
            if (!first && !_running.EndsAside || Bounced(__0) != (first ? 0 : __0.ricochetAmount - 1)) return;
            var way = __0.rigidbody2D.velocity;
            var middle = (Vector2)_running._room!.transform.Find("BossSpawnPosition").position - (Vector2)__0.transform.position;
            // Along the wall: it stands across the greater part of the way there. Towards the middle of the room, where no corner is.
            var aside = Physics2D.Raycast(__0.transform.position, way.normalized, 2f, ChaosCollisions.layerAllWallAndObst) is var wall && wall.collider != null
                ? new Vector2(-wall.normal.y, wall.normal.x) : new Vector2(-way.y, way.x).normalized;
            if (Vector2.Dot(aside, middle) < 0f) aside = -aside;
            Diagnostics.SyncRecorder.StepApart(first ? "the first wall is met further along" : "the last wall is met further along");
            __0.transform.position += (Vector3)((first ? BesideBy : Aside) * aside);
            _running._ownWallMet++;
        }

        private static readonly AccessTools.FieldRef<Projectile, int> Bounced = AccessTools.FieldRefAccess<Projectile, int>("ricochetCounter");

        private IEnumerator BlastStep(Attempt attempt, string who, bool versus)
        {
            string name = $"{who}-{(versus ? "versus" : "co-op")}-host";
            if (!Test.Wants(name)) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position;
            PlaceEverywhere(Wizard(0), middle + Vector2.left);
            PlaceEverywhere(Wizard(Guest), middle + new Vector2(-2f, -5f)); // beside the lane
            Order(BlastReady, who, "0", versus ? "0" : "1");
            yield return Within(ReadySec, () => HostSays("ready") && GuestSays() == "ready");
            bool ready = HostSays("ready") && GuestSays() == "ready";
            Order(BlastGoes, Blast, "0", "0");
            yield return Within(AppearSec, () => _seen.Count > 0);
            yield return Wait(1f);
            yield return Within(OverSec, () => !_seen.Keys.Any(ReboundSync.Flies));
            bool over = _seen.Count > 0 && !_seen.Keys.Any(ReboundSync.Flies);
            yield return Wait(SettleSec);
            string says = GuestSays(), here = Explosions();
            string[] answer = says.Split(';');
            var host = Places(here);
            var guest = Places(answer[0]);
            var left = new List<Vector2>(host);
            // Each of the guest's takes the nearest one of the host's that is left.
            var alone = guest.Where(place =>
            {
                if (left.Count == 0) return true;
                var nearest = left.OrderBy(h => Vector2.Distance(h, place)).First("an end of the host's");
                if (Vector2.Distance(nearest, place) > Near) return true;
                left.Remove(nearest);
                return false;
            }).ToList();
            float beside = answer.Length == 4 ? float.Parse(answer[2], CultureInfo.InvariantCulture) : -1f;
            string wrong = !ready ? "the guest is not ready"
                : !over ? "nothing flew on the host, or it still flies"
                : host.Count == 0 ? "proves nothing: nothing exploded on the host"
                : answer.Length != 4 || answer[1] == "0" ? "proves nothing: the guest's copy did not meet its wall, or the word was there first"
                : who == ReboundPlan.BouncesBeside && answer[3] != "1" ? "proves nothing: no copy had bounced beside the host's line when the word came"
                : who == ReboundPlan.BouncesBeside && beside < 0f ? "proves nothing: no copy was looked at after its first wall"
                : who == ReboundPlan.BouncesBeside && beside > FlightLog.Beside ? $"the guest's flew beside the host's line, by {answer[2]} units"
                : alone.Count > 0 ? $"{alone.Count} exploded where the host's did not"
                : left.Count > 0 ? $"{left.Count} of the host's did not explode on the guest" : "";
            string detail = $"host {here}; guest {says}";
            if (wrong.StartsWith("proves nothing", StringComparison.Ordinal) && attempt.Again($"{wrong} ({detail})")) { }
            else if (wrong == "") Test.Pass(name, detail);
            else Test.Fail(name, $"{wrong} ({detail})");
            _done++;
            Order(BlastEnds, Blast, "0", "0");
            yield return Within(ReadySec, () => GuestSays() == "over");
            yield return Wait(0.5f);
        }

        private string Explosions() => string.Join("/", _explosions.Select(e => Text(new[] { e.x, e.y })).ToArray());

        private static List<Vector2> Places(string text) => text == "" ? new List<Vector2>() : text.Split('/').Where(p => p.Contains(",")).Select(Place).ToList();

        private void ObeyBlast(string[] order, bool isNew, float now)
        {
            if (order[1] == BlastEnds)
            {
                _cast = false;
                _atWalls = "";
                _relic?.Deactivate();
                _relic = null;
                if (_ownWall != null) UnityEngine.Object.Destroy(_ownWall);
                foreach (var icicle in _cleared)
                    if (icicle != null) icicle.SetActive(true);
                _cleared.Clear();
                Answer(order, "over");
                return;
            }
            if (order[1] == BlastReady)
            {
                if (isNew)
                {
                    _cast = false;
                    _wordFirst = _wordPassed = false;
                    ReboundSync.LongFrameMs = 0;
                    ReboundSync.TouchesAtTheEnd = false;
                    ReboundSync.TimeIsUpFirst = false;
                    _explosions.Clear();
                    _atWalls = order[2] == Blast ? "" : order[2];
                    _bouncedAt.Clear();
                    _ownBounce.Clear();
                    _wasBeside = false;
                    _beside = -1f;
                    _ownWallMet = 0;
                    _putAhead.Clear();
                    _seen.Clear();
                    foreach (var flight in LogsOf(WaterShots)) _before.Add(flight.Key);
                    if (InputCapture.LocalSlot == 0) Equip(Water, ArcanaSlot);
                    if (_relic == null) (_relic = new ProjectileExplosionOnWall()).Activate();
                }
                if (_room == null || !AllFree || !PlayerConfigSync.Is(Wizard(0).assignedSkills[ArcanaSlot], Water)
                    || Projectile.globalProjectileWallCollisionEvents == null) return;
                Vector2 from = (Vector2)_room.transform.Find("BossSpawnPosition").position + Vector2.left;
                if (Vector2.Distance(Wizard(0).transform.position, from) > InPlace) return;
                foreach (var icicle in SceneThings.All<Icicle>())
                    if (icicle.gameObject.activeSelf && Mathf.Abs(icicle.transform.position.y - from.y) < Lane)
                    {
                        icicle.gameObject.SetActive(false);
                        _cleared.Add(icicle.gameObject);
                    }
                if (!Test.IsHostRole && _atWalls == "" && _ownWall == null && !BuildWall(from, order[4] == "1")) return;
                Wizard(0).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            foreach (var flight in LogsOf(WaterShots))
                if (!_before.Contains(flight.Key)) _seen[flight.Key] = flight.Value;
            if (_atWalls != "") NearItsEnd();
            if (_atWalls != "" && !EndsAside && !Test.IsHostRole) AfterTheFirstWall();
            // Once is enough, and the way back must be free: from then on the host's word leads. But only once the shot has bounced: its feeler touches the wall up to one step of the physics
            // before its body, and without the wall it flew on and showed what a shot shows that only grazed one, 0.05 s later (rebound-2+fps120 2027-01-01_05-26-13, cast 0.03 units off its place).
            if (_ownWall != null && _seen.Values.Any(log => log.Bounces.Length > 0))
            {
                _ownWall.SetActive(false); // Destroy waits for the end of the frame
                UnityEngine.Object.Destroy(_ownWall);
            }
            _holdSec = 0.1f;
            if (!_held) _skill = "Skill" + ArcanaSlot;
            _cast = _seen.Count == 0 && InputCapture.LocalSlot == 0;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Explosions() + ";" + _ownWallMet + ";" + _beside.ToString("0.00", CultureInfo.InvariantCulture) + ";" + (_wasBeside ? 1 : 0));
        }

        // Of the same layer as the room's wall at the end of the lane, so that the shot takes it for one.
        private bool BuildWall(Vector2 from, bool feltEarlier)
        {
            var wall = Physics2D.Raycast(from + WallAhead * Vector2.right, Vector2.right, 50f, ChaosCollisions.layerAllWallAndObst).collider;
            if (wall == null) return false;
            Diagnostics.SyncRecorder.StepApart("a wall stands in the lane");
            _ownWall = new GameObject("OwnWall") { layer = wall.gameObject.layer };
            _ownWall.transform.position = from + (WallAhead + (feltEarlier ? FeltEarlier : 0f)) * Vector2.right;
            _ownWall.AddComponent<BoxCollider2D>().size = new Vector2(WallWidth, WallHeight);
            return true;
        }

        private static void TouchesWall(Collider2D __0)
        {
            if (_running != null && _running._ownWall != null && __0 != null && __0.gameObject == _running._ownWall) _running._ownWallMet++;
        }

        private static void Explodes(Projectile __0)
        {
            if (_running == null || !(__0 is WaterBounceProjectile) || __0.attackBox == null || __0.attackBox.atkInfo == null) return; // the game shows none then
            _running._explosions.Add(__0.transform.position);
        }

        private IEnumerator Step(Attempt attempt, string who, Arcana arcana, int caster, bool versus)
        {
            if (!Test.Wants($"{who}-{arcana.Id}-{(versus ? "wizard" : "knight")}-{NameOf(caster)}")) yield break;
            Vector2 middle = _room!.transform.Find("BossSpawnPosition").position + arcana.Back * Vector3.left;
            PlaceEverywhere(Wizard(caster), middle + Vector2.left);
            PlaceEverywhere(Wizard(1 - caster), versus ? middle + arcana.Reach * Vector2.right : middle + 6f * Vector2.left);
            var knights = new List<Enemy>();
            if (!versus || who == ReboundPlan.GoesHome)
                foreach (var place in new[] { new Vector2(Away - 1f, 0f), new Vector2(Away + 1f, 2.5f) })
                {
                    var knight = Enemy.Spawn("Knight", middle + place, Level.levelContainer, false, true, false, true, false);
                    HarmlessEnemy.Make(knight); // it does not strike
                    knight.health.deathProof.AddMod(_survive);
                    knights.Add(knight);
                }
            yield return Within(2f, () => knights.All(EnemyStateSync.HasId));
            // They stand: the guest's dart meets the knight at once and the host's some 0.2 s later, in which a knight walks more than a unit. In 18 of 40 laps their ends lay more than EndsNear apart for
            // that alone, everything else was alike (rebound-1 2027-01-01_02-20-56 and 02-24-39).
            bool stand = who == ReboundPlan.TwoAtOnce || who == ReboundPlan.SpringsAside;
            if (stand)
            {
                yield return Within(5f, () => knights.All(knight => knight.fsm != null && knight.fsm.currentState != null));
                foreach (var knight in knights)
                {
                    EnemyKept.Still(knight, true);
                    knight.rigidbody2D.velocity = Vector2.zero; // nothing brakes it while it is kept
                }
            }

            string number = Array.IndexOf(All, arcana).ToString(), slot = caster.ToString();
            var problems = new List<string>();
            Order("arm", who, number, slot);
            yield return Within(ReadySec, () => HostSays("ready") && Ready(arcana, caster) && GuestSays() == "ready");
            if (GuestSays() != "ready") problems.Add("the guest is not ready");
            Order("go", who, number, slot);
            _longest = 0f;
            yield return Within(AppearSec, () => _seen.Count > 0);
            if (arcana.Retreat)
            {
                // The flames are home 0.15 seconds after they turned, before the host's word is there. So their wizard goes back, once
                // all are in the air and before the first one turns. Knights do not drive it back fast enough when the host's frames are long.
                yield return Wait(RetreatSec);
                PlaceEverywhere(Wizard(caster), middle + RetreatTo * Vector2.left);
            }
            yield return Wait(FlightSec);
            if (arcana.Chain)
            {
                // A splinter flies for up to 3.75 s after each touch: two lists of a flight that still goes on differ by the way of the word. So does the water
                // shot, to and fro between the walls for more than 4 s: with a wizard the guest's list was read 0.3 s after a touch, before that had been refused.
                yield return Within(OverSec, () => !_seen.Keys.Any(ReboundSync.Flies));
                if (_seen.Keys.Any(ReboundSync.Flies)) problems.Add("the host's still flies");
                yield return Wait(SettleSec);
            }

            if (stand)
                foreach (var knight in knights)
                    if (knight != null) EnemyKept.Still(knight, false);
            string says = GuestSays();
            string name = $"{who}-{arcana.Id}-{(versus ? "wizard" : "knight")}-{NameOf(caster)}", detail = $"host {Flights()}; guest {says}";
            if (who != ReboundPlan.TwoAtOnce || MetTwo(Read(Flights()), Read(says)) || !attempt.Again($"no word came to a dart that had had its last contact ({detail})"))
            // Of a longer frame the game counts no more than this, and a splinter lives by its clock. The host's game stood still for 0.54 s, its splinters flew on for 0.2 s after the guest's own were
            // over, and touched twice more (rebound-2 2026-12-30_10-36-44, lap 1 of goes-home-UseVoltSplinter-knight-guest). The last try is judged as it is.
            if (arcana.Type != typeof(VoltSplinterProjectile) || _longest <= Time.maximumDeltaTime
                || !attempt.Again($"the host's game stood still for {_longest.ToString("0.00", CultureInfo.InvariantCulture)} s while they flew ({detail})"))
            // The host's spear meets the second knight one or two frames after the first. With both words in one physics step of the guest its own cannot touch in between (trial of VOLLEYICICLE,
            // rebound-1 2026-12-31_13-58-52: words 15 ms apart, 18 in the lap that was good).
            if (who != WordFirst || versus || arcana.Type != typeof(ShockSpear) || Read(says) is not { Count: > 0 } spears || spears.Values.Any(f => f[4] != "0")
                || !attempt.Again($"both words came before the guest's could touch again ({detail})"))
            {
                Judge(who, arcana, caster, versus, says, problems);
                if (problems.Count == 0) Test.Pass(name, detail);
                else Test.Fail(name, $"{string.Join("; ", problems.ToArray())} ({detail})");
                _done++;
            }

            if (knights.Count > 0)
            {
                Order("end", who, number, slot);
                yield return Wait(0.3f);
                foreach (var knight in knights)
                {
                    knight.health.deathProof.RemoveMod(_survive);
                    if (knight != null) knight.health.TakeDamage(new AttackInfo { skillID = "ReboundTest", damage = 99999 });
                }
            }
            yield return Wait(1.5f);
        }

        private void Judge(string who, Arcana arcana, int caster, bool versus, string says, List<string> problems)
        {
            var host = Read(Flights());
            var guest = Read(says);
            bool hostMisses = who == HostMisses || who == LastMisses || who == PlainMisses || ReboundPlan.IsShortened(who);
            if (who == WordPassed)
            {
                _passedSteps++;
                _struckAgain += guest.Values.Sum(f => int.Parse(f[5]));
                _passedAgain += guest.Values.Sum(f => int.Parse(f[4]) + int.Parse(f[5]));
            }
            if (host.Count == 0) problems.Add("nothing flew on the host");
            if (arcana.Chain && host.Values.Any(f => f[1] != "") == hostMisses)
                problems.Add(hostMisses ? "the host's touched somebody" : "the host's touched nobody");
            if ((who == ReboundPlan.OwnOver || who == ReboundPlan.FriendOver) && guest.Values.All(f => f[12] == "0" && (who != ReboundPlan.FriendOver || f[13] == "")) && problems.Count == 0 && guest.Values.Any(f => f[1] != "")) problems.Add("nothing was tested: none of the guest's was over before the word about a touch");
            if (who == OverFirst)
            {
                if (host.Values.All(f => !f[1].Contains(","))) problems.Add("proves nothing: the host's touched only one");
                foreach (var flight in guest)
                    if (flight.Value[9] != (flight.Value[1].Split(',').Length - 1).ToString()) problems.Add($"{flight.Key} burst {flight.Value[9]} times on the guest once it was over");
            }
            if (who == ReboundPlan.TwoAtOnce && !MetTwo(host, guest)) problems.Add("proves nothing: no word came to a dart that had had its last contact");
            if (who == ReboundPlan.TimeFirst && guest.Values.All(f => f[13] == "")) problems.Add("proves nothing: the host's word found none that was over");
            if ((caster == 0 || who == ReboundPlan.TimeFirst) && arcana.Type == typeof(ThunderOrbProjectile))
            {
                foreach (var flight in host)
                    if (guest.TryGetValue(flight.Key, out var friends) && !SameBursts(flight.Value[16], friends[16]))
                        problems.Add($"{flight.Key} burst {friends[16].Split('/').Length} times on the guest, at {friends[16]}, and on the host at {flight.Value[16]}");
                if (problems.Count == 0 && hostMisses && guest.Values.All(f => f[4] == "0")) problems.Add("proves nothing: the guest's met nobody");
            }
            else if (hostMisses && arcana.Type == typeof(ThunderOrbProjectile))
                foreach (var flight in guest)
                    if (flight.Value[9] != "1") problems.Add($"{flight.Key} burst {flight.Value[9]} times on the guest where the host's time was up");
            if (!arcana.Chain && host.Values.All(f => f[0] == "")) problems.Add("the host's never turned");
            if (who == WordFirst && !versus && arcana.Type == typeof(ShockSpear) && guest.Values.All(f => f[4] == "0")) problems.Add("proves nothing: the guest's touched nobody again");
            if (hostMisses && arcana.Type == typeof(VoltSplinterProjectile))
            {
                if (guest.Values.All(f => f[6] == "0")) problems.Add("proves nothing: the guest's touched nobody by itself");
                foreach (var flight in guest)
                    if (flight.Value[6] != "0" && flight.Value[7] == "0") problems.Add($"{flight.Key} ended on the guest after a touch that did not count");
            }
            if (arcana.Type == typeof(VoltSplinterProjectile))
                foreach (var flight in guest)
                    if (float.Parse(flight.Value[14], CultureInfo.InvariantCulture) > StraysUpTo)
                        problems.Add($"{flight.Key} flew {flight.Value[14]} units from a touch on the guest while the host's word was late");
            if (who == ReboundPlan.GoesHome)
            {
                if (guest.Values.All(f => f[12] == "0")) problems.Add("proves nothing: the guest's never went on where the host's went home");
                foreach (var flight in guest)
                    if (flight.Value[11] != "" && Vector2.Distance(Place(flight.Value[11]), Wizard(caster).transform.position) > StaysWithin)
                        problems.Add($"{flight.Key} left the room on the guest, it ended at {flight.Value[11]}");
            }
            if (hostMisses && arcana.Type == typeof(ShockSpear) && host.Values.All(f => f[10] == "0")) problems.Add("proves nothing: the host's met no wall");
            // Where nothing on the host's way stopped it: a copy that touched somebody there was seen to go another way, up to the other end of the room.
            // The guest's own keeps the longer wait: its player has seen the hit.
            if (ReboundPlan.IsShortened(who))
            {
                if (guest.Values.All(f => f[7] == "0")) problems.Add("proves nothing: none went back on the guest");
                foreach (var flight in host)
                    if (guest.TryGetValue(flight.Key, out var other) && other[7] != "0" && flight.Value[11] != "" && (other[11] == "" || Vector2.Distance(Place(flight.Value[11]), Place(other[11])) > EndsNear))
                        problems.Add($"{flight.Key} was over early on the guest and ended at {other[11]}, not at {flight.Value[11]}");
            }
            if (who == ReboundPlan.SpringsAside)
            {
                if (guest.Values.All(f => f[3] == "0")) problems.Add("proves nothing: the guest's touched nobody by itself");
                foreach (var flight in host)
                    if (flight.Value[1] != "" && guest.TryGetValue(flight.Key, out var other) && flight.Value[11] != "" && (other[11] == "" || Vector2.Distance(Place(flight.Value[11]), Place(other[11])) > EndsNear))
                        problems.Add($"{flight.Key} ended elsewhere on the guest, at {other[11]} and not at {flight.Value[11]}");
            }
            if (hostMisses && caster == 0 && arcana.Type == typeof(ShockSpear) && guest.Values.Any(f => f[7] == "0" || f[2] != "")) problems.Add("proves nothing: the guest's was not taken back, or met a thing afterwards");
            if (arcana.Type == typeof(ShockSpear))
                foreach (var side in new[] { host, guest })
                    foreach (var flight in side)
                        if (flight.Value[17] != "0") problems.Add($"{flight.Value[17]} glows without its spear {(side == host ? "on the host" : "on the guest")}");
            foreach (var flight in guest)
            {
                string[] back = flight.Value[15].Split('/'); // before its first touch, after it was refused, walls, ends shown again
                if (back[3] != "0") problems.Add($"{flight.Key} showed its end again on the guest after it was taken away");
                if (back[1] == "0.0") continue;
                if (back[0] != back[1]) problems.Add($"{flight.Key} flew on at {back[1]} units a second after a touch that did not count, and at {back[0]} before it");
                if (back[2] != "1") problems.Add($"{flight.Key} flew on through walls after a touch that did not count");
            }
            if (hostMisses && !ReboundPlan.IsShortened(who) && caster == 0 && (arcana.Type == typeof(ShockDart) || arcana.Type == typeof(ShockSpear)))
                foreach (var flight in host)
                    if (guest.TryGetValue(flight.Key, out var other) && flight.Value[11] != "" && (other[11] == "" || Vector2.Distance(Place(flight.Value[11]), Place(other[11])) > EndsNear))
                        problems.Add($"{flight.Key} ended elsewhere on the guest, at {other[11]} and not at {flight.Value[11]}");
            foreach (var flight in host)
            {
                if (!guest.TryGetValue(flight.Key, out var there)) problems.Add($"{flight.Key} did not fly on the guest");
                else if (!(arcana.Type == typeof(VoltSplinterProjectile) ? ReboundPlan.SameTouches(flight.Value[1], there[1], there[13]) : flight.Value[1] == there[1] || MetTwoAtOnce(arcana, flight.Value, there))) problems.Add($"{flight.Key} touched others on the guest");
                else if (arcana.Type == typeof(ShockSpear) && (flight.Value[8] != flight.Value[3] || there[8] != there[3]))
                    problems.Add($"{flight.Key} sparked {flight.Value[8]} times for {flight.Value[3]} touches on the host, {there[8]} for {there[3]} on the guest");
                else if (flight.Value[10] != "0" && there[10] == "0") problems.Add($"{flight.Key} met a wall on the host only");
                else if ((flight.Value[0] == "") != (there[0] == "") || (there[0] != "" && Vector2.Distance(Place(flight.Value[0]), Place(there[0])) > Near))
                    problems.Add($"{flight.Key} turned elsewhere on the guest");
                else if ((who == WordFirst || who == WordPassed) && there[5] != "0") problems.Add($"{flight.Key} touched the same one again too soon on the guest, {there[5]} times");
                else if ((who == WordFirst || who == WordPassed) && int.Parse(there[6]) > (versus ? 1 : 2)) problems.Add($"{flight.Key} struck {there[6]} times on the guest without the host");
                else if (!hostMisses && !SameWalls(flight.Value[2], there[2])) problems.Add($"{flight.Key} bounced elsewhere on the guest");
            }
        }

        // -- Both copies -------------------------------------------------------------------------

        private static readonly AccessTools.FieldRef<ParticleEffect, bool> Plays = AccessTools.FieldRefAccess<ParticleEffect, bool>("playing");

        // The way of the spears goes past the room's icicles. A touch taken back leaves the guest's spear free to meet one by itself, and that puts its glow out: without the repair the steps passed
        // (rebound-3 2026-12-31_05-28-45). In a whole run the steps before had broken them. On both screens.
        private static void FreeTheWay()
        {
            foreach (var thing in SceneThings.All<Destructible>())
                if (Mathf.Abs(thing.transform.position.y - 38.5f) < 4f)
                    foreach (var part in thing.GetComponentsInChildren<Collider2D>()) part.enabled = false;
        }

        // Of the kind that the spear has: on, and what it followed is gone.
        private static int LoneGlows() => UnityEngine.Object.FindObjectsOfType<ParticleEffect>()
            .Count(e => Plays(e) && e.followTransform == null && e.name.StartsWith("LightningAuraEffect", StringComparison.Ordinal));

        private static bool SameBursts(string host, string guest)
        {
            string[] here = host.Split('/'), there = guest.Split('/');
            return host != "" && guest != "" && here.Length == there.Length && !here.Where((place, i) => Vector2.Distance(Place(place), Place(there[i])) > Near).Any();
        }

        // By the number of the flight: where it burst, on this screen.
        private readonly Dictionary<int, string> _orbBursts = new Dictionary<int, string>();

        private static void OrbBursts(ThunderOrbProjectile __instance, Vector2 __0, bool ___burstCreated)
        {
            int id = ReboundSync.IdOf(__instance);
            if (_running == null || id == 0 || ___burstCreated) return;
            string at = Text(new[] { __0.x, __0.y });
            _running._orbBursts[id] = _running._orbBursts.TryGetValue(id, out string others) ? others + "/" + at : at;
        }

        // The host's had one contact more than it may, and the guest's was over with its last one as the word came.
        private static bool MetTwo(Dictionary<string, string[]> host, Dictionary<string, string[]> guest) => host.Any(f =>
            f.Value[18].Split('/') is var met && int.Parse(met[0]) > int.Parse(met[1]) && guest.TryGetValue(f.Key, out var there) && there[19] != "");

        private static bool MetTwoAtOnce(Arcana arcana, string[] host, string[] guest)
        {
            if (!arcana.Short) return false;
            string[] here = host[18].Split('/'), there = guest[18].Split('/');
            return host[11] != "" && guest[11] != "" && Vector2.Distance(Place(host[11]), Place(guest[11])) <= EndsNear
                && ReboundPlan.MetTwoAtOnce(host[1], guest[1], guest[19], int.Parse(here[0]), int.Parse(there[0]), int.Parse(here[1]));
        }

        // The last one of the guest's can come after the host's is over.
        private static bool SameWalls(string host, string guest)
        {
            string[] here = host.Split('/'), there = guest.Split('/');
            return host == "" || (guest != "" && there.Length >= here.Length && !here.Where((place, i) => Vector2.Distance(Place(place), Place(there[i])) > Near).Any());
        }

        // The last three: glows of the spear's kind whose spear is gone, on this screen; its contacts as it ended/how many it may have; whom the word named that came once it had had them all.
        // number:x,y:whom,whom:x,y/x,y:touches:repeats:too soon:ahead:went back:sparks:bursts once it was over:walls that a spark or a burst showed for each:where it was as it ended:times sent home or on by the word:whom the host's touched when it was over:how far it strayed while a word was late:speed before its first touch/after that was refused/whether walls stop it then/times its end showed again after it was taken away:where an orb burst; the fourth are the walls that it bounced off
        private float _glowsAt;
        private int _glows;

        // The glows are looked for only once the shots are over, twice a second.
        private string Flights()
        {
            if (_seen.Count == 0 || _seen.Keys.Any(ReboundSync.Flies)) _glows = 0;
            else if (Time.unscaledTime >= _glowsAt)
            {
                _glowsAt = Time.unscaledTime + 0.5f;
                _glows = LoneGlows();
            }
            return Flights(_glows);
        }

        private string Flights(int lone) => string.Join(" ", _seen.Take(MostFlights).Select(f =>
        {
            var turn = f.Value.Turn;
            string place = turn == null ? "" : Text(turn), walls = string.Join("/", f.Value.Bounces.Select(Text).ToArray());
            return $"{f.Key}:{place}:{string.Join(",", f.Value.Whom.Select(w => w.ToString()).ToArray())}:{walls}:{f.Value.Touches}:{f.Value.Repeats}:{f.Value.TooSoon}:{f.Value.MostAhead}:{f.Value.WentBack}:{f.Value.Sparks}:{f.Value.Afterwards}:{f.Value.Walls}:{(f.Value.End == null ? "" : Text(f.Value.End))}:{f.Value.Homeward + f.Value.FlewOn}:{string.Join(",", f.Value.After.Select(w => w.ToString()).ToArray())}:{f.Value.Strayed.ToString("F1", CultureInfo.InvariantCulture)}:{f.Value.SpeedBefore.ToString("F1", CultureInfo.InvariantCulture)}/{f.Value.SpeedBack.ToString("F1", CultureInfo.InvariantCulture)}/{(f.Value.WallsBack ? 1 : 0)}/{f.Value.EndedAgain}:{(_orbBursts.TryGetValue(f.Key, out string bursts) ? bursts : "")}:{lone}:{f.Value.Contacts}/{f.Value.Most}:{string.Join(",", f.Value.AfterItsLast.Select(w => w.ToString()).ToArray())}";
        }).ToArray());

        private static string Text(float[] place) => string.Join(",", place.Select(n => n.ToString("F2", CultureInfo.InvariantCulture)).ToArray());

        private static Dictionary<string, string[]> Read(string flights) => flights.Split(' ').Select(f => f.Split(':')).Where(f => f.Length == 21)
            .ToDictionary(f => f[0], f => f.Skip(1).ToArray());

        private static Vector2 Place(string text)
        {
            var n = text.Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            return new Vector2(n[0], n[1]);
        }

        public new void Tick(float now)
        {
            // Nobody walks through the door here, and the boss must not come.
            if (_room == null && SceneManager.GetActiveScene().name == RoomScene) _room = SceneThings.One<BossRoomEventHandler>();
            if (_room != null) _room.GetComponent<Collider2D>().enabled = false;
            _longest = Mathf.Max(_longest, Time.unscaledDeltaTime);
            base.Tick(now);
        }

        private static bool Ready(Arcana arcana, int caster) => AllFree
            && PlayerConfigSync.Is(Wizard(caster).assignedSkills[arcana.Slot], arcana.Wanted);

        // order: number, stage, who misses, which arcana, slot of the caster
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Wizard(0) == null || Wizard(Guest) == null) return;
            foreach (int slot in new[] { 0, Guest })
                if (!Wizard(slot).health.deathProof.CurrentValue) Wizard(slot).health.deathProof.AddMod(_survive);
            if (order[1] == AxeReady || order[1] == AxeGoes) { ObeyAxe(order, isNew, now); return; }
            if (order[1] == BlastReady || order[1] == BlastGoes || order[1] == BlastEnds) { ObeyBlast(order, isNew, now); return; }
            if (order[1] == WallReady || order[1] == WallGoes || order[1] == WallOver) { ObeyWall(order, isNew, now); return; }
            if (order[1] == RoomReady || order[1] == RoomGoes) { ObeyRoom(order, isNew, now); return; }
            _asksRoom = false;
            var arcana = All[int.Parse(order[3])];
            int caster = int.Parse(order[4]);
            _wordFirst = !Test.IsHostRole && (order[2] == WordFirst || order[2] == WordPassed);
            _wordPassed = _wordFirst && order[2] == WordPassed;
            // The guest's knights die only when the host's do.
            if (!Test.IsHostRole && SceneManager.GetActiveScene().name == RoomScene) KeepKnightsAlive(_survive, order[1] != "end");
            if (order[1] == "end") { _cast = false; return; }
            if (order[1] == "arm")
            {
                if (isNew)
                {
                    _cast = false;
                    _seen.Clear();
                    _orbBursts.Clear();
                    _delayed.Clear();
                    _napped = false;
                    _napAt = 0f;
                    _off.Clear();
                    _seesAgain.Clear();
                    _passing.Clear();
                    _twoAtOnce = null;
                    _springsAside = false;
                    _hasFirst = false;
                    _passes = null;
                    foreach (var flight in LogsOf(arcana)) _before.Add(flight.Key);
                    if (caster == InputCapture.LocalSlot) Equip(arcana.Wanted, arcana.Slot);
                    if (arcana.Type == typeof(ShockSpear)) FreeTheWay();
                }
                if (!Ready(arcana, caster)) return;
                Wizard(caster).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
                return;
            }
            foreach (var flight in LogsOf(arcana))
                if (!_before.Contains(flight.Key)) _seen[flight.Key] = flight.Value;
            bool isOrb = arcana.Type == typeof(ThunderOrbProjectile);
            if (order[2] == PlainMisses) MakePlain(arcana);
            if (Test.IsHostRole && order[2] == PlainMisses) Miss(arcana);
            else if (!Test.IsHostRole && isOrb && order[2] == HostMisses) TouchOne(arcana);
            else if (order[2] == (Test.IsHostRole ? HostMisses : GuestMisses) || Test.IsHostRole && (order[2] == LastMisses || ReboundPlan.IsShortened(order[2]))) Miss(arcana);
            else if (order[2] == ReboundPlan.TimeFirst)
            {
                if (Test.IsHostRole) TouchOne(arcana);
                else WaitsForTheWord(arcana);
            }
            else if (order[2] == EndsEarly) HasLessTime(arcana);
            else if (order[2] == ReboundPlan.LongFrame)
            {
                HasLessTime(arcana);
                StandsStillOnce(now);
            }
            else if ((order[2] == ReboundPlan.OwnOver || order[2] == ReboundPlan.FriendOver) && !Test.IsHostRole)
            {
                Miss(arcana);
                IsOverSoon(arcana);
            }
            else if (order[2] == LastMisses) HasOneLeft(arcana);
            else if (order[2] == ReboundPlan.TwoAtOnce) MeetsTwoAtOnce(arcana, caster);
            else if (order[2] == ReboundPlan.SpringsAside)
            {
                foreach (Projectile flying in SceneThings.All(arcana.Type)) flying.ricochetRadius = SeesNobody;
                _springsAside = !Test.IsHostRole;
            }
            else if (order[2] == ReboundPlan.GoesHome && Test.IsHostRole)
                foreach (Projectile flying in SceneThings.All(arcana.Type)) flying.ricochetRadius = SeesNobody;
            else if (order[2] == OverFirst && !Test.IsHostRole) TouchOne(arcana);
            else if (_wordFirst)
            {
                LetPassed();
                Miss(arcana);
            }
            ReboundSync.LongFrameMs = order[2] == GuestMisses ? HitchMs : 0;
            ReboundSync.TouchesAtTheEnd = order[2] == ReboundPlan.TouchAtEnd && !Test.IsHostRole;
            ReboundSync.TimeIsUpFirst = order[2] == ReboundPlan.TimeFirst && !Test.IsHostRole;
            if (ReboundSync.TouchesAtTheEnd) Diagnostics.SyncRecorder.StepApart("a dart has less time");
            _holdSec = arcana.HoldSec;
            if (!_held) _skill = "Skill" + arcana.Slot;
            _cast = _seen.Count == 0 && caster == InputCapture.LocalSlot;
            if (now < _answerAt) return;
            _answerAt = now + AnswerSec;
            Answer(order, Flights());
        }

        private static IEnumerable<KeyValuePair<int, FlightLog>> LogsOf(Arcana arcana) =>
            arcana.Type == typeof(EarthDrillProjectile) ? DrillSync.Logs : ReboundSync.LogsOf(arcana.Type);

        private static void Equip(RunArcana wanted, int slot)
        {
            var arcana = Own.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            Wardrobe.Put(arcana, slot, wanted);
            PlayerConfigSync.GiveArcana(Own, arcana, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
        }

        private readonly HashSet<Projectile> _seesAgain = new HashSet<Projectile>();
        private readonly List<KeyValuePair<Projectile, Collider2D>> _off = new List<KeyValuePair<Projectile, Collider2D>>(); // what Miss switched off

        // Only in word-first anything but the guest's first touch depends on this: elsewhere they stay off.
        private static void SeesAgain(Projectile shot, Entity? target)
        {
            if (_running == null || !_running._wordFirst || _running._seesAgain.Contains(shot)) return;
            if (_running._wordPassed)
            {
                if (!_running._passing.ContainsKey(shot)) _running._passing.Add(shot, shot.transform.position);
                return;
            }
            if (shot is ShockSpear && target is Enemy knight)
            {
                // The host's word puts right where it stands a moment later.
                Vector2 off = (Vector2)shot.transform.position + Under * shot.moveVector.normalized - (Vector2)knight.hurtBoxTransform.position;
                knight.transform.position += (Vector3)off;
                knight.rigidbody2D.position = knight.transform.position;
            }
            _running.TouchesAgain(shot);
        }

        private void TouchesAgain(Projectile shot)
        {
            _seesAgain.Add(shot);
            foreach (var one in _off)
                if (ReferenceEquals(one.Key, shot) && one.Value != null) one.Value.enabled = true;
        }

        private void LetPassed()
        {
            foreach (var shot in _passing.Keys.ToList())
            {
                if (shot != null && Vector2.Distance(shot.transform.position, _passing[shot]) < Passed) continue;
                _passing.Remove(shot!);
                if (shot != null) TouchesAgain(shot);
            }
        }

        private readonly Dictionary<Projectile, Vector2> _passing = new Dictionary<Projectile, Vector2>(); // where the host's word put them
        private bool _wordFirst, _wordPassed; // on this screen, in this step

        private static readonly AccessTools.FieldRef<Projectile, int> Counted = AccessTools.FieldRefAccess<Projectile, int>("ricochetCounter");

        private static void HasOneLeft(Arcana arcana)
        {
            foreach (Projectile flying in SceneThings.All(arcana.Type))
                if (Counted(flying) < flying.ricochetAmount - 1) Counted(flying) = flying.ricochetAmount - 1;
        }

        // The dart that left first, once: it has one contact left and is put where its target stands, with a thing. The guest's goes at once and meets the thing only. The host's goes through its target and
        // is put back there from behind it, so the guest's is over when the word comes. The others touch nobody.
        private void MeetsTwoAtOnce(Arcana arcana, int caster)
        {
            var from = (Vector2)Wizard(caster).transform.position;
            if (!_hasFirst)
            {
                _twoAtOnce = SceneThings.All(arcana.Type).Cast<Projectile>().OrderByDescending(p => Vector2.Distance(p.transform.position, from)).FirstOrDefault();
                _hasFirst = _twoAtOnce != null; // once it is over it equals null as well
            }
            var first = _twoAtOnce;
            foreach (Projectile flying in SceneThings.All(arcana.Type))
                if (flying != first) MissOne(flying);
            if (first == null || _delayed.Contains(first)) return;
            Diagnostics.SyncRecorder.StepApart("a dart meets two at once");
            Counted(first) = first.ricochetAmount - 1;
            var target = GameController.pvpOn ? Wizard(1 - caster)
                : (Entity?)SceneThings.All<Enemy>().Where(e => e.GetComponent<EnemyNetId>() != null).OrderBy(e => Vector2.Distance(e.transform.position, from)).FirstOrDefault();
            if (target == null) return;
            Vector2 there = target.hurtBoxTransform != null ? target.hurtBoxTransform.position : target.transform.position;
            if (Test.IsHostRole && _passes == null && target.hurtBoxCollider != null)
            {
                _passes = target.hurtBoxCollider;
                GoThrough(first, _passes, true);
            }
            if (Test.IsHostRole && Vector2.Dot((Vector2)first.transform.position - there, (there - from).normalized) < BehindIt) return;
            // One that is whole: a broken one stays in the room with its hurt box switched off, and so would its copy be. In a whole run the steps before break some (rebound-1 2027-01-01_00-03-44: no dart met the copy).
            var icicle = SceneThings.All<Icicle>().OrderByDescending(i => i.hurtBoxTransform != null && i.hurtBoxTransform.gameObject.activeInHierarchy).FirstOrDefault();
            if (icicle == null) { Test.Fail("two-at-once", "no icicle in this room"); return; }
            _delayed.Add(first);
            var copy = UnityEngine.Object.Instantiate(icicle, there, Quaternion.identity);
            copy.health.deathProof.AddMod(_survive); // each screen has its own
            // Its hurt box alone: the target stands in it, and a dart that comes to a body of the walls' layer is over before the game counts that (Projectile.HandleWallCollision).
            foreach (var part in copy.GetComponentsInChildren<Collider2D>()) part.enabled = part == copy.hurtBoxCollider;
            if (copy.hurtBoxCollider == null) { Test.Fail("two-at-once", "the icicle has no hurt box"); return; }
            copy.hurtBoxCollider.gameObject.SetActive(true); // if all are broken
            copy.hurtBoxCollider.enabled = true;
            if (!copy.hurtBoxCollider.isActiveAndEnabled) { Test.Fail("two-at-once", "the icicle's hurt box is switched off: nothing can meet it"); return; }
            copy.hurtBoxCollider.isTrigger = true;
            if (Test.IsHostRole && _passes != null) GoThrough(first, _passes, false); // now it meets both in one step
            else if (!Test.IsHostRole && target.hurtBoxCollider != null) GoThrough(first, target.hurtBoxCollider, true);
            UnityEngine.Object.Destroy(copy.gameObject, 1f);
            first.transform.position = new Vector3(there.x, there.y, first.transform.position.z);
        }

        // So far behind its target the host's is put back: 0.2 s after it left the hand or more, and it flies three units further at least. As it was laid 1.5 units before the target, the copy of a friend's
        // dart, which sets out by the way of the line later, had once not had its last contact as the word came (rebound-1 2027-01-01_01-55-00, one try of two).
        private const float BehindIt = 3f;

        // The host's touches its target only once the thing lies there, however the pictures fall: a dart flies half a unit in one and touches a knight from 1.9 to 1.6 units on, so that it had often
        // done so before a picture saw it nearly there (rebound-1 2027-01-01_00-52-18, two tries of six, and 01-33-10, three in a row).
        private Collider2D? _passes; // what it goes through until then

        private static void GoThrough(Projectile dart, Collider2D whom, bool through)
        {
            if (dart.attackBox == null) return;
            foreach (var touch in dart.attackBox.GetComponentsInChildren<Collider2D>()) Physics2D.IgnoreCollision(touch, whom, through);
        }
        private Projectile? _twoAtOnce;
        private bool _hasFirst;

        private static void MissOne(Projectile flying)
        {
            if (flying.attackBox == null) return;
            foreach (var touch in flying.attackBox.GetComponentsInChildren<Collider2D>()) touch.enabled = false;
        }

        // A guest's dart that is ahead of the host's, once each and before it touches anybody.
        private const float TurnedBy = 14f; // less than what a shot with a target may differ by
        private bool _springsAside; // guest: this step

        private static void DartComes(ShockDart __instance, out Vector2 __state) => __state = __instance.moveVector;

        private static void DartSpringsAside(ShockDart __instance, Vector2 __state)
        {
            if (_running == null || !_running._springsAside || __instance.moveVector == __state) return;
            Diagnostics.SyncRecorder.StepApart("a dart springs another way");
            __instance.moveVector = Quaternion.Euler(0f, 0f, TurnedBy) * __instance.moveVector;
        }

        private void HasLessTime(Arcana arcana)
        {
            Diagnostics.SyncRecorder.StepApart("a dart has less time");
            foreach (Projectile flying in SceneThings.All(arcana.Type))
                if (Counted(flying) == 0 && _delayed.Add(flying)) ChaosStopwatch.AddToRemaingTime(flying.flyStopwatchID, -LessSec);
        }

        // As the fourth dart has just left: it, the one before and the one after it touch, end and are told of within one frame.
        private void StandsStillOnce(float now)
        {
            if (_delayed.Count < 4 || _napped) return;
            if (_napAt == 0f) _napAt = now + 0.05f;
            if (now < _napAt) return;
            _napped = true;
            LaneLink.Nap(LongNapMs);
        }

        private const int LongNapMs = 200;
        private float _napAt;
        private bool _napped;

        // A touch is four units away or more, and it flies 28 a second.
        private void IsOverSoon(Arcana arcana)
        {
            Diagnostics.SyncRecorder.StepApart("a dart is over early");
            foreach (Projectile flying in SceneThings.All(arcana.Type))
                if (Counted(flying) == 0 && _delayed.Add(flying)) ChaosStopwatch.Refresh(flying.flyStopwatchID, SoonSec);
        }

        // Touches nobody by itself and still flies when the word comes: that ends it, see ReboundSync.TimeIsUpFirst.
        private void WaitsForTheWord(Arcana arcana)
        {
            Diagnostics.SyncRecorder.StepApart("the time of an orb is up");
            Miss(arcana);
            foreach (Projectile flying in SceneThings.All(arcana.Type))
                if (_delayed.Add(flying)) ChaosStopwatch.AddToRemaingTime(flying.flyStopwatchID, LongerSec);
        }

        private static void TouchOne(Arcana arcana)
        {
            Diagnostics.SyncRecorder.StepApart("a shot has one target left");
            foreach (Projectile flying in SceneThings.All(arcana.Type)) flying.ricochetAmount = 1;
        }

        // As without the upgrade (Player.ThunderOrbBasic.CreateThunderOrb).
        private static void MakePlain(Arcana arcana)
        {
            Diagnostics.SyncRecorder.StepApart("an orb without the upgrade");
            foreach (Projectile flying in SceneThings.All(arcana.Type))
            {
                flying.ricochet = false;
                flying.disableOnHit = true;
            }
        }

        private void Miss(Arcana arcana)
        {
            foreach (Projectile flying in SceneThings.All(arcana.Type))
            {
                if (flying.attackBox == null || _seesAgain.Contains(flying)) continue;
                foreach (var touch in flying.attackBox.GetComponentsInChildren<Collider2D>())
                {
                    if (!touch.enabled) continue;
                    touch.enabled = false;
                    if (_wordFirst) _off.Add(new KeyValuePair<Projectile, Collider2D>(flying, touch));
                }
                if (!arcana.Chain && !flying.boomerangReturning && !ChaosStopwatch.Check(flying.flyStopwatchID) && _delayed.Add(flying))
                    ChaosStopwatch.AddToRemaingTime(flying.flyStopwatchID, LongerSec);
            }
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.right };
            float now = Time.unscaledTime;
            if (_held && now >= _releaseAt)
            {
                _held = false;
                _pressAt = now + RetrySec;
                state.ReleasedButtons.Add(_skill);
            }
            else if (_held) state.HeldButtons.Add(_skill);
            else if (_cast && now >= _pressAt)
            {
                _held = true;
                _releaseAt = now + _holdSec;
                state.PressedButtons.Add(_skill);
                state.HeldButtons.Add(_skill);
            }
            return state;
        }

        private static List<ReboundPlan.Row> AllRows() => ReboundPlan.Rows(All.Select(a => new ReboundPlan.Arcana
        {
            Id = a.Id, Chain = a.Chain, Immune = a.Immune, Circles = a.Type == typeof(VoltSplinterProjectile), OnlyOver = a.Type == typeof(ThunderOrbProjectile), Short = a.Short,
        }).ToList(), NameOf);

        public override Func<IEnumerable<string>> StepNames => () => AllRows().Select(row => row.Name);

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            // Whether a shot comes past the same knight again is up to where the knights walk: 2 to 13 times in each of twelve steps. One step may have none.
            if (_passedSteps > 1)
                Test.None("passed-again", _struckAgain, _passedAgain, $"touches of the one that the host's word had named counted again, in {_passedSteps} steps");
            if (_done > 0) Test.Pass("all-turned", $"{_done} steps");
            else Test.Fail("all-turned", "no step was done");
        }
    }
}
#endif
