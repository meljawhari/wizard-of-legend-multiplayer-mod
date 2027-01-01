#if DEBUG
using System.Collections;
using System.Globalization;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    internal sealed partial class AttackMeetsProof
    {
        private const float ShortRestSec = 0.335f;       // as long as the shortest rests of his own (attack-meets-2 2026-12-30_17-53-30: 0.334 to 0.349 s)
        private const float RestHeldSec = 0.13f;    // the guest's copy begins it so long after the word
        private const float SwingAfterSec = 0.29f;  // a copy that rested longer made the swing by itself (0.296 to 0.298 s there): nothing was tried
        private const int RestTries = 3;
        private const string RestSay = "rest-say", LateRest = "the rest begins late", BeforeRest = "AirBossGaleBlast", AfterRest = "AirBossAirRail", Rest = "Idle";

        private float _restFrom = -1f, _rested = -1f;

        // Guest, in every frame: how long the copy rests after that one attack, and what is heard from then on. The ball turned in the rest before, too.
        private void WatchRest(bool isNew)
        {
            var boss = FightingBoss();
            if (isNew)
            {
                _restFrom = _rested = -1f;
                EnemyStateSync.HoldsFor = RestHeldSec;
                EnemyStateSync.HoldsOnly = Rest;
                EnemyStateSync.HoldsStates = true;
                Diagnostics.SyncRecorder.StepApart(LateRest);
            }
            if (boss == null || boss.fsm == null) return;
            string state = boss.fsm.currentStateName;
            if (state == BeforeRest)
            {
                _parts = 0;
                _restFrom = -1f;
            }
            else if (state == Rest && _restFrom < 0f) _restFrom = Time.time;
            else if (state == AfterRest && _restFrom >= 0f && _rested < 0f) _rested = Time.time - _restFrom;
        }

        private static void LetRestsGo()
        {
            EnemyStateSync.HoldsStates = false;
            EnemyStateSync.HoldsOnly = null;
            EnemyStateSync.HoldsFor = EnemyStateSync.UsualHold;
            Diagnostics.SyncRecorder.StepOver(LateRest);
        }

        // host: one attack, a rest as short as his own, the next attack.
        private IEnumerator TryRestSwing(PartCase one, int index, Boss boss)
        {
            string detail = "";
            for (int i = 0; i < RestTries; i++)
            {
                bool rests = false, ready = false, came = false;
                yield return Until(LimitSec, () => rests = EnemyKept.Rests(boss));
                if (!rests) break;
                KeepStill(boss, true);
                Order(Parts, index.ToString());
                yield return Until(LimitSec, () => ready = GuestSays() != "");
                KeepStill(boss, false);
                _sound = one.Sound;
                EnemyKept.Begins(boss, BeforeRest);
                yield return Until(AttackSec, () => came = boss.fsm.currentStateName == Rest);
                float from = Time.time;
                _parts = 0;
                yield return Until(LimitSec, () => boss.fsm.currentStateName != Rest || Time.time - from >= ShortRestSec);
                if (boss.fsm.currentStateName == Rest) EnemyKept.Begins(boss, AfterRest);
                float rested = Time.time - from;
                bool goesOn = boss.fsm.currentStateName == AfterRest;
                yield return Wait(ThereTooSec);
                int here = _parts;
                _sound = null;
                Order(Count);
                yield return Until(LimitSec, () => GuestSays() != "");
                string there = GuestSays().Split(' ')[0];
                Order(RestSay);
                yield return Until(LimitSec, () => GuestSays() != "");
                if (!float.TryParse(GuestSays(), NumberStyles.Float, CultureInfo.InvariantCulture, out float restedThere)) restedThere = -1f;
                detail = $"swings on the host's screen / on the guest's: {here} / {there}; he rested {rested:F3} s, the guest's copy {restedThere:F3} s";
                // The next attack was another one, or the copy rested as long as the swing needs.
                if (!ready || !came || !goesOn || here != 1 || restedThere < 0f || restedThere >= SwingAfterSec) continue;
                Tell(one.Name, there == here.ToString(), detail);
                yield break;
            }
            Tell(one.Name, false, $"nothing was tested: the copy's rest was never the shorter one, or he never rested; {detail}");
        }
    }
}
#endif
