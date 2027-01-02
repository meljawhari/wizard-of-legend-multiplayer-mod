#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // landing-cut / landing-cut-versus   the host's wizard casts an arcana that strikes a while after its cast (as it lands, at the end of a dash, when its
    //                 vine comes back), and is hit in the frame after the strike. The guest's copy is held right before its own strike, so the news of the blow
    //                 comes first, as it does by a few milliseconds in play. In versus also those that strike whom they met.
    //   strikes-<arcana>   the strike is seen on the guest all the same, once, and then the blow
    //   between-UseBlazingBlitz   the signature leaves a burst with each blow: the host's wizard is hit after its third, the guest's copy is held at two. It shows three,
    //                      and not the closing blow, which leaves a burst too and which the host's had not come to
    //   stopped-UseFlameLeap   the host's wizard is hit in its leap and held there; the copy's leap has most of its way to go as the stun ends. It stays where the host's is.
    //                      Without the fix: in WizardCopies.cs let StopsInTheAir begin with "return;". Expected then: some 4 units on the guest.
    //   on-the-spot-UseWaterSlam   the host's wizard is hit as it rises, which a Water Slam does on the spot, and dashes as its stun ends. The game's own leap still holds it there, so the dash goes nowhere,
    //                      on the guest neither. Without the fix: in StoppedFlight.cs let LeastToGo be 0. Expected then: some 3 units on the guest.
    //   Without the fix of that one: in LateStrikes.cs leave out "First = BlowByBlow" (a closing blow too many), or in StepShots.cs "UseBlazingBlitz CreateUltBurst" (two bursts).
    //   Of Hammer Throw and Chaos Scythe: in LateStrikes.cs let ThrowHammer and SpinLast begin with "return;". The lines of _kinds have to stay, or the copy is not held.
    //   Without the fix: in LateShots.cs, EndCast, leave out the line with LateStrikes.StrikeOwed: all fail but those of Vine Jump, Shield Charge and Water Dash.
    //   In WizardHitSync.cs leave out LateStrikes.MakeReady: strikes-UseVineJump and -UseShieldCharge fail. Leave out LateStrikes.EndFirst: -WaterDash fails.
    //   next-<arcana>    the host's wizard is not hit: right after the strike it casts a signature, or dashes (Mortal Coil). The guest's copy is still held before its strike as that press comes. The strike is seen all the
    //                 same, once, and then the signature. Without the fix: in LandingsOwed.cs let SaidByPress return 0: all of them fail but those of InCalls.
    //                 Those are CutCasts' (the cast counts as done only with its last strike): in CutCasts.cs, FinishCopy, leave out LateStrikes.MakeReady. Their strikes- steps: as -UseShieldCharge above.
    //   air-<arcana>     as next-, but the guest's copy is still in the middle of its leap as the press comes. It is set down where the leap goes and stays there: in no step of the physics
    //                 after that is it further off than a push takes it. Without the fix: in WizardFlights.cs, EndAt, leave out the line with NextPlace.
    //   runs-out-<arcana>   nobody is hit and nothing is pressed: the host's wizard comes to the end of its cast, and the guest's copy is still held before its strike as it is ended with it. The strike is seen all the
    //                 same, once. Without the fix: in CopiedCast.cs let RanOut return false: all of them fail.
    //   ahead-<arcana>   the other way round: the host's wizard is held right before its strike, and hit once the guest's copy has struck. What the strike left standing there goes out at the blow,
    //                 and nothing that the arcana itself sounded with it is heard on (RefusedSounds.StrikeNeverCame; without it ahead-UseThunderDrop fails by its clap).
    //                 Without the fix: in LateStrikes.cs let TakeAhead begin with "return;": all of them fail.
    //   long-picture-FreezingLunge   the host's wizard makes the three lunges of the signature, and the guest's game stands still right before the stroke of the third. Its last three daggers set out
    //                 where the host's do. Without the fix: in LungeWays.cs let MakeUp begin with "return;".
    //   other-button-FreezingLunge   the host's wizard makes one Water Dash, and exactly 702 inputs later, with no blow in between, the signature of Freezing Lunge on another button. As sums of 13
    //                 bits those two casts had one name, so the guest's copy believed that the dash button had begun a second dash, and left its signature for one after the first lunge
    //                 (landing-cut-versus 2026-12-31_21-52-19, 94.2 s: there by chance, 1882 inputs apart). It must make all three lunges and no dash.
    //                 Without the fix: in Network/ToldHands.cs let NameOf return Mark | ((skill * 2545 + press * 2091 + blow * 967 + count * 4059) & 0x1FFF).
    //   strikes-, ahead-UseDragonBreath   the same with the moment from which its blast comes without its wizard: one screen is past it as the blow falls, and the other is not. As many blasts are
    //                 certain on both. Without the fix: in LateStrikes.cs, After, return before the two counts if kind.Has is set, and leave out its Ready in StepShots.cs. Expected then: strikes- with none on the guest, ahead- with one.
    //   dashes-UseDragonBreath   as ahead-, but no blow: the host's wizard dashes out of the cast. Without the fix: as above, or in LateShots.cs, TakeSurplus, leave out the line with TakeAhead.
    //   ahead-UseHeroicLeap   the same with its first tornado, which comes as it leaps off: the host's wizard is held, and hit, at the end of its dash. Without the fix: in StepShots.cs leave UseHeroicLeap out of
    //                 Numbered.
    //   takes-off-UseEarthRebound   in versus: the host's wizard has met somebody with its third rock, leaps back and stands in ice in the next moment, which lands it. The guest's copy is held before that rock. The
    //                 word about that rock is held until the landing. The copy takes off once (sound and dust) and bursts as many rocks as the host's. Without the fixes: in ArcanaMeets.cs let HearNow begin with "return;" (it does not take off), or in LateMeets.cs leave
    //                 out "else if (one.Value.Gone" (a rock too few).
    [Scenario("landing-cut")]
    [Scenario("landing-cut-versus")]
    internal sealed class LandingCutProof : SweepSession, IAutoTestScenario
    {
        private const string Scene = "IceBossLevel";
        private const int Swing = 0, Dash = 1, Spell = 2;
        private const float LimitSec = 20f, SettleSec = 0.8f, GoneSec = 0.3f, FreeSec = 0.1f, TapSec = 0.03f, ChargeSec = 4f, Apart = 2.5f;

        private static readonly Type[] Alone =
        {
            typeof(Player.UseEarthJump), typeof(Player.UseFlameLeap), typeof(Player.UseWaterSlam), typeof(Player.UseThunderDrop), typeof(Player.UseRisingDragon),
            typeof(Player.UseWhirlpool), typeof(Player.UseWindSlam), typeof(Player.UseHeroicLeap), typeof(Player.UseTornadoKick), typeof(Player.UseThrowBoulder),
            typeof(Player.UseHammerThrow), // it is thrown after a whole turn and one more to the aim
            typeof(Player.UseChaosScytheBasic), // charged: its last spin
            typeof(Player.UseShatterStone), typeof(Player.UseFlameSwirl), typeof(Player.UseShieldCharge),
            typeof(Player.UseDragonBreath), // its blast is certain some 0.4 s after the breath is made
            typeof(Player.SummonTumbleFistState), typeof(Player.UseLightningFist), typeof(Player.UseBlazingCombo), typeof(Player.UseChaosBall), // their last fist or ball waits for a picture or a clock
            typeof(Player.WaterDash)
        };
        // Somebody has to be met first.
        private static readonly Type[] AtSomebody = { typeof(Player.UseVineJump), typeof(Player.UseEarthRebound), typeof(Player.UseBlazingBlitz), typeof(Player.UseFlameWolf) };

        private const string Then = ">"; // an order for next-<arcana> ends so
        // Of Mortal Coil only the signature strikes at the end, with its storm. That takes the meter, so what cuts it is a dash.
        private static readonly Type[] AsSignature = { typeof(Player.UseMortalCoil) };
        private bool _signs;
        private string NextId => _signs ? "Dash" : "FreezingLunge";
        private int NextSlot => _signs ? Dash : 3;
        private bool _then, _nextPressed, _nextReleased, _nextBegan, _late;
        private static Type[] ThatStrikeLate(bool versus) => (versus ? AtSomebody.Concat(Alone) : Alone).Where(type => type != typeof(Player.UseVineJump) && type != typeof(Player.UseDragonBreath) && type != typeof(Player.UseChaosBall) && type != typeof(Player.WaterDash)).Concat(AsSignature).ToArray();

        private const string RunsOut = "."; // an order for runs-out-<arcana> ends so
        private bool _runsOut, _isOut;
        private static Type[] ThatRunOut(bool versus) => versus ? new[] { typeof(Player.UseBlazingBlitz), typeof(Player.UseEarthJump), typeof(Player.UseThrowBoulder) } : new[] { typeof(Player.UseEarthJump), typeof(Player.UseThrowBoulder) };

        private const string InTheAir = "^"; // an order for air-<arcana> ends with this and Then
        private static readonly Type[] ThatFly = { typeof(Player.UseEarthJump), typeof(Player.UseFlameLeap) };
        private const float FliesTo = 0.5f, WatchSec = 0.4f, StaysWithin = 0.75f;
        private bool _air;
        private int _flown; // steps of the physics in this flight
        private float _setDownAt = -1f, _wentOff = -1f; // since when it is on the ground here, and how far from there it was after that

        // The flight of the copy stands still in the middle, until the press sets it down.
        private static bool FlightWaits(ThrownItem __instance)
        {
            var test = _running;
            if (test != null && !test.Test.IsHostRole && test._stops && test._mode == "cast" && ReferenceEquals(Wizard(0)?.throwScript, __instance)) return LeapWaits(__instance);
            if (test == null || test.Test.IsHostRole || !test._air || test._mode != "cast" || !(test._cast is Player.BaseJumpState leap)
                || !ReferenceEquals(leap.parentThrow, __instance) || !test._began) return true;
            if (LateStrikes.MadeUp[0] == test._owedBefore)
            {
                // In its first step the share is still that of the flight before (1): the copy waited at the very start (rehearsal of 2026-12-31_18-12-56).
                if (!__instance.throwInitiated || __instance.throwComplete || test._flown++ == 0 || __instance.percentComplete < FliesTo) return true;
                test.NoteHeld();
                return false;
            }
            float now = Time.unscaledTime;
            if (test._setDownAt < 0f) test._setDownAt = now;
            else if (now - test._setDownAt <= WatchSec) test._wentOff = Mathf.Max(test._wentOff, Vector2.Distance(__instance.GetComponent<Rigidbody2D>().position, __instance.targetPosition));
            return true;
        }

        private IEnumerator InTheMiddle(Type type, Vector2 middle)
        {
            string what = type.Name + InTheAir + Then;
            yield return CastAndHit(what, middle);
            bool here = HasStruck();
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(',');
            float off = said.Length == 4 ? float.Parse(said[3], System.Globalization.CultureInfo.InvariantCulture) : -1f;
            bool tested = here && _nextBegan && said.Length == 4 && said[2] == "True" && off >= 0f;
            Check("air-" + type.Name, tested && said[0] == "True" && said[1] == "True" && off <= StaysWithin,
                (tested ? "" : "nothing was tested: no signature right after the strike, or the copy was not in the air. ")
                + $"struck here {here}, next cast after it {_nextBegan}; guest: {GuestSays()} (struck, next cast, held in the air, furthest from where the leap goes in the steps after it was set down, limit {StaysWithin})");
        }

        private const string Stopped = "stopped-UseFlameLeap", InMidAir = "!"; // an order for it ends so
        private const float BlowAt = 0.25f, FreedSec = 1f;
        private bool _stops, _freed;
        private float _restSec = -1f, _tookIt = -1f; // of the copy's flight as it was held, and how far from the host's wizard the leap still took the copy after its stun
        private int _stopsBefore;

        // The leap of the copy stands still from a quarter of its way on until the stun is over, and has the rest of its way to go then. In play it is a knight that holds the host's wizard, and
        // the copy's leap has some hundredths of a second left.
        private static bool LeapWaits(ThrownItem flight)
        {
            var test = _running!;
            var wizard = Wizard(0);
            if (!test._began || !flight.throwInitiated || flight.throwComplete) return true;
            bool over = test._hurt && !ReferenceEquals(wizard.fsm.currentState, test._cast) && !WizardHitSync.Reacting(wizard);
            if (over)
            {
                test._freed = true;
                test._tookIt = Mathf.Max(test._tookIt, Vector2.Distance(flight.lineLerpPosition, PlayerStateSync.LastStreamPos[0]));
                return true;
            }
            if (test._restSec < 0f && (test._flown++ == 0 || flight.percentComplete < BlowAt)) return true;
            if (test._restSec < 0f) test._restSec = ChaosStopwatch.GetRemainingTime(flight.flightStopwatchID);
            StepShots.EndsIn(flight.flightStopwatchID, test._restSec);
            test.NoteHeld();
            return false;
        }

        private IEnumerator HeldByTheHost(Vector2 middle)
        {
            string what = nameof(Player.UseFlameLeap) + InMidAir;
            yield return CastAndHit(what, middle);
            yield return Wait(FreedSec);
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(',');
            bool tested = _hurt && _stopped && said.Length == 4 && said[0] == "True" && said[1] == "True";
            float off = tested ? float.Parse(said[2], System.Globalization.CultureInfo.InvariantCulture) : -1f;
            Check(Stopped, tested && off <= StaysWithin,
                (tested ? "" : "nothing was tested: the host's wizard was not hit and held in its leap, or the copy's leap was not held until its stun was over. ")
                + $"hit {_hurt}, held here {_stopped}; guest: {GuestSays()} (leap held, free again, furthest from the host's wizard that the leap still took it to after that, limit {StaysWithin}, leaps ended by the host's place)");
        }

        private bool _stopped; // host: its wizard was hit in the air and stays there

        private const string OnTheSpot = "on-the-spot-UseWaterSlam", Rises = "="; // an order for it ends so
        private const float RisesSec = 0.7f, HeldWithin = 0.1f; // the leap rises for 0.875 s; how far the host's wizard may come in that time
        private bool _rises;
        private float _roseAt = -1f, _strayed; // by the time of the game; how far it was from there on this screen until the leap was nearly up
        private Vector2 _roseFrom;

        private void WatchTheSpot(Player wizard, bool casts)
        {
            if (!_began) return;
            if (_roseAt < 0f)
            {
                _roseAt = Time.time;
                _roseFrom = wizard.transform.position;
            }
            if (Time.time - _roseAt > RisesSec) return;
            _nextBegan |= _hurt && wizard.fsm.currentState is Player.BaseDashState;
            _strayed = Mathf.Max(_strayed, Vector2.Distance(wizard.transform.position, _roseFrom));
            if (Test.IsHostRole && casts && !_hurt && BeginPlaces.Flies(wizard) && _flown++ > 0) Blow(wizard);
        }

        private IEnumerator DashesOnTheSpot(Vector2 middle)
        {
            string what = nameof(Player.UseWaterSlam) + Rises;
            yield return CastAndHit(what, middle, OutOfReach); // of its water
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(',');
            bool tested = _hurt && _nextBegan && _strayed <= HeldWithin && said.Length == 3 && said[0] == "True" && said[1] == "True";
            float off = tested ? float.Parse(said[2], System.Globalization.CultureInfo.InvariantCulture) : -1f;
            Check(OnTheSpot, tested && off <= StaysWithin,
                (tested ? "" : "nothing was tested: the host's wizard was not hit as it rose, did not dash before its leap was up, or came away from there. ")
                + $"hit {_hurt}, dashed {_nextBegan}, furthest from the spot here {_strayed:F2}; guest: {GuestSays()} (hit, dashed, furthest from the spot, limit {StaysWithin})");
        }

        private const string OtherButton = "other-button-FreezingLunge", TieArm = "tie-arm", TieCast = "tie-cast", TieCount = "tie-count";
        private const int SameNameInputs = 702, MostLunges = 3;
        private const float TieLimitSec = 20f, LungesSec = 8f;
        private ushort _dashedAt; // the input with the press of the dash, 0 = none yet
        private bool _tieOver;    // the host's lunge was pressed, and went up again
        private bool _lungeBegan;
        private ushort _blowBefore; // the last blow that stunned the host's wizard before the dash
        private int _lunges;      // that this screen has made

        private IEnumerator TheWordOfAnotherButton(Vector2 middle)
        {
            Order(TieArm, OtherButton);
            yield return Until("both-have-it", LimitSec, () => GuestSays() == "ready" && HostSays("ready"));
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            yield return Wait(FreeSec);
            PlaceEverywhere(Wizard(0), middle);
            PlaceEverywhere(Wizard(Guest), middle - 2f * Apart * Vector2.up); // the lunges go the other way
            yield return Wait(SettleSec);
            Order(TieCast, OtherButton);
            yield return Within(TieLimitSec, () => _lungeBegan);
            yield return Within(LungesSec, () => _tieOver && IsFree(Wizard(0)));
            yield return Wait(GoneSec);
            Order(TieCount, OtherButton);
            yield return Within(LimitSec, () => GuestSays() != "");
            string want = $"{SameNameInputs},1,{MostLunges}", miss = "";
            if (WizardHitSync.LastBlow(0) != _blowBefore) miss += "nothing was tested: a blow came in between. ";
            if (AttackDice.CastsSincePress(0, Dash) != 1) miss += "nothing was tested: the host's wizard did not dash once. ";
            if (_lunges != MostLunges) miss += "nothing was tested: not three lunges on the host. ";
            if (miss == "" && TieSeen() != want || !GuestSays().StartsWith(SameNameInputs + ",", StringComparison.Ordinal)) miss += "nothing was tested: the two presses are not so many inputs apart. ";
            Check(OtherButton, miss == "" && GuestSays() == want, miss
                + $"here {TieSeen()}, guest: {GuestSays()}, expected {want} (inputs between the two presses, dashes with the first, lunges)");
        }

        private string TieSeen()
        {
            int apart = unchecked((ushort)(AttackDice.LastCast(0, Spell).Press - AttackDice.LastCast(0, Dash).Press));
            return $"{apart},{AttackDice.CastsSincePress(0, Dash)},{_lunges}";
        }

        private void ObeyTie(string[] order, Player wizard)
        {
            if (_mode == TieArm)
            {
                var dash = wizard.skillsDict.Values.First(skill => skill is Player.WaterDash, "the Water Dash of a wizard");
                if (!IsFree(wizard)) return;
                if (!ReferenceEquals(wizard.assignedSkills[Dash], dash))
                {
                    wizard.AssignSkillSlot(Dash, dash.skillID, false, false);
                    return;
                }
                if (!HasSignature(wizard, wizard.skillsDict["FreezingLunge"], Spell)) return;
                _dashedAt = 0;
                _lunges = 0;
                _lungeBegan = false;
                _blowBefore = WizardHitSync.LastBlow(0);
                if (Test.IsHostRole) wizard.health.invulnerable = true; // a blow in between is part of the name: without the fix the two had one only if none came
                _tieOver = false;
                for (int slot = 0; slot < 2; slot++) Wizard(slot).cooldownManager.ResetCooldowns();
                Answer(order, "ready");
            }
            else if (_mode == TieCast)
            {
                if (wizard.fsm.currentState is Player.FreezingLungeState lunge) {
                    _lungeBegan = true;
                    _lunges = Math.Max(_lunges, lunge.ultCounter);
                }
                else if (Test.IsHostRole && !_lungeBegan && wizard.OverdriveProgress < 50f) wizard.OverdriveProgress = 100f; // it runs down while the inputs pass; once empty, it would sound anew
            }
            else if (!Test.IsHostRole) Answer(order, TieSeen());
        }

        private void PollTie(InputState state, float now)
        {
            void Press(int skill)
            {
                state.PressedButtons.Add(InputCapture.GameplayActions[skill]);
                state.HeldButtons.Add(InputCapture.GameplayActions[skill]);
                _nextUpAt = now + TapSec;
                _pressSlot = skill;
            }
            ushort next = NetManager.NextInputSeq;
            if (_nextUpAt > 0f)
            {
                bool held = now < _nextUpAt;
                (held ? state.HeldButtons : state.ReleasedButtons).Add(InputCapture.GameplayActions[_pressSlot]);
                if (held) return;
                _nextUpAt = 0f;
                _tieOver = _pressSlot == Spell;
            }
            else if (_dashedAt == 0 && IsFree(Own))
            {
                _dashedAt = next;
                Press(Dash);
            }
            else if (_dashedAt != 0 && !_tieOver && unchecked((ushort)(next - _dashedAt)) == SameNameInputs) Press(Spell);
        }

        private const string Ahead = "<"; // an order for ahead-<arcana> ends so
        private static readonly Type[] ThatStandThere =
        {
            typeof(Player.UseMortalCoil),
            typeof(Player.UseDragonBreath),
            typeof(Player.UseThunderDrop),
            typeof(Player.UseHeroicLeap)
        };
        private const string Dashes = "dashes-UseDragonBreath", ByDash = "&"; // an order for it ends with this and Ahead
        private bool _dashes, _dashPressed, _dashUp;

        // On the screen that is behind, the breath stands still right before the step that makes its blast certain. Its cast goes on meanwhile, and looks for a dash as always.
        private static bool BreathWaits(DragonBreath __instance)
        {
            var test = _running;
            if (test == null || test._mode != "cast" || test._hurt || !test._began || !(test._cast is Player.UseDragonBreath cast) || test._ahead != test.Test.IsHostRole
                || !ReferenceEquals(cast.dbLeft, __instance) || !cast.blastCreated || __instance.blastQueued || __instance.destroyQueued || !StepShots.IsAtItsEnd(__instance.hitStopwatchID)) return true;
            cast.blastStopwatch.IsRunning = true;
            test.NoteHeld();
            return false;
        }

        private IEnumerator DashedAhead(Vector2 middle)
        {
            string what = nameof(Player.UseDragonBreath) + ByDash + Ahead;
            yield return Ready(what, middle);
            Order("cast", what);
            yield return Within(LimitSec, () => GuestSays() == "struck");
            _guestStruck = GuestSays() == "struck";
            yield return Within(LimitSec, () => _isOut);
            yield return Wait(GoneSec);
            int certain = StandingNow(_type);
            bool dashed = _nextBegan;
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(',');
            bool tested = _guestStruck && _held && dashed && !_hurt && certain == 0 && said.Length == 5;
            Check(Dashes, tested && said[3] == "0" && said[4] == "False",
                (tested ? "" : "nothing was tested: the host's wizard did not dash out of its cast before the blast was certain, or the guest's copy was not past that. ")
                + $"held {_held}, dashed {dashed}, hit {_hurt}, blasts certain here {certain}; guest: {GuestSays()} (two sounds, blasts certain as it struck, now, hit)");
        }
        private bool _ahead, _guestStruck;
        private int _stoodThere = -1;
        private string _heardStrike = "", _heardOn = ""; // guest: a sound of the strike itself as it struck, and one that went on after the blow

        private static int StandingNow(Type? type) => type == typeof(Player.UseMortalCoil) ? SceneThings.All<ChaosCircle>().Count(IsThere) : type == typeof(Player.UseHeroicLeap) ? SceneThings.All<Tornado>().Count(IsThere) : type == typeof(Player.UseDragonBreath) ? SceneThings.All<DragonBreath>().Count(one => IsThere(one) && one.blastQueued && !one.destroyQueued) : SceneThings.All<ThunderBlast>().Count(IsThere);
        // Of a Heroic Leap, which has not struck yet, this would name the sound with which it began, and that is heard on the host as well.
        private string HeardNow() => _type == typeof(Player.UseHeroicLeap) ? "" : RefusedSounds.LeftOfWork(0, LateStrikes.StruckAt(0));
        private static bool IsThere(Component one) => one != null && one.gameObject.activeInHierarchy;

        private const string TakesOff = "takes-off-UseEarthRebound", AsItLeaps = "%"; // an order for it ends so
        private bool _leaves, _crumbled;
        private int _takeOffs, _rocks; // on this screen

        private static void TookOff(Player.UseEarthRebound __instance)
        {
            if (_running != null && ReferenceEquals(__instance, _running._cast)) _running._takeOffs++;
        }

        private static void RockBurst()
        {
            if (_running != null && _running._leaves) _running._rocks++;
        }

        // The word that a rock met somebody comes after the landing. The third one has met nobody here and crumbled by then.
        private static bool RockWordWaits(TargetCaught word) => _running != null && word.By == Catcher.ReboundRock && !_running.HasStruck();

        // A copy that had thrown its third rock a frame earlier by itself has lost it by the landing: the rock met nobody, and the word of the blow stopped its clock (moments-4 2027-01-01_03-00-23, 43.5 s).
        // Here the rock is thrown and the wizard lands in two frames, one after the other, so it is made to crumble as it is thrown, before it can touch anybody.
        private static void CrumblesFirst(Player.UseEarthRebound __instance, List<EarthRebound> ___erList)
        {
            var test = _running;
            if (test == null || test.Test.IsHostRole || !test._leaves || test._mode != "cast" || !ReferenceEquals(__instance, test._cast) || __instance.comboCounter < __instance.maxComboCount) return;
            var last = ___erList[___erList.Count - 1];
            SyncRecorder.StepApart("the third rock of the copy has crumbled before the landing, on this screen only");
            last.Crumble();
            test._crumbled = true;
        }

        // The guest's copy waits before its third rock.
        private static bool RockWaits(Player.UseEarthRebound __instance)
        {
            var test = _running;
            if (test == null || test.Test.IsHostRole || !test._leaves || test._mode != "cast" || LateStrikes.Owing || !ReferenceEquals(__instance, test._cast) || __instance.comboCounter != __instance.maxComboCount - 1) return true;
            test.NoteHeld();
            return false;
        }

        private IEnumerator AsItTakesOff(Vector2 middle)
        {
            string what = nameof(Player.UseEarthRebound) + AsItLeaps;
            yield return CastAndHit(what, middle);
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            bool tested = _hurt && _takeOffs == 1 && _rocks > 0 && GuestSays().EndsWith(",True,True", StringComparison.Ordinal);
            Check(TakesOff, tested && GuestSays() == $"1,{_rocks},True,True",
                (tested ? "" : "nothing was tested: the host's wizard did not stand in ice right after its take-off, or the copy was not held or had its third rock still. ") + $"in ice {_hurt}, take-offs here {_takeOffs}, rocks that burst {_rocks}; guest: {GuestSays()} (take-offs, rocks, the copy was held and its third rock had crumbled, in ice)");
        }

        private const string LongPicture = "long-picture-FreezingLunge", InALongPicture = "~"; // an order for it ends so
        private const int StandsStillMs = 200, LungesInAll = 3;
        private const float BeforeSec = 0.05f, LungesWithin = 1.5f; // as the comparison of the screens
        private const float ShorterLunges = 0.4f; // three whole ones take it 11 units on, and the ground here is some 9 wide
        private readonly List<Vector2> _daggers = new List<Vector2>(); // where those of each lunge set out on this screen
        private bool _long, _stoodStill;
        private float _lungeSpeed;

        private static void DaggersSetOut(FreezingLungeFist __instance)
        {
            if (_running != null && _running._long && ReferenceEquals(__instance.parentEntity, Wizard(0))) _running._daggers.Add(__instance.transform.position);
        }

        private static void StandsStill(Player.FreezingLungeState __instance)
        {
            var test = _running;
            if (test == null || test.Test.IsHostRole || !test._long || test._stoodStill || !ReferenceEquals(__instance, test._cast) || __instance.ultCounter != LungesInAll - 1) return;
            var picture = __instance.parent.anim.GetCurrentAnimatorStateInfo(0);
            if ((__instance.animExecTime - picture.normalizedTime) * picture.length > BeforeSec) return;
            test._stoodStill = true;
            LaneLink.Nap(StandsStillMs);
        }

        private void ShortenLunges(bool wanted)
        {
            if (wanted == _lungeSpeed > 0f) return;
            if (wanted) _lungeSpeed = Player.FreezingLungeState.velocityMagnitude;
            Player.FreezingLungeState.velocityMagnitude = wanted ? _lungeSpeed * ShorterLunges : _lungeSpeed;
            if (!wanted) _lungeSpeed = 0f;
        }

        private IEnumerator LungeInALongPicture(Vector2 middle, Attempt attempt)
        {
            string what = nameof(Player.FreezingLungeState) + InALongPicture;
            yield return CastAndHit(what, middle);
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(',');
            bool tested = _daggers.Count == LungesInAll && said.Length == 4 && said[0] == LungesInAll.ToString() && said[1] == "True";
            if (!tested)
            {
                attempt.Miss($"nothing was tested: not three lunges on both screens, or the guest's game did not stand still: lunges here {_daggers.Count}, guest: {GuestSays()} (lunges, it stood still, the place)");
                yield break;
            }
            float Of(string number) => float.Parse(number, System.Globalization.CultureInfo.InvariantCulture);
            float apart = Vector2.Distance(_daggers[LungesInAll - 1], new Vector2(Of(said[2]), Of(said[3])));
            Check(LongPicture, _daggers.Count > 0 && apart <= LungesWithin, $"the last three daggers from {_daggers[LungesInAll - 1]}, {apart:F2} apart, limit {LungesWithin}; guest: {GuestSays()} (lunges, it stood still, the place)");
        }

        private const string Between = "between-UseBlazingBlitz", BetweenBlows = "+"; // an order for it ends so
        private const int BurstsThere = 3;
        private int _bursts; // on this screen
        private bool _between, _counts;

        private static LandingCutProof? _running;
        private string _mode = "";
        private Type? _type;
        private Player.SkillState? _cast; // of the host's wizard, on this screen
        private int _struckBefore, _owedBefore, _pressSlot;
        private bool _pressed, _began, _hurt, _held, _holds;
        private float _releaseAt = -1f, _nextUpAt;

        public LandingCutProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _running = this;
            InputCapture.SetScriptedProvider(Poll);
        }

        // In a level, when the game's arcana have their data.
        private static void HoldThem()
        {
            var held = LateStrikes.Strikers.Where(method => method.Name != "StartFlameSwirl").ToList();
            held.Add(AccessTools.Method(typeof(Player.UseFlameSwirl), nameof(Player.UseFlameSwirl.Update)));
            held.AddRange(InCalls.Select(type => AccessTools.DeclaredMethod(type, nameof(Player.SummonTumbleFistState.ExecuteSkill))));
            held.Add(AccessTools.Method(typeof(Player.WaterDash), nameof(Player.WaterDash.Update)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(ThrownItem), nameof(ThrownItem.FixedUpdate)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(FlightWaits)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(DragonBreath), nameof(DragonBreath.FixedUpdate)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(BreathWaits)));
            foreach (var method in held) F4Patches.Harmony.Patch(method, prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(Waits)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(FreezingLungeFist), nameof(FreezingLungeFist.SpawnIceShards)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(DaggersSetOut)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.FreezingLungeState), nameof(Player.FreezingLungeState.HandleHoldButton)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(StandsStill)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player.UseBlazingBlitz), nameof(Player.UseBlazingBlitz.FixedUpdate)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(BlowWaits)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), nameof(Player.UseEarthRebound.Update)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(RockWaits)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), nameof(Player.UseEarthRebound.CreateEarthRebound)), postfix: new HarmonyMethod(typeof(LandingCutProof), nameof(CrumblesFirst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(Player.UseEarthRebound), nameof(Player.UseEarthRebound.InitJump)), postfix: new HarmonyMethod(typeof(LandingCutProof), nameof(TookOff)));
            // The game's own landing, and a rock that is made up for (LateMeets).
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), nameof(EarthBurst.CreateBurst), new[] { typeof(Vector3), typeof(AttackInfo), typeof(float) }), postfix: new HarmonyMethod(typeof(LandingCutProof), nameof(RockBurst)));
            F4Patches.Harmony.Patch(AccessTools.DeclaredMethod(typeof(EarthBurst), nameof(EarthBurst.CreateBurst), new[] { typeof(Vector3), typeof(string), typeof(string), typeof(int), typeof(float) }), postfix: new HarmonyMethod(typeof(LandingCutProof), nameof(RockBurst)));
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(VineJumpWhip), nameof(VineJumpWhip.FixedUpdate)), prefix: new HarmonyMethod(typeof(LandingCutProof), nameof(VineWaits)));
        }

        // Leaps are held only once they have landed: before that their Update shows the fall, and without it some never come down.
        private static bool Waits(Player.SkillState __instance)
        {
            var test = _running;
            if (test == null || test._mode != "cast" || LateStrikes.Owing || __instance.parent == null || __instance.parent.playerID != 0 || __instance.GetType() != test._type) return true;
            if (test._between || test._air || test._stops || test._rises) return true; // BlowWaits, FlightWaits
            if (test._leaves) return true; // RockWaits
            if (__instance is Player.UseDragonBreath) return true; // BreathWaits
            if (test._ahead != test.Test.IsHostRole) return true; // ahead: only the host's waits
            if (LateStrikes.KindOf(__instance) is LateStrikes.Kind kind && kind.Says != null && !kind.Struck && kind.HasStruck(__instance)) return true;
            // ahead: at the end of its dash, before it leaps off.
            if (__instance is Player.UseHeroicLeap leap && !(test._ahead ? leap.finishedDashing : leap.hasLanded)) return true;
            if ((__instance is Player.UseHammerThrow or Player.UseChaosScytheBasic) && !LastStepIsDue(__instance)) return true;
            // Its tornado is there from the first frame, and a copy that is a little behind has it too: made with the kick in one frame, it was heard 2.5 units further on (2026-12-31_02-56-20, 52.6 s).
            if (__instance is Player.UseTornadoKick && !(((Player.UseTornadoKick)__instance).tornadoCreated
                && !(((Player.UseTornadoKick)__instance).kickStopwatch).IsRunning)) return true;
            // A copy that is a little behind has thrown it too, and waits for it to come back. Once it has struck it goes on: its Update lets the dash in, and a copy that was held
            // for longer dashed 0.2 s late, 4 units away (landing-cut-versus 2026-12-31_04-25-18, 16.5 s).
            if (__instance is Player.UseMortalCoil && LateStrikes.KindOf(__instance)!.HasStruck(__instance)) return true;
            if (__instance is Player.UseMortalCoil && !(((Player.UseMortalCoil)__instance).currentMC is MortalCoil coil && coil != null && coil.attackComplete)) return true;
            if (__instance is Player.UseFlameSwirl && !__instance.skillExecuted) return true; // the first swirl is the cast
            if (Array.IndexOf(InCalls, test._type) > 0 && !LastCallIsNext(__instance)) return true;
            // Its dash has a sound of its own, and is over before the shield bursts.
            if (__instance is Player.UseShieldCharge && !((Player.UseShieldCharge)__instance).dashCompleted) return true;
            test.NoteHeld();
            return false;
        }

        private static readonly Type[] InCalls = { typeof(Player.UseShieldCharge), typeof(Player.SummonTumbleFistState), typeof(Player.UseLightningFist), typeof(Player.UseBlazingCombo), typeof(Player.UseChaosBall) };

        private const float NotYet = 2f, NotYetSec = 5f; // later than any picture; longer than any step
        private float _actsAt = -1f;

        // A copy that is a little behind has the picture or the clock of its last call still before it. Only stopped there, it was past them as the news came, and one call was enough without the repair
        // (landing-cut 2027-01-01_22-36-07).
        private void KeepBehind()
        {
            if (_cast == null || Test.IsHostRole || Array.IndexOf(InCalls, _type) <= 0 || !LastCallIsNext(_cast)) return;
            if (_cast is Player.UseChaosBall) StepShots.EndsIn(((Player.UseChaosBall)_cast).ultStopwatchID, NotYetSec);
            else if (!(_cast is Player.UseBlazingCombo) && _actsAt < 0f)
            {
                _actsAt = _cast.animExecTime;
                _cast.animExecTime = NotYet;
            }
            NoteHeld();
        }

        private void LetGo()
        {
            if (_actsAt >= 0f && _cast != null) _cast.animExecTime = _actsAt;
            _actsAt = -1f;
        }

        // What it has to strike with still comes, and everything before that is there, as on a copy that is a little behind.
        private static bool LastCallIsNext(Player.SkillState cast)
        {
            return cast.skillExecuted ? false
                : cast is Player.SummonTumbleFistState fist ? fist.gustFistStarted && !fist.gustFistCreated
                : cast is Player.UseBlazingCombo combo ? combo.comboCounter == combo.comboCountMax - 1
                : !(cast is Player.UseChaosBall ball) || cast.isUltimate && ball.ultFired;
        }

        private static bool BlowWaits(Player.UseBlazingBlitz __instance)
        {
            var test = _running;
            if (test == null || test.Test.IsHostRole || !test._between || test._mode != "cast" || LateStrikes.Owing || !ReferenceEquals(__instance, test._cast) || test._bursts < BurstsThere - 1) return true;
            test.NoteHeld();
            return false;
        }

        private static void CountBurst(Player.UseBlazingBlitz __instance)
        {
            if (_running != null && ReferenceEquals(__instance, _running._cast)) _running._bursts++;
        }

        // The step of the physics that would throw the hammer, or swing the scythe for the last time.
        private static bool LastStepIsDue(Player.SkillState cast)
        {
            return cast is Player.UseHammerThrow hammer ? hammer.spinStarted && hammer.targetCompleted && hammer.spinStopwatch.TimePercentage >= 1f
                : cast is Player.UseChaosScytheBasic scythe && scythe.queueFinalSpin && ChaosStopwatch.Check(scythe.atkStopwatchID);
        }

        private static bool VineWaits()
        {
            if (_running == null || _running.Test.IsHostRole || _running._mode != "cast" || LateStrikes.Owing) return true;
            _running.NoteHeld();
            return false;
        }

        private void NoteHeld()
        {
            if (!_held) SyncRecorder.CastSlowed(0, true);
            _held = true;
        }

        protected override IEnumerator Play()
        {
            Say.Settled = true;
            GuestClaims.BelieveAll = true;
            yield return Load(Versus ? Arena.Scene : Scene);
            if (Versus) yield return Bell();
            Vector2 middle = SpellSweepProof.OpenPlace(Versus ? 0.5f * (Vector2)(Wizard(0).transform.position + Wizard(Guest).transform.position)
                : (Vector2)SceneThings.One<BossRoomEventHandler>().transform.Find("BossSpawnPosition").position);
            foreach (var type in Versus ? AtSomebody.Concat(Alone).ToArray() : Alone)
                yield return Only("strikes-" + type.Name, () => Step(type, middle));
            if (Versus) yield return Only(Between, () => BetweenTheBlows(middle));
            if (Versus) yield return Only(TakesOff, () => AsItTakesOff(middle));
            foreach (var type in ThatStrikeLate(Versus)) yield return Only("next-" + type.Name, () => NextCast(type, middle));
            foreach (var type in ThatFly) yield return Only("air-" + type.Name, () => InTheMiddle(type, middle));
            foreach (var type in ThatRunOut(Versus)) yield return Only("runs-out-" + type.Name, () => ToItsEnd(type, middle));
            foreach (var type in ThatStandThere) yield return Only("ahead-" + type.Name, () => StruckAhead(type, middle));
            yield return Only(Dashes, () => DashedAhead(middle));
            yield return Only(LongPicture, () => UntilMet(LongPicture, attempt => LungeInALongPicture(middle, attempt)));
            yield return Only(OtherButton, () => TheWordOfAnotherButton(middle));
            yield return Only(OnTheSpot, () => DashesOnTheSpot(middle));
            yield return Only(Stopped, () => HeldByTheHost(middle));
            Order("rest");
        }

        public override Func<IEnumerable<string>> StepNames => () => (Versus ? AtSomebody.Concat(Alone) : Alone).Select(type => "strikes-" + type.Name)
            .Concat(Versus ? new[] { Between, TakesOff } : new string[0]).Concat(ThatStrikeLate(Versus).Select(type => "next-" + type.Name))
            .Concat(ThatFly.Select(type => "air-" + type.Name)).Concat(ThatRunOut(Versus).Select(type => "runs-out-" + type.Name)).Concat(ThatStandThere.Select(type => "ahead-" + type.Name))
            .Concat(new[] { Dashes })
            .Concat(new[] { OnTheSpot })
            .Concat(new[] { LongPicture, OtherButton, Stopped });

        private IEnumerator NextCast(Type type, Vector2 middle)
        {
            yield return CastAndHit(type.Name + Then, middle, Versus && Array.IndexOf(AsSignature, type) >= 0 ? OutOfReach : (Vector2?)null);
            bool here = HasStruck();
            int struck = LateStrikes.Struck[0] - _struckBefore;
            Order("count", type.Name + Then);
            yield return Within(LimitSec, () => GuestSays() != "");
            bool tested = _nextBegan && here && GuestSays().EndsWith(",True", StringComparison.Ordinal);
            Check("next-" + type.Name, tested && GuestSays() == $"True,{struck},True,True",
                (tested ? "" : "nothing was tested: no signature right after the strike, or the copy was not held. ") + $"struck here {here}, next cast after it {_nextBegan}, late strikes {struck}; guest: {GuestSays()} (struck, late strikes, next cast, the copy was behind)");
        }

        private IEnumerator ToItsEnd(Type type, Vector2 middle)
        {
            yield return CastAndHit(type.Name + RunsOut, middle);
            bool here = HasStruck();
            int struck = LateStrikes.Struck[0] - _struckBefore;
            Order("count", type.Name + RunsOut);
            yield return Within(LimitSec, () => GuestSays() != "");
            bool tested = _isOut && !_hurt && here && GuestSays().EndsWith(",True,False", StringComparison.Ordinal);
            Check("runs-out-" + type.Name, tested && GuestSays() == $"True,{struck},True,False",
                (tested ? "" : "nothing was tested: the cast did not come to its end, or the copy was not held. ") + $"struck here {here}, over {_isOut}, hit {_hurt}, late strikes {struck}; guest: {GuestSays()} (struck, late strikes, the copy was held, hit)");
        }

        private IEnumerator Ready(string what, Vector2 middle)
        {
            Order("arm", what);
            yield return Until("both-have-it", LimitSec, () => GuestSays() == "ready" && HostSays("ready"));
            // Moved in the picture in which its stun ended, it had its sign of that 4.4 units apart on the two screens (landing-cut-versus 2026-12-31_20-22-00, 57.6 s).
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            yield return Wait(FreeSec);
            for (int slot = 0; slot < 2; slot++)
            {
                Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                PlaceEverywhere(Wizard(slot), middle + slot * Apart * Vector2.up);
            }
            yield return Wait(SettleSec);
        }

        private IEnumerator StruckAhead(Type type, Vector2 middle)
        {
            string what = type.Name + Ahead;
            yield return Ready(what, middle);
            Order("cast", what);
            yield return Within(LimitSec, () => GuestSays() == "struck");
            _guestStruck = GuestSays() == "struck";
            yield return Within(LimitSec, () => _hurt);
            yield return Wait(GoneSec);
            bool here = HasStruck();
            int stands = StandingNow(type);
            Order("count", what);
            yield return Within(LimitSec, () => GuestSays() != "");
            string[] said = GuestSays().Split(',');
            bool sounds = type != typeof(Player.UseThunderDrop) || said[0] != ""; // its clap; the storm of Mortal Coil sounds by itself
            bool tested = _guestStruck && _hurt && _held && !here && stands == 0 && said.Length == 5 && sounds;
            Check("ahead-" + type.Name, tested && said[1] == "" && said[3] == "0" && said[4] == "True",
                (tested ? "" : "nothing was tested: the host's wizard was not hit right before its strike, or the guest's had not struck, or was not heard. ")
                + $"struck here {here}, held {_held}, hit {_hurt}, standing here {stands}; guest: {GuestSays()} (a sound of the strike itself, one that is heard after the blow, things that stood there as it struck, now, hit)");
        }

        private IEnumerator BetweenTheBlows(Vector2 middle)
        {
            yield return CastAndHit(nameof(Player.UseBlazingBlitz) + BetweenBlows, middle);
            Order("count", nameof(Player.UseBlazingBlitz) + BetweenBlows);
            yield return Within(LimitSec, () => GuestSays() != "");
            bool met = _hurt && _bursts == BurstsThere && GuestSays().EndsWith(",True", StringComparison.Ordinal);
            Check(Between, met && GuestSays() == $"{_bursts},0,True",
                (met ? "" : "nothing was tested: the host's wizard was not hit after that burst, or the copy was not held. ") + $"hit {_hurt}, bursts here {_bursts}; guest: {GuestSays()} (bursts, closing blows, the copy was held)");
        }

        private IEnumerator Step(Type type, Vector2 middle)
        {
            yield return CastAndHit(type.Name, middle);
            bool here = HasStruck();
            int struck = LateStrikes.Struck[0] - _struckBefore;
            Order("count", type.Name);
            yield return Within(LimitSec, () => GuestSays() != "");
            string want = $"True,{struck},True,True";
            Check("strikes-" + type.Name, _hurt && here && GuestSays() == want,
                (_hurt && here ? "" : "nothing was tested: the host's wizard was not hit right after its strike. ") + $"struck here {here}, hit after it {_hurt}, late strikes {struck}; guest: {GuestSays()} (struck, late strikes, only made up for, hit)");
        }

        // The storm of Mortal Coil struck the guest's wizard in the very frame in which its stun from the coil ended. Its own screen let it go for 2 ms, the host's did not, so that the
        // stars were gone on one screen (landing-cut-versus 2026-12-31_05-37-47, 16.8 s; LEFT-ON-PURPOSE). Not the topic here: the guest stands out of its reach.
        private static readonly Vector2 OutOfReach = 6f * Vector2.left;

        private IEnumerator CastAndHit(string what, Vector2 middle, Vector2? friend = null)
        {
            Order("arm", what);
            yield return Until("both-have-it", LimitSec, () => GuestSays() == "ready" && HostSays("ready"));
            // Moved in the picture in which its stun ended, it had its sign of that 4.4 units apart on the two screens (landing-cut-versus 2026-12-31_20-22-00, 57.6 s).
            yield return Within(LimitSec, () => IsFree(Wizard(0)) && IsFree(Wizard(Guest)));
            yield return Wait(FreeSec);
            for (int slot = 0; slot < 2; slot++)
            {
                Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                PlaceEverywhere(Wizard(slot), middle + slot * (friend ?? Apart * Vector2.up));
            }
            yield return Wait(SettleSec);
            Order("cast", what);
            yield return Within(LimitSec, () => _runsOut ? _isOut : _then ? _nextBegan : _hurt);
            yield return Wait(SettleSec);
        }

        private void Check(string name, bool good, string what)
        {
            if (good) Test.Pass(name, what);
            else Test.Fail(name, what);
        }

        // The cast keeps its flags after its end, until the next one.
        private bool HasStruck()
        {
            if (_cast == null || !_began) return false;
            // A dash that ended by itself has let go of its ball. One that a blow ended still names it, though it is gone.
            if (_cast is Player.WaterDash dash) return !ReferenceEquals(Wizard(0).fsm.currentState, dash) && ReferenceEquals(dash.currentWB, null);
            // The first swirl comes with the cast.
            if (LateStrikes.KindOf(_cast) != null) return LateStrikes.Struck[0] >= _struckBefore + (_cast is Player.UseFlameSwirl ? 2 : 1);
            return _cast.skillExecuted;
        }

        // Both copies, every frame.
        protected override void Obey(string[] order, bool isNew, float now)
        {
            if (GameController.playerScripts == null || Wizard(0) == null || Wizard(Guest) == null) return;
            _mode = order[1];
            if (_mode == "rest")
            {
                ShortenLunges(false);
                ArcanaMeets.HoldsWord = null;
            }
            if (!_holds)
            {
                _holds = true;
                HoldThem();
            }
            if (!_counts)
            {
                _counts = true;
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(Player.UseBlazingBlitz), nameof(Player.UseBlazingBlitz.CreateUltBurst)), postfix: new HarmonyMethod(typeof(LandingCutProof), nameof(CountBurst)));
            }
            var wizard = Wizard(0);
            switch (_mode)
            {
                case TieArm:
                case TieCast:
                case TieCount:
                    ObeyTie(order, wizard);
                    break;
                case "arm":
                    // Nobody walks through the door here, and the boss must not come: a Heroic Leap met the ice boss (landing-cut 2026-12-29_01-24-56, 34.7 s).
                    if (!Versus && SceneThings.One<BossRoomEventHandler>() is BossRoomEventHandler room && room != null) room.GetComponent<Collider2D>().enabled = false;
                    var made = wizard.skillsDict.Values.FirstOrDefault(skill => skill.GetType().Name == order[2].TrimEnd('.', '&', '+', '>', '<', '^', '~', '%', '!', '='));
                    if (made == null || !IsFree(wizard)) return;
                    _type = made.GetType();
                    _between = order[2].EndsWith(BetweenBlows, StringComparison.Ordinal);
                    _then = order[2].EndsWith(Then, StringComparison.Ordinal);
                    _long = order[2].EndsWith(InALongPicture, StringComparison.Ordinal);
                    _leaves = order[2].EndsWith(AsItLeaps, StringComparison.Ordinal);
                    _takeOffs = _rocks = 0;
                    _crumbled = false;
                    ArcanaMeets.HoldsWord = _leaves && !Test.IsHostRole ? RockWordWaits : (Func<TargetCaught, bool>?)null;
                    _runsOut = _long || order[2].EndsWith(RunsOut, StringComparison.Ordinal);
                    ShortenLunges(_long);
                    _stoodStill = false;
                    _daggers.Clear();
                    _isOut = false;
                    _ahead = order[2].EndsWith(Ahead, StringComparison.Ordinal);
                    _dashes = order[2].EndsWith(ByDash + Ahead, StringComparison.Ordinal);
                    _dashPressed = _dashUp = false;
                    _nextUpAt = 0f;
                    _air = order[2].EndsWith(InTheAir + Then, StringComparison.Ordinal);
                    _stops = order[2].EndsWith(InMidAir, StringComparison.Ordinal);
                    _rises = order[2].EndsWith(Rises, StringComparison.Ordinal);
                    _roseAt = -1f;
                    _strayed = 0f;
                    _freed = _stopped = false;
                    _restSec = _tookIt = -1f;
                    _stopsBefore = WizardCopies.Stopped[0];
                    _setDownAt = _wentOff = -1f;
                    _flown = 0;
                    _pressSlot = _type == typeof(Player.WaterDash) ? Dash : _type == typeof(Player.UseChaosScytheBasic) ? Swing : Spell;
                    if (!ReferenceEquals(wizard.assignedSkills[_pressSlot], made))
                    {
                        wizard.AssignSkillSlot(_pressSlot, made.skillID, false, false);
                        return;
                    }
                    // A plain Heroic Leap: with the slow motion of a signature its dash lasts 0.03 s or 0.43, by one step of the physics, and the copy leapt off 0.3 s before the host's (2027-01-01_03-44-35, 17.7 s).
                    if ((_between || _ahead && _type != typeof(Player.UseHeroicLeap) && _type != typeof(Player.UseDragonBreath) || _long || _type == typeof(Player.UseChaosBall)) && !HasSignature(wizard, made, Spell)) return;
                    _signs = _then && Array.IndexOf(AsSignature, _type) >= 0;
                    if (_rises && !ReferenceEquals(wizard.assignedSkills[Dash], wizard.skillsDict["Dash"]))
                    {
                        wizard.AssignSkillSlot(Dash, "Dash", false, false);
                        return;
                    }
                    if (_signs && !ReferenceEquals(wizard.assignedSkills[Dash], wizard.skillsDict[NextId]))
                    {
                        wizard.AssignSkillSlot(Dash, NextId, false, false);
                        return;
                    }
                    if (_then && !HasSignature(wizard, _signs ? made : wizard.skillsDict[NextId], _signs ? Spell : NextSlot)) return;
                    _cast = made;
                    _bursts = 0;
                    _guestStruck = false;
                    _stoodThere = -1;
                    _heardStrike = _heardOn = "";
                    _pressed = _began = _hurt = _held = _nextPressed = _nextReleased = _nextBegan = _late = false;
                    _struckBefore = LateStrikes.Struck[0];
                    _owedBefore = LateStrikes.MadeUp[0];
                    for (int slot = 0; slot < 2; slot++) Wizard(slot).cooldownManager.ResetCooldowns();
                    Answer(order, "ready");
                    break;
                case "cast":
                    bool casts = ReferenceEquals(wizard.fsm.currentState, _cast);
                    if (casts) KeepBehind();
                    _began |= casts;
                    bool wasHurt = _hurt;
                    _hurt |= _began && wizard.fsm.currentStateName == (_leaves ? "Frozen" : "Hurt");
                    if (_hurt && !wasHurt && _ahead && !Test.IsHostRole) _heardOn = HeardNow();
                    _isOut |= _began && !casts;
                    if (_dashes && _isOut) _nextBegan |= wizard.fsm.currentState is Player.BaseDashState;
                    if (_runsOut) break;
                    if (_rises)
                    {
                        WatchTheSpot(wizard, casts);
                        break;
                    }
                    if (_then && _began && !_nextBegan && wizard.fsm.currentStateName == NextId)
                    {
                        _nextBegan = true;
                        _late |= !HasStruck(); // cut in the air, before it could be held
                    }
                    if (_stops)
                    {
                        if (!Test.IsHostRole || !casts || _hurt || _stopped || !BeginPlaces.Flies(wizard) || _flown++ == 0 || wizard.throwScript.percentComplete < BlowAt) break;
                        Blow(wizard);
                        _stopped = true;
                        SyncRecorder.StepApart("the host's wizard is held where it was hit in its leap, as by a body in its way");
                        WizardFlights.EndAt(wizard.throwScript, wizard.rigidbody2D.position);
                        break;
                    }
                    if (_leaves)
                    {
                        if (Test.IsHostRole && casts && !_hurt && ((Player.UseEarthRebound)_cast!).jumpStarted) Blow(wizard, ice: true);
                        break;
                    }
                    if (_ahead)
                    {
                        if (!Test.IsHostRole && _stoodThere < 0 && (HasStruck() || _type == typeof(Player.UseHeroicLeap)) && StandingNow(_type) is int there && there > 0)
                        {
                            _stoodThere = there;
                            _heardStrike = HeardNow();
                            Answer(order, "struck");
                        }
                        if (Test.IsHostRole && _began && casts && !_hurt && _held && _guestStruck && !_dashes) Blow(wizard);
                        break;
                    }
                    // A dash strikes as it ends: its wizard is out of it then.
                    if (Test.IsHostRole && !_then && _began && !_hurt && (_between ? _bursts >= BurstsThere : HasStruck()) && (casts || _cast is Player.WaterDash)) Blow(wizard);
                    break;
                case "count":
                    LetGo();
                    if (_held) SyncRecorder.CastSlowed(0, false);
                    if (_long)
                    {
                        var at = _daggers.Count > 0 ? _daggers[_daggers.Count - 1] : Vector2.zero;
                        if (!Test.IsHostRole) Answer(order, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2:F2},{3:F2}", _daggers.Count, _stoodStill, at.x, at.y));
                        break;
                    }
                    if (_rises)
                    {
                        if (!Test.IsHostRole) Answer(order, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2:F2}", _hurt, _nextBegan, _strayed));
                        break;
                    }
                    if (_stops)
                    {
                        if (!Test.IsHostRole) Answer(order, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2:F2},{3}", _held, _freed || _restSec >= 0f && WizardCopies.Stopped[0] > _stopsBefore, _tookIt, WizardCopies.Stopped[0] - _stopsBefore));
                        break;
                    }
                    if (_leaves)
                    {
                        if (!Test.IsHostRole) Answer(order, $"{_takeOffs},{_rocks},{_held && _crumbled},{_hurt}");
                        break;
                    }
                    if (_ahead)
                    {
                        if (!Test.IsHostRole) Answer(order, $"{_heardStrike},{_heardOn},{_stoodThere},{StandingNow(_type)},{_hurt}");
                        break;
                    }
                    if (_between)
                    {
                        if (!Test.IsHostRole) Answer(order, $"{_bursts},{LateStrikes.Struck[0] - _struckBefore},{_held}");
                        break;
                    }
                    if (_air)
                    {
                        if (!Test.IsHostRole) Answer(order, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0},{1},{2},{3:F2}", HasStruck(), _nextBegan, _held, _wentOff));
                        break;
                    }
                    if (_then)
                    {
                        if (!Test.IsHostRole) Answer(order, $"{HasStruck()},{LateStrikes.Struck[0] - _struckBefore},{_nextBegan},{_held || _late || LateStrikes.MadeUp[0] > _owedBefore}");
                        break;
                    }
                    if (!Test.IsHostRole) Answer(order, $"{HasStruck()},{LateStrikes.Struck[0] - _struckBefore},{_held || LateStrikes.MadeUp[0] > _owedBefore},{_hurt}"); // a leap can still be in the air as the news comes
                    if (!Test.IsHostRole && isNew) Plugin.Log.LogInfo($"[AUTOTEST] landing-cut {order[2]}: {LateStrikes.MadeUp[0]} strikes made up for so far");
                    break;
            }
        }

        // The host says when it is charged.
        private bool HasSignature(Player wizard, Player.SkillState made, int at)
        {
            var arcana = wizard.assignedSkills.Select(PlayerConfigSync.ArcanaOf).ToArray();
            // Blazing Blitz was still the signature of between-UseBlazingBlitz: it took the meter, and no other could follow (landing-cut-versus 2026-12-31_07-22-09 and 19-30-22).
            if (!arcana[at].Signature || arcana[at].Id != made.skillID || arcana.Where((one, i) => i != at && one.Signature).Any())
            {
                // The game has one signature.
                for (int i = 0; i < arcana.Length; i++)
                    if (i != at && arcana[i].Signature) arcana[i] = new RunArcana { Id = arcana[i].Id, Upgraded = arcana[i].Upgraded };
                Wardrobe.Put(arcana, at, new RunArcana { Id = made.skillID, Signature = true, Upgraded = true });
                PlayerConfigSync.GiveArcana(wizard, arcana, PlayerConfigSync.ArcanaOf(wizard.stockSkill));
                return false;
            }
            if (Test.IsHostRole && !wizard.overdriveReady) wizard.OverdriveProgress = 100f;
            return wizard.overdriveReady;
        }

        private const float IceSec = 0.6f;

        private static void Blow(Player wizard, bool ice = false)
        {
            var by = Wizard(Guest);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "LandingCut", damage = 1, canHitStun = !ice, hitStunDurationModifier = ice ? 0f : 1f, attackerPosition = by.transform.position,
                elementType = ice ? ElementType.Water : default(ElementType), freezeChance = ice ? 1e6f : 0f, freezeDuration = ice ? IceSec : 0f,
            }, by, ice); // true: the chance is not lessened (MomentHooks)
        }

        private InputState Poll()
        {
            var state = new InputState { AimVector = Vector2.up };
            string button = InputCapture.GameplayActions[_pressSlot];
            float now = Time.unscaledTime;
            if (_mode == TieCast || _mode == TieCount)
            {
                if (Test.IsHostRole && Own != null) PollTie(state, now);
                return state;
            }
            if (_releaseAt >= 0f)
            {
                // A charged swing goes off by itself.
                bool held = now < _releaseAt && !(Own != null && Own.fsm.currentState is Player.NegMeleeState swing && swing.holdReleased);
                (held ? state.HeldButtons : state.ReleasedButtons).Add(button);
                if (!held) _releaseAt = -1f;
            }
            else if (Test.IsHostRole && _mode == "cast" && !_dashPressed && (_dashes && _held && _guestStruck && _nextUpAt <= 0f || _rises && _hurt && Own != null && IsFree(Own)))
            {
                _dashPressed = true;
                _nextUpAt = now + TapSec;
                state.PressedButtons.Add(InputCapture.GameplayActions[Dash]);
                state.HeldButtons.Add(InputCapture.GameplayActions[Dash]);
            }
            else if (_dashPressed && !_dashUp)
            {
                _dashUp = now >= _nextUpAt;
                (_dashUp ? state.ReleasedButtons : state.HeldButtons).Add(InputCapture.GameplayActions[Dash]);
            }
            else if (Test.IsHostRole && _mode == "cast" && _then && _began && !_nextPressed && HasStruck())
            {
                _nextPressed = true;
                _nextUpAt = now + TapSec; // not one picture: in quick ones that is 8 ms, and no signature came of it
                state.PressedButtons.Add(InputCapture.GameplayActions[NextSlot]);
                state.HeldButtons.Add(InputCapture.GameplayActions[NextSlot]);
            }
            else if (_nextPressed && !_nextReleased && now < _nextUpAt) state.HeldButtons.Add(InputCapture.GameplayActions[NextSlot]);
            else if (_nextPressed && !_nextReleased)
            {
                _nextReleased = true;
                state.ReleasedButtons.Add(InputCapture.GameplayActions[NextSlot]);
            }
            else if (Test.IsHostRole && _mode == "cast" && !_pressed && GameController.playerScripts != null && Own != null && IsFree(Own))
            {
                _pressed = true;
                state.PressedButtons.Add(button);
                state.HeldButtons.Add(button);
                _releaseAt = now + (_pressSlot == Swing ? ChargeSec : TapSec);
            }
            return state;
        }

        protected override void Judge(bool isHost) { } // the host asks the guest on the way
    }
}
#endif
