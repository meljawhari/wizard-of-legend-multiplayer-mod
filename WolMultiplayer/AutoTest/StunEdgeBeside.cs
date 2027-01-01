#if DEBUG
using System.Collections;
using System.Linq;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // One of the last steps of stun-edge and stun-edge-versus, on the first guest's screen alone.
    //   dash-beside   The host's wizard dashes with a charged Dash, which makes a Wind Slam, and in the same frame the guest's with a plain one, which makes none. The guest's stands right
    //                 where the slam is, and its dash is taken back as one that the host refused. The slam has to stay: it was booked to the nearest wizard whose dash could have made one
    //                 (relics-duel-11 2026-12-31_09-52-32, 62.7 s). Without the fix: in RefusedThings.cs, NearestDue, let owner be -1: "gone".
    internal sealed partial class StunEdgeProof
    {
        private const string Beside = "dash-beside", BesideOver = "dash-beside-over", PlainDash = "Dash";
        private static readonly BoolVarStatMod _charged = new BoolVarStatMod("StunEdgeBeside", true, 10);
        private WindSlam? _slam;
        private CastId _besideCast;
        private int _besideFrame;
        private Player.SkillState? _friendsBefore, _ownBefore;

        private IEnumerator PlayBeside()
        {
            IntoTheOpen();
            yield return Wait(SettleSec);
            yield return Within(LimitSec, () => IsFree(Wizard(Guest)) && IsFree(Wizard(0)));
            Order("arm"); // a new number
            Order(Beside);
            yield return Within(LimitSec, () => GuestSays() != "");
            Check(Beside, GuestSays() == "stays", $"the Wind Slam of the host's wizard after the dash of the one beside it was taken back: {GuestSays()}");
            Order(BesideOver);
            yield return Wait(SettleSec);
        }

        // True: the order was one of this step.
        private bool ObeyBeside(string[] order, bool isNew)
        {
            if (order[1] != Beside && order[1] != BesideOver) return false;
            if (isNew) _hostAnswer = "";
            if (InputCapture.LocalSlot != Guest) return true;
            Player own = Wizard(Guest), friend = Wizard(0);
            if (order[1] == BesideOver)
            {
                if (_friendsBefore != null) friend.assignedSkills[Dash] = _friendsBefore;
                if (_ownBefore != null) own.assignedSkills[Dash] = _ownBefore;
                _friendsBefore = _ownBefore = null;
                return true;
            }
            if (isNew)
            {
                // A cast has a number only once its button was pressed.
                _besideFrame = -1;
                _button = Dash;
                _tapSec = TapSec;
                _swingStunned = false;
                _swing = true;
            }
            else if (_besideFrame < 0)
            {
                if (!_swing && !_down && AttackDice.LastCast(Guest, Dash).IsKnown) DashTogether(own, friend);
            }
            else if (Time.frameCount == _besideFrame + 3) RefusedThings.TakeBack(Guest, Dash, _besideCast.Press, false, _besideCast.Number);
            else if (Time.frameCount == _besideFrame + 5)
                Answer(order, !_besideCast.IsKnown ? "nothing was tested: the own dash has no number" : ReferenceEquals(_slam, null) ? "nothing was tested: no slam"
                    : _slam == null || !_slam.gameObject.activeInHierarchy ? "gone" : "stays");
            return true;
        }

        private void DashTogether(Player own, Player friend)
        {
            if (!IsFree(own) || !IsFree(friend)) return; // in the next frame then
            SyncRecorder.StepApart("two wizards dash on this screen only");
            _besideFrame = Time.frameCount;
            _friendsBefore = friend.assignedSkills[Dash];
            _ownBefore = own.assignedSkills[Dash];
            var charged = (Player.SkillState)friend.fsm.GetState(PlainDash);
            friend.assignedSkills[Dash] = charged;
            own.assignedSkills[Dash] = (Player.SkillState)own.fsm.GetState(PlainDash);
            foreach (var wizard in new[] { own, friend }) wizard.cooldownManager.ResetCooldowns();
            bool before = charged.IsEmpowered;
            if (!before) charged.SetEmpowered(true, _charged);
            try { friend.fsm.ChangeState(PlainDash, true); }
            finally { if (!before) charged.SetEmpowered(false, _charged); }
            own.fsm.ChangeState(PlainDash, true);
            _besideCast = AttackDice.LastCast(Guest, Dash);
            _slam = SceneThings.All<WindSlam>().FirstOrDefault(slam => slam.gameObject.activeInHierarchy && slam.attack.atkInfo?.skillCategory == friend.skillCategory);
            if (_slam != null) own.transform.position = _slam.transform.position; // its Start comes with the next frame
        }
    }
}
#endif
