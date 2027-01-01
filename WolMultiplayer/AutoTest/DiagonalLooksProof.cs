#if DEBUG
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // diagonal-looks          in the hub
    // diagonal-looks-versus   in the arena
    // Both players walk to and fro on a diagonal, as with two keys, and strike that way from ever new places. Every screen
    // must show both wizards looking to the side in each strike. Without the fix (WizardFacing.FaceTargetPostfix: begin with "return;")
    // rounding decides it for every strike and place: looks-sideways-* fails for most, and the recordings differ (SyncCompare, wiz).
    [Scenario("diagonal-looks", -1)]
    [Scenario("diagonal-looks-versus", 2)]
    internal sealed class DiagonalLooksProof : HubScenario
    {
        private const float EverySec = 0.8f, WalkSec = 0.3f, TapSec = 0.1f, ActSec = 26f, SettleSec = 1f;
        private const int Fewest = 15; // of the 32 that each player begins

        private readonly int[] _strikes = new int[2], _upright = new int[2];
        private readonly bool[] _striking = new bool[2];
        private float _from;
        private bool _down;

        public DiagonalLooksProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 2) { }

        protected override void Begin(float now) => _from = now;

        // Two one way, two back, then the other diagonal.
        private static Vector2 Way(int strike)
        {
            var way = new Vector2(strike / 4 % 2 == 0 ? 1f : -1f, 1f).normalized;
            return strike / 2 % 2 == 0 ? way : -way;
        }

        protected override void Drive(InputState state)
        {
            float t = Time.unscaledTime - _from;
            int strike = (int)(t / EverySec);
            float since = t - strike * EverySec;
            state.AimVector = Way(strike);
            if (since < WalkSec && t < ActSec) state.MoveVector = state.AimVector;
            bool down = t < ActSec && since >= WalkSec && since < WalkSec + TapSec;
            if (down)
            {
                state.HeldButtons.Add("Skill0");
                if (!_down) state.PressedButtons.Add("Skill0");
            }
            else if (_down) state.ReleasedButtons.Add("Skill0");
            _down = down;
        }

        protected override bool Act(float now)
        {
            for (int slot = 0; slot < _strikes.Length; slot++)
            {
                var wizard = GameController.playerScripts[slot];
                bool striking = wizard != null && wizard.fsm != null && wizard.fsm.currentState is Player.MeleeAttackState;
                if (striking && !_striking[slot])
                {
                    _strikes[slot]++;
                    if (wizard!.facingDirection == FacingDirection.Up || wizard.facingDirection == FacingDirection.Down) _upright[slot]++;
                }
                _striking[slot] = striking;
            }
            if (now - _from < ActSec + SettleSec) return false;
            for (int slot = 0; slot < _strikes.Length; slot++)
                Check("looks-sideways-P" + slot, _strikes[slot] >= Fewest && _upright[slot] == 0,
                    $"{_strikes[slot]} strikes seen, in {_upright[slot]} of them it looked up or down");
            return true;
        }
    }
}
#endif
