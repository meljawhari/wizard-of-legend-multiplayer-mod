#if DEBUG
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // extra-swing-look / extra-swing-look-versus   the guest strikes upwards and then to the right, and stands. As its wizard comes to stand on the host, one more swing begins there, to the
    //                                  front, and is ended in the same frame, as when the release says that there was none (PlayerStateSync.EndExtraCast). The host's wizard must then stand as
    //                                  its player's does, and not only look there by its numbers.
    //   Without the fix: in PressFacing.cs, ComeToStand, without the line with MendStanding. Expected then: stands-as-its-player fails.
    [Scenario("extra-swing-look", 0)]
    [Scenario("extra-swing-look-versus", 1)]
    internal sealed class ExtraSwingLookProof : HubScenario
    {
        private const string Button = "Skill0", Arcana = "WindSlashBasic";
        private const int Guest = 1;
        private const float UpAt = 2f, RightAt = 3.5f, LooksAfter = 0.3f, DoneAt = 7f;

        private float _from, _endedAt;
        private int _presses, _swings;
        private bool _down, _wasSwinging, _ended, _turned, _looked;
        private string _seen = "never looked at";

        public ExtraSwingLookProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) { }

        protected override void Begin(float now)
        {
            _from = now;
            GameController.playerScripts[Guest].AssignSkillSlot(0, Arcana, false, false);
        }

        protected override void Drive(InputState state)
        {
            float passed = Time.unscaledTime - _from;
            state.AimVector = passed < RightAt ? Vector2.up : Vector2.right;
            if (IsHost) return;
            if (_down)
            {
                _down = false;
                state.ReleasedButtons.Add(Button);
            }
            else if (passed >= (_presses == 0 ? UpAt : RightAt) && _presses < 2)
            {
                _presses++;
                _down = true;
                state.PressedButtons.Add(Button);
                state.HeldButtons.Add(Button);
            }
        }

        protected override bool Act(float now)
        {
            var wizard = GameController.playerScripts[Guest];
            bool swings = wizard.fsm.currentState is Player.MeleeAttackState;
            if (swings && !_wasSwinging) _swings++;
            _wasSwinging = swings;
            if (IsHost && _ended && !_looked)
            {
                // The turn comes in the frame of the end, after this; the picture of the old side a frame later.
                if (wizard.facingDirection == FacingDirection.Right) _turned = true;
                if (now - _endedAt >= LooksAfter)
                {
                    _looked = true;
                    _seen = Shown(wizard);
                }
            }
            if (IsHost && !_ended && _swings == 2 && wizard.fsm.currentStateName == "Idle")
            {
                _ended = true;
                _endedAt = now;
                wizard.fsm.ChangeState(wizard.assignedSkills[0].skillID, true);
                wizard.facingDirection = FacingDirection.Down; // its player aimed there on the way
                PlayerStateSync.EndExtraCast(Guest);
            }
            if (now - _from < DoneAt) return false;

            if (IsHost)
            {
                Check("turned-as-it-came-to-stand", _ended && _turned, _ended && _turned ? "ended, and turned to its player's side" : $"nothing was tested: {_swings} swings of the guest here, ended={_ended}, turned={_turned}");
                Check("stands-as-its-player", _seen == "IdleRight", $"{LooksAfter:0.0} s after the end its picture was {_seen}");
            }
            else Check("own-wizard-stands-to-the-right", Shown(wizard) == "IdleRight", $"{_swings} swings here, its picture is {Shown(wizard)}");
            return true;
        }

        private static string Shown(Player wizard)
        {
            var shown = wizard.anim.GetCurrentAnimatorStateInfo(0);
            foreach (string side in new[] { "IdleUp", "IdleRight", "IdleDown" })
                if (shown.IsName(side)) return side;
            return $"another one, in {wizard.fsm.currentStateName}";
        }
    }
}
#endif
