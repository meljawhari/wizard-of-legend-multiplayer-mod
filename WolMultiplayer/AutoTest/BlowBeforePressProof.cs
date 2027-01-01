#if DEBUG
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // blow-before-press / blow-before-press-versus: the host's wizard casts Chaos Drop and is hit at once. The clone that it left strikes on for a second. The guest loses the inputs of the
    // host's wizard until it has heard of the blow, so the press comes after it, as it can on any line: the two go by different ways (moments-versus at 120 pictures a second
    // 2026-12-31_16-46-40, 82.0 s: no guest saw the clone that hurt one of them). The copy must cast first, and only then be hit out of it.
    // Without the fix: in Network/CastFirst.cs, IsUnheard, return false. Expected then: clone-after-the-blow fails on the guest.
    [Scenario("blow-before-press", 0)]
    [Scenario("blow-before-press-versus", 1)]
    internal sealed class BlowBeforePressProof : HubScenario
    {
        private const string Button = "Skill2", Drop = "UseChaosDrop";
        private const int DropSlot = 2, Rounds = 3;
        private const float FirstAt = 3f, EverySec = 7f, DoneSec = 4f, ClockSec = 1.5f; // the guest's clock may be a moment behind the host's

        private float _from;
        private int _round = -1, _cut, _seen, _first, _hurt, _heard;
        private bool _down, _up, _hit, _clone, _wasHurt;

        public BlowBeforePressProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) { }

        protected override void Begin(float now)
        {
            _from = now;
            GameController.playerScripts[0].AssignSkillSlot(DropSlot, Drop, false, false);
        }

        protected override void Drive(InputState state)
        {
            if (!IsHost || _round < 0 || _up) return;
            (_down ? state.ReleasedButtons : state.PressedButtons).Add(Button);
            if (!_down) state.HeldButtons.Add(Button);
            _up = _down;
            _down = true;
        }

        private static void Hit(Player wizard)
        {
            var by = GameController.playerScripts[1];
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "BlowBeforePress", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
        }

        protected override bool Act(float now)
        {
            var caster = GameController.playerScripts[0];
            float at = now - _from - FirstAt;
            if (IsHost)
            {
                if (at >= 0f && (int)(at / EverySec) is int round && round > _round && round < Rounds)
                {
                    _round++;
                    _down = _up = _hit = false;
                }
                else if (_round >= 0 && !_hit && caster.fsm.currentState is Player.UseChaosDrop cast && cast.skillExecuted)
                {
                    _hit = true;
                    Hit(caster);
                    if (caster.fsm.currentStateName == "Hurt" && SceneThings.All<ChaosDropClone>().Length > 0) _cut++;
                }
            }
            else
            {
                if (_round + 1 < Rounds && at >= (_round + 1) * EverySec - ClockSec)
                {
                    _round++;
                    _heard = WizardHitSync.Heard;
                    NetManager.LosesInputsOf = 0;
                    Diagnostics.SyncRecorder.StepApart("the inputs of a wizard are lost until its blow is here");
                }
                else if (NetManager.LosesInputsOf == 0 && WizardHitSync.Heard > _heard)
                {
                    NetManager.LosesInputsOf = -1;
                    if (!SceneHas()) _first++; // the blow is here, and no cast of it
                }
                bool there = SceneHas(), hurt = caster.fsm.currentStateName == "Hurt";
                if (there && !_clone) _seen++;
                if (hurt && !_wasHurt) _hurt++;
                _clone = there;
                _wasHurt = hurt;
            }
            if (at < (Rounds - 1) * EverySec + DoneSec) return false;

            NetManager.LosesInputsOf = -1;
            if (IsHost) Check("hit-out-of-the-drop", _cut == Rounds, $"{_cut} of {Rounds} times, and the clone was there: without it nothing was tested");
            else
            {
                Check("blow-was-first", _first == Rounds, $"{_first} of {Rounds} times the blow was here and the cast was not: without it nothing was tested");
                Check("clone-after-the-blow", _seen == Rounds, $"{_seen} of {Rounds} clones were seen on this screen");
                Check("hit-all-the-same", _hurt == Rounds, $"{_hurt} of {Rounds} times the blow stunned it here");
            }
            return true;
        }

        private static bool SceneHas() => SceneThings.All<ChaosDropClone>().Length > 0;
    }
}
#endif
