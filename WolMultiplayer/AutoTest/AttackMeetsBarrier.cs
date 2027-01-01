#if DEBUG
using System.Collections;
using System.Globalization;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A case of attack-meets (AttackMeetsProof.cs says what it shows and when it fails).
    internal sealed partial class AttackMeetsProof
    {
        private const string BarrierCase = "FinalBoss-barrier-other-side", BarrierArm = "barrier-arm", BarrierGo = "barrier-go", NoBarrier = "no barrier";
        private const float BesideBarrier = 1.7f, BarrierSame = 0.3f, BarrierSec = 1f; // units, units, and what it may take to come back
        private float _barrierAt;
        private string _barrierBefore = "";

        private IEnumerator TryBarrier()
        {
            yield return MeetBoss(BarrierCase, "FinalBossLevel");
            if (_boss == null) yield break;
            var boss = _boss;
            var raises = typeof(FinalBoss.FinalBossChaosShieldState);
            string state = StateOf(boss, raises);
            bool up = LastBossPuppet.BodyOfBarrier(boss) != null;
            yield return Until(RestSec, () => AtRest(boss));
            up = LastBossPuppet.BodyOfBarrier(boss) != null; // he has raised it himself by now
            if (!up && state != "")
            {
                boss.fsm.ChangeState(state, true);
                yield return Until(AttackSec, () => up = LastBossPuppet.BodyOfBarrier(boss) != null);
                yield return Until(AttackSec, () => boss.fsm.currentStateName != state);
                yield return Until(RestSec, () => AtRest(boss)); // kept still in the middle of an attack, he would throw on on the guest's screen alone
            }
            KeepStill(boss, true);
            HostPlaces.Put(Wizard(Guest), (Vector2)boss.transform.position + BesideBarrier * Vector2.down);
            yield return Wait(ShownSec);
            Order(BarrierArm);
            yield return Until(LimitSec, () => GuestSays() != "");
            bool ready = GuestSays() == Ready;
            if (ready)
            {
                Order(BarrierGo);
                yield return Until(LimitSec, () => GuestSays() != "");
            }
            string there = GuestSays();
            KeepStill(boss, false);
            // "before after": how far it was from the host's place, as it was put there and a second later.
            var said = there.Split(' ');
            bool right = up && ready && said.Length == 2 && Number(said[0]) > BesideBarrier && Number(said[1]) < BarrierSame;
            Tell(BarrierCase, right && _fault == "", $"the barrier is {(up ? "up" : "not up")}, the guest's own wizard was put off and is off a second later: {there} units {_fault}");
        }

        private static string OwnOff() =>
            Vector2.Distance(Wizard(Guest).transform.position, PlayerStateSync.LastStreamPos[Guest]).ToString("F2", CultureInfo.InvariantCulture);

        private void ObeyBarrier(string[] order, bool isNew)
        {
            var boss = FightingBoss();
            if (order[1] == BarrierArm)
            {
                if (isNew) Answer(order, boss != null && LastBossPuppet.BodyOfBarrier(boss) != null ? Ready : NoBarrier);
                return;
            }
            if (isNew)
            {
                Vector2 there = (Vector2)boss!.transform.position + BesideBarrier * Vector2.up;
                var own = Wizard(Guest);
                Diagnostics.SyncRecorder.WizardPut(Guest, own.transform.position, there);
                own.rigidbody2D.position = there;
                own.transform.position = new Vector3(there.x, there.y, own.transform.position.z);
                _barrierBefore = OwnOff();
                _barrierAt = Time.unscaledTime + BarrierSec;
            }
            if (_barrierAt == 0f || Time.unscaledTime < _barrierAt) return;
            _barrierAt = 0f;
            Answer(order, _barrierBefore + " " + OwnOff());
        }
    }
}
#endif
