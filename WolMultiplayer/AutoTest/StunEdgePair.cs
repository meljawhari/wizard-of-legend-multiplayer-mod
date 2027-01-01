#if DEBUG
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A step of stun-edge and stun-edge-versus: the first guest's own stun is over a little later than the host's, as with a longer way between them, and its player dashes in the
    // last moment of it and casts a fire ball 33 ms later, just after it. The host's wizard stands at both presses. What the host says of them comes only after the second one.
    //   two-buttons   three times: the dash, and then the ball, on each of the three screens. And each time the first press met the stun, the second one did not, and nothing had
    //                 been said of the first by then. Else that try counts for nothing and comes again. The host says itself whether the dash met its wizard's stun: once the blow
    //                 was 75 ms late on the guest's screen and the host's own stun 60 ms longer, both were over at the same moment, and all three screens rightly had the ball
    //                 alone (2026-12-30_16-06-50, 82.8 s). If the screens do not agree then, it is a fault all the same.
    //                 The ball's button is held until the ball is there, as a player holds it: pressed in a dash, it is cast only if it is still down as the dash is over. The dash
    //                 comes as late as the host's word, 116 ms after its press, and 150 ms once the test's game had stood still for 100 ms. Let go after 0.5 s the button was up
    //                 some 25 ms before the end of that dash, and no screen had the ball (2026-12-30_19-21-31, 56.9 s).
    //   second-held   the same once more, but the ball is let go 0.43 s after its press. As the dash comes late to its player, that button is up before the dash is over, and yet the ball
    //                 comes on all screens, as it would have after a dash at once: the button counts for as long as it was held, from the moment on in which the wizard felt it. A
    //                 try in which the ball came while the button was still down tested nothing. And then with a tap of 0.1 s: the dash alone, for no press is made longer than it was.
    //   pair-signature  as two-buttons, but the second button is the signature, which is ready. It cuts an arcana short that stands on the ground, but the game begins none in the air: the
    //                 host's wizard dashed first, and its player saw the signature alone, up to 5 units away for 4 s (moments-random-fight 2026-12-30_20-48-26, 224.5 s).
    //   pair-signature-in-stun  the same with the signature a picture after the dash, while its player's wizard is still in its stun, as in that run: there it ends the stun.
    //   tapped-signature  no stun: a dash, and a picture later the signature, which is ready. Tapped for 0.08 s it is over before the dash is, so no screen has a signature: it was on all but
    //                 its player's (moments-random-fight 2026-12-31_01-03-25, 227.3 s). And then held: the signature after the dash on all screens.
    // (moments-random-fight 2026-12-30_09-21-49, 56.6 s, and 2026-12-29_19-04-59, 56.9 s: an Earth Dash for all others, and a Tele Strike at once for its own player)
    // Without the fix: in Network/OwnPresses.cs, MustWait, begin with "return false;". Expected then: two-buttons fails with "ball" alone on its player's screen.
    //                  In OwnActionPrediction.BeforeButtons, pass 0 in place of InTheAir(__instance). Expected then: pair-signature fails with "signature" alone on its player's screen.
    //                  Leave out "|| signs" there. Expected then: pair-signature-in-stun fails in the same way.
    //                  In Released there, return before "_held = _stretched = true;". Expected then: second-held fails with "dash" alone on all screens.
    //                  In InputState.ToSign: "=> Signed(0, 1, skill);". Expected then: tapped-signature fails with "signature" on the host's screen after the tap.
    internal sealed partial class StunEdgeProof
    {
        private const string Pair = "pair", PairHeld = "pair-held", PairTap = "pair-tap", PairOver = "pair-over", BallCast = "ball ", PairSign = "pair-sign", PairSignIn = "pair-sign-in", PairSignTap = "pair-sign-tap", PairSignHeld = "pair-sign-held", SignCast = "signature ", DashAlone = "dash ", DashThenBall = DashAlone + BallCast, AsMeant = "as meant";
        private const int PairLaps = 3;
        private const float PairSpeed = 0.7f, PairFrom = 0.9f /* of the picture of the stun */, PairGapSec = 0.033f, PairNewsSec = 0.06f, PairHeldSec = 1f, PairLetGoSec = 0.43f, PairTapSec = 0.1f, PairSignTapSec = 0.08f;

        private static bool _pairHolds; // the first guest: what the host says of its presses waits
        private static bool _pairLooks, _pairInStun; // the host: the dash met its wizard's stun
        private static int _pairLeftOut;
        private int _pairPress;         // the next one: 1 the dash, 2 the ball, 0 none
        private bool _pairDown, _pairStunned, _pairSlow, _pairMet;
        private float _pairFirst, _pairSecond;
        private int _pairBefore, _pairMeets; // the last: tries of the host that had their moment
        private string _pairCasts = "", _pairWrong = "", _pairKind = Pair;
        private string _pairTimes = ""; // for the log: the states of that wizard on this screen, and its buttons on its own, in ms since the first of them
        private float _pairZero;
        private string _pairState = "";
        private bool _pairDownAsBall; // the ball began while its button was down

        private IEnumerator PlayPair()
        {
            _pairWrong = "";
            _pairMeets = 0;
            _pairKind = Pair;
            for (int lap = 1; lap <= PairLaps; lap++) yield return UntilMet("two-buttons", TryPair);
            Check("two-buttons", _pairWrong == "" && _pairMeets == PairLaps, _pairWrong != "" ? _pairWrong : _pairMeets == PairLaps
                ? $"the dash and then the ball on all screens, {PairLaps} times" : $"nothing was tested in {PairLaps - _pairMeets} of {PairLaps} times");
        }

        private IEnumerator PlayHeldPair()
        {
            _pairWrong = "";
            _pairMeets = 0;
            foreach (string kind in new[] { PairHeld, PairTap })
            {
                _pairKind = kind;
                yield return UntilMet("second-held", TryPair);
            }
            Check("second-held", _pairWrong == "" && _pairMeets == 2, _pairWrong != "" ? _pairWrong : _pairMeets == 2
                ? "held for 0.43 s the ball came after the dash on all screens, and tapped it did not" : $"nothing was tested in {2 - _pairMeets} of 2 times");
        }

        private IEnumerator PlayPairSignature() => PlaySignature("pair-signature", PairSign);
        private IEnumerator PlayPairSignatureInStun() => PlaySignature("pair-signature-in-stun", PairSignIn);
        private bool PairSigns => _pairKind == PairSign || _pairKind == PairSignIn || PairIsFree;
        private bool PairIsFree => _pairKind == PairSignTap || _pairKind == PairSignHeld; // no blow, and nothing of the host is held back

        private IEnumerator PlayTappedSignature()
        {
            _pairWrong = "";
            _pairMeets = 0;
            foreach (string kind in new[] { PairSignTap, PairSignHeld })
            {
                _pairKind = kind;
                yield return UntilMet("tapped-signature", TryPair);
            }
            Check("tapped-signature", _pairWrong == "" && _pairMeets == 2, _pairWrong != "" ? _pairWrong : _pairMeets == 2
                ? "tapped in a dash the signature came on no screen, and held it came after the dash on all of them" : $"nothing was tested in {2 - _pairMeets} of 2 times");
        }

        private IEnumerator PlaySignature(string step, string kind)
        {
            _pairWrong = "";
            _pairMeets = 0;
            _pairKind = kind;
            for (int lap = 1; lap <= PairLaps; lap++) yield return UntilMet(step, TryPair);
            Check(step, _pairWrong == "" && _pairMeets == PairLaps, _pairWrong != "" ? _pairWrong : _pairMeets == PairLaps
                ? $"the dash and then the signature on all screens, {PairLaps} times" : $"nothing was tested in {PairLaps - _pairMeets} of {PairLaps} times");
        }

        private IEnumerator TryPair(Attempt attempt)
        {
            yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
            IntoTheOpen();
            yield return Wait(SettleSec);
            Order("arm"); // a new number
            yield return Within(LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready");
            if (PairSigns)
            {
                Order(DashGive);
                yield return Within(LimitSec, () =>
                {
                    Wizard(Guest).OverdriveProgress = 100f;
                    return AllSay("ready");
                });
            }
            _pairInStun = false;
            _pairLooks = true;
            Order(_pairKind);
            yield return Within(LimitSec, () => AllSay("ready"));
            if (!PairIsFree) Strike();
            yield return Wait(2f * SettleSec);
            Order(PairOver);
            yield return Within(LimitSec, () => AllAnswer);
            _pairLooks = false;
            if (_pairInStun && _hostAnswer == GuestSays(Friend) && GuestSays() == _hostAnswer + AsMeant)
            {
                attempt.Miss($"the host's wizard was still in its stun as the dash came, and every screen has \"{_hostAnswer}\"");
                yield break;
            }
            if (!GuestSays().EndsWith(AsMeant))
            {
                attempt.Miss($"its player's screen: {GuestSays()}");
                yield break;
            }
            _pairMeets++;
            string wanted = _pairKind == PairTap || _pairKind == PairSignTap ? DashAlone : PairSigns ? DashAlone + SignCast : DashThenBall;
            if (_hostAnswer != wanted || GuestSays() != wanted + AsMeant || GuestSays(Friend) != wanted)
                _pairWrong += $"{_pairKind}: host \"{_hostAnswer}\", its player \"{GuestSays()}\", other guest \"{GuestSays(Friend)}\"; ";
        }

        private static bool LeaveOutOwnFate(StunnedInput __instance)
        {
            if (!_pairHolds || !ReferenceEquals(__instance, PlayerStateSync.StunsOf(NetManager.OwnSlot))) return true;
            _pairLeftOut++;
            return false;
        }

        // Host: these presses meet a wizard that takes none.
        private static void SeePressInStun(PressQueue __instance, HashSet<string> __0)
        {
            if (_pairLooks && ReferenceEquals(__instance, ((PressQueue[])Queues.GetValue(null))[Guest]) && __0.Contains(InputCapture.GameplayActions[Dash])) _pairInStun = true;
        }

        private void PairCast(int skill)
        {
            if (skill == Dash) _pairCasts += DashAlone;
            else if (skill == Fireball)
            {
                _pairCasts += BallCast;
                _pairDownAsBall = _pairPress != 0;
            }
            else if (skill == CutSlot) _pairCasts += Wizard(Guest).assignedSkills[skill].isUltimate ? SignCast : "its plain arcana ";
        }

        // True: the order was one of this step.
        private bool ObeyPair(string[] order, bool isNew, float now)
        {
            bool pair = order[1] == Pair || order[1] == PairHeld || order[1] == PairTap || order[1] == PairSign || order[1] == PairSignIn
                || order[1] == PairSignTap || order[1] == PairSignHeld;
            if (!pair && order[1] != PairOver) return false;
            var wizard = Wizard(Guest);
            if (isNew) DummiesAside(order[1] != PairOver);
            bool mine = InputCapture.LocalSlot == Guest;
            if (isNew && pair)
            {
                _pairKind = order[1];
                _pairDownAsBall = false;
                _pairTimes = _pairState = "";
                _pairZero = 0f;
                _pairCasts = "";
                _pairDown = _pairStunned = _pairMet = false;
                _pairFirst = _pairSecond = 0f;
                _pairLeftOut = 0;
                _pairHolds = mine && !PairIsFree;
                _pairPress = mine ? 1 : 0;
                if (_pairHolds) SyncRecorder.StepApart("the host's word on a press is heard late");
            }
            if (mine && pair)
            {
                bool stunned = wizard.fsm.currentStateName == "Hurt";
                if (stunned != _pairSlow)
                {
                    _pairSlow = stunned;
                    if (stunned) SyncRecorder.StunSlowed(Guest, true);
                    else
                    {
                        wizard.anim.speed = 1f;
                        SyncRecorder.StunSlowed(Guest, false);
                    }
                }
                if (stunned) wizard.anim.speed = PairSpeed;
                _pairStunned |= stunned;
                if (_pairSecond > 0f && now - _pairSecond >= PairNewsSec) _pairHolds = false;
            }
            if (pair) PairNote(wizard.fsm.currentStateName, now);
            if (pair) AnswerNow(order, "ready");
            else if (isNew)
            {
                _pairHolds = false;
                _pairPress = 0;
                Plugin.Log.LogInfo($"[AUTOTEST] {_pairKind}: {_pairTimes}(ms)");
                AnswerNow(order, _pairCasts + (!mine ? "" : _pairMet ? _pairKind == PairHeld && _pairDownAsBall ? "the ball's button was still down" : AsMeant : PairIsFree ? "the dash was over first" : !_pairStunned ? "no stun" : _pairFirst == 0f ? "no press in the stun" : "the host had answered"));
            }
            return true;
        }

        // For the log: when that wizard's state changed here.
        private void PairNote(string state, float now)
        {
            if (state == _pairState) return;
            _pairState = state;
            PairSay(state, now);
        }

        private void PairSay(string what, float now)
        {
            if (_pairZero == 0f) _pairZero = now;
            _pairTimes += $"{what} {(now - _pairZero) * 1000f:F0}, ";
        }

        // Each screen, in co-op: nobody is there for the ball. The word on the presses is held back here and the places are not, so the wizard is led after the host's until its dash is repeated, and
        // its ball begins up to 0.5 units further on. It met one of the hub's dummies more or fewer than the host's, and burst elsewhere (2026-12-30_21-04-14, 28.8, 35.0 and 52.8 s).
        // In a game the word and the places come in one message.
        private readonly List<TrainingDummy> _dummiesAside = new List<TrainingDummy>();

        private void DummiesAside(bool aside)
        {
            foreach (var dummy in _dummiesAside)
                if (dummy != null && dummy.hurtBoxCollider != null) dummy.hurtBoxCollider.enabled = true;
            _dummiesAside.Clear();
            if (!aside) return;
            foreach (var dummy in SceneThings.All<TrainingDummy>())
            {
                if (dummy.hurtBoxCollider == null || !dummy.hurtBoxCollider.enabled) continue;
                dummy.hurtBoxCollider.enabled = false;
                _dummiesAside.Add(dummy);
            }
        }

        // The first guest's buttons in this step.
        private void PollPair(InputState state, float now)
        {
            int second = PairSigns ? CutSlot : Fireball;
            bool inStun = _pairKind == PairSignIn;
            void Down(int button, bool first)
            {
                if (first) state.PressedButtons.Add(InputCapture.GameplayActions[button]);
                state.HeldButtons.Add(InputCapture.GameplayActions[button]);
            }
            if (_pairPress == 1 && Own != null && Own.fsm.currentStateName == "Hurt" && Own.anim.GetCurrentAnimatorStateInfo(0) is var picture
                && IsHurtPicture(picture) && picture.normalizedTime >= PairFrom)
            {
                _pairPress = 2;
                _pairFirst = now;
                _pairDown = true;
                PairSay("dash pressed", now);
                _pairBefore = _pairLeftOut;
                Down(Dash, true);
                return;
            }
            bool dashes = Own != null && Own.fsm.currentState is Player.BaseDashState;
            if (_pairPress == 1 && PairIsFree && Own != null && IsFree(Own))
            {
                _pairPress = 2;
                _pairFirst = now;
                _pairDown = true;
                PairSay("dash pressed", now);
                Down(Dash, true);
                return;
            }
            if (_pairDown)
            {
                if (now - _pairFirst < TapSec) Down(Dash, false);
                else
                {
                    _pairDown = false;
                    state.ReleasedButtons.Add(InputCapture.GameplayActions[Dash]);
                }
            }
            if (_pairPress == 2 && Own != null && (PairIsFree ? now > _pairFirst && (dashes || now - _pairFirst > PairSignTapSec) : inStun ? now > _pairFirst && Own.fsm.currentStateName == "Hurt" : now - _pairFirst >= PairGapSec && IsFree(Own)))
            {
                _pairPress = 3;
                _pairSecond = now;
                PairSay("ball pressed", now);
                _pairMet = PairIsFree ? dashes : _pairHolds && (inStun || _pairLeftOut > _pairBefore); // a picture after the first the host has mostly said nothing yet that could be held back
                Down(second, true);
            }
            else if (_pairPress == 3)
            {
                if (_pairKind == PairSignTap ? now - _pairSecond < PairSignTapSec : _pairKind == PairHeld ? now - _pairSecond < PairLetGoSec : _pairKind == PairTap ? now - _pairSecond < PairTapSec : now - _pairSecond < PairHeldSec && !_pairCasts.Contains(PairSigns ? SignCast : BallCast)) Down(second, false);
                else
                {
                    _pairPress = 0;
                    if (_pairKind == PairSignTap) _pairMet &= dashes;
                    PairSay("ball let go", now);
                    state.ReleasedButtons.Add(InputCapture.GameplayActions[second]);
                }
            }
        }
    }
}
#endif
