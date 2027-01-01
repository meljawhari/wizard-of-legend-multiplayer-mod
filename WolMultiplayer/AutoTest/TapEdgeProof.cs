#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // tap-edge          in the hub
    // tap-edge-versus   in the arena
    // The game keeps no press for after a cast. The guest's own wizard ends its fireball a moment sooner than the host's and
    // swings with a tap that is over before the host's is through. The button must stay down on the host until its wizard is
    // ready for the swing. Without that the guest sees a swing that never happened.
    //
    // Without the fix: in Network/PressTurn.cs, Comes, let the answer count for nothing:
    //     && presses.WaitsForCast(wizard.IsStillToCast(tapped, presses.NextEndsCasts), gameMs)) return false;   ->   ... gameMs) && false) return false;
    // Expected then: met-the-cast passes, every-swing-on-the-host fails with fewer on the host.
    //
    // Then the other way round: the host's wizard is through with the fireball sooner than the guest's own, which taps a button in its last moment.
    //   busy   the host's could cut the fireball short already, the guest's cannot: nothing comes of the tap (no-swing-of-a-button-let-go,
    //          met-the-end-of-the-cast). Without the fix: in HeldCasts.cs let Waits begin with "return false;". Expected then: both fail.
    //   free   the host's stands already and casts another arcana with the tap: then so does the guest's own (every-late-tap-on-both).
    //          Without the fix: in OwnActionPrediction.cs let MetAnotherCast return false. Expected then: it fails with none on the guest's screen.
    //   swing  as busy, but out of a swing into the next one, which is of the same arcana (no-second-swing-of-a-button-let-go).
    //          Without the fix: in HeldCasts.cs let MayFollow return false. Expected then: it fails, with more swings on the host's screen.
    //   stands as swing, but the host's wizard stands already (no-swing-of-a-copy-that-stood).
    //          Without the fix: in HeldCasts.cs let IsBasic return false. Expected then: it fails, with more swings on the host's screen.
    //   combo  the other way: the tapping wizard ends the last swing of its combo sooner and swings from standing, while its copy is still in that swing
    //          (no-swing-lost-after-a-combo). Without the fix: in HeldCasts.cs let MakeUpAfterCast begin with "return;". Expected then: it fails, with fewer swings of the copy.
    //   stands-host, combo-host   the same with the host tapping, so for its copy on the guest's screen.
    //   cut    an arcana was cast and its button stays down; the tapping wizard's own fireball is cut short by it once more, and then it goes up. The copy's fireball can be cut short LaterSec later, when
    //          that word is here: it ends then too and does not go on to its end, 0.3 s later (no-whole-tail-of-a-cut-cast). Without the fix: in HeldCasts.cs let StaysDown begin with
    //          "return false;". Expected then: it fails, and met-a-button-that-is-up passes. cut-host: the same with the host tapping.
    //   heal   with the relic that heals for a full meter the guest taps its signature's button in the middle of a cast (every-heal-on-both).
    //          Without the fix: in MeterHeal.cs let Asks return false. Expected then: it fails with fewer heals on the host's screen.
    //   ice    the host lets ice of a moment meet the guest's wizard, which presses in the very frame in which the ice begins on its own screen; the host's is out of it
    //          by then and casts (every-press-at-the-ice-on-both). Without the fix: in OwnActionPrediction.BeforeButtons ask IsStunned instead of MeetsStun. Expected then: it
    //          fails with none on the guest's screen.
    //   root   the guest's own wizard is still rooted, the host's is not, and the guest taps its dash (every-dash-out-of-a-root-on-both, met-the-root).
    //          Without the fix: in Network/OwnPresses.cs let MetRefusal return false. Expected then: the first fails with 0 dashes on the guest's screen, met-the-root passes.
    //          Between the tap and that dash the wizard stays where it is (no-way-before-a-dash-that-waits). Without the fix: in OwnActionPrediction.cs let WaitsForItsCast begin with
    //          "return false;". Expected then: it fails with 0.2 to 2 units, for it is led after the host's dash and then dashes the whole way as well.
    //   refused  the same with an arcana that has a condition of its own: Vortex Orbitals, of which the last ones are still about on the guest's own screen
    //          (every-refused-arcana-on-both, met-the-refusal). Without the fix: as root.
    // busy, swing: in a long picture a tap can come to its wizard only after the end of the cast. Then it swings, and rightly so, on both screens (2026-12-30_08-16-07: 83 ms and
    //          39 ms, 7 swings instead of 6). Such a lap is seen by the wizard's own state as it meets the button (MeetsTheTap), and it is played again, MostMissed times at the most.
    // Last: the host's game stands still for StallMs while an arcana of the guest cools down (cooldown-after-a-standstill). The recordings end before that.
    //          Without the fix: in LostTimeSync.cs let Tick begin with "return;". Expected then: it fails, 0.6 s apart.
    // And it stands still for LongStallMs while the guest casts a Fireball: longer than PressQueue keeps a press, so the host's wizard never casts it, and its player must hear that
    //          (tap-in-a-standstill). Without the fix: in RefusedPresses.cs leave out the line with SaysAgain. Expected then: it fails with "not told".
    // tap-edge-3p, tap-edge-versus-3p: only "free", and the copy of the tapping guest on the third player's screen, still in its fireball, casts as well (every-late-tap-at-a-friend).
    //          Not known to fail without the fix (PlayerStateSync.CanBegin and DoesNothing): the unit test OrdersTests.ALateTap does, where the friend loses the messages of that moment.
    [Scenario("tap-edge")]
    [Scenario("tap-edge-versus")]
    [Scenario("tap-edge-3p")]
    [Scenario("tap-edge-versus-3p")]
    internal sealed class TapEdgeProof : SweepSession, IAutoTestScenario
    {
        private const int First = 3, Second = 0; // of the default loadout: ShootFireball, and a basic arcana without a cooldown
        private const float EarlySec = 0.1f;     // below PressQueue.TapMs
        private const float TapSec = 0.04f;
        // The host's copy waits so long at the most for the word that a button is up, less a frame here and the way there. In a long frame of the guest the button stays down: 122 ms
        // of a tap in versus 2026-12-30_09-28-17 (60.7 s), the host's could not know and swung, and the guest's swung with it. One swing on both is right then.
        private const float LongestTapSec = HeldCast.MostSec - 0.02f;
        private const float StoodSec = 0.25f;    // no word of a guest for so long: its game stands still. It says something sixty times a second
        private const float LimitSec = 60f, SettleSec = 1f; // six fireballs take 30 s
        private const int Casts = 6, MostMissed = 6;
        private const int Other = 2;             // an arcana with a cooldown, for free
        private const float EndSec = 0.08f, SoonerSec = 0.12f; // how long before its end the guest taps, and how much sooner the host's is through
        private const float FireballRestSec = 0.25f; // busy, free: after the cooldown, so that the host's is over too
        private const float CatchUpSec = 0.6f;   // combo: a swing lasts 0.45 s
        private const float IntoCastSec = 0.1f;  // heal: the cast is under way on both screens
        private const string Busy = "busy", Free = "free", Swing = "swing", Stands = "stands", Combo = "combo", ByHostToo = "-host", Heal = "heal", Ice = "ice", Rooted = "root", Refused = "refused", Cool = "cool", Rest = "rest";
        private const float IceSec = 0.01f, IceEverySec = 1f; // ice: over before the guest's press is here. One picture: with 0.02 s it
                                                                 // lasted two, and the press met the host's ice too (0 of 6 casts, 2026-12-30_08-47-20)
        private const int Dash = 1;
        private const float RootSec = 0.4f, DashedSec = 0.8f; // root: how long, and what is left after it for the dash and its slide
        private const string RootName = "TapEdgeRoot";
        private const string Orbitals = "UseVortexOrbital";
        private const int FewCasts = 3;                 // refused: they circle for 3 s, and the cooldown begins after that
        private static readonly AccessTools.FieldRef<Player.UseVortexOrbital, bool> OrbitalsGone = AccessTools.FieldRefAccess<Player.UseVortexOrbital, bool>("skillReady");
        private const int StallMs = 900;         // the engine counts 333 of it
        private const int LongStallMs = 2600;    // more than NetManager.OldMs
        private const float IntoStallSec = 0.4f;
        private const string Still = "still", Told = "told ";
        private float _tapsAt = float.PositiveInfinity; // guest
        private ushort _pressWas;                       // guest: its last Fireball before
        private int _hostsFireballs;                    // host: those of the guest's wizard in the standstill and after it
        private bool _wasTold;
        private const float LongerSec = 6f, SameRestSec = 0.2f;
        private const string Cut = "cut";
        private const float LaterSec = 0.07f;       // cut: three frames late at 60 pictures a second, and a little
        private const float CutUpSec = 0.01f;       // cut: so long after the own swing began
        private const float TailSec = 0.1f;         // cut: the copy goes on for less than this from where it can be cut short
        private int _tailsCut, _tailsWhole, _upThere; // cut, copy: its fireballs that ended soon after that, those that went on; those whose button was up by then
        private const float ReadyThereSec = 0.5f;   // cut: the copy's cooldown ends a little later than the own one
        private const float LongestCastSec = 2f;    // cut: the fireball is over by then, and nothing cut it short
        private int _hold;                          // cut: 0 rests, 1 pressed, 2 cast and still down, 3 and 4 the fireball, 5 cut short
        private float _cutAt;                       // when it could be cut short; 0 = not yet in this fireball

        private static int _waits;
        private static ushort _lastWait; // the release that waited last
        private readonly int[] _begun = new int[2]; // host: swings by the guest's wizard here, by it on the guest's screen
        private Player? _watched;
        private int _here;
        private bool _go, _swing;
        private int _down = -1;
        private float _releaseAt;
        private string _mode = "";
        private bool _lengthened, _pressed;
        private int _again, _againLeftOut;          // host: swings by a press that was swung already, since the last word of the guest; those of them while its game stood still
        private ushort _word;                       // host: number of the guest's newest input, and since when
        private float _wordAt;
        private int _castsBefore;                   // cool: of Other on this screen, as the stage began
        private int _taps, _others;                 // the guest's taps of this stage; casts of Other by its wizard on this screen
        private bool _tapped;                       // in this fireball
        private float _downAt;
        private bool _open, _missedTap;             // busy, swing: this lap is not counted yet; its tap met the wizard free, or was no tap for a long frame
        private int _missed, _rightSwings;          // such laps in this stage, and the swings that came of them
        private float _threshold = -1f;             // host: what the fireball had, while it is changed
        private readonly int[] _alone = new int[2], _late = new int[2]; // busy: swings, free: casts of Other; host, guest
        private int _dashes, _metRoot;              // root: dashes of the guest's wizard on this screen; root, refused: taps for which its own one was not ready
        private float _rootedUntil;                 // or refused
        private Vector2 _tappedAt;                  // root: where the own wizard was at the tap, and how far from there its dash began (the farthest, in hundredths of a unit)
        private int _ledBefore, _inHostsIce;        // ice, host: presses that met its wizard in the ice
        private const int MostLed = 15;
        private string? _before;                    // refused: what the wizard had in that place
        private int _kept, _keptSwings;
        private int _keptBefore, _madeUpBefore;     // on this screen, as the stage began
        private float _restUntil;
        private bool _ended;                        // combo: the last swing was cut short, the next one is to come
        private Player? _watchedHost;

        private bool HostTaps => _mode.EndsWith(ByHostToo, StringComparison.Ordinal);
        private string Kind => HostTaps ? _mode.Substring(0, _mode.Length - ByHostToo.Length) : _mode;
        private int Tapper => HostTaps ? 0 : Guest;
        private int Watching => HostTaps ? Guest : 0; // the screen with the copy
        private readonly int[] _swings = new int[2], _healed = new int[3]; // host, guest, and the guest's taps
        private static int _heals;                  // on this screen, in this stage
        private float _castAt;
        private float _restHere = -1f, _restThere = -1f; // of the cooldown

        public TapEdgeProof(IScenarioHost test) : base(test, test.ScenarioName.Contains("-versus"))
        {
            _withFriend = test.ScenarioName.EndsWith("-3p", StringComparison.Ordinal);
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(SoundManager), "PlayAudio"), prefix: new HarmonyMethod(typeof(TapEdgeProof), nameof(CountHeals)));
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PressQueue), nameof(PressQueue.WaitsForCast)),
                    postfix: new HarmonyMethod(typeof(TapEdgeProof), nameof(CountWaits)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "Update"), prefix: new HarmonyMethod(typeof(TapEdgeProof), nameof(MeetsTheTap)) { priority = Priority.First });
            _this = this;
            InputCapture.SetScriptedProvider(Poll);
        }

        private static TapEdgeProof? _this;

        // As its wizard reads the button. Not by whether it swings: that is what is tested.
        private static void MeetsTheTap(Player __instance)
        {
            var test = _this;
            if (test == null || !test._tapped || !test._open || __instance != Own || __instance.fsm == null || !(__instance.assignedSkills[test.CutOut] is Player.SkillState first)
                || !ReferenceEquals(__instance.fsm.currentState, first)) return;
            string button = InputCapture.GameplayActions[Second];
            if ((InputCapture.ScriptedButtonDown(button) || InputCapture.ScriptedHeld(button)) && UntilFree(__instance, first) <= 0f) test._missedTap = true;
        }

        private void NoteWay(Player wizard)
        {
            if (_tapped && InputCapture.LocalSlot == Guest)
                _ledBefore = Mathf.Max(_ledBefore, Mathf.RoundToInt(100f * Vector2.Distance(wizard.transform.position, _tappedAt)));
        }

        // The lap is over: a tap that missed its moment does not count.
        private void CountLap()
        {
            if (!_open) return;
            _open = false;
            if (_missedTap && _missed < MostMissed) _missed++;
            else _taps++;
        }

        private const int Friend = 2;
        private readonly bool _withFriend;

        protected override string? CannotRun => !_withFriend ? base.CannotRun : Guests == 2 ? null : "this test is written for two guests";

        // The host casts with the guest's late tap, for its wizard stands already. The other two screens are in the tail of the fireball.
        private IEnumerator WithFriend()
        {
            Order(Free);
            yield return Within(LimitSec, () => _mode == Free && GuestCount(0) >= Casts);
            yield return Wait(SettleSec);
            Order(Free, "end");
            yield return Within(10f, () => GuestSays().EndsWith("end", StringComparison.Ordinal) && GuestSays(Friend).EndsWith("end", StringComparison.Ordinal));
            int host = _others, guest = GuestCount(2), friend = GuestCount(2, Friend);
            Decide("every-late-tap-on-both", host >= Casts / 2 && host == guest, $"{guest} casts on the guest's screen, {host} on the host's, of {Casts} taps");
            Decide("every-late-tap-at-a-friend", host >= Casts / 2 && host == friend, $"{friend} casts on the friend's screen, {host} on the host's, of {Casts} taps");
            _mode = "";
        }

        private static void CountHeals(string __0)
        {
            // The relic itself sounds so too, as it is picked up.
            if (__0 == "Powerup" && Wizard(Guest) is Player healer && healer != null && MeterHeal.Asks(healer)) _heals++;
        }

        private static void CountWaits(PressQueue __instance, bool __result)
        {
            if (!__result || __instance.NextSeq == _lastWait) return;
            _lastWait = __instance.NextSeq;
            _waits++;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            if (Versus)
            {
                yield return Load(Arena.Scene);
                yield return Until("bell", 60f, () => Arena.RoundFresh(Party()));
            }
            if (_withFriend)
            {
                yield return WithFriend();
                yield break;
            }
            Order("go");
            yield return Within(LimitSec, () => GuestCasts() >= Casts);
            yield return Wait(SettleSec);
            _begun[0] = _here;
            _begun[1] = GuestCasts();
            string counts = $"{_begun[1]} swings on the guest's screen, {_begun[0]} on the host's";
            if (_begun[1] >= Casts && _begun[0] == _begun[1]) Test.Pass("every-swing-on-the-host", counts);
            else Test.Fail("every-swing-on-the-host", counts);
            // If no release had to wait, nothing was tested.
            if (_waits >= Casts / 2) Test.Pass("met-the-cast", $"{_waits} taps ended during the cast before on the host");
            else Test.Fail("met-the-cast", $"{_waits} taps ended during the cast before on the host, expected {Casts / 2}");
            foreach (string mode in new[] { Busy, Free, Swing, Stands, Combo, Stands + ByHostToo, Combo + ByHostToo, Cut, Cut + ByHostToo, Ice, Rooted, Refused, Heal })
            {
                yield return Wait(SettleSec);
                int kept = HeldCasts.Kept;
                if (mode == Heal) FoundRelic.Give(Guest, OverdriveToHealth.staticID);
                Order(mode); // the counts begin anew with it
                yield return Within(LimitSec, () => _mode == mode && (HostTaps ? _taps : GuestCount(0)) >= (mode == Refused ? FewCasts : Casts));
                yield return Wait(SettleSec);
                Order(mode, "end");
                yield return Within(10f, () => GuestSays().EndsWith("end", StringComparison.Ordinal));
                if (mode == Busy)
                {
                    _alone[0] = _here;
                    _alone[1] = GuestCount(1);
                    _kept = HeldCasts.Kept - kept;
                    int right = GuestCount(9);
                    Decide("no-swing-of-a-button-let-go", _kept > 0 && _alone[0] == right && _alone[1] == right, $"{_kept} taps waited; {_alone[1]} swings on the guest's screen, {_alone[0]} on the host's, expected {right}{Missed()}");
                    Decide("met-the-end-of-the-cast", _kept >= Casts / 2, $"{_kept} of {Casts} taps waited on the host for the guest's word");
                }
                else if (mode == Swing)
                {
                    _swings[0] = _here;
                    _swings[1] = GuestCount(1);
                    int expected = Casts + GuestCount(8) + GuestCount(9);
                    _keptSwings = HeldCasts.Kept - kept;
                    Decide("no-second-swing-of-a-button-let-go", _keptSwings >= Casts / 2 && _swings[0] == expected && _swings[1] == expected,
                        $"{_keptSwings} taps waited; {_swings[1]} swings on the guest's screen, {_swings[0]} on the host's, expected {expected}{Missed()}");
                }
                else if (Kind == Stands || Kind == Combo)
                {
                    int came = Kind == Stands ? HeldCasts.Kept - _keptBefore : HeldCasts.MadeUp - _madeUpBefore;
                    int[] all = HostTaps ? new[] { _taps, _here, GuestCount(1), GuestCount(Kind == Stands ? 4 : 5) } : new[] { GuestCount(0), GuestCount(1), _here, came };
                    string who = HostTaps ? ByHostToo : "";
                    if (Kind == Stands)
                        Decide("no-swing-of-a-copy-that-stood" + who, all[3] >= Casts / 2 && all[1] >= Casts && all[1] == all[2],
                            $"{all[3]} of {all[0]} taps waited; {all[1]} swings on the player's own screen, {all[2]} of the copy");
                    else
                        Decide("no-swing-lost-after-a-combo" + who, all[3] >= Casts / 2 && all[1] >= Casts && all[1] == all[2],
                            $"{all[3]} of {all[0]} taps came again; {all[1]} swings on the player's own screen, {all[2]} of the copy");
                }
                else if (Kind == Cut)
                {
                    int[] seen = HostTaps ? new[] { GuestCount(11), GuestCount(12), GuestCount(13) } : new[] { _tailsCut, _tailsWhole, _upThere };
                    string who = HostTaps ? ByHostToo : "", all = $"{seen[0]} fireballs of the copy ended with the player's, {seen[1]} went on to their end, for {seen[2]} the button was up by then";
                    Decide("no-whole-tail-of-a-cut-cast" + who, seen[0] >= Casts && seen[1] == 0, all);
                    Decide("met-a-button-that-is-up" + who, seen[2] >= Casts / 2, all);
                }
                else if (mode == Ice)
                {
                    int here = _others, there = GuestCount(2);
                    Decide("every-press-at-the-ice-on-both", here >= Casts / 2 && here == there,
                        $"{there} casts on the guest's screen, {here} on the host's, of {Casts} presses, {_inHostsIce} of them while the host's was in the ice too");
                }
                else if (mode == Rooted)
                {
                    int here = _dashes, there = GuestCount(6), met = GuestCount(7);
                    Decide("every-dash-out-of-a-root-on-both", here >= Casts / 2 && there == here, $"{there} dashes on the guest's screen, {here} on the host's, of {GuestCount(0)} taps");
                    Decide("no-way-before-a-dash-that-waits", met >= Casts / 2 && there >= Casts / 2 && GuestCount(10) <= MostLed,
                        $"between tap and dash the guest's own wizard went up to {GuestCount(10) / 100f:F2} units, expected {MostLed / 100f:F2} at the most; {there} dashes");
                    Decide("met-the-root", met >= Casts / 2 && here >= Casts / 2, $"{met} of {GuestCount(0)} taps met the guest's own wizard rooted, and the host's dashed {here} times");
                }
                else if (mode == Refused)
                {
                    int here = _others, there = GuestCount(2), met = GuestCount(7);
                    Decide("every-refused-arcana-on-both", here >= FewCasts - 1 && there == here, $"{there} casts on the guest's screen, {here} on the host's, of {GuestCount(0)} taps");
                    Decide("met-the-refusal", met >= FewCasts - 1 && here >= FewCasts - 1, $"for {met} of {GuestCount(0)} taps the guest's own wizard was not ready, and the host's cast {here} times");
                }
                else if (mode == Heal)
                {
                    _healed[0] = _heals;
                    _healed[1] = GuestCount(3);
                    _healed[2] = GuestCount(0);
                    Decide("every-heal-on-both", _healed[2] >= Casts / 2 && _healed[0] == _healed[2] && _healed[1] == _healed[2],
                        $"{_healed[2]} taps, {_healed[1]} heals on the guest's screen, {_healed[0]} on the host's");
                }
                else
                {
                    _late[0] = _others;
                    _late[1] = GuestCount(2);
                    Decide("every-late-tap-on-both", _late[0] >= Casts / 2 && _late[0] == _late[1], $"{_late[1]} casts on the guest's screen, {_late[0]} on the host's, of {Casts} taps");
                }
            }
            _mode = "";
            Order(Cool);
            yield return Within(LimitSec, () => GuestSays() == Cool && Rests() > LongerSec - 1f);
            yield return Wait(SettleSec);
            LaneLink.Nap(StallMs);
            yield return Wait(SettleSec);
            Order(Rest);
            float asked = Time.time;
            yield return Within(10f, () => GuestSays().StartsWith(Rest, StringComparison.Ordinal));
            _restHere = Rests() + (Time.time - asked) / 2f; // the guest looked about half way
            if (!GuestSays().StartsWith(Rest, StringComparison.Ordinal)
                || !float.TryParse(GuestSays().Substring(Rest.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out _restThere)) _restThere = -1f;
            Decide("cooldown-after-a-standstill", _restHere > 1f && _restThere > 1f && Mathf.Abs(_restHere - _restThere) <= SameRestSec,
                $"{_restHere:F2} s left on the host, {_restThere:F2} s on the guest's screen");

            yield return Within(8f, () => IsFree(Wizard(Guest)!) && Wizard(Guest)!.assignedSkills[First].cooldownRef.Ready);
            Order(Still);
            yield return Within(5f, () => GuestSays() == Still);
            _hostsFireballs = 0;
            LaneLink.Nap(LongStallMs);
            yield return Wait(2f * SettleSec);
            Order(Told);
            yield return Within(5f, () => GuestSays().StartsWith(Told, StringComparison.Ordinal));
            Decide("tap-in-a-standstill", GuestSays() == Told + "cast, told" && _hostsFireballs == 0,
                $"the guest says: {GuestSays()}; {_hostsFireballs} Fireballs of its wizard on the host's screen, expected 0");
        }

        private static float Rests() => Wizard(Guest) is Player wizard && wizard != null && wizard.assignedSkills[Other]?.cooldownRef is Cooldown cooldown
            ? ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID) : 0f;

        private static readonly AccessTools.FieldRef<Dictionary<int, ChaosTimeValues>> Clocks =
            AccessTools.StaticFieldRefAccess<Dictionary<int, ChaosTimeValues>>(AccessTools.Field(typeof(ChaosStopwatch), "entries"));

        // Host. The guest's game stood still with the button down, as the computer had no time for it. The host's copy goes on as if the button were held, which is right, and swings
        // once more: nobody can know better (tap-edge-versus 2026-12-31_18-32-39, 105.2 s: 553 ms). Such a swing is not what is tested.
        private void LeaveOutSwingsWhileItStood(float now)
        {
            ushort word = NetManager.RemoteInputs[Guest].Seq;
            if (word == _word) return;
            if (now - _wordAt >= StoodSec && !HostTaps)
            {
                _here -= _again;
                _againLeftOut += _again;
            }
            _word = word;
            _wordAt = now;
            _again = 0;
        }

        // Every screen: the arcana that has just been cast cools down for longer than any does.
        private bool CoolsLonger(Player wizard)
        {
            if (_lengthened) return true;
            // Not before the cast. It has charges, and with one just back the clock runs for the next: made longer then, the word of the host's charge set it anew on the guest's screen
            // (tap-edge 2026-12-31_15-56-48, 4.11 s and 0.28 s; the order had come 8 ms after the host's charge).
            if (_others == _castsBefore) return false;
            float rest = Rests();
            // While the wizard casts the clock is paused, and what is added to it then is lost as the cast ends (both runs of 2026-12-28_15-5x hung here).
            if (rest <= 0f || !IsFree(wizard)) return false;
            // As one that began so long. A clock with more left than its whole time there is not in the game: LostTimeSync takes the difference for how long it has run, and set
            // it back by nothing after the standstill (tap-edge 2026-12-31_18-28-32, 3.66 s and 3.07 s).
            int clock = wizard.assignedSkills[Other].cooldownRef.remainingTimeStopwatchID;
            Clocks()[clock].timeVal += LongerSec - rest;
            ChaosStopwatch.ReduceTimeRemaining(clock, rest - LongerSec);
            return _lengthened = true;
        }

        private string Missed() => (_againLeftOut == 0 ? "" : $"; {_againLeftOut} more of the host's while the guest's game stood still with the button down") + MissedLaps();

        private string MissedLaps() => GuestCount(8) == 0 ? "" : $"; {GuestCount(8)} more laps, whose tap came after the end of the guest's own cast or lasted too long, {GuestCount(9)} swings of them";

        // taps, swings and casts of Other in this stage
        private int GuestCount(int i, int guest = Guest)
        {
            string[] says = GuestSays(guest).Split(' ');
            return says.Length > i && int.TryParse(says[i], out int count) ? count : 0;
        }

        public new void Tick(float now)
        {
            base.Tick(now);
            if (Test.IsHostRole) LeaveOutSwingsWhileItStood(now);
            if (InputCapture.LocalSlot == Watching && (Kind == Busy || Kind == Free || Kind == Swing || Kind == Stands)) EndSooner(Wizard(Tapper));
            if (InputCapture.LocalSlot == Watching && Kind == Cut) EndLater(Wizard(Tapper));
            if (_mode == Still && !Test.IsHostRole)
            {
                var cast = AttackDice.LastCast(Guest, First);
                _wasTold |= cast.Press != _pressWas && PlayerStateSync.StunsOf(Guest).Refuses(cast.Press, First);
            }
            if (Test.IsHostRole && _mode == Ice)
            {
                LetFreeze(now);
                if (Wizard(Guest) is Player cold && cold != null && cold.fsm?.currentStateName == "Frozen"
                    && NetManager.RemoteInputs[Guest].PressedButtons.Contains(InputCapture.GameplayActions[Other])) _inHostsIce++;
            }
            if (Test.IsHostRole && _mode == Heal && Wizard(Guest) is Player healer && healer != null && IsFree(healer) && !healer.overdriveReady) healer.OverdriveProgress = 100f;
        }

        // Host. A moment of ice for the guest's wizard whenever it stands and could cast.
        private void LetFreeze(float now)
        {
            if (!(Wizard(Guest) is Player wizard) || wizard == null || !(Wizard(0) is Player attacker) || attacker == null || now < _restUntil) return;
            if (!IsFree(wizard) || wizard.assignedSkills[Other] == null || !wizard.assignedSkills[Other].cooldownRef.Ready) return;
            _restUntil = now + IceEverySec;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = attacker, skillCategory = attacker.skillCategory, skillID = "Test", damage = 1, attackerPosition = attacker.transform.position,
                elementType = ElementType.Water, freezeChance = 1e6f, freezeDuration = IceSec
            }, attacker, true);
        }

        // Where the copy is: it is through with its fireball SoonerSec before the end.
        private void EndSooner(Player? wizard)
        {
            if (wizard == null || wizard.fsm == null || !(wizard.assignedSkills[CutOut] is Player.SkillState first)) return;
            bool casts = ReferenceEquals(wizard.fsm.currentState, first);
            if (!casts && _threshold >= 0f)
            {
                first.cancelThreshold = _threshold;
                _threshold = -1f;
            }
            if (!casts || !HasActed(first) || _threshold >= 0f || UntilFree(wizard, first) > SoonerSec) return;
            if (Kind == Free || Kind == Stands) Ends(wizard);
            else
            {
                _threshold = first.cancelThreshold;
                first.cancelThreshold = wizard.anim.GetCurrentAnimatorStateInfo(0).normalizedTime;
            }
        }

        // The copy, for cut: its fireball can be cut short LaterSec later than its player's.
        private void EndLater(Player? wizard)
        {
            if (wizard == null || wizard.fsm == null || !(wizard.assignedSkills[First] is Player.SkillState first)) return;
            float now = Time.unscaledTime;
            if (ReferenceEquals(wizard.fsm.currentState, first))
            {
                if (!HasActed(first)) return;
                if (_threshold < 0f)
                {
                    var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
                    _threshold = first.cancelThreshold;
                    first.cancelThreshold = Mathf.Min(first.cancelThreshold + LaterSec / shown.length, first.exitThreshold);
                    _cutAt = 0f;
                }
                if (_cutAt == 0f && UntilFree(wizard, first) <= 0f)
                {
                    _cutAt = now;
                    CountUp();
                }
                return;
            }
            if (_threshold < 0f) return;
            first.cancelThreshold = _threshold;
            _threshold = -1f;
            if (_cutAt == 0f) CountUp(); // cut short in the first frame in which it could be
            if (_cutAt == 0f || now - _cutAt < TailSec) _tailsCut++;
            else _tailsWhole++;
        }

        private void CountUp()
        {
            if (!NetManager.RemoteInputs[Tapper].HeldButtons.Contains(InputCapture.GameplayActions[Other])) _upThere++;
        }

        // On this screen alone. The comparison is told, or it takes this for a fault of the mod: every run was red for that (2026-12-29_04-50-50, _11-56-16).
        private static void Ends(Player wizard)
        {
            Diagnostics.SyncRecorder.CastEnded(wizard.playerID);
            wizard.fsm.ChangeState(wizard.fsm.defaultStateName);
        }

        // The cast in whose last moment the guest taps.
        private int CutOut => Kind == Swing || Kind == Stands ? Second : First;

        private static bool HasActed(Player.SkillState cast) => cast is Player.MeleeAttackState swing ? swing.attackExecuted : cast.skillExecuted;

        private int GuestCasts() => int.TryParse(GuestSays(), out int casts) ? casts : 0;

        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (_orbitalsUntil > 0f && now >= _orbitalsUntil)
            {
                _orbitalsUntil = 0f;
                Diagnostics.SyncRecorder.StepOver(RefusedHere);
            }
            var wizard = Wizard(Guest);
            if (wizard == null) return;
            if (_watched != wizard)
            {
                _watched = wizard;
                wizard.skillEnterEventHandlers += skill => { if (_go && !HostTaps && ReferenceEquals(skill, wizard.assignedSkills[Second])) { _here++; if (_open && _tapped && _missedTap) _rightSwings++; if (Test.IsHostRole && AttackDice.LastCast(Guest, Second).Number > 1) _again++; } };
                wizard.skillEnterEventHandlers += skill => { if (ReferenceEquals(skill, wizard.assignedSkills[Other])) _others++; };
                wizard.skillEnterEventHandlers += skill => { if (ReferenceEquals(skill, wizard.assignedSkills[First])) _hostsFireballs++; };
                wizard.skillEnterEventHandlers += skill => { if (_mode == Rooted && skill is Player.BaseDashState) { _dashes++; NoteWay(wizard); } };
            }
            if (Wizard(0) is Player host && host != null && _watchedHost != host)
            {
                _watchedHost = host;
                host.skillEnterEventHandlers += skill => { if (HostTaps && ReferenceEquals(skill, host.assignedSkills[Second])) _here++; };
            }
            if (order[1] == "go")
            {
                _go = true;
                Answer(order, _here.ToString());
                return;
            }
            if (order[1] == Cool)
            {
                if (isNew)
                {
                    _mode = Cool;
                    _castsBefore = _others;
                    Diagnostics.SyncRecorder.EndFile();
                }
                if (CoolsLonger(wizard)) Answer(order, Cool);
                return;
            }
            if (order[1] == Rest)
            {
                if (isNew) Answer(order, Rest + Rests().ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (order[1] == Still)
            {
                if (isNew && InputCapture.LocalSlot == Guest)
                {
                    _mode = Still;
                    _wasTold = false;
                    _pressWas = AttackDice.LastCast(Guest, First).Press;
                    _tapsAt = now + IntoStallSec;
                }
                if (isNew) Answer(order, Still);
                return;
            }
            if (order[1] == Told)
            {
                if (isNew) Answer(order, Told + (AttackDice.LastCast(Guest, First).Press != _pressWas ? "cast, " : "no cast, ") + (_wasTold ? "told" : "not told"));
                return;
            }
            bool ends = order[2] == "end";
            if (isNew && !ends)
            {
                _mode = order[1];
                _taps = _here = _others = _heals = _dashes = _metRoot = _missed = _rightSwings = _ledBefore = _inHostsIce = _again = _againLeftOut = 0;
                _tapped = _ended = _open = _missedTap = false;
                _hold = _tailsCut = _tailsWhole = _upThere = 0;
                if (_rootedUntil > 0f) Refuse(false);
                _rootedUntil = 0f;
                if (_mode == Refused)
                {
                    _before = wizard.assignedSkills[Other]?.skillID;
                    wizard.AssignSkillSlot(Other, Orbitals, false, false);
                }
                else if (_before != null)
                {
                    wizard.AssignSkillSlot(Other, _before, false, false);
                    _orbitalsUntil = now + OrbitalsSec;
                    _before = null;
                }
                _keptBefore = HeldCasts.Kept;
                _madeUpBefore = HeldCasts.MadeUp;
            }
            Answer(order, $"{_taps} {_here} {_others} {_heals} {HeldCasts.Kept - _keptBefore} {HeldCasts.MadeUp - _madeUpBefore} {_dashes} {_metRoot} {_missed} {_rightSwings} {_ledBefore} {_tailsCut} {_tailsWhole} {_upThere}" + (ends ? " end" : ""));
        }

        private InputState Poll()
        {
            var state = new InputState();
            float now = Time.unscaledTime;
            if (_down >= 0)
            {
                bool held = now < _releaseAt;
                if (_open && now - _downAt > LongestTapSec) _missedTap = true;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(InputCapture.GameplayActions[_down]);
                if (!held) _down = -1;
                return state;
            }
            if (InputCapture.LocalSlot != Tapper) return state;
            if (_mode != "") return Tap(state, now);
            if (!_go || _here >= Casts || Wizard(0) == null || Own == null) return state;
            state.AimVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right; // not at the host
            var first = Own.assignedSkills[First];
            if (first == null) return state;
            if (ReferenceEquals(Own.fsm.currentState, first))
            {
                _swing = true;
                if (!first.skillExecuted || UntilFree(Own, first) > EarlySec) return state;
                Ends(Own);
                return state; // the swing in the next frame, from standing
            }
            if (!IsFree(Own)) return state;
            if (_swing) Press(state, Second, now);
            else if (first.cooldownRef.Ready) Press(state, First, now);
            _swing = false;
            return state;
        }

        // busy and free: a fireball, and a tap in its last moment, over before the wizard is through.
        private InputState Tap(InputState state, float now)
        {
            if (Wizard(0) == null || Own == null || Own.fsm == null) return state; // its arcana come with its fsm
            if (_mode == Cool)
            {
                if (_pressed || !IsFree(Own) || Own.assignedSkills[Other] == null || !Own.assignedSkills[Other].cooldownRef.Ready) return state;
                _pressed = true;
                Press(state, Other, now);
                return state;
            }
            if (_mode == Still)
            {
                if (now < _tapsAt || !IsFree(Own)) return state;
                _tapsAt = float.PositiveInfinity;
                Press(state, First, now);
                return state;
            }
            if (_mode == Rooted || _mode == Refused) return TapRefused(state, now);
            if (_taps >= Casts) return state;
            var beside = Wizard(HostTaps ? Guest : 0);
            if (beside == null) return state;
            state.AimVector = Own.transform.position.x < beside.transform.position.x ? Vector2.left : Vector2.right;
            if (Kind == Combo) return TapCombo(state, now);
            if (Kind == Cut) return HoldThrough(state, now);
            if (_mode == Heal) return TapToHeal(state, now);
            if (_mode == Ice)
            {
                // This is asked at the end of a frame: the wizard meets the press in the next one, in which its ice begins.
                if (!IsFree(Own) || Own.fsm.queuedState != "Frozen" || Own.assignedSkills[Other]?.cooldownRef.Ready != true) return state;
                _taps++;
                Press(state, Other, now);
                return state;
            }
            var first = Own.assignedSkills[CutOut];
            var other = Own.assignedSkills[Other];
            if (first == null || other == null) return state;
            if (ReferenceEquals(Own.fsm.currentState, first))
            {
                if (_tapped || !HasActed(first) || UntilFree(Own, first) > EndSec) return state;
                _tapped = true;
                if (_mode == Busy || _mode == Swing) _open = true;
                else _taps++;
                Press(state, _mode == Free ? Other : Second, now);
                return state;
            }
            if (IsFree(Own)) CountLap();
            if (_taps >= Casts) return state;
            if (!IsFree(Own) || !first.cooldownRef.Ready || _mode == Free && !other.cooldownRef.Ready)
            {
                _restUntil = now + FireballRestSec;
                return state;
            }
            // Cast at the very moment its cooldown is over, each fireball begins later on the host than here, for its cooldown there began later too. That added up to 70 ms and
            // more, the tap met the host's still in its fireball, and "free" tried what "busy" does (2026-12-29_16-20-37: 5 of 6 taps).
            if (CutOut == First && now < _restUntil) return state;
            _tapped = _missedTap = false;
            Press(state, CutOut, now);
            return state;
        }

        // cut: an arcana whose button stays down, a fireball meanwhile, and the arcana again out of that, for its cooldown is over. Its button goes up as soon as that has begun.
        // A press during the fireball proves nothing: the copy lets it wait for its cast anyway (2026-12-31_18-15-51: the same without the fix).
        private InputState HoldThrough(InputState state, float now)
        {
            var held = Own!.assignedSkills[Other];
            var first = Own.assignedSkills[First];
            if (held == null || first == null) return state;
            string button = InputCapture.GameplayActions[Other], fireball = InputCapture.GameplayActions[First];
            bool casts = ReferenceEquals(Own.fsm.currentState, held), burns = ReferenceEquals(Own.fsm.currentState, first);
            if (_hold == 0)
            {
                if (now < _restUntil || !IsFree(Own) || !held.cooldownRef.Ready || !first.cooldownRef.Ready) return state;
                state.PressedButtons.Add(button);
                _hold = 1;
            }
            else if (_hold == 1 && casts) _hold = 2;
            else if (_hold == 2 && (!IsFree(Own) || !held.cooldownRef.Ready || !first.cooldownRef.Ready)) _restUntil = now + ReadyThereSec;
            else if (_hold == 2 && now >= _restUntil)
            {
                state.PressedButtons.Add(fireball);
                state.HeldButtons.Add(fireball);
                _downAt = now;
                _hold = 3;
            }
            else if (_hold == 3)
            {
                (now < _downAt + TapSec ? state.HeldButtons : state.ReleasedButtons).Add(fireball);
                if (now >= _downAt + TapSec) _hold = 4;
            }
            else if (_hold == 4 && casts)
            {
                _hold = 5;
                _releaseAt = now + CutUpSec;
            }
            else if (_hold == 4 && !burns && now > _downAt + LongestCastSec || _hold == 5 && now >= _releaseAt)
            {
                if (_hold == 5) _taps++;
                else _missed++;
                _hold = 0;
                _restUntil = now + ReadyThereSec;
                state.ReleasedButtons.Add(button);
                return state;
            }
            state.HeldButtons.Add(button);
            return state;
        }

        // combo: swings in a row, and out of the last one, a little before its end, a new one from standing.
        private InputState TapCombo(InputState state, float now)
        {
            if (!(Own!.assignedSkills[Second] is Player.MeleeAttackState swing)) return state;
            if (ReferenceEquals(Own.fsm.currentState, swing))
            {
                if (!swing.attackExecuted || _tapped) return state;
                if (swing.allowSelfTransition)
                {
                    if (UntilFree(Own, swing) <= 0f) Press(state, Second, now);
                    return state;
                }
                var shown = Own.anim.GetCurrentAnimatorStateInfo(0);
                if ((swing.exitThreshold - shown.normalizedTime) * shown.length > EarlySec) return state;
                _ended = true;
                Ends(Own);
                return state;
            }
            if (!IsFree(Own)) return state;
            if (_ended)
            {
                _taps++;
                _ended = false;
                _tapped = true; // this swing is let go to its end
                Press(state, Second, now);
                return state;
            }
            if (_tapped)
            {
                // Both stand again before the next combo. Without that the copy fell back by a tenth of a second with each, and lost a swing by that (2026-12-29_04-06-09).
                _tapped = false;
                _restUntil = now + CatchUpSec;
            }
            if (now >= _restUntil) Press(state, Second, now);
            return state;
        }

        // root, refused: only on the guest's own screen is the arcana not ready. So the host's is ready sooner, by as much as the tap comes before the end of that.
        private InputState TapRefused(InputState state, float now)
        {
            state.AimVector = Own!.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right;
            int button = _mode == Rooted ? Dash : Other;
            if (_rootedUntil > 0f)
            {
                if (now >= _rootedUntil)
                {
                    Refuse(false);
                    _rootedUntil = 0f;
                    _restUntil = now + DashedSec;
                }
                else if (!_tapped && now >= _rootedUntil - EndSec)
                {
                    _tapped = true;
                    _taps++;
                    if (!Own.assignedSkills[button].IsReady() && IsFree(Own)) _metRoot++;
                    _tappedAt = Own.transform.position;
                    Press(state, button, now);
                }
                return state;
            }
            if (_taps >= (_mode == Refused ? FewCasts : Casts) || now < _restUntil || !IsFree(Own) || !(Own.assignedSkills[button] is Player.SkillState arcana) || !arcana.IsReady()
                || !arcana.cooldownRef.Ready || _mode == Refused && !(arcana is Player.UseVortexOrbital)) return state;
            Refuse(true);
            _tapped = false;
            _rootedUntil = now + RootSec;
            return state;
        }

        // As the game's own root does it (RootDotEffect), without its picture and its blow. And as the arcana does it while its orbitals circle.
        private const string RefusedHere = "only the guest's own wizard is refused";
        private const float OrbitalsSec = 3f; // that they strike on after they were let go
        private float _orbitalsUntil;

        private void Refuse(bool on)
        {
            // The guest's orbitals begin up to 0.2 s later, so they are elsewhere on their circle when they fly off, and one of them comes to rest beside the other wizard on one screen
            // only, where it strikes four times a second (2026-12-30_10-06-48, 188.5 s: seven blows more on the guest; which screen has more is chance).
            bool orbits = Own!.assignedSkills[Other] is Player.UseVortexOrbital;
            const string Blow = "snd/ImpactAir";
            Diagnostics.SyncRecorder.StepApart(RefusedHere, orbits ? Blow : "", orbits ? Blow : "");
            if (Own.assignedSkills[Other] is Player.UseVortexOrbital orbitals) OrbitalsGone(orbitals) = !on;
            else RootDotEffect.ToggleMovementMods(Own, on, true, false, RootName);
        }

        // heal: the arcana, and a tap of the signature's button in the middle of it.
        private InputState TapToHeal(InputState state, float now)
        {
            var other = Own!.assignedSkills[Other];
            int signature = Array.IndexOf(Own.assignedSkills, Own.GetSignatureSkill());
            if (other == null || signature < 0 || signature == Other || !Own.overdriveForceInstead.CurrentValue) return state;
            if (ReferenceEquals(Own.fsm.currentState, other))
            {
                if (_tapped || now - _castAt < IntoCastSec || !Own.overdriveReady) return state;
                _tapped = true;
                _taps++;
                Press(state, signature, now);
                return state;
            }
            if (!IsFree(Own) || !other.cooldownRef.Ready || Own.OverdriveProgress < 50f) return state;
            _tapped = false;
            _castAt = now;
            Press(state, Other, now);
            return state;
        }

        // Until this cast can be cut short (s).
        private static float UntilFree(Player wizard, Player.SkillState cast)
        {
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            return (cast.cancelThreshold - shown.normalizedTime) * shown.length;
        }

        private void Press(InputState state, int skill, float now)
        {
            string button = InputCapture.GameplayActions[skill];
            state.PressedButtons.Add(button);
            state.HeldButtons.Add(button);
            _down = skill;
            _downAt = now;
            _releaseAt = now + TapSec;
        }

        // Each stage is judged as it ends: the runs of 2026-12-28 hung in the last one and told nothing of the others, and a wait in vain counts against the check after it.
        protected override void Judge(bool isHost) { }

        private void Decide(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
