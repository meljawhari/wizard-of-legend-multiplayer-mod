#if DEBUG
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // moment-edge          in the hub
    // moment-edge-versus   in the arena
    // Faults of one frame that the random player found (moments-random, seed 1, 2026-12-28_12-35-13), each brought about on purpose:
    //   held-first     The guest holds its fire ball during a fire arc and taps its swing right after the ball has begun. Its own wizard ends the arc a
    //                  moment sooner than the host's. The host's must throw the ball too, and not swing.
    //   met-held       the taps did wait on the host, else held-first says nothing.
    //   ice-holds      The host puts the guest's wizard into ice, and the guest presses as the ice begins. The ice stays, and nothing is cast.
    //   met-ice        those presses were made.
    //   slow-goes-on   A slow motion on both screens. The host opens and closes its menu meanwhile: the slow motion lasts as long as it would have.
    //   menu-goes-on   Each player's wizard turns to ice, and that player opens the pause menu at once: behind it the own wizard thaws, as on the other screens.
    //
    // Without the fix: in PauseSyncPatch.cs, KeepWorldRunning, skip the own wizard again (i == InputCapture.LocalSlot). Expected then: menu-goes-on fails with
    // "still in ice" for both.
    // Without the fix: in Network/PressQueue.cs, WaitsForHeld, begin with "return false;". Expected then: held-first fails with swings on the host, and met-held.
    // Without the fix: in Network/PlayerStateSync.cs, MeetInput, ask only for the state and not for the one that is queued. Expected then: ice-holds fails in
    // some of the rounds.
    // Without the fix: in Network/PausedPace.cs, GoesOnWith, begin with "return Full;". Expected then: slow-goes-on fails with about 0.2 s.
    [Scenario("moment-edge")]
    [Scenario("moment-edge-versus")]
    internal sealed class MomentEdgeProof : SweepSession, IAutoTestScenario
    {
        private const string HeldStage = "held", IceStage = "ice", SlowStage = "slow", MenuStage = "menu";
        private const int Tapped = 0, First = 2, Held = 3; // of the default loadout: a swing, Fire Arc, Fireball
        private const float EarlySec = 0.05f, TapSec = 0.1f, ShortTapSec = 0.04f; // EarlySec below PressQueue.TapMs
        private const int HeldRounds = 6, IceRounds = 10, Numbers = 7;
        private const float LimitSec = 150f, SettleSec = 1f, VersusIce = 0.375f; // VersusIce: of its usual time, the game's own rule
        private static float LeastIceSec => 0.75f * MomentHooks.FreezeSec * (GameController.pvpOn ? VersusIce : 1f);
        private const float SlowSec = 1.2f, SlowPace = 0.05f, OpenAfterSec = 0.2f, CloseAfterSec = 0.5f;
        private const float MenuSec = 1.5f; // longer than the ice
        private const int NoIce = 0, StillIce = 1, Thawed = 2;

        private enum Step { Rest, Arc, Ball, Tap, LetGo }

        private static int _waits;
        private static ushort _lastWait;
        private readonly int[] _casts = new int[InputState.Skills];
        private Player? _watched;
        private string _stage = "";
        private Step _step;
        private int _rounds, _icePresses, _iceCasts, _iced;
        private float _downAt, _iceSince, _iceDown = -1f, _shortestIce = 99f, _wholeArc;
        private bool _wasIce, _pressedInIce;
        private float _slowSince, _slowFor, _menuAt = -1f;
        private int _behindMenu, _guestBehindMenu; // NoIce ...
        private int _balls, _swings;
        private int[] _guest = new int[0], _guestIce = new int[0];

        public MomentEdgeProof(IScenarioHost test) : base(test, test.ScenarioName.EndsWith("-versus", StringComparison.Ordinal))
        {
            _waits = _lastWait = 0;
            if (test.IsHostRole)
                F4Patches.Harmony.Patch(AccessTools.Method(typeof(PressQueue), nameof(PressQueue.WaitsForHeld)),
                    postfix: new HarmonyMethod(typeof(MomentEdgeProof), nameof(CountWaits)));
            else InputCapture.SetScriptedProvider(Poll);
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
            Order(HeldStage);
            yield return Within(LimitSec, () => Said().Length == Numbers && Said()[0] >= HeldRounds);
            yield return Wait(SettleSec);
            _balls = _casts[Held];
            _swings = _casts[Tapped];
            _guest = Said();

            Order(IceStage);
            yield return Wait(SettleSec);
            for (int round = 0; round < IceRounds; round++)
            {
                yield return Within(5f, () => IsFree(Wizard(Guest)));
                if (MomentHooks.Apply(MomentThing.Freeze, Guest)) _iced++;
                yield return Wait(2f * MomentHooks.FreezeSec);
            }
            yield return Wait(SettleSec);
            _guestIce = Said();

            Order(SlowStage);
            yield return Within(5f, () => _slowSince > 0f);
            yield return Wait(OpenAfterSec);
            GameUI.TogglePause();
            yield return Wait(CloseAfterSec - OpenAfterSec);
            yield return Until("menu closed", 10f, () =>
            {
                if (GameUI.pauseMenu.gameObject.activeSelf) GameUI.TogglePause(); // does nothing before the menu has the focus
                return !GameUI.pauseMenu.gameObject.activeSelf;
            });
            yield return Within(3f * SlowSec, () => _slowFor > 0f);
            yield return Wait(SettleSec);

            // One after the other: with both menus open the world stands still.
            Order(MenuStage);
            yield return Wait(SettleSec);
            foreach (int slot in new[] { Guest, 0 })
            {
                yield return Within(5f, () => IsFree(Wizard(slot)));
                MomentHooks.Apply(MomentThing.Freeze, slot);
                yield return Wait(MenuSec + 2f * SettleSec);
            }
            _guestBehindMenu = Said().Length == Numbers ? Said()[Numbers - 1] : NoIce;
        }

        // The guest's rounds, balls, swings, presses in ice, casts in ice, shortest ice in ms.
        private int[] Said()
        {
            string says = GuestSays();
            return says == "" ? new int[0] : says.Split(',').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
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
                    int button = Array.IndexOf(wizard.assignedSkills, skill);
                    if (_stage == HeldStage && button >= 0 && button < _casts.Length) _casts[button]++;
                    if (_stage == IceStage) _iceCasts++;
                };
            }
            _stage = order[1];
            if (_stage == SlowStage)
            {
                if (isNew)
                {
                    TimeScaleController.SetTimeScaleDelayOverRealTime(SlowSec, SlowPace, false, true);
                    _slowSince = now;
                }
                else if (_slowFor == 0f && !PauseSync.InSlowMotion) _slowFor = now - _slowSince;
            }
            if (_stage == MenuStage) WatchBehindMenu(now);
            if (Test.IsHostRole) return;
            if (_stage == IceStage) WatchIce(now);
            Answer(order, string.Join(",", new[] { _rounds, _casts[Held], _casts[Tapped], _icePresses, _iceCasts, (int)(1000f * _shortestIce), _behindMenu }
                .Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray()));
        }

        private void WatchBehindMenu(float now)
        {
            if (Own == null || Own.fsm == null || GameUI.pauseMenu == null) return;
            bool ice = Own.fsm.currentStateName == "Frozen", open = GameUI.pauseMenu.gameObject.activeSelf;
            if (_menuAt < 0f)
            {
                if (!ice) return;
                _menuAt = now;
                _behindMenu = StillIce;
                if (!open) GameUI.TogglePause();
            }
            else if (now - _menuAt < MenuSec)
            {
                if (open && !ice) _behindMenu = Thawed;
            }
            else if (open) GameUI.TogglePause();
        }

        // Guest: how long its own wizard stands in ice.
        private void WatchIce(float now)
        {
            bool ice = Own.fsm.currentStateName == "Frozen";
            if (ice && !_wasIce) _iceSince = now;
            if (!ice && _wasIce) _shortestIce = Mathf.Min(_shortestIce, now - _iceSince);
            _wasIce = ice;
        }

        private InputState Poll()
        {
            var state = new InputState();
            if (GameController.playerScripts == null || Wizard(0) == null || Own == null || Own.fsm == null) return state;
            state.AimVector = Own.transform.position.x < Wizard(0).transform.position.x ? Vector2.left : Vector2.right; // not at the host
            float now = Time.unscaledTime;
            if (_stage == HeldStage) PlayHeld(state, now);
            else if (_stage == IceStage) PlayIce(state, now);
            return state;
        }

        private void PlayHeld(InputState state, float now)
        {
            var arc = Own.assignedSkills[First];
            var ball = Own.assignedSkills[Held];
            if (arc == null || ball == null) return;
            bool inArc = ReferenceEquals(Own.fsm.currentState, arc);
            switch (_step)
            {
                case Step.Rest:
                    if (_rounds >= HeldRounds || !IsFree(Own) || !arc.cooldownRef.Ready || !ball.cooldownRef.Ready) return;
                    _wholeArc = arc.cancelThreshold;
                    Press(state, First, now);
                    _step = Step.Arc;
                    return;
                case Step.Arc:
                    if (now < _downAt + ShortTapSec)
                    {
                        Hold(state, First);
                        return;
                    }
                    LetGo(state, First);
                    _downAt = 0f;
                    _step = Step.Ball;
                    return;
                case Step.Ball:
                    if (ReferenceEquals(Own.fsm.currentState, ball))
                    {
                        arc.cancelThreshold = _wholeArc;
                        Hold(state, Held);
                        Press(state, Tapped, now);
                        _step = Step.Tap;
                        return;
                    }
                    if (!inArc && IsFree(Own)) // the arc ended without it: another try
                    {
                        arc.cancelThreshold = _wholeArc;
                        if (_downAt > 0f) LetGo(state, Held);
                        _step = Step.Rest;
                        return;
                    }
                    if (_downAt > 0f) Hold(state, Held);
                    else if (inArc && arc.skillExecuted) Press(state, Held, now);
                    // It is through a moment before the host's.
                    if (inArc && _downAt > 0f && UntilFree(Own, arc, _wholeArc) <= EarlySec)
                    {
                        Diagnostics.SyncRecorder.StepApart("the own cast is over sooner");
                        arc.cancelThreshold = 0f;
                    }
                    return;
                case Step.Tap:
                    Hold(state, Held);
                    if (now < _downAt + TapSec) Hold(state, Tapped);
                    else
                    {
                        LetGo(state, Tapped);
                        _step = Step.LetGo;
                    }
                    return;
                case Step.LetGo:
                    LetGo(state, Held);
                    _rounds++;
                    _step = Step.Rest;
                    return;
            }
        }

        // Every other time a frame sooner: as the blow is shown, and as the ice is there.
        private void PlayIce(InputState state, float now)
        {
            if (_iceDown >= 0f)
            {
                if (now < _iceDown + ShortTapSec) Hold(state, Tapped);
                else
                {
                    LetGo(state, Tapped);
                    _iceDown = -1f;
                }
                return;
            }
            bool ice = Own.fsm.currentStateName == "Frozen", comes = Own.fsm.queuedState == "Frozen";
            if (!ice && !comes) _pressedInIce = false;
            if (_pressedInIce || !(ice || comes && _icePresses % 2 == 0)) return;
            _pressedInIce = true;
            _icePresses++;
            Press(state, Tapped, now);
            _iceDown = now;
        }

        // Until this cast can be cut short (s).
        private static float UntilFree(Player wizard, Player.SkillState cast, float threshold)
        {
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            return (threshold - shown.normalizedTime) * shown.length;
        }

        private void Press(InputState state, int skill, float now)
        {
            state.PressedButtons.Add(InputCapture.GameplayActions[skill]);
            Hold(state, skill);
            _downAt = now;
        }

        private static void Hold(InputState state, int skill) => state.HeldButtons.Add(InputCapture.GameplayActions[skill]);
        private static void LetGo(InputState state, int skill) => state.ReleasedButtons.Add(InputCapture.GameplayActions[skill]);

        protected override void Judge(bool isHost)
        {
            if (!isHost) return; // the host asks the guest
            const string Silent = "the guest did not answer";
            bool heard = _guest.Length == Numbers, heardIce = _guestIce.Length == Numbers;
            Decide("held-first", heard && _guest[1] >= HeldRounds && _balls == _guest[1] && _swings == _guest[2],
                heard ? $"balls: {_guest[1]} on the guest's screen, {_balls} on the host's; swings: {_guest[2]} and {_swings}" : Silent);
            Decide("met-held", _waits >= HeldRounds / 2, $"{_waits} taps waited on the host, expected {HeldRounds / 2}");
            Decide("ice-holds", heardIce && _guestIce[4] == 0 && _guestIce[5] >= 1000f * LeastIceSec,
                heardIce ? $"{_guestIce[4]} casts on the guest's screen, shortest ice {_guestIce[5]} ms, expected {1000f * LeastIceSec:F0}" : Silent);
            Decide("met-ice", heardIce && _iced >= IceRounds / 2 && _guestIce[3] >= IceRounds / 2, heardIce ? $"{_iced} times in ice, {_guestIce[3]} presses" : Silent);
            Decide("slow-goes-on", _slowFor >= 0.9f * SlowSec && _slowFor <= 1.5f * SlowSec, $"{_slowFor:F2} s of {SlowSec} s");
            Decide("menu-goes-on", _behindMenu == Thawed && _guestBehindMenu == Thawed, $"host: {Behind(_behindMenu)}, guest: {Behind(_guestBehindMenu)}");
        }

        private static string Behind(int seen) => seen == Thawed ? "free again behind the menu" : seen == StillIce ? "still in ice" : "never in ice";

        private void Decide(string name, bool good, string detail)
        {
            if (good) Test.Pass(name, detail);
            else Test.Fail(name, detail);
        }
    }
}
#endif
