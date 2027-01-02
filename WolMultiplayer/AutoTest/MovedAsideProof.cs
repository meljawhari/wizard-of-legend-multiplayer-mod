#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // moved-aside          in an empty boss room
    // moved-aside-versus   in the arena, the first part, back-in-slow-motion, past-a-friend, put-and-pushed, put-in-flight, portal-where-it-landed, stunned-in-a-body,
    //                      stunned-under-a-block and stunned-on-the-dead only
    // Something moves the guest's wizard on the host while it only stands.
    //   carried               as by an enemy that walks into it: on the guest it went along
    //   carried-without-jump  and did not stay behind first and jump after it
    //   stuck-in-the-wall     the host's game freed it from a wall every time
    //   only-the-host-frees-it   the guest's game did not do that too, at another moment and to another place
    //                         (the game does it on the floors of a run only: here it is told that this is one)
    //   on-an-enemy           a knight comes to stand where the wizard is, on the host a little to the left of it and on the guest
    //                         to the right, and walks to the right: it does not take the guest's own wizard along. The wizard
    //                         counts as one that casts (NotWhileCasting): one that only stands goes to the host's place at once,
    //                         through the knight if need be, and would pass without Overlap
    //   passed-through        for that the two passed through each other on the guest each time
    //
    //   put-and-pushed        the host puts the standing wizard 2.4 units further on, and the bodies there have already pushed the one on the
    //                         guest just as far when the word comes (the test puts it there itself): it ends where the host has it. Without
    //                         "place && _stands ? hostPosition" in OwnActionPrediction.Correct it ends 2.4 units beyond, as when a portal put
    //                         three wizards on one spot
    //
    //   put-in-flight         the same while the guest's wizard is still in its flight back to where it stood ("TeleToLoc", as after a pit), which has ended on the host:
    //                         it comes down at the host's place
    //   portal-where-it-landed  for that, and for the copy of the host's wizard: the flight is over at once and opens its one portal where the host's came down, not where the wizard was
    //                         put after it (last-shots-3 2026-12-30_10-36-59, 271.4 s)
    //
    //   in-a-ring             the pillars of the earth boss rise around the guest's wizard, which stands in the middle on the host and at that moment between two of them
    //                         on its own screen: it goes to the host's place and is not thrown out of the ring
    //   ring-was-passed       for that it really stood there, and passed through pillars, each time
    //
    //   against-a-ring        such a ring rises right before the host's wizard, and before the guest's own, which walks against it: on the guest it does not walk
    //                         into the ring that holds up the host's
    //   ring-held-it          for that it was held up there, and really walked on the host, each time
    //   in-a-notch            the same into the notch between two of the pillars, where the host's stands: the guest's stands there too and does not shake. The game's physics makes the host's
    //                         own wizard tremble there by less than a pixel, now and then: what the copy does after it does not count (StepsBack.cs)
    //
    //   late-lunge-at-an-enemy  the lunge again, while the guest's pictures take 0.1 s: its copy casts after it has heard where the host's slid to, and slides no further than that.
    //                         Without HostWentInCast in BodyOverlaps.cs it slides a whole unit
    //   run-at-an-enemy       the host's wizard runs against an enemy in which its copy stands a little: the copy does not run on through it
    //   on-a-friend           the host's wizard stands behind such a knight, and its copy on the guest came to stand before it, as after a step
    //                         that the host's could not make: the knight does not take the copy along
    //
    //   in-a-friend           a knight comes to stand where the host's wizard casts, a little to the right of it, and to the left of its copy:
    //                         the copy passes through it and is not pushed off to the right first
    //   lunge-at-an-enemy     the host's wizard stands before such a knight and casts Creeping Tendril at it, while its copy is in the knight: the copy does not fly
    //                         through the knight that holds up the host's
    //   lunge-was-stopped     for that something had to stop the copy there
    //   swing-at-an-enemy, swing-was-stopped   the same with the step of a Wind Slash, which is slower than any lunge and hardly faster than a run
    //
    //   friend-was-aside      for these two that the copy really was where it was put. It once was put back within a frame, and both passed without testing anything
    //
    //   past-a-friend         the host's wizard stands on one side of the guest's, and its copy came to stand on the other: it passes through the guest's own
    //                         wizard on its way back by itself, as fast as nothing were there, and that one is not pushed away
    //
    //   blow-beside           a knight stands right beside a wizard and is hurt by a blow that throws it at the wizard on the guest's screen only, in a frame of
    //                         80 ms: neither the guest's own wizard nor its copy of the host's is pushed away
    //   blow-was-shown        for that the guest's game really gave the knight that speed, beside the wizard and in so long a frame, each time
    //
    //   stunned-in-a-body     a wizard is stunned where the host has it, and a knight stands 0.2 units deep in it, as one that the same blow has flung: on the guest the knight does not
    //                         push it off that place, neither the guest's own wizard nor the copy of the host's. "nothing was tested" if they were not that deep in each other there
    //
    //   stunned-on-the-dead   the same where the wizard comes, in its stun, to the body of a knight that has just died: for 0.7 s it is as solid as a living one
    //
    //   stunned-under-a-block a super coffin's block comes down on the stunned wizard and stands there, as in the corner of two walls: on the guest it pushes the wizard nowhere, neither in the
    //                         stun nor after it. Only the guest has the block, as the host's wizard had no room to go anywhere either
    //
    //   the-last-bit          the guest's own wizard came to stand 0.13 units beside the host's: a second later it is where the host has it
    //
    //   back-in-slow-motion   the guest's own wizard, and its copy of the host's, are half a unit off, while the time runs as always and while both games run at a
    //                         fifth of it: each is back as soon for the player
    //   slow-motion-ran       for that the game's clock really went at a fifth of the real one from beginning to end
    //
    // Without the fixes: in OwnActionPrediction.cs, Correct:   _stands = known && ...   ->   _stands = false && known && ...
    // and in WizardMoves.cs:   HostFreesIt() => true
    // Expected then: carried-without-jump and only-the-host-frees-it fail, carried and stuck-in-the-wall pass.
    // And in Network/Overlap.cs, Deep = 99f: on-an-enemy and passed-through fail.
    // And in WizardCopies.cs, IsLed => false: on-a-friend fails.
    // And in BodyOverlaps.cs, at the top of Look: a copy (wizard.playerID != NetManager.OwnSlot) that is not led returns: in-a-friend fails.
    // And in Network/Overlap.cs, WizardsPass => false: past-a-friend fails.
    // And in Network/Overlap.cs, Lunge = 999f: lunge-at-an-enemy and lunge-was-stopped fail.
    // And in Network/Overlap.cs, StopsFrom => Lunge: swing-at-an-enemy and swing-was-stopped fail.
    // And in Network/Overlap.cs, PassesRising => false: in-a-ring and ring-was-passed fail.
    // And in BodyOverlaps.cs, StopsLunges leaves out the state "Run": run-at-an-enemy and run-was-stopped fail.
    // And in RisingPillars.cs, WalksAgainst returns at the top: against-a-ring and ring-held-it fail.
    // And in OwnActionPrediction.cs, LandHere returns at the top: put-in-flight fails.
    // And in Network/FlightHome.cs, EndsAtOnce => false: portal-where-it-landed fails, with a portal 2.4 units off for the own wizard and for the copy; put-in-flight passes.
    // And in OwnActionPrediction.cs and WizardCopies.cs, GoesWithHosts => only what IsLed says: stunned-in-a-body fails.
    // And in BodyOverlaps.cs, BeforeStep does not look at EnemyStateSync.Fallen: stunned-on-the-dead fails, stunned-in-a-body passes.
    // And in BodyOverlaps.cs, BeforeStep does not call LookAtThings: stunned-under-a-block fails, the two before it pass.
    // And in BodyShoves.cs, AfterBlow leaves the puppet its velocity: blow-beside fails, blow-was-shown passes.
    // And in Network/Overlap.cs, StopsAtPillars, "free" is always true: in-a-notch fails.
    // And in Network/PositionHistory.cs, Tolerance => 0.15f: the-last-bit fails.
    // And in Network/PositionHistory.cs, RealSec => stepSec: back-in-slow-motion fails, slow-motion-ran passes.
    [Scenario("moved-aside")]
    [Scenario("moved-aside-versus")]
    internal sealed class MovedAsideProof : SweepSession, IAutoTestScenario
    {
        private const string Room = "IceBossLevel"; // wide and empty while nobody crosses the strip
        private const float Speed = 5f, CarrySec = 0.9f; // a knight's walk
        private const float LongestJump = 1.4f;          // in one frame; the wizard that stayed behind jumped 1.5 and more
        private const float SettleSec = 1.5f, LimitSec = 20f;
        private const int Laps = 3, Walls = 8; // both look once a second, so the guest is first in only some of them

        private static readonly System.Reflection.MethodInfo Stuck = AccessTools.Method(typeof(Player), "IsStuckInWall");
        private const float Aside = 0.2f /* a body is 0.6 away when it only touches */, PushSpeed = 8f, PushSec = 0.4f, PushedOff = 1.4f;
        private static int _freed; // on this screen
        private static bool _onAFloor, _looks, _casts;

        private Vector2 _carry, _wall, _last;
        private bool _watches, _measures;
        private Enemy? _knight;
        private Vector2 _knightAt, _knightWalks;
        private float _off;
        private int _passedBefore, _passed;
        private string _offs = "";
        private float _mostOff, _friendOff;
        private string _friendOffs = "", _inFriendOffs = "";
        private float _inFriendOff;
        private float _began, _friendBegan = float.MaxValue, _inFriendBegan = float.MaxValue; // how far off it was in the first frame
        private bool _first;
        private int _measuredSlot = Guest;
        private int _freedBefore;
        private float _jump, _way;
        private string _carried = "", _freedThere = "";

        public MovedAsideProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player), "TeleportToArea"),
                postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(Freed)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "RecordTilePos"),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(Looks)), postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(Looked)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(NextLevelLoader), "InTierScene"),
                postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(IsAFloor)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PositionHistory), nameof(PositionHistory.Record)),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(NotWhileCasting)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(OwnActionPrediction), "Correct"),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(PushedBefore)), postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(PutThere)));
            _awaitsFlight = _flew = false;
            _opened.Clear();
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WizardCopies), nameof(WizardCopies.Hear)),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(CopyFlies)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(LateShots), nameof(LateShots.EndByFall)),
                postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(FliesToo)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SpawnAllyPortal)),
                postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(PortalOpens)));
            _thrown = null;
            _besideIt = null;
            _blowsShown = _stepsAfter = 0;
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Entity), "ApplyKnockback"),
                postfix: new HarmonyMethod(typeof(MovedAsideProof), nameof(BlowComes)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(BlowStep)));
            _stunned = null;
            _stunnedIn = null;
            _liesAt = null;
            _awaitsBlock = false;
            _block = null;
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(StunStep)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(CopyPath), nameof(CopyPath.Record)),
                prefix: new HarmonyMethod(typeof(MovedAsideProof), nameof(NotWhileCasting)));
        }

        // stunned-in-a-body. Less deep than Overlap.Deep, or they would pass through each other anyway.
        private const string StunnedStep = "stunned-in-a-body", OnTheDeadStep = "stunned-on-the-dead", BlockStep = "stunned-under-a-block";
        private static readonly string[] Stuns = { StunnedStep, BlockStep, OnTheDeadStep }; // the order of the lists below
        private const float DiesBy = 1f, DiesAfterSec = 0.1f, LiesSec = 0.15f, ToItSec = 0.1f, StandsSec = 0.1f; // the stun, its death, then the wizard goes to it
        private const int DeadSteps = 10;
        private const float InBy = 0.4f, LeastDeep = 0.1f, StunTimes = 4f, StunSec = 1f, StunPushed = 0.03f;
        private const float GlidedSec = 0.25f; // a difference at the beginning of a stun glides away in 0.15 s (GrabFollow.EaseSec)
        private const int StunSteps = 30;
        private readonly string[] _stuns = { "", "", "" }, _stunWrong = { "", "", "" };
        private readonly int[] _stunsMet = new int[3]; // of the two wizards
        private Vector2? _holdsAt; // host: this wizard stays there, whatever pushes it
        private int _holds;
        // Guest.
        private static Player? _stunned;
        private static Enemy? _stunnedIn;
        private static bool _awaitsBlock;
        private static Rigidbody2D? _block; // only the block's body: a whole one bursts into stones as it goes, which the host's screen does not show
        private static readonly Vector2 BlockBy = new Vector2(-0.47f, -0.13f); // from the wizard, as in the red run: its feet are 0.28 from the right edge
        private static float _stunBegan, _stunPushed, _stunDeep;
        private static int _stunSteps;
        private static Vector2? _liesAt; // a dead one: the wizard would push it out of its way within a few steps, and then nothing is tested any more
        private static Vector2 _toldAt; // where the host had the wizard, and since when
        private static float _toldSince;

        // Guest, every step: where the bodies have left it, before the next news of its place.
        private static void StunStep(Player __instance)
        {
            if (!ReferenceEquals(__instance, _stunned)) return;
            if (_awaitsBlock) UnderTheBlock(__instance);
            if (_stunnedIn == null) return;
            if (_liesAt == null && _stunnedIn.fsm.currentStateName == "Dead") _liesAt = _stunnedIn.rigidbody2D.position;
            if (_liesAt is Vector2 lies) EnemyPlaces.Put(_stunnedIn, lies);
            if (!WizardHitSync.Reacting(__instance)) { _stunBegan = -1f; return; }
            if (_stunBegan < 0f) _stunBegan = Time.unscaledTime;
            if (Time.unscaledTime - _stunBegan < GlidedSec) return;
            Vector2 told = PlayerStateSync.LastStreamPos[__instance.playerID];
            var between = __instance.floorContact.GetComponent<Collider2D>().Distance(_stunnedIn.floorContact.GetComponent<Collider2D>());
            if (_liesAt != null)
            {
                if (Vector2.Distance(told, _toldAt) > 0.01f) { _toldAt = told; _toldSince = Time.unscaledTime; }
                if (!between.isValid || between.distance > 0f && Vector2.Distance(told, __instance.rigidbody2D.position) < StunPushed || Time.unscaledTime - _toldSince < StandsSec) return; // solid no more, not there yet, or still on its way
            }
            _stunSteps++;
            _stunPushed = Mathf.Max(_stunPushed, Vector2.Distance(__instance.rigidbody2D.position, told));
            if (between.isValid) _stunDeep = Mathf.Max(_stunDeep, -between.distance);
        }

        private static void UnderTheBlock(Player wizard)
        {
            if (_block == null)
            {
                if (!WizardHitSync.Reacting(wizard)) { _stunBegan = -1f; return; }
                if (_stunBegan < 0f) _stunBegan = Time.unscaledTime;
                if (Time.unscaledTime - _stunBegan < GlidedSec) return;
                _liesAt = (Vector2)PlayerStateSync.LastStreamPos[wizard.playerID] + BlockBy;
                var prefab = ThrownCoffinBlock.Prefab.GetComponent<Rigidbody2D>();
                _block = new GameObject("TestBlock").AddComponent<Rigidbody2D>();
                _block.mass = prefab.mass;
                _block.drag = prefab.drag;
                _block.gravityScale = prefab.gravityScale;
                _block.constraints = prefab.constraints;
                _block.transform.position = _liesAt.Value;
                UnityEngine.Object.Instantiate(prefab.transform.Find("FloorContact").gameObject, _block.transform, false);
                return;
            }
            var body = _block.GetComponentInChildren<Collider2D>();
            _block.position = _liesAt!.Value; // as heavy as 200 wizards: it stays
            var between = wizard.floorContact.GetComponent<Collider2D>().Distance(body);
            if (WizardHitSync.Reacting(wizard)) _stunSteps++;
            _stunPushed = Mathf.Max(_stunPushed, Vector2.Distance(wizard.rigidbody2D.position, PlayerStateSync.LastStreamPos[wizard.playerID]));
            if (between.isValid) _stunDeep = Mathf.Max(_stunDeep, -between.distance);
        }

        private IEnumerator StunnedInABody(string name, Vector2 middle, Vector2 along, int slot) =>
            UntilMet(name, attempt => StunOnce(attempt, Array.IndexOf(Stuns, name), middle, along, slot));

        private IEnumerator StunOnce(Attempt attempt, int kind, Vector2 middle, Vector2 along, int slot)
        {
            bool dead = Stuns[kind] == OnTheDeadStep, block = Stuns[kind] == BlockStep;
            _knightWalks = Vector2.zero;
            _knightAt = middle + 4f * along; // it comes from that side: on its way through the wizard it would be deep enough to pass for good
            if (!block)
            {
                _knight = Enemy.Spawn("Knight", _knightAt, Level.levelContainer, false, true, false, true, false);
                HarmlessEnemy.Make(_knight);
                yield return Within(2f, () => EnemyStateSync.HasId(_knight));
            }
            Vector2 away = middle - 3f * along;
            PutAt(slot == Guest ? middle : away);
            HostPlaces.PutQuietly(Wizard(0), slot == 0 ? middle : away);
            if (dead) _knightAt = middle + DiesBy * along; // they do not touch yet
            yield return Wait(1f);
            Order("stun", slot.ToString(), block ? "block" : _knight!.GetComponent<EnemyNetId>().Id.ToString());
            yield return Until("guest-awaits-stun", LimitSec, () => GuestSays() != "");
            bool hit = MomentHooks.Stun(slot, StunTimes);
            _holds = slot;
            _holdsAt = Wizard(slot).transform.position;
            if (dead)
            {
                yield return Wait(DiesAfterSec);
                _knight!.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
                yield return Wait(LiesSec); // the guest's lies there too
                Vector2 from = _holdsAt.Value, to = _knightAt - InBy * along;
                for (float began = Time.time; Time.time - began < ToItSec;)
                {
                    yield return null;
                    _holdsAt = Vector2.Lerp(from, to, (Time.time - began) / ToItSec);
                }
            }
            else _knightAt = _holdsAt.Value + InBy * along;
            yield return Wait(StunSec);
            Order("stun-over");
            yield return Until("guest-was-stunned", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // pushed, steps, deep
            if (!hit || said.Length != 3 || Read(said[1]) < (dead ? DeadSteps : StunSteps) || Read(said[2]) < LeastDeep && Read(said[0]) <= StunPushed) attempt.Miss($"nothing was tested of P{slot + 1}: stunned there and that deep in each other (the blow counted: {hit}; pushed, steps, deep: {GuestSays()})");
            else
            {
                _stunsMet[kind]++;
                if (Read(said[0]) > StunPushed) _stunWrong[kind] += $"P{slot + 1} was pushed {said[0]} units; ";
                _stuns[kind] += $"P{slot + 1} {GuestSays()}, ";
            }
            _holdsAt = null;
            if (_knight != null && !dead) _knight.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
            _knight = null;
            yield return Within(5f, () => IsFree(Wizard(slot)));
            yield return Wait(1f);
        }

        // Guest.
        private void AwaitStun(string[] order, bool isNew)
        {
            if (!isNew) return;
            if (order[1] == "stun-over")
            {
                Answer(order, Text(_stunPushed) + " " + _stunSteps + " " + Text(_stunDeep));
                _stunned = null;
                _stunnedIn = null;
                _liesAt = null;
                _awaitsBlock = false;
                if (_block != null) UnityEngine.Object.Destroy(_block.gameObject);
                _block = null;
                return;
            }
            _casts = _watches = _measures = false;
            _stunned = Wizard(int.Parse(order[2]));
            _awaitsBlock = order[3] == "block";
            if (_awaitsBlock) Diagnostics.SyncRecorder.StepApart("only this screen has the block");
            _stunnedIn = _awaitsBlock ? null : EnemyStateSync.NetIdOf(int.Parse(order[3]))?.Entity as Enemy;
            _liesAt = null;
            _toldAt = Vector2.zero;
            _toldSince = Time.unscaledTime;
            _stunBegan = -1f;
            _stunPushed = _stunDeep = 0f;
            _stunSteps = 0;
            Answer(order, _awaitsBlock || _stunnedIn != null ? "ready" : "no-knight");
        }

        // blow-beside. The bodies touch at 0.6 units.
        private const string BlowBeside = "blow-beside";
        private const float BesideBy = 0.75f, BlowSpeed = 30f, BlowPushed = 0.3f, BlowSec = 0.6f, LongestGap = 0.2f;
        private const int BlowFrameMs = 80, BlowSteps = 5; // at least, of 0.01 s each
        private string _blows = "", _blowWrong = "";
        private float _blowMost;
        // Guest.
        private static Enemy? _thrown;
        private static Player? _besideIt;
        private static Vector2 _stoodAt;
        private static float _thrownFrom, _blowPushed;
        private static int _blowsShown, _blowFrame, _stepsAfter;

        private static void BlowComes(Entity __instance, bool __result)
        {
            if (!__result || _thrown == null || _besideIt == null || !ReferenceEquals(__instance, _thrown) || _blowsShown > 0) return;
            _blowsShown++;
            _blowFrame = Time.frameCount;
            _stoodAt = _besideIt.rigidbody2D.position;
            _thrownFrom = Vector2.Distance(_stoodAt, __instance.rigidbody2D.position);
            LaneLink.Nap(BlowFrameMs); // the next frame makes up for it in as many steps of the bodies
        }

        // Every step, before the bodies move: a later frame may have led it back already.
        private static void BlowStep(Player __instance)
        {
            if (_blowsShown == 0 || !ReferenceEquals(__instance, _besideIt)) return;
            _blowPushed = Mathf.Max(_blowPushed, Vector2.Distance(__instance.rigidbody2D.position, _stoodAt));
            if (Time.frameCount == _blowFrame + 1) _stepsAfter++;
        }

        // The host's blow throws nobody, so nothing moves there.
        private IEnumerator BlowIsBeside(Vector2 middle, Vector2 along, int slot)
        {
            _knightWalks = Vector2.zero;
            _knightAt = middle - 6f * along;
            _knight = Enemy.Spawn("Knight", _knightAt, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(_knight);
            yield return Within(2f, () => EnemyStateSync.HasId(_knight));
            Vector2 away = middle - 3f * along;
            PutAt(slot == Guest ? middle : away);
            HostPlaces.PutQuietly(Wizard(0), slot == 0 ? middle : away);
            yield return Wait(1f);
            _knightAt = middle + BesideBy * along;
            yield return Wait(0.5f); // the guest has both there
            Order(BlowBeside, slot.ToString(), _knight.GetComponent<EnemyNetId>().Id.ToString(), Text(-BlowSpeed * along.x), Text(-BlowSpeed * along.y));
            yield return Until("guest-awaits-blow", LimitSec, () => GuestSays() != "");
            _knight.fsm.ChangeState("Hurt", true);
            yield return Wait(BlowSec);
            Order("blow-over");
            yield return Until("guest-saw-blow", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            _blowMost = Mathf.Max(_blowMost, Read(said[0]));
            _blows += $"P{slot + 1} {said[0]} ";
            if (said[1] != "1" || Read(said[2]) > BesideBy + LongestGap || Read(said[3]) < BlowSteps) _blowWrong += $"P{slot + 1} {GuestSays()}; ";
            if (_knight != null) _knight.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
            _knight = null;
            yield return Wait(1f);
        }

        // Guest.
        private void AwaitBlow(string[] order, bool isNew)
        {
            if (!isNew) return;
            _measures = _watches = false;
            _casts = true;
            _blowsShown = _stepsAfter = 0;
            _blowPushed = _thrownFrom = 0f;
            _besideIt = Wizard(int.Parse(order[2]));
            _thrown = EnemyStateSync.NetIdOf(int.Parse(order[3]))?.Entity as Enemy;
            if (_thrown != null)
            {
                Diagnostics.SyncRecorder.StepApart("only this screen has seen the blow");
                _thrown.health.lastAttack = new AttackInfo { skillID = "MovedAsideTest", canHitStun = true, knockbackVector = new Vector2(Read(order[4]), Read(order[5])) };
            }
            Answer(order, _thrown != null ? "ready" : "no-knight");
        }

        private void TellOfBlow(string[] order)
        {
            Answer(order, Text(_blowPushed) + " " + _blowsShown + " " + Text(_thrownFrom) + " " + _stepsAfter);
            _thrown = null;
            _besideIt = null;
            _casts = false;
        }

        // Guest: put-and-pushed.
        private const float PutBy = 2.4f, EndsWithin = 0.5f;
        private static readonly System.Reflection.FieldInfo Stands = AccessTools.Field(typeof(OwnActionPrediction), "_stands");
        private static bool _awaitsPut;
        private static string _putEnd = "";
        private string _puts = "", _putWrong = "";

        private static void PushedBefore(Player own, Vector2 hostPosition, bool place, out float __state)
        {
            __state = -1f;
            if (!place) return;
            if (_flier == Guest) HostHasPut(own, hostPosition);
            if (!_awaitsPut) return;
            _awaitsPut = false;
            __state = Vector2.Distance(own.transform.position, hostPosition);
            own.rigidbody2D.position = hostPosition;
            own.transform.position = new Vector3(hostPosition.x, hostPosition.y, own.transform.position.z);
        }

        private static void PutThere(Player own, Vector2 hostPosition, float __state)
        {
            if (__state >= 0f) _putEnd = Text(Vector2.Distance(own.rigidbody2D.position, hostPosition)) + " " + Text(__state) + " " + ((bool)Stands.GetValue(null) ? "stood" : "moved");
        }

        private IEnumerator PutAndPushed(Vector2 middle, Vector2 along)
        {
            HostPlaces.PutQuietly(Wizard(0), middle - 3f * along); // out of the way
            PutAt(middle);
            yield return Wait(1f);
            Order("put");
            yield return Until("guest-awaits-put", LimitSec, () => GuestSays() != "");
            HostPlaces.Put(Wizard(Guest), middle + PutBy * along);
            yield return Wait(0.5f);
            Order("was-put");
            yield return Until("guest-was-put", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // how far off it ended, how far it was put, whether it stood
            if (said.Length != 3 || Mathf.Abs(Read(said[1]) - PutBy) > EndsWithin || said[2] != "stood") _putWrong += $"nothing was tested: {GuestSays()}; ";
            else if (Read(said[0]) > EndsWithin) _putWrong += $"it ended {said[0]} units off; ";
            _puts += said[0] + " ";
        }

        private const string Flight = "TeleToLoc", NoFlight = "none";
        private static bool _awaitsFlight, _flew;
        private static int _flier = Guest;
        private static readonly List<float> _opened = new List<float>(); // portals since its flight began: how far from the place where it would come down
        private string _portalsOff = "", _portalWrong = "";
        private static Vector2 _flightFrom;
        private static Vector2 _fliesTo;
        private string _landed = "", _landings = "", _landingWrong = "";

        // Guest: the host's wizard flies, and so does the one on this screen, a moment later. It flies on until the host's is over and was put somewhere else: in play
        // that is a frame or two (last-shots-3 2026-12-30_10-36-59, 271.4 s).
        private static void FliesToo(Player __0, string __2)
        {
            if (NetManager.IsHost || !_awaitsFlight || _flew || __2 != LateShots.Pull || __0 != GameController.playerScripts[_flier]) return;
            Diagnostics.SyncRecorder.StepApart("this screen's wizard flies until the host has put its own elsewhere");
            _opened.Clear();
            __0.RequestTeleportMoveToLocation(_flightFrom, false); // where it would come down if nothing told it otherwise
            _flew = __0.fsm.currentStateName == Flight;
        }

        private static readonly System.Reflection.FieldInfo FlightClock = AccessTools.Field(typeof(Player.PlayerTeleToLocState), "moveStopwatch");

        private static void FlyOn()
        {
            if (_awaitsFlight && _flew && GameController.playerScripts[_flier].fsm.currentState is Player.PlayerTeleToLocState flight)
                ((ChaosQuickStopwatch)FlightClock.GetValue(flight)).IsRunning = true; // from the start again
        }

        // Before the mod hears of it.
        private static void HostHasPut(Player wizard, Vector2 hostPosition)
        {
            if (!_awaitsFlight || Vector2.Distance(hostPosition, _flightFrom) <= PutBy - EndsWithin) return;
            _awaitsFlight = false;
            _fliesTo = hostPosition;
            _flew = _flew && wizard.fsm.currentStateName == Flight; // else nothing was tested
        }

        private static void CopyFlies(Player wizard, PlayerRow row)
        {
            if (!NetManager.IsHost && _flier == 0 && row.Slot == 0) HostHasPut(wizard, new Vector2(row.X, row.Y));
        }

        // The arena gives an arcana every few seconds, through a portal of its own.
        private static void PortalOpens(Vector3 __0)
        {
            if (!PvpSkillSpawnSuppressPatch.Running && !PvpSkillDropRelayPatch.Applying) _opened.Add(Vector2.Distance(__0, _flightFrom));
        }

        private IEnumerator PutInFlight(Vector2 middle, Vector2 along, int slot)
        {
            Vector2 aside = middle - 3f * along; // the other one, out of the way
            HostPlaces.PutQuietly(Wizard(0), slot == 0 ? middle : aside);
            PutAt(slot == 0 ? aside : middle);
            yield return Wait(1f);
            Order("flight", slot.ToString());
            yield return Until("guest-awaits-flight", LimitSec, () => GuestSays() != "");
            // The guest's flies as soon as it hears of this flight, and is still on its way to the same place when this one is over.
            var wizard = Wizard(slot);
            wizard.RequestTeleportMoveToLocation(middle, false);
            yield return Until("host-has-landed", LimitSec, () => wizard.fsm.currentStateName != Flight);
            HostPlaces.Put(wizard, middle + PutBy * along);
            yield return Wait(1f);
            Order("flight-over");
            yield return Until("guest-landed", LimitSec, () => GuestSays() != "");
            string who = slot == 0 ? "copy" : "own";
            if (GuestSays() == NoFlight)
            {
                _landingWrong += $"nothing was tested: the {who} one did not fly; ";
                _portalWrong += $"nothing was tested: the {who} one did not fly; ";
                yield break;
            }
            string[] said = GuestSays().Split(' '); // how far off it came down, how many portals opened, how far off the furthest
            if (slot == Guest)
            {
                if (Read(said[0]) > EndsWithin) _landingWrong += $"it came down {said[0]} units off; ";
                _landings += said[0] + " ";
            }
            if (said[1] != "1" || Read(said[2]) > EndsWithin) _portalWrong += $"{who}: {said[1]} portals, {said[2]} units off; ";
            _portalsOff += $"{who} {said[2]} ";
        }

        private IEnumerator FlightAlone(string name, Vector2 middle, Vector2 along)
        {
            _landings = _landingWrong = _portalsOff = _portalWrong = "";
            for (int kind = 0; kind < Stuns.Length; kind++)
            {
                _stuns[kind] = _stunWrong[kind] = "";
                _stunsMet[kind] = 0;
            }
            foreach (int slot in new[] { Guest, 0 }) yield return Stuns.Contains(name) ? StunnedInABody(name, middle, along, slot) : PutInFlight(middle, along, slot);
            JudgeFlight(name);
        }

        private void JudgeFlight(string name)
        {
            if (name == PutInFlightStep) Check(name, _landings != "" && _landingWrong == "", _landingWrong + $"units off after each flight: {_landings}(limit {EndsWithin})");
            else if (Stuns.Contains(name))
            {
                int kind = Array.IndexOf(Stuns, name);
                Check(name, _stunsMet[kind] == 2 && _stunWrong[kind] == "", _stunWrong[kind] + $"pushed, steps, deep: {_stuns[kind]}(limit {StunPushed})");
            }
            else Check(name, _portalsOff != "" && _portalWrong == "", _portalWrong + $"units off after each flight: {_portalsOff}(limit {EndsWithin})");
        }

        // Guest: the first frame after the flight. A later one has led it back a little.
        private void LookAtLanding()
        {
            var wizard = Wizard(_flier);
            if (!_flew || _awaitsFlight || wizard.fsm.currentStateName == Flight) return;
            _flew = false;
            _landed = Text(Vector2.Distance(wizard.transform.position, _fliesTo));
        }

        // Thrown out, it stands 2.1 units from the middle of the ring for a quarter of a second, until it is put back. If it passes, it goes back as after any
        // difference: most of the way within that time.
        private const float RingPut = 1.3f, RingLooksSec = 0.15f, RingSec = 0.3f, RingOff = 1.2f;
        private static readonly System.Reflection.MethodInfo Ring = AccessTools.Method(typeof(EarthBoss), "SpawnIntroPillars");
        private string _rings = "", _ringWrong = "";
        private float _ringMost, _ringOff, _ringPutAt = -1f, _ringPut;
        private bool _ringWaits;
        private Vector2 _ringAt;
        private int _ringBefore;

        private static void Raise(Vector2 at) => Ring.Invoke(null, new object[] { (Vector3)at, Level.levelContainer, 0, 1f });

        private IEnumerator InARing(Vector2 middle, Vector2 along)
        {
            HostPlaces.PutQuietly(Wizard(0), middle - 4f * along); // out of the way
            PutAt(middle);
            yield return Wait(1f);
            Order("ring", Text(middle.x), Text(middle.y));
            Raise(middle);
            yield return Until("guest-in-the-ring", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // how far off it was put, how far off it was later, through how many pillars it passed
            if (said.Length != 3 || Read(said[0]) < 0.8f * RingPut || Read(said[2]) < 1f) _ringWrong += GuestSays() + "; ";
            _ringMost = Mathf.Max(_ringMost, said.Length == 3 ? Read(said[1]) : float.MaxValue);
            _rings += (said.Length == 3 ? said[1] : "?") + " ";
            yield return Wait(1.5f); // they stand for one second
        }

        // Guest. In the frame in which the first pillar is solid: the next physics step is the first to push.
        private void LookIntoRing(string[] order, bool isNew)
        {
            if (isNew)
            {
                _ringAt = new Vector2(Read(order[2]), Read(order[3]));
                _ringBefore = RisingPillars.Count;
                _ringPutAt = -1f;
                _ringOff = 0f;
                _ringWaits = true;
                Raise(_ringAt);
                return;
            }
            if (!_ringWaits) return;
            Vector2 host = PlayerStateSync.LastStreamPos[Guest];
            if (_ringPutAt < 0f)
            {
                bool stands = false;
                // Not below Level.levelContainer: a boss room and an arena are not generated, and have none (2026-12-29_05-23-45, 05-24-01).
                foreach (var pillar in SceneThings.All<EarthPillar>())
                    foreach (var body in pillar.GetComponentsInChildren<Collider2D>()) stands |= !body.isTrigger && body.enabled;
                if (!stands) return;
                Diagnostics.SyncRecorder.StepApart("the own wizard is put into the ring");
                Vector2 there = _ringAt + RingPut * Vector2.right;
                Own.rigidbody2D.position = there;
                Own.transform.position = new Vector3(there.x, there.y, Own.transform.position.z);
                _ringPutAt = Time.unscaledTime;
                _ringPut = Vector2.Distance(there, host);
                return;
            }
            float since = Time.unscaledTime - _ringPutAt;
            if (since >= RingLooksSec) _ringOff = Mathf.Max(_ringOff, Vector2.Distance(Own.transform.position, host));
            if (since < RingSec) return;
            _ringWaits = false;
            Answer(order, Text(_ringPut) + " " + Text(_ringOff) + " " + (RisingPillars.Count - _ringBefore));
        }

        // Its edge is 2.35 units from the middle, and a wizard passes through a pillar that rises within 0.3 units of it.
        private const float WalkFrom = 2.5f, WalkLooksSec = 0.2f, WalkSec = 0.9f, WalkOff = 0.8f; // without the repair it was 1.6 units off, then put back, and so on
        private const float NotchFrom = 2.1f, RestsSec = 0.4f, NotchOff = 0.15f; // the feet are a little below the middle of the body, so below the ring they are farther out
        private const int NotchShakes = 2;
        private const string NotchStep = "in-a-notch";
        private const string WallStep = "stuck-in-the-wall";
        private string _notches = "";
        private bool _notchWell = true;
        private StepsBack _shakes = new StepsBack();
        private float _restOff;
        private string _walks = "", _walkWrong = "";
        private float _walkMost, _walkOff, _walkBegan = -1f;
        private int _walkSlot, _heldBefore;
        private Vector2 _walk; // the stick of this screen's player
        private bool _walkWaits;

        private InputState WalkOn() => new InputState { MoveVector = _walk, AimVector = _walk };

        private static bool RingStands()
        {
            foreach (var pillar in SceneThings.All<EarthPillar>())
                foreach (var body in pillar.GetComponentsInChildren<Collider2D>())
                    if (!body.isTrigger && body.enabled) return true;
            return false;
        }

        // away: the wizard comes from there. along: a free way, where the other one waits.
        private IEnumerator AgainstARing(Vector2 middle, Vector2 away, int slot, Vector2 along, bool notch = false)
        {
            Vector2 from = middle + (notch ? NotchFrom : WalkFrom) * away;
            InputCapture.SetScriptedProvider(WalkOn);
            if (slot == 0)
            {
                PutAt(middle - 4f * along); // out of the way
                HostPlaces.PutQuietly(Wizard(0), from);
            }
            else
            {
                HostPlaces.PutQuietly(Wizard(0), middle - 4f * along);
                PutAt(from);
            }
            yield return Wait(1f);
            Order("ring-walk", Text(middle.x), Text(middle.y), slot.ToString());
            Raise(middle);
            yield return Within(3f, RingStands);
            if (slot == 0) _walk = -away;
            yield return Wait(WalkSec);
            _walk = Vector2.zero;
            float came = Vector2.Distance(Wizard(slot).transform.position, middle);
            yield return Until("guest-looked-at-walk", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // how far off it was, in how many steps it was held up, how far off it was at the end, how often it went back then, and how often after the host's own
            if (notch)
            {
                _notchWell &= said.Length == 5 && Read(said[1]) >= 1f && Read(said[2]) < NotchOff && Read(said[3]) <= NotchShakes;
                _notches += $"wizard {slot}: {GuestSays()}; ";
                yield return Wait(1.5f);
                yield break;
            }
            if (said.Length != 5 || Read(said[1]) < 1f || came > WalkFrom - 0.05f) _walkWrong += $"wizard {slot}: {GuestSays()}, {Text(came)} from the middle on the host; ";
            _walkMost = Mathf.Max(_walkMost, said.Length == 5 ? Read(said[0]) : float.MaxValue);
            _walks += (said.Length == 5 ? said[0] : "?") + " ";
            yield return Wait(1.5f);
        }

        // The pillars stand at every eighth of the ring, from the right on.
        private IEnumerator InTheNotches(Vector2 middle, Vector2 along)
        {
            _notches = "";
            _notchWell = true;
            for (int i = 0; i < 2 * Laps; i++)
                yield return AgainstARing(middle, Quaternion.Euler(0f, 0f, i / 2 % 2 == 0 ? -67.5f : -112.5f) * Vector2.right, i % 2 == 0 ? 0 : Guest, along, notch: true);
        }

        private IEnumerator NotchesAlone(Vector2 middle, Vector2 along)
        {
            yield return InTheNotches(middle, along);
            JudgeNotches();
        }

        private void JudgeNotches() => Check(NotchStep, _notches != "" && _notchWell, $"farthest off, steps held up, off in the last {RestsSec} s, steps back then, steps back after the host's own (do not count): "
            + $"{_notches}(limits {NotchOff} and {NotchShakes})");

        // Guest.
        private void LookAtWalk(string[] order, bool isNew)
        {
            if (isNew)
            {
                InputCapture.SetScriptedProvider(WalkOn);
                _ringAt = new Vector2(Read(order[2]), Read(order[3]));
                _walkSlot = int.Parse(order[4]);
                _heldBefore = RisingPillars.WalksStopped;
                _walkBegan = -1f;
                _walkOff = _restOff = 0f;
                _shakes = new StepsBack();
                _walkWaits = true;
                Raise(_ringAt);
                return;
            }
            if (!_walkWaits) return;
            if (_walkBegan < 0f)
            {
                if (!RingStands()) return;
                _walkBegan = Time.unscaledTime;
                if (_walkSlot == Guest) _walk = (_ringAt - (Vector2)Own!.transform.position).normalized;
            }
            float since = Time.unscaledTime - _walkBegan;
            if (since >= WalkLooksSec) _walkOff = Mathf.Max(_walkOff, Vector2.Distance(Wizard(_walkSlot).transform.position, PlayerStateSync.LastStreamPos[_walkSlot]));
            Vector2 at = Wizard(_walkSlot).transform.position, hosts = PlayerStateSync.LastStreamPos[_walkSlot];
            bool rests = since >= WalkSec - RestsSec;
            if (rests) _restOff = Mathf.Max(_restOff, Vector2.Distance(at, hosts));
            _shakes.Look(Time.unscaledTime, at.x, at.y, hosts.x, hosts.y, _walkSlot != Guest, rests);
            if (since < WalkSec) return;
            _walk = Vector2.zero;
            _walkWaits = false;
            Answer(order, Text(_walkOff) + " " + (RisingPillars.WalksStopped - _heldBefore) + " " + Text(_restOff) + " " + _shakes.Count + " " + _shakes.WithHost);
        }

        private static void Freed(bool __result)
        {
            if (__result) _freed++;
        }

        // Only for that look into the walls: the rest of the game must not take the room for a floor.
        private static void Looks() => _looks = _onAFloor;
        private static void Looked() => _looks = false;
        private static void IsAFloor(ref bool __result) => __result |= _looks;
        private static void NotWhileCasting(ref bool stands) => stands &= !_casts;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            yield return Load(Versus ? Arena.Scene : Room);
            if (Versus) yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            Vector2 middle = Versus ? (Vector2)Wizard(Guest).transform.position
                : (Vector2)SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position;
            PutAt(middle);
            yield return Wait(SettleSec);
            Vector2 along = FreeWay(middle);
            if (Test.OnlySome)
            {
                foreach (string name in Strikes)
                    if (!Versus && Test.Wants(name)) yield return EachTime(() => StrikeAlone(name, middle, along));
                foreach (string name in Flights)
                    if (Test.Wants(name)) yield return EachTime(() => FlightAlone(name, middle, along));
                if (!Versus && Test.Wants(WallStep)) yield return EachTime(() => WallsAlone(middle));
                if (Test.Wants(NotchStep)) yield return EachTime(() => NotchesAlone(middle, along));
                yield break;
            }
            Order("carry");
            yield return Until("guest-watches", LimitSec, () => GuestSays() != "");
            for (int i = 0; i < 2 * Laps; i++)
            {
                _carry = i % 2 == 0 ? along : -along;
                yield return Wait(CarrySec);
            }
            _carry = Vector2.zero;
            yield return Wait(SettleSec);
            Order("carried");
            yield return Until("guest-was-carried", LimitSec, () => GuestSays() != "");
            _carried = GuestSays();
            Order(LastBit);
            yield return Until("guest-stood-beside", LimitSec, () => GuestSays() != "");
            _lastBit = GuestSays();
            for (int i = 0; i < Laps; i++)
                foreach (int slot in new[] { Guest, 0 })
                {
                    yield return BackAgain(slot, 1f);
                    yield return BackAgain(slot, Slowly);
                }
            for (int i = 0; i < Laps; i++) yield return PastAFriend(middle, along);
            for (int i = 0; i < Laps; i++) yield return PutAndPushed(middle, along);
            for (int i = 0; i < Laps; i++)
                foreach (int slot in new[] { Guest, 0 }) yield return PutInFlight(middle, along, slot);
            foreach (string name in Stuns)
                foreach (int slot in new[] { Guest, 0 }) yield return StunnedInABody(name, middle, along, slot);
            for (int i = 0; i < Laps; i++) yield return InARing(middle, along);
            for (int i = 0; i < 2 * Laps; i++) yield return AgainstARing(middle, Quaternion.Euler(0f, 0f, 11f * (i / 2)) * along, i % 2 == 0 ? 0 : Guest, along);
            yield return InTheNotches(middle, along);
            if (Versus) yield break;

            yield return StuckInTheWall(middle);
            for (int i = 0; i < Laps; i++) yield return OnAnEnemy(middle, along);
            for (int i = 0; i < 2 * Laps; i++) yield return BlowIsBeside(middle, along, i % 2 == 0 ? Guest : 0);
            for (int i = 0; i < Laps; i++) yield return OnAFriend(middle, along);
            for (int i = 0; i < Laps; i++) yield return InAFriend(middle, along);
            for (int i = 0; i < LungeLaps; i++) yield return LungeAtAnEnemy(middle, along);
            _late = true;
            for (int i = 0; i < LungeLaps; i++) yield return LungeAtAnEnemy(middle, along);
            _late = false;
            _strikes = Swings;
            _button = SwingButton;
            for (int i = 0; i < LungeLaps; i++) yield return LungeAtAnEnemy(middle, along);
            _strikes = Runs;
            for (int i = 0; i < LungeLaps; i++) yield return LungeAtAnEnemy(middle, along);
        }

        private IEnumerator StuckInTheWall(Vector2 middle)
        {
            _wall = Vector2.zero;
            // Into the wall on the left: not known where, so step by step. Each place is told (Put): quietly, the host had it inside the wall and the guest's stood before
            // the same wall for a quarter of a second, until the mod put it there (2027-01-02_10-48-25, 145.7 s).
            for (float away = 5f; away < 40f && _wall == Vector2.zero; away += 0.5f)
            {
                Vector2 at = middle + away * Vector2.left;
                HostPlaces.Put(Wizard(Guest), at, Under.Wall);
                yield return Wait(0.05f);
                if (!IsStuck()) continue;
                // The wall pushes it: on from there, until it stays in it. Told a few times on its way, as the guest's wall can push the other way.
                Vector2 rest = at;
                for (int i = 0; i < 3; i++)
                {
                    yield return Wait(0.1f);
                    rest = HostPlaces.Put(Wizard(Guest), Wizard(Guest).transform.position, Under.Wall);
                }
                yield return Wait(0.3f);
                if (IsStuck() && Vector2.Distance(rest, Wizard(Guest).transform.position) < 0.1f) _wall = rest;
            }
            PutAt(middle);
            yield return Wait(SettleSec);
            Order("walls");
            yield return Until("guest-counts", LimitSec, () => GuestSays() != "");
            _freedBefore = _freed;
            _onAFloor = true;
            for (int i = 0; i < Walls && _wall != Vector2.zero; i++)
            {
                int before = _freed;
                // Not PutAt: the host can free it a few milliseconds later, and the test's own word to the guest came after that and put it back into the
                // wall for a quarter of a second (2026-12-28_16-29-07, 58.6 s). These places come from the host by the mod alone.
                HostPlaces.Put(Wizard(Guest), _wall, Under.Wall);
                Wizard(Guest).lastCheckpoint = _wall;
                yield return Within(3f, () => _freed > before);
                yield return Wait(0.5f + 0.13f * i);
                PutAt(middle);
                yield return Wait(0.5f);
            }
            _onAFloor = false;
            Order("walls-over");
            yield return Until("guest-counted", LimitSec, () => GuestSays() != "");
            _freedThere = GuestSays();
        }

        private void JudgeWalls()
        {
            int here = _freed - _freedBefore;
            Check(WallStep, _wall != Vector2.zero && here >= Walls, $"freed {here} times from {_wall}, expected {Walls}");
            Check("only-the-host-frees-it", _freedThere == "0", $"the guest's game moved a wizard {_freedThere} times");
        }

        private IEnumerator WallsAlone(Vector2 middle)
        {
            yield return StuckInTheWall(middle);
            JudgeWalls();
        }

        // Steps that can be played alone. What stopped them goes with them.
        private const string Lunge = "lunge-at-an-enemy", LateLunge = "late-lunge-at-an-enemy", Swing = "swing-at-an-enemy", Run = "run-at-an-enemy";
        private const string PutInFlightStep = "put-in-flight", PortalStep = "portal-where-it-landed";
        private static readonly string[] Flights = { PutInFlightStep, StunnedStep, BlockStep, OnTheDeadStep, PortalStep };
        private static readonly string[] Strikes = { Lunge, LateLunge, Swing, Run };

        public override Func<IEnumerable<string>> StepNames => () => (Versus ? Flights : Strikes.Concat(Flights).Concat(new[] { WallStep })).Concat(new[] { NotchStep });

        private IEnumerator StrikeAlone(string name, Vector2 middle, Vector2 along)
        {
            _late = name == LateLunge;
            _strikes = name == Swing ? Swings : name == Run ? Runs : Lunges;
            _button = name == Swing ? SwingButton : LungeButton;
            _lungeOff = _lateOff = _swingOff = _runOff = 0f;
            _lungeOffs = _lateOffs = _swingOffs = _runOffs = "";
            _lungesStopped = _swingsStopped = _runsStopped = 0;
            for (int i = 0; i < LungeLaps; i++) yield return LungeAtAnEnemy(middle, along);
            JudgeStrike(name);
            _late = false;
        }

        private void JudgeStrike(string name)
        {
            switch (name)
            {
                case Lunge:
                    Check(Lunge, _lungeOffs != "" && _lungeOff < LungeOff, $"the copy of the host's wizard was up to {_lungeOffs}units from its place (limit {LungeOff})");
                    Check("lunge-was-stopped", _lungesStopped > 0, $"in {_lungesStopped} steps of {LungeLaps} casts");
                    break;
                case LateLunge:
                    Check(LateLunge, _lateOffs != "" && _lateOff < LungeOff, $"the copy of the host's wizard, which cast later, was up to {_lateOffs}units from its place (limit {LungeOff})");
                    break;
                case Swing:
                    Check(Swing, _swingOffs != "" && _swingOff < SwingOff, $"the copy of the host's wizard was up to {_swingOffs}units from its place (limit {SwingOff})");
                    Check("swing-was-stopped", _swingsStopped > 0, $"in {_swingsStopped} steps of {LungeLaps} casts");
                    break;
                case Run:
                    Check(Run, _runOffs != "" && _runOff < SwingOff, $"the copy of the host's wizard was up to {_runOffs}units from its place while the enemy held that one (limit {SwingOff})");
                    Check("run-was-stopped", _runsStopped > 0, $"in {_runsStopped} steps of {LungeLaps} runs");
                    break;
            }
        }

        private const string LastBit = "last-bit";
        private const float BitAside = 0.13f, BitGone = 0.05f, BitSec = 1f;
        private string _lastBit = "";
        private float _bitBegan, _bitAt;

        // Guest.
        private void LookAtLastBit(string[] order, bool isNew)
        {
            if (isNew)
            {
                _casts = _watches = _measures = false;
                PutBeside((Vector2)Own!.transform.position + BitAside * FreeWay(Own.transform.position));
                _bitBegan = Vector2.Distance(Own.transform.position, PlayerStateSync.LastStreamPos[Guest]);
                _bitAt = Time.unscaledTime;
            }
            else if (_bitAt > 0f && Time.unscaledTime - _bitAt > BitSec)
            {
                _bitAt = 0f;
                Answer(order, Text(_bitBegan) + " " + Text(Vector2.Distance(Own!.transform.position, PlayerStateSync.LastStreamPos[Guest])));
            }
        }

        private void PutBeside(Vector2 there)
        {
            Diagnostics.SyncRecorder.StepApart("the own wizard is put aside");
            Own!.rigidbody2D.position = there;
            Own.transform.position = new Vector3(there.x, there.y, Own.transform.position.z);
        }

        private const float Slowly = 0.2f, NormalStep = 0.01f; // the game's own physics step, which it makes shorter with the time scale
        private const float AsideBy = 0.5f, IsBack = 0.2f, BackLimit = 6f; // it is back at 0.6 units a second
        private const float SameTime = 1.5f, FrameSec = 0.1f;
        private int _asides;
        private readonly float[] _backNormal = new float[2], _backSlow = new float[2]; // the longest, by slot
        private string _backs = "", _wrongAside = "", _wrongTime = "";

        // As TimeScaleController does it.
        private static void RunAt(float scale)
        {
            Time.timeScale = scale;
            Time.fixedDeltaTime = NormalStep * scale;
        }

        private IEnumerator BackAgain(int slot, float scale)
        {
            Vector2 at = (Vector2)Wizard(slot).transform.position, there = at + AsideBy * FreeWay(at);
            RunAt(scale);
            Order("aside-" + _asides++, slot.ToString(), Text(there.x), Text(there.y), Text(scale));
            yield return Until("guest-is-back", LimitSec, () => GuestSays() != "");
            RunAt(1f);
            string[] said = GuestSays().Split(' '); // how long it took, how far off it was at first, how fast the time ran
            float sec = Read(said[0]), began = Read(said[1]), ran = Read(said[2]);
            var longest = scale < 1f ? _backSlow : _backNormal;
            longest[slot] = Mathf.Max(longest[slot], sec);
            string what = $"{(slot == 0 ? "copy" : "own")} at {Text(scale)}: {said[0]} s";
            _backs += what + "; ";
            if (began < AsideBy - 0.1f) _wrongAside += $"{what}, was only {said[1]} units off; ";
            if (Mathf.Abs(ran - scale) > 0.1f * scale) _wrongTime += $"{what}, the time ran at {said[2]}; ";
            yield return Wait(1f);
        }

        private static string Text(float number) => number.ToString("F3", CultureInfo.InvariantCulture);
        private static float Read(string number) => float.Parse(number, CultureInfo.InvariantCulture);

        // Guest.
        private string[]? _aside;
        private int _asideSlot;
        private float _asideAt, _asideGameAt, _asideOff;

        private void PutAside(string[] order)
        {
            Diagnostics.SyncRecorder.StepApart("a wizard is put aside");
            _asideSlot = int.Parse(order[2]);
            var there = new Vector2(Read(order[3]), Read(order[4]));
            RunAt(Read(order[5]));
            var wizard = Wizard(_asideSlot);
            if (_asideSlot == InputCapture.LocalSlot)
            {
                wizard.rigidbody2D.position = there;
                wizard.transform.position = new Vector3(there.x, there.y, wizard.transform.position.z);
            }
            else WizardCopies.GoesTo(wizard, there);
            _aside = order;
            _asideOff = -1f;
            _asideAt = Time.unscaledTime;
            _asideGameAt = Time.time;
        }

        private void LookWhetherBack()
        {
            float off = Vector2.Distance(Wizard(_asideSlot).transform.position, PlayerStateSync.LastStreamPos[_asideSlot]), sec = Time.unscaledTime - _asideAt;
            if (_asideOff < 0f) _asideOff = off;
            if (off > IsBack && sec < BackLimit) return;
            float ran = sec > 0f ? (Time.time - _asideGameAt) / sec : 0f;
            RunAt(1f);
            Answer(_aside!, $"{Text(sec)} {Text(_asideOff)} {Text(ran)}");
            _aside = null;
        }

        private static bool IsStuck() => (bool)Stuck.Invoke(Wizard(Guest), null);

        private IEnumerator OnAnEnemy(Vector2 middle, Vector2 along)
        {
            _knightWalks = Vector2.zero;
            _knightAt = middle - 6f * along;
            _knight = Enemy.Spawn("Knight", _knightAt, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(_knight);
            yield return Within(2f, () => EnemyStateSync.HasId(_knight));
            PutAt(middle + Aside * along);
            yield return Wait(1f); // the guest has the knight, and the wizard stands
            Order("on-an-enemy");
            yield return Until("guest-measures", LimitSec, () => GuestSays() != "");
            // In one frame, so that the guest hears of both at once.
            HostPlaces.PutQuietly(Wizard(Guest), middle - Aside * along);
            _knightAt = middle;
            yield return Wait(0.1f);
            _knightWalks = PushSpeed * along;
            yield return Wait(PushSec);
            _knightWalks = Vector2.zero;
            yield return Wait(0.3f);
            Order("measured");
            yield return Until("guest-measured", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            float off = float.Parse(said[0], CultureInfo.InvariantCulture);
            _mostOff = Mathf.Max(_mostOff, off);
            _passed += int.Parse(said[1]);
            _offs += said[0] + " ";
            if (_knight != null) _knight.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
            _knight = null;
            yield return Wait(1f);
        }

        private const float Behind = 0.65f, Before = 0.5f; // of the knight's middle: the one just does not touch it, the other is pushed off to the front

        private IEnumerator OnAFriend(Vector2 middle, Vector2 along)
        {
            _knightWalks = Vector2.zero;
            _knightAt = middle - 6f * along;
            _knight = Enemy.Spawn("Knight", _knightAt, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(_knight);
            yield return Within(2f, () => EnemyStateSync.HasId(_knight));
            PutAt(middle - 3f * along); // out of the way
            HostPlaces.PutQuietly(Wizard(0), middle - Behind * along);
            yield return Wait(1f);
            _knightAt = middle;
            yield return Wait(0.5f); // the guest has both there
            Vector2 before = middle + Before * along;
            Order("on-a-friend", before.x.ToString("F3", CultureInfo.InvariantCulture), before.y.ToString("F3", CultureInfo.InvariantCulture));
            yield return Until("guest-measures-friend", LimitSec, () => GuestSays() != "");
            _knightWalks = PushSpeed * along;
            yield return Wait(PushSec);
            _knightWalks = Vector2.zero;
            yield return Wait(0.3f);
            Order("measured");
            yield return Until("guest-measured-friend", LimitSec, () => GuestSays() != "");
            string off = GuestSays().Split(' ')[0];
            _friendBegan = Mathf.Min(_friendBegan, Read(GuestSays().Split(' ')[2]));
            _friendOff = Mathf.Max(_friendOff, float.Parse(off, CultureInfo.InvariantCulture));
            _friendOffs += off + " ";
            if (_knight != null) _knight.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
            _knight = null;
            yield return Wait(1f);
        }

        private const float NextTo = 0.7f; // on both sides together less than what puts a copy there at once (CopyPath.Off)
        private const float NotPushed = 0.3f, BackAtFriend = 0.4f, News = 0.4f;
        // A friend that casts comes back slowly on purpose. A time of the test's own (0.7 s) was over before it could be there.
        private static float BackSec => CopyPath.SecToComeBack(2f * NextTo, BackAtFriend) + News;
        private int _pastFriends, _friendsBefore, _putsBefore;
        private float _ownPushed;
        private Vector2 _ownStood;
        private string _past = "";
        private bool _pastWell = true;

        private IEnumerator PastAFriend(Vector2 middle, Vector2 along)
        {
            PutAt(middle);
            HostPlaces.PutQuietly(Wizard(0), middle - NextTo * along);
            yield return Wait(1f);
            Vector2 there = middle + NextTo * along;
            Order("past-a-friend", Text(there.x), Text(there.y));
            yield return Until("guest-measures-past", LimitSec, () => GuestSays() != "");
            yield return Wait(BackSec);
            Order("past-measured");
            yield return Until("guest-measured-past", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' '); // how far off the copy still is, how often two wizards passed, how far the own one was pushed, how far off the copy was at first, how often it was put there
            _pastFriends += int.Parse(said[1]);
            _pastWell &= Read(said[0]) < BackAtFriend && Read(said[2]) < NotPushed && Read(said[3]) > 1.6f * NextTo && said[4] == "0";
            _past += $"copy {said[3]} off, then {said[0]}, passed {said[1]} times, own wizard pushed {said[2]}, put there {said[4]} times; ";
        }

        // Together less than CopyPath.Resting: until the knight is there the copy counts as right, so only the place itself lets it pass.
        private const float LeftOf = 0.12f, RightOf = 0.15f;
        private const float InFriendOff = 1f; // the host's is pushed 0.6 to the left; a copy that is pushed 0.6 to the right is 1.2 away, one that passes 0.75

        private IEnumerator InAFriend(Vector2 middle, Vector2 along)
        {
            _knightWalks = Vector2.zero;
            _knightAt = middle - 6f * along;
            _knight = Enemy.Spawn("Knight", _knightAt, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(_knight);
            yield return Within(2f, () => EnemyStateSync.HasId(_knight));
            PutAt(middle - 3f * along); // out of the way
            HostPlaces.PutQuietly(Wizard(0), middle - LeftOf * along);
            yield return Wait(1f);
            Vector2 there = middle + RightOf * along;
            // In one frame, so that the guest hears of both at once.
            Order("in-a-friend", there.x.ToString("F3", CultureInfo.InvariantCulture), there.y.ToString("F3", CultureInfo.InvariantCulture));
            _knightAt = middle;
            yield return Until("guest-measures-in-friend", LimitSec, () => GuestSays() != "");
            yield return Wait(0.7f);
            Order("measured");
            yield return Until("guest-measured-in-friend", LimitSec, () => GuestSays() != "");
            string off = GuestSays().Split(' ')[0];
            _inFriendBegan = Mathf.Min(_inFriendBegan, Read(GuestSays().Split(' ')[2]));
            _inFriendOff = Mathf.Max(_inFriendOff, float.Parse(off, CultureInfo.InvariantCulture));
            _inFriendOffs += off + " ";
            if (_knight != null) _knight.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
            _knight = null;
            yield return Wait(1f);
        }

        // The host's stands at most 0.65 before the knight. One that flew through it was 1.6 and 1.7 units off (spells-water 2026-12-28_17-18-59, 166.2 s).
        // The copy is put half a unit off (Behind - InKnight), begins its cast a frame or two later, and slides along the knight as the host's does: that adds little.
        // Up to 1.25 off were a fault, not chance: a copy deep in the knight slid round it. The limit had been 1.2, and nobody had asked where from.
        // Without the fix: in Overlap.Stops, reach = the length of (toX, toY): it fails.
        private const float LungeOff = 1f;
        private const int LungeLaps = 5;
        private const float InKnight = 0.15f; // before its middle: deep enough to pass through it
        private const string Lunges = "UseCreepingTendril";
        private const int LungeButton = 2;
        private const string Swings = "WindSlashBasic";
        private const int SwingButton = 0;
        private const float SwingOff = 0.8f; // the copy is half a unit off as it begins, and a swing steps half a unit on
        private const string Runs = "Run"; // against the same enemy, with the stick
        // A run is held for 0.2 s, then it slides round the knight and goes on, on both screens alike. From there on the host's place is as old as its message, at 8.6 units a
        // second, and the copy began half a unit ahead: 0.65 to 1.06 units that say nothing (2026-12-29_20-00-43, 196.9 to 210.9 s). A copy that is not stopped has run
        // more than 1.5 units by then. So it is measured until the host's has come this far from where it stood.
        private const float GotRound = 0.3f;
        private Vector2? _heldFrom; // guest
        // The guest's pictures take this long meanwhile: its copy casts after it has heard where the host's slid to.
        private const int LongPictureMs = 100;
        private bool _late, _naps; // host, guest
        private string _lateOffs = "";
        private float _lateOff;
        private string _runOffs = "";
        private float _runOff;
        private int _runsStopped;
        private string _strikes = Lunges, _lungeOffs = "", _swingOffs = "";
        private int _button = LungeButton;
        private float _lungeOff, _swingOff;
        private int _lungesStopped, _swingsStopped, _stoppedBefore;
        private Vector2 _lungeWay;
        private bool _press;
        private Vector2? _heldAt; // guest: the copy stays there until its cast begins

        private InputState Poll()
        {
            var state = new InputState { AimVector = _lungeWay };
            if (!_press) return state;
            _press = false;
            state.PressedButtons.Add("Skill" + _button);
            state.ReleasedButtons.Add("Skill" + _button);
            return state;
        }

        private IEnumerator LungeAtAnEnemy(Vector2 middle, Vector2 along)
        {
            _lungeWay = along;
            InputCapture.SetScriptedProvider(Poll);
            var all = new RunArcana[Own.assignedSkills.Length];
            for (int i = 0; i < all.Length; i++) all[i] = PlayerConfigSync.ArcanaOf(Own.assignedSkills[i]);
            if (_strikes != Runs) Wardrobe.Put(all, _button, new RunArcana { Id = _strikes });
            PlayerConfigSync.GiveArcana(Own, all, PlayerConfigSync.ArcanaOf(Own.stockSkill));
            PlayerConfigSync.Hurry();
            _knightWalks = Vector2.zero;
            _knightAt = middle - 6f * along;
            _knight = Enemy.Spawn("Knight", _knightAt, Level.levelContainer, false, true, false, true, false);
            HarmlessEnemy.Make(_knight);
            yield return Within(2f, () => EnemyStateSync.HasId(_knight));
            PutAt(middle - 3f * along); // out of the way
            HostPlaces.PutQuietly(Wizard(0), middle - Behind * along);
            yield return Wait(1f);
            // Long before the cast. It once came to stand there as the cast began: a cast is at the guest at once, an enemy's place later, so the copy flew off while the
            // knight was still 6 and 3 units away there, and nothing was in its way (2026-12-28_19-32-57, 103.9 s).
            _knightAt = middle;
            yield return Wait(0.5f);
            Vector2 there = middle - InKnight * along;
            Order("lunge-at-an-enemy", Text(there.x), Text(there.y), _strikes, _late ? "late" : "");
            yield return Until("guest-measures-lunge", LimitSec, () => GuestSays() != "");
            yield return Within(2f, () => IsFree(Own));
            Own.cooldownManager.ResetCooldowns();
            if (_strikes == Runs)
            {
                _walk = along;
                InputCapture.SetScriptedProvider(WalkOn);
            }
            else _press = true;
            yield return Within(1f, () => Own.fsm.currentStateName == _strikes);
            yield return Wait(0.7f);
            _walk = Vector2.zero;
            Order("lunge-measured");
            yield return Until("guest-measured-lunge", LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(' ');
            if (_strikes == Runs)
            {
                _runOff = Mathf.Max(_runOff, Read(said[0]));
                _runsStopped += int.Parse(said[1]);
                _runOffs += said[0] + " ";
            }
            else if (_button == SwingButton)
            {
                _swingOff = Mathf.Max(_swingOff, Read(said[0]));
                _swingsStopped += int.Parse(said[1]);
                _swingOffs += said[0] + " ";
            }
            else if (_late)
            {
                _lateOff = Mathf.Max(_lateOff, Read(said[0]));
                _lateOffs += said[0] + " ";
            }
            else
            {
                _lungeOff = Mathf.Max(_lungeOff, Read(said[0]));
                _lungesStopped += int.Parse(said[1]);
                _lungeOffs += said[0] + " ";
            }
            if (_knight != null) _knight.health.TakeDamage(new AttackInfo { skillID = "MovedAsideTest", damage = 99999 });
            _knight = null;
            yield return Wait(1f);
        }

        // Elsewhere in this test the host moves the wizard with HostPlaces.PutQuietly, on purpose: a wizard that something
        // pushes is no counted move (HostPlaces.Put), and the guest has to follow all the same.
        // The test puts it there on both screens.
        private void PutAt(Vector2 at)
        {
            at = HostPlaces.PutQuietly(Wizard(Guest), at);
            Wizard(Guest).lastCheckpoint = at;
            Say.PlacedAt[Guest] = at;
            Say.Placed[Guest]++;
        }

        private static Vector2 FreeWay(Vector2 from)
        {
            for (int angle = 0; angle < 360; angle += 15)
            {
                Vector2 way = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                bool free = true;
                for (float far = 1.5f; far <= Speed * CarrySec + 1f && free; far += 0.5f)
                    free = Globals.CheckCircle(from + far * way, 0.7f, ChaosCollisions.layerAll);
                if (free) return way;
            }
            return Vector2.right;
        }

        protected override void EachFrame()
        {
            // The boss must not come.
            var strip = Versus ? null : SceneThings.One<BossRoomEventHandler>();
            if (strip != null) strip.GetComponent<Collider2D>().enabled = false;
            var wizard = Wizard(Guest);
            if (!Test.IsHostRole || wizard == null) return;
            if (_knight != null && _knight.rigidbody2D != null)
            {
                _knightAt += Time.deltaTime * _knightWalks;
                EnemyPlaces.Put(_knight, _knightAt);
            }
            if (_holdsAt is Vector2 stays) HostPlaces.Push(Wizard(_holds), stays);
            if (_carry != Vector2.zero) HostPlaces.Push(wizard, (Vector2)wizard.transform.position + Speed * Time.deltaTime * _carry);
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (Test.IsHostRole || Own == null) return;
            if (order[1] == LastBit) { LookAtLastBit(order, isNew); return; }
            FlyOn();
            LookAtLanding();
            if (order[1] == "flight" && isNew)
            {
                _flier = int.Parse(order[2]);
                _awaitsFlight = true;
                _flightFrom = Wizard(_flier).transform.position;
                _flew = false;
                _landed = NoFlight;
            }
            if (order[1] == "flight-over")
            {
                _awaitsFlight = false;
                if (isNew) Answer(order, _landed == NoFlight ? NoFlight : $"{_landed} {_opened.Count} {Text(Mathf.Max(_opened.ToArray()))}");
                return;
            }
            if (order[1] == "stun" || order[1] == "stun-over") { AwaitStun(order, isNew); return; }
            if (order[1] == BlowBeside) { AwaitBlow(order, isNew); return; }
            if (order[1] == "blow-over") { if (isNew) TellOfBlow(order); return; }
            if (order[1] == "ring") { LookIntoRing(order, isNew); return; }
            if (order[1] == "ring-walk") { LookAtWalk(order, isNew); return; }
            Vector2 at = Own.transform.position;
            if (_watches && !isNew)
            {
                float step = Vector2.Distance(at, _last);
                _jump = Mathf.Max(_jump, step);
                _way += step;
            }
            _last = at;
            if (_naps && !isNew) LaneLink.Nap(LongPictureMs);
            if (_heldAt is Vector2 held && !isNew)
            {
                if (Wizard(0).fsm.currentStateName is Lunges or Swings or Runs) _heldAt = null;
                else WizardCopies.GoesTo(Wizard(0), held);
            }
            if (_aside != null && !isNew) LookWhetherBack();
            if (_measures && _first && !isNew)
            {
                _first = false;
                _began = Vector2.Distance(Wizard(_measuredSlot).transform.position, PlayerStateSync.LastStreamPos[_measuredSlot]);
            }
            if (_measures) _ownPushed = Mathf.Max(_ownPushed, Vector2.Distance(at, _ownStood));
            if (_measures && (_heldFrom is not Vector2 stood || Vector2.Distance(PlayerStateSync.LastStreamPos[_measuredSlot], stood) < GotRound))
                _off = Mathf.Max(_off, Vector2.Distance(Wizard(_measuredSlot).transform.position, PlayerStateSync.LastStreamPos[_measuredSlot]));
            if (!isNew) return;
            if (order[1].StartsWith("aside-", StringComparison.Ordinal))
            {
                _casts = true;
                _watches = _measures = false;
                PutAside(order);
                return;
            }
            bool friend = order[1] == "on-a-friend" || order[1] == "in-a-friend" || order[1] == "past-a-friend";
            _casts = _measures = friend || order[1] == "on-an-enemy";
            if (_measures)
            {
                _off = 0f;
                _first = true;
                _measuredSlot = friend ? 0 : Guest;
                if (friend)
                {
                    // A step of its own, so not by PlayerStateSync.Place, which begins its way anew.
                    var there = new Vector2(float.Parse(order[2], CultureInfo.InvariantCulture), float.Parse(order[3], CultureInfo.InvariantCulture));
                    WizardCopies.GoesTo(Wizard(0), there);
                }
                _passedBefore = BodyOverlaps.Count;
                _friendsBefore = BodyOverlaps.WizardCount;
                _putsBefore = WizardCopies.Placed;
                _ownStood = at;
                _ownPushed = 0f;
            }
            if (order[1] == "lunge-at-an-enemy")
            {
                _measures = true;
                _off = 0f;
                _measuredSlot = 0;
                _stoppedBefore = BodyOverlaps.LungesStopped;
                if (IsFree(Wizard(0))) Wizard(0).cooldownManager.ResetCooldowns(); // the host's are, too: from the second lap on the copy cast 90 ms late for that
                _heldAt = new Vector2(Read(order[2]), Read(order[3]));
                _naps = order[5] == "late";
                if (_naps) Diagnostics.SyncRecorder.StepApart("the guest's pictures are long");
                _heldFrom = order[4] == Runs ? PlayerStateSync.LastStreamPos[0] : (Vector2?)null;
            }
            if (order[1] == "lunge-measured")
            {
                _heldAt = null;
                _heldFrom = null;
                _naps = false;
                Answer(order, Text(_off) + " " + (BodyOverlaps.LungesStopped - _stoppedBefore));
                return;
            }
            _onAFloor = order[1] == "walls";
            if (order[1] == "put")
            {
                _putEnd = "none";
                _awaitsPut = true;
            }
            if (order[1] == "was-put")
            {
                _awaitsPut = false;
                Answer(order, _putEnd);
                return;
            }
            if (order[1] == "past-measured")
            {
                Answer(order, Text(Vector2.Distance(Wizard(0).transform.position, PlayerStateSync.LastStreamPos[0])) + " " + (BodyOverlaps.WizardCount - _friendsBefore)
                    + " " + Text(_ownPushed) + " " + Text(_began) + " " + (WizardCopies.Placed - _putsBefore));
                return;
            }
            if (order[1] == "measured")
            {
                Answer(order, _off.ToString("F2", CultureInfo.InvariantCulture) + " " + (BodyOverlaps.Count - _passedBefore) + " " + Text(_began));
                return;
            }
            _watches = order[1] == "carry";
            if (order[1] == "walls") _freedBefore = _freed;
            Answer(order, order[1] == "carried" ? _jump.ToString("F2", CultureInfo.InvariantCulture) + " " + _way.ToString("F1", CultureInfo.InvariantCulture) : (_freed - _freedBefore).ToString());
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost || Test.OnlySome) return; // the host asks the guest; a step alone was judged as it ended
            string[] said = _carried.Split(' ');
            bool heard = said.Length == 2;
            float jump = heard ? float.Parse(said[0], CultureInfo.InvariantCulture) : 0f, way = heard ? float.Parse(said[1], CultureInfo.InvariantCulture) : 0f;
            string detail = $"{way:F1} units on the guest's screen, {jump:F2} at most in one frame (limit {LongestJump})";
            Check("carried", way > Laps * Speed * CarrySec, detail);
            Check("carried-without-jump", heard && jump < LongestJump, detail);
            string[] bits = _lastBit.Split(' ');
            Check("the-last-bit", bits.Length == 2 && Read(bits[0]) > 2f * BitGone && Read(bits[1]) < BitGone, $"off at first and {BitSec} s later: {_lastBit} (limit {BitGone})");
            bool back = _backs != "";
            for (int slot = 0; slot < 2; slot++) back &= _backNormal[slot] < BackLimit && _backSlow[slot] <= SameTime * _backNormal[slot] + FrameSec;
            Check("back-in-slow-motion", back && _wrongAside == "", _wrongAside != "" ? "not tested: " + _wrongAside : _backs + $"slow at most {SameTime} times as long and {FrameSec} s");
            Check("slow-motion-ran", _backs != "" && _wrongTime == "", _wrongTime != "" ? _wrongTime : $"at {Slowly} of the time, {_asides / 2} times");
            Check("past-a-friend", _past != "" && _pastWell && _pastFriends >= Laps, _past + $"limits: {BackAtFriend} off after {Text(BackSec)} s, pushed {NotPushed}, passed {Laps} times, never put there");
            Check("put-and-pushed", _puts != "" && _putWrong == "", _putWrong + $"units off after each: {_puts}(limit {EndsWithin})");
            foreach (string name in Flights) JudgeFlight(name);
            Check("in-a-ring", _rings != "" && _ringMost < RingOff, $"{RingLooksSec} to {RingSec} s after the pillars rose the own wizard was up to {_rings}units from the host's place (limit {RingOff})");
            Check("ring-was-passed", _rings != "" && _ringWrong == "", _ringWrong != "" ? "put aside, off later, pillars passed: " + _ringWrong : $"each of {Laps} times");
            Check("against-a-ring", _walks != "" && _walkMost < WalkOff, $"the wizard that walked against the ring was up to {_walks}units from the host's place on the guest (limit {WalkOff})");
            Check("ring-held-it", _walks != "" && _walkWrong == "", _walkWrong != "" ? _walkWrong : $"each of {2 * Laps} times");
            JudgeNotches();
            if (Versus) return;
            JudgeWalls();
            Check("on-an-enemy", _offs != "" && _mostOff < PushedOff, $"the guest's own wizard was up to {_offs}units from the host's place (limit {PushedOff})");
            Check(BlowBeside, _blows != "" && _blowMost < BlowPushed, $"pushed away on the guest: {_blows}units (limit {BlowPushed})");
            Check("blow-was-shown", _blows != "" && _blowWrong == "", _blowWrong != "" ? "pushed, blows, from, steps in the frame after it: " + _blowWrong : $"each of {2 * Laps} times");
            Check("on-a-friend", _friendOffs != "" && _friendOff < PushedOff, $"the copy of the host's wizard was up to {_friendOffs}units from its place (limit {PushedOff})");
            Check("in-a-friend", _inFriendOffs != "" && _inFriendOff < InFriendOff, $"the copy of the host's wizard was up to {_inFriendOffs}units from its place (limit {InFriendOff})");
            foreach (string name in Strikes) JudgeStrike(name);
            Check("friend-was-aside", _friendBegan < float.MaxValue && _friendBegan > 0.8f * (Behind + Before) && _inFriendBegan < float.MaxValue && _inFriendBegan > 0.8f * (LeftOf + RightOf),
                $"{_friendBegan:F2} units on the first frame of {Behind + Before}, and {_inFriendBegan:F2} of {LeftOf + RightOf}");
            Check("passed-through", _passed >= Laps, $"{_passed} times, expected {Laps}");
        }

        private void Check(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
