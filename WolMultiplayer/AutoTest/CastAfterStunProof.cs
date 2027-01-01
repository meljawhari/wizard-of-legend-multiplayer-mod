#if DEBUG
using System.IO;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // cast-after-stun / cast-after-stun-versus: the host's wizard is hit, comes out of the stun, throws its axe and is hit again. The guest's game stands still from the first blow
    // until it has the news of the second, so everything comes in one frame, and the copy still lies there from the first blow. It must throw the axe all the same: the host's
    // flies on and strikes (versus-match-chaos 2026-12-30_00-37-58, 145.2 s: that guest never had it). And the second blow must stun it out of
    // that throw: it was thrown away for its age after the long frame (HeldHits), and the wizard threw on to the end.
    // Without the fix: in Network/CastFirst.cs, StillComes, leave out "stunned ||". Expected then: axe-after-stun fails on the guest.
    // Without the fix: in Network/HeldHits.cs, MostOfAFrameSec, take 9 s. Expected then: stunned-out-of-the-throw fails on the guest.
    // Without the fix: in Network/CastFirst.cs, IsTurnToCome, return false. Expected then: both fail on the guest.
    [Scenario("cast-after-stun", 0)]
    [Scenario("cast-after-stun-versus", 1)]
    internal sealed class CastAfterStunProof : HubScenario
    {
        private const string Button = "Skill2", Axe = "UseEarthAxe";
        private const int AxeSlot = 2, Rounds = 3, PieceMs = 100, LongestMs = 1500; // PressQueue forgets presses from before a longer standstill
        private const float FirstAt = 2f, EverySec = 7f, DoneSec = 5f, ClockSec = 1.5f;

        private float _from;
        private int _round = -1, _thrown, _seen, _stood, _lay, _stunnedAgain;
        private bool _down, _up, _again, _axe, _castOn;
        private readonly StageFile[] _hitAgain = Enumerable.Range(0, Rounds).Select(n => new StageFile(NameOf(n))).ToArray(); // written by the host with the second blow

        public CastAfterStunProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) { }

        private static string NameOf(int round) => "after-stun-" + round;

        protected override void Begin(float now)
        {
            _from = now;
            GameController.playerScripts[0].AssignSkillSlot(AxeSlot, Axe, false, false);
            if (IsHost) foreach (var file in _hitAgain) file.Clear();
        }

        private static bool IsHurt(Player wizard) => wizard.fsm.currentStateName == "Hurt";

        protected override void Drive(InputState state)
        {
            if (!IsHost || _round < 0 || _up || !_down && IsHurt(GameController.playerScripts[0])) return;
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
                entity = by, skillID = "CastAfterStun", damage = 1, canHitStun = true, hitStunDurationModifier = 1f, attackerPosition = by.transform.position,
            }, by);
        }

        protected override bool Act(float now)
        {
            var thrower = GameController.playerScripts[0];
            float at = now - _from - FirstAt;
            bool begins = at >= 0f && (int)(at / EverySec) is int round && round > _round && round < Rounds;
            if (IsHost)
            {
                if (begins)
                {
                    _round++;
                    _down = _up = _again = false;
                    Hit(thrower);
                }
                else if (_round >= 0 && !_again && thrower.fsm.currentState is Player.UseEarthAxe cast && cast.skillExecuted)
                {
                    _again = true;
                    _thrown++;
                    Hit(thrower);
                    _hitAgain[_round].Write("hit");
                }
            }
            else
            {
                bool there = SceneThings.All<EarthAxe>().Length > 0;
                if (there && !_axe) _seen++;
                _axe = there;
                // The blow says when a round begins, for its own clock may be a moment behind the host's. The second one of the round before is long over by then.
                if (_round + 1 < Rounds && at >= (_round + 1) * EverySec - ClockSec && IsHurt(thrower) && !File.Exists(StageFile.PathOf(NameOf(_round + 1))))
                {
                    _round++;
                    string said = StageFile.PathOf(NameOf(_round));
                    int stood = 0;
                    for (; !File.Exists(said) && stood < LongestMs; stood += PieceMs) LaneLink.Nap(PieceMs);
                    if (File.Exists(said)) _stood++;
                    LaneLink.Nap(PieceMs); // the news is on its way
                    if (IsHurt(thrower)) _lay++;
                    _castOn = false;
                }
                // It throws, and the second blow stuns it anew. The next round's first one comes later.
                else if (thrower.fsm.currentState is Player.UseEarthAxe) _castOn = true;
                else if (_castOn)
                {
                    _castOn = false;
                    if (IsHurt(thrower)) _stunnedAgain++;
                }
            }
            if (at < (Rounds - 1) * EverySec + DoneSec) return false;

            if (IsHost) Check("hit-again-in-the-throw", _thrown == Rounds, $"{_thrown} of {Rounds} times: without it nothing was tested");
            else
            {
                Check("stood-from-blow-to-blow", _stood == Rounds && _lay == Rounds, $"{_stood} of {Rounds} times until the second blow, {_lay} times with the copy still in its first stun: without it nothing was tested");
                Check("axe-after-stun", _seen == Rounds, $"{_seen} of {Rounds} axes were seen on this screen");
                Check("stunned-out-of-the-throw", _stunnedAgain == Rounds, $"{_stunnedAgain} of {Rounds} times the second blow ended the throw here too");
            }
            return true;
        }
    }
}
#endif
