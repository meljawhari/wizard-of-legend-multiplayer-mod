#if DEBUG
using System.Collections;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Part of stun-edge and stun-edge-versus.
    //   stars-stay   the first guest is stunned for long, and again before that is over. On every screen the time of the stars is cut short, as when their clock is ahead of the
    //                picture of the stun. They stand over the wizard for as long as it is stunned there, through the second blow too, and are gone afterwards.
    // Without the fix: in Network/EnemyStream.cs, GoWithTheStun, "=> false". Expected then: stars-stay fails with many frames without stars on every screen.
    internal sealed partial class StunEdgeProof
    {
        private const float LongStun = 3f, SecondBlowSec = 0.35f, StarsSec = 0.1f; // the first: times the picture of 0.25 s; the last: less than the time to the second blow

        private bool _starsSeen, _starsCut, _starsLeft;
        private int _starsDark, _starsLit; // frames of the stun without and with them, once they had come

        private static void StunLong()
        {
            var wizard = Wizard(Guest);
            var by = Wizard(0);
            wizard.health.invulnerable = false;
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "StunEdge", damage = 1, canHitStun = true, hitStunDurationModifier = LongStun, attackerPosition = by.transform.position
            }, by);
        }

        private IEnumerator PlayStars()
        {
            yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
            Order("arm"); // a new number
            yield return Within(LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready");
            Order("stars");
            yield return Within(LimitSec, () => AllSay("watching"));
            StunLong();
            yield return Wait(SecondBlowSec);
            StunLong();
            yield return Wait(3f * SettleSec);
            yield return Within(LimitSec, () => IsFree(Wizard(Guest)));
            Order("stars-over");
            yield return Within(LimitSec, () => AllAnswer);
            string[] says = { _hostAnswer, GuestSays(), GuestSays(Friend) };
            bool good = true;
            foreach (string one in says) good &= one == "stood throughout";
            Check("stars-stay", good, $"host: {says[0]}; guest: {says[1]}; other guest: {says[2]}");
        }

        private bool ObeyStars(string[] order, bool isNew)
        {
            if (order[1] != "stars" && order[1] != "stars-over") return false;
            var wizard = Wizard(Guest);
            if (isNew) _hostAnswer = "";
            var stun = wizard.fsm.currentState as Entity.HurtState;
            if (order[1] == "stars-over")
            {
                if (!isNew) return true;
                AnswerNow(order, !_starsSeen ? "no stars came" : !_starsCut ? "their time was not cut short" : _starsLeft ? "they stay behind"
                    : _starsDark > 0 ? $"{_starsDark} frames without them, {_starsLit} with" : "stood throughout");
                return true;
            }
            if (isNew)
            {
                _starsSeen = _starsCut = _starsLeft = false;
                _starsDark = _starsLit = 0;
            }
            bool shown = stun != null && EnemyStateSync.HasStars(wizard, stun);
            if (shown && !_starsCut)
            {
                EnemyStateSync.StarsOf(stun!).Readjust(StarsSec, -1);
                _starsCut = true;
            }
            _starsSeen |= shown;
            if (shown) _starsLit++;
            else if (stun != null && _starsSeen) _starsDark++;
            if (stun == null && _starsSeen)
                foreach (var stars in SceneThings.All<StunEffect>())
                    _starsLeft |= stars.gameObject.activeInHierarchy && Vector2.Distance(stars.transform.position, wizard.transform.position + 2.5f * Vector3.up) < 0.5f;
            Answer(order, "watching");
            return true;
        }
    }
}
#endif
