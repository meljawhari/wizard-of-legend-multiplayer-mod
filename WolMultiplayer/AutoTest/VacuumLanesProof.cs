#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // vacuum-lanes / vacuum-lanes-versus   Two vacuum shots of the guest's wizard hang side by side, with the same numbers on both screens. The guest's left one takes hold of the
    // host's wizard, then the host's right one does. The host's word must move him to the right one on the guest, and the left one must not take him back.
    //   Without the fix: in TargetCaughtSync.cs, Init, leave out the call of VacuumLanes.Hear. Expected then: the-hosts-shot-holds-him fails on the guest.
    [Scenario("vacuum-lanes", 0)]
    [Scenario("vacuum-lanes-versus", 1)]
    internal sealed class VacuumLanesProof : HubScenario
    {
        private const int Left = 0x5A11C0, Right = 0x5A11C1; // no cast has these numbers
        private const float BeginSec = 1f, StartedSec = 0.2f, HostLaterSec = 0.8f, LookSec = 1.6f, FliesSec = 6f, Beside = 0.75f;

        private enum Step { Wait, Made, Held, Done }

        private static readonly AccessTools.FieldRef<VacuumShot, List<Entity>> Holds = AccessTools.FieldRefAccess<VacuumShot, List<Entity>>("hitList");
        private Step _step;
        private float _from, _stepAt;
        private VacuumShot? _left, _right;
        private bool _tookHold, _hostTook;

        public VacuumLanesProof(IScenarioHost host, int menuIndex) : base(host, 1, menuIndex == 1) { }

        private static Player Target => GameController.playerScripts[0];

        protected override void Begin(float now)
        {
            _from = now;
            Target.health.invulnerable = false; // the game lets it take hold of no other
        }

        private static VacuumShot Make(Vector2 at, int number)
        {
            var shot = Object.Instantiate(VacuumShot.Prefab, at, Quaternion.identity).GetComponent<VacuumShot>();
            shot.attackBox.SetAttackInfo("Player1", "ShootVacuumShot", 1, false);
            shot.attackBox.collider.enabled = false; // it touches only whom the test says
            shot.moveVector = Vector2.zero;
            shot.flyTime = FliesSec;
            shot.destroyOnDisable = true;
            AttackDice.Renumber(shot, number);
            return shot;
        }

        private static void Touch(VacuumShot shot) => AccessTools.DeclaredMethod(typeof(VacuumShot), "GrabTargetOnContact").Invoke(shot, new object[] { Target });

        private static bool Has(VacuumShot? shot) => shot != null && Holds(shot).Contains(Target);

        private void Go(Step step, float now)
        {
            _step = step;
            _stepAt = now;
        }

        protected override bool Act(float now)
        {
            switch (_step)
            {
                case Step.Wait:
                    if (now - _from < BeginSec) break;
                    Vector2 at = Target.hurtBoxTransform.position;
                    _left = Make(at + Beside * Vector2.left, Left);
                    _right = Make(at + Beside * Vector2.right, Right);
                    Go(Step.Made, now);
                    break;
                case Step.Made:
                    if (now - _stepAt < (IsHost ? HostLaterSec : StartedSec)) break;
                    Touch(IsHost ? _right! : _left!);
                    _tookHold = Has(IsHost ? _right : _left);
                    Go(Step.Held, now);
                    break;
                case Step.Held:
                    _hostTook |= !IsHost && Has(_right);
                    if (now - _stepAt < LookSec) break;
                    if (!IsHost) Touch(_left!);
                    Go(Step.Done, now);
                    break;
                case Step.Done:
                    Check("a-shot-takes-hold", _tookHold, $"held={_tookHold}: if not, nothing was tested");
                    if (!IsHost)
                    {
                        Check("the-hosts-shot-holds-him", _hostTook && Has(_right), $"ever={_hostTook} still={Has(_right)}");
                        Check("the-other-let-go", !Has(_left), $"held={Has(_left)}, touched once more before");
                    }
                    return true;
            }
            return false;
        }
    }
}
#endif
