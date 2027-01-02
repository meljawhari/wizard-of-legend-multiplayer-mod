#if DEBUG
using System;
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
    // stun-edge          in the hub, with two guests
    // stun-edge-versus   in the arena
    // Every screen ends a stun by its own frames. Here the host's copy of the first guest's wizard plays its stun a little slower, as when
    // the host's game stands still for a moment, and the guest swings as soon as its own wizard is free: the press gets to the host
    // in the last moment of the stun there. The host must let it wait and swing too. Without that only its player saw
    // the swing (versus-match-lightning 2026-12-27_22-37-17, 64.7, 73.2 and 87.6 s).
    //   refused-cast-*   the other way round: the guest casts a fire ball, and just before the press is looked at the host's wizard is hit.
    //                    That press must not wait for the end of the stun: the blow ends the cast on the guest's screen too. Nobody may keep its
    //                    cooldown, the second guest's copy of that wizard neither: it would refuse the next cast (the same run, 39.1 s). And the
    //                    ball goes without its blast on both guests' screens, whether it was still in the hand or flew.
    //   refused-dash     the same with a dash: its channel of air, which would burst again 0.14 s later, goes from both guests' screens.
    //   made-dash        a dash that nothing stops keeps its channel.
    //   waits-to-walk    the first guest holds the stick through three stuns. On the second guest's screen the stun of that wizard's copy is over sooner
    //                    than the host's, and the copy stays stunned until that one is free too: it neither stands nor walks.
    //   ends-with-the-host   both guests' copies play a stun at a quarter of its speed, as the slow motion does to one that began a moment later. It
    //                    must end when the host's does (at most LagLimitSec later). The recording says when, as the picture is slower than the host's on purpose.
    //   stun-was-cut-short   and on both screens that stun had not run its course by then (at most MostShown of its picture was seen). Else it ended
    //                    by itself, and ends-with-the-host says nothing.
    //   press-before-the-blow-*   the host is hit and swings in that stun. The guests get the press, but the news of the blow and of the press's
    //                    fate only 0.2 s later, as with jitter. Their copy of the host's wizard must not swing.
    //   two-buttons, second-held, pair-signature, pair-signature-in-stun, tapped-signature       StunEdgePair.cs
    //   never-began-*, next-cast-*   StunEdgeCut.cs
    //   no-cast-*, not-held-*, friend-free-*, balls-*   StunEdgeStop.cs
    //   home-*                                          StunEdgeHome.cs
    //   short-*                                         StunEdgeShort.cs
    //   light-blow-*                                    StunEdgeLight.cs
    //   signature-*, heal-in-stun   StunEdgeBurst.cs
    //   parry-*                     StunEdgeParry.cs
    //   dash-signature*             StunEdgeDash.cs
    //   owed-dash*                  StunEdgeOwed.cs
    //
    // Without the fix: in Network/PlayerStateSync.cs, leave out the line with EndsWithHost. Expected then: ends-with-the-host fails with about 1 s, and stun-was-cut-short with about 1.
    // Without the fix: in Network/PlayerStateSync.cs, StunEnds, begin with "return true;". Expected then: waits-to-walk fails with 0 frames of a longer stun.
    // Without the fix: in Network/NetManager.cs, FreshBlow, begin with "return 0;". Expected then: press-before-the-blow-* fail with 1 swing.
    // Without the fix: in Network/PressQueue.cs, WaitsForStun, begin with "stunned = false;". Expected then: every-swing-on-the-host fails
    // with fewer on the host, and so does met-the-stun.
    // Without the fix: in RefusedAttacks.cs, End, leave out LateShots.IsDropped. Expected then: refused-cast-friend says that the ball burst, if
    // the word comes in the frame in which the ball falls from the hand (so in three of four runs on 502 and 504).
    // Without the fix: in ShotTakeBack.cs, Finish, leave out the line with BaseResetOnly. Expected then: refused-cast-own says so, if the ball flew.
    // Without the fix: in WaitsForStun, leave out the part with NextBlow. Expected then: refused-cast-waits-not fails.
    // Without the fix: in Network/PlayerStateSync.cs, leave out the line with GiveBackWithHost. Expected then: refused-cast-friend fails
    // with a rest of the cooldown. Without the fix: in RefusedThings.TakeBack, begin with "return;". Expected then: refused-dash fails.
    [Scenario("stun-edge")]
    [Scenario("stun-edge-versus")]
    internal sealed partial class StunEdgeProof : SweepSession, IAutoTestScenario
    {
        private const int Friend = 2;
        private const int Swing = 0, Dash = 1, Fireball = 3, Stuns = 6; // the ball of the default loadout: no charges, so only the cooldown counts
        private const float Slowed = 0.8f; // of a stun of a quarter of a second: 0.06 s longer, less than PressQueue.StunMs
        private const float TapSec = 0.04f, LimitSec = 15f, SettleSec = 1f, LookSec = 0.4f;
        private const float LeastCooldownSec = 1f; // else its end, and not the mod, would make the ball ready again
        private const int HeldFrames = 4; // so long the press waits before the blow: the friend's copy casts meanwhile
        // And no longer than this: four long frames of the host took 146 ms, and the dash on the guest's screen was over before the blow (2026-12-30_07-10-35, 39.5 s).
        private const float LongestHeldSec = 0.06f;
        private float _heldFrom;

        private static readonly System.Reflection.FieldInfo Queues = AccessTools.Field(typeof(NetManager), "_presses");
        private static StunEdgeProof? _running;
        private static int _waits;
        private static ushort _lastWait;
        private Player? _watched;
        private int _swings, _stunSwings, _balls, _guestSwings, _blowFrames = -1, _ballsOnHost;
        private float _longestRest, _releaseAt;
        private bool _slow, _slowed, _swing, _down, _wasStunned;
        private int _button = Swing;
        private string _own = "", _friend = "", _walk = "";
        private int _refusedSkill = Fireball, _madeBefore, _takenBefore, _brokeBefore;
        private static int _bursts;       // guests: blasts of the first guest's fire balls since its cast was ordered
        private static int _burstsBefore; // those that came while nobody here knew of the refusal yet
        private static int _ballsBackBefore;
        private const string MetFirst = "met something first", BurstsFirst = "the ball of a refused cast meets something before the refusal is there";
        private const int CastLaps = 3;
        private static bool _countsBursts;
        private string _ownDash = "", _friendDash = "", _ownMade = "";
        private const int Walks = 3;
        private const float WalkSec = 0.3f;
        private int _early = -1, _steps;  // the friend's screen: frames in which its copy was kept in its stun, and in which it was free all the same
        private bool _walks, _wentLeft, _wasHurt;
        private float _freeAt;
        private const float LagSpeed = 0.25f, LagLimitSec = 0.15f; // the game's stun: 0.25 s
        private const float MostShown = 0.6f; // of the picture of the slowed stun, by which the game ends it at 1. Seen: 0.36
        private bool _lags;
        private float _dazed;             // guests: how long the wizard was stunned here after the host's was free
        private float _shown;             // guests: how far the picture of the slowed stun came
        private string _ownLag = "", _friendLag = "";
        private const float LateSec = 0.2f; // less than the stun
        private static readonly Vector2 OpenAbove = new Vector2(-4.1f, 1f); // in the hub: nothing for three units
        private static readonly Vector2 OpenInTheArena = new Vector2(20f, -22f), AsideInTheArena = new Vector2(30f, -22f); // the walls are at 8, 40, -12.4 and -32; a dash goes 6 units

        // Where this wizard has room to be pushed, to dash and to throw. In versus it stayed where the step before had left it. The blow turns it, so its dashes went one way or another, and in
        // 2026-12-30_22-35-53 it ended at the upper wall (8.85 | -12.39): nothing could push it, it could not dash away, and its darts struck the wall.
        private Vector2 Open => Versus ? OpenInTheArena : OpenAbove;

        private void IntoTheOpen(int slot = Guest)
        {
            PlaceEverywhere(Wizard(slot), Open);
            if (Versus) PlaceEverywhere(Wizard(slot == 0 ? Guest : 0), AsideInTheArena); // out of the way of its dashes and swings, and the blows come from there
        }
        private static bool _holdsNews;   // guests: about the host's wizard
        private static readonly List<WizardHit> _lateBlows = new List<WizardHit>();
        private Player? _hostWatched;
        private int _hostSwings, _blowsHeld;
        private float _newsAt;
        private bool _swingStunned;       // the host presses in its stun
        private string _ownLate = "", _friendLate = "";

        public StunEdgeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            _waits = 0;
            _lastWait = 0;
            if (test.IsHostRole)
            {
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PressQueue), nameof(PressQueue.WaitsForStun)),
                    postfix: new HarmonyMethod(typeof(StunEdgeProof), nameof(CountWaits)));
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(NetManager), nameof(NetManager.FlushRemoteInput)),
                    prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(BlowAtThePress)));
                _pairLooks = false;
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(PressQueue), nameof(PressQueue.MetStun)),
                    prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(SeePressInStun)));
            }
            else
            {
                _holdsNews = false;
                _lateBlows.Clear();
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(WizardHitSync), "GuestReceive"),
                    prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(KeepBlow)));
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(StunnedInput), nameof(StunnedInput.Hear)),
                    prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(LeaveOutFate)));
                _pairHolds = false;
                F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(StunnedInput), nameof(StunnedInput.Hear)),
                    prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(LeaveOutOwnFate)));
            }
            WatchCut();
            WatchStop();
            InputCapture.SetScriptedProvider(Poll);
        }

        private static bool KeepBlow(WizardHit hit)
        {
            if (!_holdsNews || hit.Slot != 0) return true;
            Diagnostics.SyncRecorder.StepApart("a blow is told late");
            _lateBlows.Add(hit);
            return false;
        }

        private static bool LeaveOutFate(StunnedInput __instance) => !_holdsNews || !ReferenceEquals(__instance, PlayerStateSync.StunsOf(0));

        private static void LetNewsIn()
        {
            _holdsNews = false;
            foreach (var hit in _lateBlows) AccessTools.DeclaredMethod(typeof(WizardHitSync), "GuestReceive").Invoke(null, new object[] { hit });
            _lateBlows.Clear();
        }

        private static void CountBurst(Fireball __instance, bool ___impactPlayed)
        {
            if (___impactPlayed || !ReferenceEquals(__instance.parentEntity, Wizard(Guest))) return;
            if (LateShots.TakenBack[Guest] > _ballsBackBefore) // it bursts because it is taken back, or after that
            {
                _bursts++;
                return;
            }
            // Its blast is the game's. In one frame of 225 ms the ball flew on, met something and burst, and only then the mod had its turn: the refusal, else there 9 to 28 ms after
            // the blow, was heard 131 ms after it (stun-edge 2026-12-30_10-39-31, 29.2 s). cast-over asks whether the word did come.
            _burstsBefore++;
            SyncRecorder.StepApart(BurstsFirst, more: "snd/BlazingBlitzEnd,cos/FireExplosion");
        }

        protected override string? CannotRun => Guests == 2 ? null : "this test needs exactly two guests";

        private static void CountWaits(PressQueue __instance, bool __result)
        {
            if (!__result || __instance.NextSeq == _lastWait) return;
            _lastWait = __instance.NextSeq;
            _waits++;
        }

        // Host: no press is looked at for a few frames, and then the wizard is hit just before its turn.
        private static bool BlowAtThePress()
        {
            var test = _running;
            if (test == null || test._blowFrames < 0 || Wizard(Guest) == null) return true;
            var presses = ((PressQueue[])Queues.GetValue(null))[Guest];
            if (presses.Count == 0 || presses.NextCast != test._refusedSkill) return true;
            if (test._blowFrames == 0) test._heldFrom = Time.realtimeSinceStartup;
            if (test._blowFrames++ < (test._light ? LightHeldFrames : HeldFrames) && Time.realtimeSinceStartup - test._heldFrom < LongestHeldSec) return false;
            if (test._light && !test.LightBlowIsOver()) return false;
            test._blowFrames = -1;
            if (!test._light) Strike();
            SyncRecorder.PressHeld(Guest, false);
            return true;
        }

        private static void Strike(int slot = Guest, Vector2 push = default(Vector2), bool freezes = false, float stun = 1f)
        {
            var wizard = Wizard(slot);
            var by = Wizard(slot == 0 ? Guest : 0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "StunEdge", damage = 1, elementType = freezes ? ElementType.Water : ElementType.Neutral, freezeChance = freezes ? 1e6f : 0f, freezeDuration = 1f, canHitStun = true, hitStunDurationModifier = stun, attackerPosition = by.transform.position, knockbackVector = push
            }, by);
        }

        // What is played together, with the names of its verdicts: whoever asks for one of them gets the whole part. In this order: the last one's relic takes the signature away for good.
        private Part[] Parts() => new[]
        {
            new Part(First, PlayFirst), new Part("light-blow-host light-blow-own light-blow-friend light-blow-next light-blow-swing light-blow-came", PlayLight) { Often = true },
            new Part("parry-second-guest", () => PlayParry("parry-second-guest")) { Often = true }, new Part("parry-third-guest", () => PlayParry("parry-third-guest")) { Often = true },
            new Part("parry-second-host", () => PlayParry("parry-second-host")) { Often = true }, new Part("parry-third-host", () => PlayParry("parry-third-host")) { Often = true },
            new Part("two-buttons", PlayPair) { Often = true }, new Part("second-held", PlayHeldPair) { Often = true }, new Part("stars-stay", PlayStars),
            // From here on the screens are made to differ.
            new Part("never-began-UseWindBall next-cast-UseWindBall never-began-SwordThrow next-cast-SwordThrow", PlayCut) { Unrecorded = true },
            new Part("no-cast-SummonTornado not-held-SummonTornado friend-free-SummonTornado no-cast-UseWaterBlast not-held-UseWaterBlast friend-free-UseWaterBlast balls-held balls-go-quietly", PlayStop) { Unrecorded = true },
            new Part("home-dash home-lunge", PlayHome) { Unrecorded = true }, new Part("short-stun short-stun-slow short-was-a-push", PlayShort) { Unrecorded = true },
            new Part("short-stun-signature", PlayShortBurst) { Unrecorded = true },
            new Part("signature-in-stun signature-under-way signature-in-turn signature-old-blow signature-refused signature-let-go signature-in-ice", PlayBurst) { Unrecorded = true },
            new Part(Beside, PlayBeside) { Unrecorded = true },
            new Part("dash-signature-apart dash-signature", PlayDashSignature) { Unrecorded = true, Often = true },
            new Part("pair-signature", PlayPairSignature) { Unrecorded = true, Often = true },
            new Part("pair-signature-in-stun", PlayPairSignatureInStun) { Unrecorded = true, Often = true },
            new Part("tapped-signature", PlayTappedSignature) { Often = true },
            new Part("basic-uncast basic-cast basic-uncast-touch basic-cast-touch", PlayBasic) { Unrecorded = true, Often = true },
            new Part(Twice, PlayTwice) { Unrecorded = true },
            new Part("owed-dash-came-about owed-dash", PlayOwed) { Unrecorded = true, Often = true }, new Part("heal-in-stun", PlayMeterHeal) { Unrecorded = true },
        };

        private sealed class Part
        {
            public readonly string[] Names;
            public readonly Func<IEnumerator> Play;
            public bool Unrecorded; // the recording ends before it, also if none of the parts before it was asked for
            public bool Often;      // it can be played several times in one run (EachTime)
            public Part(string names, Func<IEnumerator> play) { Names = names.Split(' '); Play = play; }
        }

        private const string Refunded = "1, ready again";
        private const string NoRecord = "no-record";

        // Judged at the end.
        private const string First = "every-swing-on-the-host met-the-stun waits-to-walk ends-with-the-host stun-was-cut-short press-before-the-blow-own press-before-the-blow-friend " +
            "refused-cast-waits-not refused-cast-own refused-cast-friend made-dash refused-dash-own refused-dash-friend";

        public override Func<IEnumerable<string>> StepNames => () => Parts().SelectMany(part => part.Names);

        // Each is asked for, not only up to the first: Test counts those that it was asked for.
        private bool IsWanted(string[] names) => names.Where(Test.Wants).ToList().Count > 0;

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            bool recorded = true;
            foreach (var part in Parts())
            {
                if (!IsWanted(part.Names)) continue;
                SaysWhatIsLeft(part.Names[0]);
                if (part.Unrecorded && recorded)
                {
                    recorded = false;
                    Order(NoRecord);
                    yield return Within(LimitSec, () => GuestSays() == NoRecord && GuestSays(Friend) == NoRecord);
                }
                if (Versus)
                {
                    yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
                    IntoTheOpen();
                    yield return Wait(SettleSec);
                }
                yield return part.Often ? EachTime(part.Play) : part.Play();
            }
        }

        private IEnumerator PlayFirst()
        {
            _slow = true;
            for (int i = 0; i < Stuns; i++)
            {
                yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
                Order("arm"); // a new number, so that each stun is a new order
                yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready");
                Order("stun");
                Strike();
                yield return Within(LimitSec, () => int.TryParse(GuestSays(), out int swings) && swings > i);
                yield return Wait(SettleSec);
            }
            int.TryParse(GuestSays(), out _guestSwings);
            _stunSwings = _swings; // later steps swing too (basic-cast)

            for (int i = 0; i < Walks; i++)
            {
                yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
                Order("arm");
                yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready");
                Order("walk");
                yield return Within(LimitSec, () => Wizard(Guest).fsm.currentStateName == "Run");
                yield return Wait(WalkSec);
                Strike();
                yield return Wait(SettleSec);
                Order("walk-over");
                yield return Within(LimitSec, () => GuestSays(Friend) != "");
                _walk = GuestSays(Friend);
            }
            _slow = false;

            yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready");
            Order("lag");
            yield return Within(LimitSec, () => GuestSays() == "lagging" && GuestSays(Friend) == "lagging");
            Strike();
            yield return Wait(2f * SettleSec);
            Order("lag-over");
            yield return Within(LimitSec, () => GuestSays() != "" && GuestSays(Friend) != "");
            _ownLag = GuestSays();
            _friendLag = GuestSays(Friend);

            yield return Until("free", LimitSec, () => IsFree(Wizard(0)));
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready");
            Order("late");
            yield return Within(LimitSec, () => GuestSays() == "holding" && GuestSays(Friend) == "holding");
            _button = Swing;
            _swing = _swingStunned = true;
            Strike(0);
            yield return Wait(LateSec);
            Order("late-over");
            yield return Within(LimitSec, () => GuestSays() != "" && GuestSays(Friend) != "");
            _ownLate = GuestSays();
            _friendLate = GuestSays(Friend);
            bool pressed = !_swing;
            _swing = _swingStunned = false;
            if (!pressed) _ownLate = _friendLate = "the host did not press";
            yield return CastAndBlow();

            // A dash that the host makes, then one that it refuses.
            foreach (bool refused in new[] { false, true })
            {
                yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
                Order("arm");
                yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready" && PlayerStateSync.ColdRest(Wizard(Guest), Dash) <= 0f);
                _refusedSkill = Dash;
                if (refused)
                {
                    _blowFrames = 0;
                    SyncRecorder.PressHeld(Guest, true);
                }
                Order("dash");
                yield return Within(LimitSec, () => _blowFrames < 0);
                yield return Wait(SettleSec);
                Order("dash-over");
                yield return Within(LimitSec, () => GuestSays() != "" && GuestSays(Friend) != "");
                if (!refused) _ownMade = GuestSays();
                else
                {
                    _ownDash = GuestSays();
                    _friendDash = GuestSays(Friend);
                }
            }
        }

        // The guest casts, and its press meets a blow on the host. Sets _ballsOnHost, _own and _friend.
        private IEnumerator CastAndBlow()
        {
            int waited = _waits;

            yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
            // The blows before drove it up to a planter by now, and once the ball struck that before the host's refusal could be there: 0.4 units
            // in 0.1 s, a blast that nobody can take back (2026-12-28_19-30-09).
            _ballsOnHost = 0;
            for (int lap = 1; lap <= CastLaps; lap++) // again if the ball met something first: nothing was left to take back
            {
                yield return ReadyToCast();
                _balls = 0;
                _blowFrames = 0;
                _lightStunned = _lightFree = false;
                SyncRecorder.PressHeld(Guest, true);
                Order("cast");
                yield return Within(LimitSec, () => _blowFrames < 0);
                yield return Wait(LookSec); // the cooldown itself would take longer
                Order("cast-over");
                yield return Within(LimitSec, () => GuestSays() != "" && GuestSays(Friend) != "");
                _own = GuestSays();
                _friend = GuestSays(Friend);
                yield return Wait(SettleSec);
                _ballsOnHost += _balls;
                if (!_own.Contains(MetFirst) && !_friend.Contains(MetFirst)) break;
            }
            _ballsOnHost += _waits - waited;
        }

        private IEnumerator ReadyToCast()
        {
            yield return Until("free", LimitSec, () => IsFree(Wizard(Guest)));
            IntoTheOpen();
            yield return Wait(SettleSec);
            Order("arm");
            yield return Until("guest-ready", LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready" && Wizard(Guest).assignedSkills[Fireball].IsReady());
        }

        protected override void Obey(string[] order, bool isNew, float now)
        {
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill =>
                {
                    PairCast(Array.IndexOf(wizard.assignedSkills, skill));
                    if (ReferenceEquals(skill, wizard.assignedSkills[Swing])) _swings++;
                    else if (ReferenceEquals(skill, wizard.assignedSkills[Fireball])) _balls++;
                    else if (ReferenceEquals(skill, wizard.assignedSkills[CutSlot])) _stopCasts++;
                };
            }
            var hosts = Wizard(0);
            if (hosts != null && _hostWatched != hosts)
            {
                _hostWatched = hosts;
                hosts.skillEnterEventHandlers += skill =>
                {
                    if (ReferenceEquals(skill, hosts.assignedSkills[Swing])) _hostSwings++;
                    else if (ReferenceEquals(skill, hosts.assignedSkills[CutSlot])) _begun++;
                };
            }
            if (order[1] == NoRecord)
            {
                if (!isNew) return;
                SyncRecorder.EndFile();
                Answer(order, NoRecord);
                return;
            }
            if (hosts != null && ObeyParry(order, isNew, now)) return;
            if (ObeyStars(order, isNew)) return;
            if (ObeyLight(order, isNew)) return;
            if (ObeyPair(order, isNew, now)) return;
            if (hosts != null && ObeyBurst(order, isNew, now)) return;
            if (hosts != null && ObeyStop(order, isNew, now)) return;
            if (hosts != null && ObeyHome(order, isNew, now)) return;
            if (hosts != null && ObeyShort(order, isNew, now)) return;
            if (hosts != null && ObeyBasic(order, isNew, now)) return;
            if (ObeyBeside(order, isNew)) return;
            if (hosts != null && ObeyCut(order, isNew, now)) return;
            if (hosts != null && ObeyDashSignature(order, isNew, now)) return;
            if (ObeyOwed(order, isNew)) return;
            bool stunned = wizard.fsm.currentStateName == "Hurt";
            if (Test.IsHostRole)
            {
                if (_slow && stunned) { wizard.anim.speed = Slowed; _slowed = true; }
                else if (_slowed) { wizard.anim.speed = 1f; _slowed = false; }
                return;
            }
            _longestRest = Mathf.Max(_longestRest, PlayerStateSync.ColdRest(wizard, Fireball));
            bool mine = InputCapture.LocalSlot == Guest;
            switch (order[1])
            {
                case "arm":
                    _wasStunned = false;
                    // A dash can be made while it cools down, but only a ready one leaves its channel of air.
                    if (IsFree(wizard) && wizard.assignedSkills[Fireball].IsReady() && PlayerStateSync.ColdRest(wizard, Dash) <= 0f) Answer(order, "ready");
                    break;
                case "stun":
                    if (mine && _wasStunned && !stunned) { _swing = true; _button = Swing; }
                    _wasStunned = stunned;
                    Answer(order, _swings.ToString());
                    break;
                case "walk":
                    if (isNew)
                    {
                        _wasHurt = false;
                        _freeAt = 0f;
                        _wentLeft = !_wentLeft;
                    }
                    if (mine) // it walks on for a moment, until the host's is free too
                    {
                        if (_wasHurt && !stunned && _freeAt == 0f) _freeAt = now;
                        _wasHurt |= stunned;
                        _walks = _freeAt == 0f || now - _freeAt < WalkSec;
                        break;
                    }
                    if (_early < 0)
                    {
                        _early = 0;
                        PlayerStateSync.StunsLonger[Guest] = 0;
                    }
                    // After the stun here, until the host's news say that its wizard is free.
                    if (stunned) _wasHurt = true;
                    else if (_wasHurt && PlayerStateSync.HostFree[Guest]) _wasHurt = false;
                    else if (_wasHurt) _steps++;
                    _early = PlayerStateSync.StunsLonger[Guest];
                    break;
                case "late":
                    if (isNew)
                    {
                        _hostSwings = 0;
                        _holdsNews = true;
                    }
                    Answer(order, "holding");
                    break;
                case "late-over":
                    if (isNew)
                    {
                        _blowsHeld = _lateBlows.Count;
                        LetNewsIn();
                        _newsAt = now;
                    }
                    if (now - _newsAt >= LookSec) Answer(order, $"{_hostSwings} swings, {_blowsHeld} late blow");
                    break;
                case "lag":
                    if (isNew)
                    {
                        _wasHurt = false;
                        _dazed = _shown = 0f;
                        _lags = true;
                        SyncRecorder.StunSlowed(Guest, true);
                    }
                    _wasHurt |= stunned;
                    if (stunned)
                    {
                        wizard.anim.speed = LagSpeed;
                        var picture = wizard.anim.GetCurrentAnimatorStateInfo(0);
                        if (IsHurtPicture(picture)) _shown = Mathf.Max(_shown, picture.normalizedTime);
                    }
                    if (stunned && PlayerStateSync.HostFree[Guest]) _dazed += Time.unscaledDeltaTime;
                    Answer(order, "lagging");
                    break;
                case "lag-over":
                    if (_lags)
                    {
                        wizard.anim.speed = 1f;
                        SyncRecorder.StunSlowed(Guest, false);
                    }
                    _lags = false;
                    Answer(order, _wasHurt ? string.Format(CultureInfo.InvariantCulture, "{0:F2} {1:F2}", _dazed, _shown) : "no stun");
                    break;
                case "walk-over":
                    _walks = false;
                    Answer(order, $"{_early} {_steps}");
                    break;
                case "cast":
                    if (!isNew) break;
                    _balls = 0;
                    _longestRest = 0f;
                    _brokeBefore = PropSync.StatOwn;
                    if (!Test.IsHostRole && !_countsBursts)
                    {
                        _countsBursts = true; // not sooner: the game's types are ready now
                        F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Fireball), nameof(global::Fireball.PlayImpact)),
                            prefix: new HarmonyMethod(typeof(StunEdgeProof), nameof(CountBurst)));
                    }
                    _bursts = _burstsBefore = 0;
                    _ballsBackBefore = LateShots.TakenBack[Guest];
                    _swing = mine;
                    _button = Fireball;
                    break;
                case "dash":
                    if (!isNew) break;
                    _madeBefore = RefusedThings.Made[Guest];
                    _takenBefore = RefusedThings.TakenBack[Guest];
                    _swing = mine;
                    _button = Dash;
                    break;
                case "dash-over":
                    if (isNew) Answer(order, $"{RefusedThings.Made[Guest] - _madeBefore} made, {RefusedThings.TakenBack[Guest] - _takenBefore} taken back");
                    break;
                case "cast-over":
                    if (!isNew) break;
                    string rest = PlayerStateSync.ColdRest(wizard, Fireball) > 0f ? "still waits" : "ready again";
                    string tested = _longestRest >= LeastCooldownSec ? "" : $", but its cooldown was only {_longestRest.ToString("F2", CultureInfo.InvariantCulture)} s";
                    // Whatever the blast of a refused cast's ball would reach.
                    string broke = PropSync.StatOwn > _brokeBefore ? ", but the ball broke something" : "";
                    // In the hand or in flight: it never was, so it goes without its blast.
                    // One that burst before the word is no fault, if the word came. A refusal that nobody ever dealt with is one.
                    bool wordCame = LateShots.TakenBack[Guest] > _ballsBackBefore;
                    string burst = _bursts > 0 || _burstsBefore > 0 && !wordCame ? ", but the ball burst" : _burstsBefore > 0 ? ", but the ball " + MetFirst : "";
                    SyncRecorder.StepOver(BurstsFirst);
                    Answer(order, $"{_balls}, {rest}{tested}{broke}{burst}");
                    break;
            }
        }

        private static bool IsHurtPicture(AnimatorStateInfo picture) =>
            picture.IsName("HurtRight") || picture.IsName("HurtUp") || picture.IsName("HurtDown") || picture.IsName("HurtLeft") || picture.IsName("Hurt");

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.up };
            string button = InputCapture.GameplayActions[_button];
            float now = Time.unscaledTime;
            if (_pairPress > 0 || _pairDown)
            {
                PollPair(state, now);
                return state;
            }
            if (_parryPresses)
            {
                PollParry(state, now);
                return state;
            }
            if (_walks) state.MoveVector = _wentLeft ? Vector2.left : Vector2.right;
            if (_down)
            {
                _down = now < _releaseAt;
                (_down ? state.HeldButtons : state.ReleasedButtons).Add(button);
            }
            else if (_swing && Own != null && (_swingStunned ? Own.fsm.currentStateName == "Hurt" : IsFree(Own)))
            {
                _swing = false;
                _down = true;
                _releaseAt = now + _tapSec;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
            }
            return state;
        }

        protected override void Judge(bool isHost)
        {
            if (!isHost || !IsWanted(First.Split(' '))) return; // the host asks the guests
            void Say(string name, bool right, string detail)
            {
                if (right) Test.Pass(name, detail);
                else Test.Fail(name, detail);
            }
            Say("every-swing-on-the-host", _guestSwings == Stuns && _stunSwings == Stuns, $"{Stuns} stuns, {_guestSwings} swings on the guest's screen, {_stunSwings} on the host's");
            // If no press had to wait, nothing was tested.
            Say("met-the-stun", _waits >= Stuns / 2, $"{_waits} presses came before the stun was over on the host, expected {Stuns / 2}");
            string[] walk = _walk.Split(' ');
            // If the copy's stun was never over too soon, nothing was tested.
            Say("waits-to-walk", walk.Length == 2 && walk[0] != "0" && walk[1] == "0", walk.Length == 2
                ? $"on the other guest's screen the stun was kept for {walk[0]} frames in all, and the wizard was free too soon in {walk[1]}" : "the other guest did not answer");
            // "how long after the host's, how much of its picture", or "no stun"
            string[] own = _ownLag.Split(' '), friend = _friendLag.Split(' ');
            bool Is(string[] says, int part, float least, float most) => says.Length == 2
                && float.TryParse(says[part], NumberStyles.Float, CultureInfo.InvariantCulture, out float number) && number >= least && number <= most;
            string Told(string[] says, int part) => says.Length == 2 && says[0] != "no" ? says[part] : "no stun";
            Say("ends-with-the-host", Is(own, 0, 0f, LagLimitSec) && Is(friend, 0, 0f, LagLimitSec),
                $"stunned after the host's wizard was free (s): {Told(own, 0)} on its player's screen, {Told(friend, 0)} on the other guest's");
            Say("stun-was-cut-short", Is(own, 1, 0.01f, MostShown) && Is(friend, 1, 0.01f, MostShown),
                $"of the picture of that stun was shown: {Told(own, 1)} on its player's screen, {Told(friend, 1)} on the other guest's, at most {MostShown.ToString("F2", CultureInfo.InvariantCulture)} if the mod ended it");
            const string NoSwing = "0 swings, 1 late blow";
            Say("press-before-the-blow-own", _ownLate == NoSwing, $"the host's wizard on the first guest's screen: {_ownLate}");
            Say("press-before-the-blow-friend", _friendLate == NoSwing, $"on the other guest's: {_friendLate}");
            Say("refused-cast-waits-not", _blowFrames < 0 && _ballsOnHost == 0, $"casts of that press on the host, and waits for it: {_ballsOnHost}");
            Say("refused-cast-own", _own == Refunded, $"on its player's screen: {_own}");
            Say("refused-cast-friend", _friend == Refunded, $"on the other guest's: {_friend}");
            // A copy need not have cast at all: what it made must be gone again.
            bool Gone(string says, bool hasCast) => System.Text.RegularExpressions.Regex.Match(says, "^(\\d+) made, \\1 taken back$") is var all && all.Success
                && (!hasCast || all.Groups[1].Value != "0");
            Say("made-dash", _ownMade == "1 made, 0 taken back", $"a dash that the host made, on its player's screen: {_ownMade}");
            Say("refused-dash-own", Gone(_ownDash, true), $"on its player's screen: {_ownDash}");
            Say("refused-dash-friend", Gone(_friendDash, false), $"on the other guest's: {_friendDash}");
        }
    }
}
#endif
