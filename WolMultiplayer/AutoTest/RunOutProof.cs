#if DEBUG
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // run-out / run-out-versus: a guest fires its fire arc to the right (one press fires all its arcs) and ends the cast by a short
    // step upwards, taken after the last arc: its stick is let go as soon as its wizard has run. On the host and on the other guest the copy casts at half speed (on a
    // busy computer, or at 20 frames a second, it is behind by a little, with the same result), so the step is over long
    // before the copy is far enough to run.
    //   all-fired        the fire arc was cast and ran out of arcs
    //   stepped-out      the guest's own wizard ran out of it
    //   step-was-over    on the other screens the stick that arrived said "still" again when the copy left its cast
    //   ran-out-too      there the copy ran and turned upwards all the same
    //
    // Without the fix: in RunOuts.cs, Stick, return arrived. Expected then: ran-out-too fails on the host and the other guest.
    [Scenario("run-out", -1)]
    [Scenario("run-out-versus", 2)]
    internal sealed class RunOutProof : HubScenario
    {
        private const string Button = "Skill2", Arc = "ShootFireArc";
        private const int ArcSlot = 2, Caster = 1;
        private const float CastAt = 2f, DoneAt = 8f, Slowed = 0.5f, TurnWithin = 0.3f;

        private float _from, _leftAt;
        private bool _pressed, _down, _stepping, _stepped, _ran, _spent, _casting, _stillThen, _slowed, _turned;

        public RunOutProof(IScenarioHost host, int menuIndex) : base(host, 2, menuIndex == 2) { }

        private bool Own => NetManager.OwnSlot == Caster;

        protected override void Begin(float now) => _from = now;

        protected override void Drive(InputState state)
        {
            if (!Own || _from == 0f) return;
            float now = Time.unscaledTime;
            if (_down)
            {
                _down = false;
                state.ReleasedButtons.Add(Button);
            }
            else if (!_pressed && now - _from >= CastAt)
            {
                _pressed = _down = true;
                state.PressedButtons.Add(Button);
                state.HeldButtons.Add(Button);
            }
            state.AimVector = Vector2.right;
            if (_stepping) state.MoveVector = Vector2.up;
        }

        protected override bool Act(float now)
        {
            var wizard = GameController.playerScripts[Caster];
            var cast = wizard.fsm.currentState as Player.SkillState;
            bool casting = cast != null && cast.skillID == Arc;
            bool spent = casting && cast!.cooldownRef.chargeCount == 0;
            _spent |= spent;
            if (Own)
            {
                if (spent && !_stepped) _stepping = true;
                if (_stepping && !casting)
                {
                    _stepping = false;
                    _stepped = true;
                    _ran = wizard.fsm.currentStateName == "Run";
                }
            }
            else
            {
                if (casting != _slowed)
                {
                    wizard.anim.speed = casting ? Slowed : 1f;
                    SyncRecorder.CastSlowed(Caster, _slowed = casting);
                }
                if (casting) wizard.anim.speed = Slowed;
                if (_casting && !casting)
                {
                    _leftAt = now;
                    _stillThen = NetManager.RemoteInputs[Caster].MoveVector == Vector2.zero;
                }
                _turned |= _leftAt > 0f && now - _leftAt <= TurnWithin && wizard.facingDirection == FacingDirection.Up;
            }
            _casting = casting;
            if (now - _from < DoneAt) return false;

            var held = wizard.assignedSkills[ArcSlot];
            Check("all-fired", _spent, $"spent={_spent} holds={(held != null ? held.skillID : "nothing")}");
            if (Own) Check("stepped-out", _ran, $"stepped={_stepped} ran={_ran}");
            else
            {
                Check("step-was-over", _leftAt > 0f && _stillThen, $"left={_leftAt > 0f} still={_stillThen}");
                Check("ran-out-too", _turned, $"looks {wizard.facingDirection}, turned upwards={_turned}");
            }
            return true;
        }
    }
}
#endif
