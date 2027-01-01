#if DEBUG
using System.Collections;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // The air boss's Tornado Dash: two dashes, each with a tornado of its own, and one that touches a wizard stays there and strikes on for 0.4 s. In a fight that is chance, so here the host's
    // tornado touches wizard 0, or both, when the step says so, through the game's own call, and no other touch of it counts (AttackTouchSync.OnlyTheTestsTornado).
    //   tornado-second       the second one touches both wizards in the frame in which it is out. The guest has both words before its own second one.
    //                        Without the fix: let AttackTouchWire.IsStillToCome return false, and the guest has one tornado instead of two.
    //                        Or let AttackTouchSync.DashOf give 0 once exitQueued is set: the word about the second wizard ends the copy's attack.
    //   tornado-at-its-end   the first one touches at the very end of its dash. On the guest the word finds that dash over (AttackTouchSync.TornadoComesTooLate).
    //                        Without the fix: leave out "TornadoNow(dash) = tornado" in AttackTouchSync.ShowState, and the guest's goes out at once.
    //                        Or let AttackTouchWire.IsDashOver return false: the word waits on, and the guest has a second tornado.
    //   tornado-on-its-way   the second one touches as the host's boss has just set off with it. The guest has the word while its copy still winds up for that dash.
    //                        Without the fix: let AttackTouchWire.Touched leave out Goes, and the guest's boss never dashes.
    // Each step tries three times: whether the word was here first, and whether a frame fell into the end of the dash, is asked for, not hoped for.
    internal sealed partial class OwnKicksProof
    {
        private const string TornadoRoom = "AirBossLevel", TornadoArms = "tornado", TornadoCounts = "tornado-count", Second = "tornado-second", AtItsEnd = "tornado-at-its-end", OnItsWay = "tornado-on-its-way";
        private const float AtTheEndSec = 0.06f, LooksSec = 0.7f, StrikesOnSec = 0.25f;
        private const int Tries = 3;
        private const string Went = "went";
        private static readonly string[] Tornadoes = { Second, AtItsEnd, OnItsWay };
        private static readonly AccessTools.FieldRef<Boss.BossDashSkillState, float> DashSec = AccessTools.FieldRefAccess<Boss.BossDashSkillState, float>("dashDuration");

        // Both screens.
        private AirBoss.AirBossTornadoDashState? _dash;
        private Tornado? _tornado;
        private int _tornadoes;
        private bool _hasTouched, _isOut; // host: the test's touch was given. Both: the state has a tornado in its hand
        private bool _went; // both: the last dash that he wound up for has begun
        private float _dashSince, _letGoAt, _strikesOn; // for how long the last one went on after the state had let go of it

        private IEnumerator Touches(string name)
        {
            for (int i = 1; ; i++)
            {
                var boss = AttackMeetsProof.FightingBoss();
                if (boss == null) { Test.Fail(name, "no boss fights in " + TornadoRoom); yield break; }
                boss.health.CurrentHealthValue = (int)boss.health.healthStat.ModifiedValue;
                yield return Within(LimitSec, () => EnemyStateSync.HasId(boss) && boss.fsm.currentState != null && !EnemyKept.Attacks(boss.fsm.currentState) && !(boss.fsm.currentState is Boss.BossReadyState));
                if (EnemyKept.Still(boss, true)) boss.movement.EndMovement();
                EnemyPlaces.Put(boss, boss.stageCenter);
                foreach (int slot in new[] { 0, Guest })
                {
                    Wizard(slot).health.CurrentHealthValue = (int)Wizard(slot).health.healthStat.ModifiedValue;
                    PlaceEverywhere(Wizard(slot), (Vector2)boss.stageCenter + Away * Vector2.right + slot * Vector2.up);
                }
                yield return Wait(SettleSec);
                _enemy = boss;
                Order(TornadoArms, name, EnemyStateSync.IdOf(boss.fsm)!.Id.ToString(CultureInfo.InvariantCulture));
                yield return Within(LimitSec, () => GuestSays() == Ready && HostSays(Ready));
                EnemyKept.Still(boss, false);
                boss.UpdateTargetInfo(-1f, false);
                yield return BeginAsInGame(boss, AttackMeetsProof.StateOf(boss, typeof(AirBoss.AirBossTornadoDashState)));
                yield return Within(StateSec, () => _dash != null && !ReferenceEquals(boss.fsm.currentState, _dash));
                yield return Wait(SettleSec);
                int here = _tornadoes;
                float hereOn = _strikesOn;
                bool hasTouched = _hasTouched;
                Order(TornadoCounts);
                yield return Within(LimitSec, () => GuestSays() != "");
                string[] said = GuestSays().Split(' ');
                int there = int.Parse(said[0], CultureInfo.InvariantCulture);
                float thereOn = float.Parse(said[1], CultureInfo.InvariantCulture);
                bool went = said[3] == Went;
                int due = name == AtItsEnd ? 1 : 2;
                bool asWanted = hasTouched && here == due && hereOn >= StrikesOnSec, isAlike = there == due && thereOn >= StrikesOnSec && (went || name != OnItsWay);
                bool isProof = asWanted && said[2] == Stayed;
                if (!isProof && !(asWanted && !isAlike) && i < Tries) continue; // what is wrong on the guest is wrong, whenever the word came
                string what = string.Format(CultureInfo.InvariantCulture, "tornadoes: host {0}, guest {1}; the last went on for {2:F2} s on the host, {3:F2} on the guest; its last dash {4} there; try {5}", here, there, hereOn, thereOn, went ? "began" : "never began", i);
                if (!isProof && !(asWanted && !isAlike)) Test.Fail(name, $"proves nothing: touched {hasTouched}, {due} due on the host, word on the guest first: {said[2] == Stayed}; {what}");
                else if (there != due) Test.Fail(name, "another number of tornadoes on the guest; " + what);
                else if (thereOn < StrikesOnSec) Test.Fail(name, "it went out on the guest as its dash was over; " + what);
                else if (!isAlike) Test.Fail(name, "the guest's boss never set off with it; " + what);
                else Test.Pass(name, what);
                yield break;
            }
        }

        private void ObeyTornado(string[] order, bool isNew)
        {
            if (order[1] == TornadoCounts)
            {
                if (!isNew) return;
                bool waited = AttackTouchSync.TornadoWaited;
                AttackTouchSync.OnlyTheTestsTornado = AttackTouchSync.TornadoComesTooLate = AttackTouchSync.TornadoWaited = false;
                if (!Test.IsHostRole) Answer(order, string.Format(CultureInfo.InvariantCulture, "{0} {1:F2} {2} {3}", _tornadoes, _strikesOn, waited ? Stayed : None, _went ? Went : None));
                return;
            }
            if (isNew)
            {
                if (!Test.IsHostRole) _enemy = null;
                _dash = null;
                _tornado = null;
                _tornadoes = 0;
                _said = _hasTouched = _isOut = _went = false;
                _dashSince = _letGoAt = -1f;
                _strikesOn = 0f;
                AttackTouchSync.OnlyTheTestsTornado = true;
                AttackTouchSync.TornadoWaited = false;
                AttackTouchSync.TornadoComesTooLate = order[2] == AtItsEnd && !Test.IsHostRole;
            }
            if (!Test.IsHostRole && _enemy == null && EnemyStateSync.SnapshotIds().TryGetValue(int.Parse(order[3], CultureInfo.InvariantCulture), out var copy)) _enemy = copy;
            if (_enemy == null) return;
            if (!_said) Answer(order, Ready);
            _said = true;
            if (_dash == null)
            {
                _dash = _enemy.fsm.currentState as AirBoss.AirBossTornadoDashState;
                if (_dash == null) return;
            }
            if (ReferenceEquals(_enemy.fsm.currentState, _dash)) _went = AttackTouchSync.DashGoes(_dash);
            var now = ReferenceEquals(_enemy.fsm.currentState, _dash) ? AttackTouchSync.TornadoNow(_dash) : null;
            if (now != null)
            {
                if (!_isOut) _tornadoes++;
                _tornado = now;
                _strikesOn = 0f;
            }
            else if (_isOut)
            {
                _letGoAt = Time.time;
                if (AttackTouchSync.TornadoComesTooLate && _tornadoes == 1) Diagnostics.SyncRecorder.DashRanOut(EnemyStateSync.IdOf(_enemy.fsm)!.Id);
            }
            // One that is put back in hand for the touch is let go of again within the same call, so it is never seen here twice.
            else if (_tornado != null && Time.time - _letGoAt <= LooksSec && _tornado.gameObject.activeInHierarchy && !_tornado.AttackComplete) _strikesOn += Time.deltaTime;
            _isOut = now != null;
            if (AttackTouchSync.TornadoComesTooLate && _isOut && _tornadoes == 1) Diagnostics.SyncRecorder.StepApart("the word about the tornado waits for the end of its dash");
            if (!Test.IsHostRole || _hasTouched || now == null) return;
            bool goes = AttackTouchSync.DashGoes(_dash);
            int dashes = AttackTouchSync.DashesCounted(_dash);
            if (goes && _dashSince < 0f) _dashSince = Time.time;
            if (order[2] == OnItsWay ? dashes != 2 || !goes : order[2] == Second ? dashes != 1 || goes : dashes != 1 || !goes || Time.time - _dashSince < DashSec(_dash) - AtTheEndSec) return;
            _hasTouched = true;
            AttackTouchSync.OnlyTheTestsTornado = false;
            foreach (int slot in order[2] == Second ? new[] { 0, Guest } : new[] { 0 })
                AccessTools.Method(typeof(Attack), "AnnounceCollisionEvent").Invoke(now.attackBox, new object[] { Wizard(slot).hurtBoxTransform.GetComponent<Collider2D>(), Wizard(slot) });
            AttackTouchSync.OnlyTheTestsTornado = true;
        }
    }
}
#endif
