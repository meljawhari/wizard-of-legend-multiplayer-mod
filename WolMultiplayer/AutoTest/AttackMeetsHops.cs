#if DEBUG
using System.Collections;
using UnityEngine;

namespace WolMultiplayer.AutoTest
{
    // A case of attack-meets (AttackMeetsProof.cs says what it shows and when it fails).
    internal sealed partial class AttackMeetsProof
    {
        private const float GaleReach = 6.5f; // units, read in the game: further away he runs up first
        private static readonly float[] Beyond = { 0.3f, 0.6f, 0.9f, 1.2f }; // he runs 0.4 units in a step, so he is there before the copy begins

        // host: he begins just out of reach. A try in which he did not run up counts for nothing.
        private IEnumerator TryHop(PartCase one, int index, Boss boss)
        {
            string state = StateOf(boss, one.State), detail = "";
            foreach (float beyond in Beyond)
            {
                bool ready = false, free = false;
                yield return Until(AttackSec, () => MayBegin(boss, one.State));
                KeepStill(boss, true);
                var way = GaleWay.normalized;
                var half = 0.5f * (GaleReach + beyond) * way;
                StandAt(boss, boss.stageCenter - half);
                HostPlaces.Put(Wizard(0), boss.stageCenter + half);
                HostPlaces.Put(Wizard(Guest), boss.stageCenter + half + 1.5f * way);
                yield return Wait(ThereTooSec);
                Order(Parts, index.ToString());
                yield return Until(LimitSec, () => ready = GuestSays() != "");
                yield return Until(LimitSec, () => free = MayBegin(boss, one.State));
                Vector2 from = boss.transform.position;
                _partOf = one.State;
                _sound = one.Sound;
                _madeIn = one.MakeIn;
                _make = one.Make;
                _addsUp = false;
                KeepStill(boss, false);
                bool begins = ready && free && boss.UpdateTargetInfo(-1f, false) != null;
                _parts = 0;
                if (begins) boss.fsm.ChangeState(state, true);
                yield return Wait(HopSec);
                int here = _parts;
                float went = Vector2.Distance(from, boss.transform.position);
                _partOf = null;
                _sound = null;
                _madeIn = null;
                Order(Count);
                yield return Until(LimitSec, () => GuestSays() != "");
                string there = GuestSays().Split(' ')[0];
                detail += $"{beyond:F1} units out of reach: he went {went:F2}, bursts on the host's screen / on the guest's: {here} / {there}; ";
                if (!begins || here != 1) continue;
                Tell(one.Name, there == "1" && _fault == "", detail + _fault);
                yield break;
            }
            Tell(one.Name, false, "nothing was tested: he never ran up; " + detail + _fault);
        }

        private const float HopSec = 0.45f; // the copy begins 0.1 s late; the attack is not over by then, nor has he begun another one
    }
}
#endif
