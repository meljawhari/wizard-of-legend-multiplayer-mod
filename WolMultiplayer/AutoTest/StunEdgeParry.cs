#if DEBUG
using System.Collections;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Diagnostics;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Steps of stun-edge and stun-edge-versus: a wizard holds the button of its basic arcana and parries a blow in the middle of the combo. Its player's screen has begun the next swing
    // already, another one has not, so that one never makes it. After the parry the button is still down and the combo goes on, on every screen. The player lets go in the second swing after it.
    // Each screen must make as many swings after the parry as the player's own: the host made up for the one from before it, with damage that nobody else saw
    // (playthrough-earth 2026-12-30_14-49-56, 348.7 s).
    //   parry-second-guest, parry-third-guest   the first guest's wizard; the host's is still before its second or third swing as the blow comes
    //   parry-second-host, parry-third-host     the host's wizard; a guest's copy of it is still before that swing as the news comes
    // A try in which every screen had begun that swing counts for nothing and comes again.
    // Without the fix: in Network/HitNews.cs, Stops, leave out Parried. Expected then: parry-*-guest fail with one swing more on the host than on its player's screen, parry-*-host with one more on a guest's.
    internal sealed partial class StunEdgeProof
    {
        private const string Parry = "parry", ParryOver = "parry-over", ParryState = "PlayerParry";
        private const float ParrySlow = 0.75f, ParryLetGoSec = 0.03f; // the copies' swings; into the second swing after the parry
        private const int SwingsAfter = 2;
        private static readonly AccessTools.FieldRef<Entity, string> StateName = AccessTools.FieldRefAccess<Entity, string>("currentStateName");

        private readonly BoolVarStatMod _mayParry = new BoolVarStatMod("StunEdgeParry", true, 0); // what the relic for parries does, on every screen
        private bool _parryPresses, _parryDown, _parrySeen, _parrySlowed, _parryStruck;
        private int _parrySlot, _parryFrom, _parryAt; // swings of that wizard here when the step began, and at the parry
        private float _parryLetGoAt;

        private int ParrySwings => (_parrySlot == Guest ? _swings : _hostSwings) - _parryFrom;

        private IEnumerator PlayParry(string step) =>
            UntilMet(step, attempt => TryParry(attempt, step, step.EndsWith("-host") ? 0 : Guest, step.Contains("second") ? 2 : 3));

        private IEnumerator TryParry(Attempt attempt, string step, int slot, int swing)
        {
            yield return Within(LimitSec, () => IsFree(Wizard(slot)));
            IntoTheOpen(slot);
            yield return Wait(SettleSec);
            Order("arm"); // a new number
            yield return Within(LimitSec, () => GuestSays() == "ready" && GuestSays(Friend) == "ready");
            Order(Parry, slot.ToString(CultureInfo.InvariantCulture), swing.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => _parryStruck);
            yield return Wait(2f * SettleSec);
            Order(ParryOver, slot.ToString(CultureInfo.InvariantCulture));
            yield return Within(LimitSec, () => AllAnswer);
            int[] host = Numbers(_hostAnswer), first = Numbers(GuestSays()), second = Numbers(GuestSays(Friend)), own = slot == 0 ? host : first;
            string told = $"swings before the parry;after it: host {_hostAnswer}, first guest {GuestSays()}, second guest {GuestSays(Friend)}";
            if (host.Length != 2 || first.Length != 2 || second.Length != 2 || own[0] != swing || own[1] < SwingsAfter
                || (slot == 0 ? first[0] >= swing && second[0] >= swing : host[0] >= swing))
            {
                attempt.Miss(told);
                yield break;
            }
            Check(step, host[1] == own[1] && first[1] == own[1] && second[1] == own[1], told);
        }

        private void ParryNow(Player wizard)
        {
            _parryStruck = true;
            // The game lets a wizard parry that walks or slides. In the middle of a cast a relic does it (EarthArcanaCountItem), by chance and with a burst of its own.
            string state = StateName(wizard);
            StateName(wizard) = "Idle";
            wizard.health.invulnerable = false;
            var by = Wizard(wizard.playerID == 0 ? Guest : 0);
            wizard.health.TakeDamage(new AttackInfo
            {
                entity = by, skillID = "StunEdge", damage = 1, canHitStun = true, attackingVector = Vector2.left, knockbackVector = Vector2.left,
                attackerPosition = wizard.transform.position + Vector3.right, targetPosition = wizard.transform.position,
            }, by);
            if (StateName(wizard) == "Idle") StateName(wizard) = state;
        }

        // True: the order was one of these steps.
        private bool ObeyParry(string[] order, bool isNew, float now)
        {
            if (order[1] != Parry && order[1] != ParryOver) return false;
            if (isNew) _hostAnswer = "";
            _parrySlot = order[2] == "0" ? 0 : Guest;
            var wizard = Wizard(_parrySlot);
            bool mine = InputCapture.LocalSlot == _parrySlot;
            if (order[1] == ParryOver)
            {
                if (_parryLetGoAt == 0f) _parryLetGoAt = now; // no parry came: the button goes up all the same
                SlowForParry(wizard, false);
                if (isNew) wizard.SetParryCheckStatus(_mayParry, false);
                if (isNew) AnswerNow(order, _parrySeen ? $"{_parryAt};{ParrySwings - _parryAt}" : "no parry");
                return true;
            }
            if (isNew)
            {
                wizard.SetParryCheckStatus(_mayParry, true);
                _parryFrom = _parrySlot == Guest ? _swings : _hostSwings;
                _parrySeen = _parryStruck = _parryDown = false;
                _parryLetGoAt = 0f;
                _parryPresses = mine;
            }
            int swing = int.Parse(order[3], CultureInfo.InvariantCulture);
            if (!_parrySeen && wizard.fsm.currentStateName == ParryState)
            {
                _parrySeen = true;
                _parryAt = ParrySwings;
            }
            if (!mine) SlowForParry(wizard, !_parrySeen && ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Swing]));
            if (mine && _parrySeen && _parryLetGoAt == 0f && ParrySwings - _parryAt >= SwingsAfter) _parryLetGoAt = now + ParryLetGoSec;
            if (!Test.IsHostRole || _parryStruck || !ReferenceEquals(wizard.fsm.currentState, wizard.assignedSkills[Swing])) return true;
            if (mine)
            {
                if (ParrySwings == swing) ParryNow(wizard);
                return true;
            }
            CastHands.InARow(_parrySlot, Swing, out int here, out int there);
            if (here == swing - 1 && there >= swing) ParryNow(wizard);
            return true;
        }

        private void SlowForParry(Player wizard, bool slow)
        {
            if (slow) wizard.anim.speed = ParrySlow;
            if (slow == _parrySlowed) return;
            _parrySlowed = slow;
            if (!slow) wizard.anim.speed = 1f;
            SyncRecorder.CastSlowed(wizard.playerID, slow);
        }

        // Held to the right: the game parries a blow only if the stick points against it.
        private void PollParry(InputState state, float now)
        {
            string button = InputCapture.GameplayActions[Swing];
            if (_parryLetGoAt > 0f && now >= _parryLetGoAt)
            {
                _parryPresses = false;
                state.ReleasedButtons.Add(button);
                return;
            }
            state.MoveVector = Vector2.right;
            if (!_parryDown) state.PressedButtons.Add(button);
            _parryDown = true;
            state.HeldButtons.Add(button);
        }
    }
}
#endif
