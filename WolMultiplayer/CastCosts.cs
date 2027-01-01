using WolMultiplayer.Network;
using UnityEngine;

namespace WolMultiplayer
{
    // Guest: a cast that the host refused has cost nothing. Its cooldown goes, but not what was left of the one before: a signature needs the
    // meter only and can be cast during it. A guest's Earth Wheel was then ready at once on its own screen, and the host refused it for
    // 2.4 s more (moments-random 2026-12-29_00-15-02, stretch-6).
    [ModFeature]
    internal static class CastCosts
    {
        private static ColdBefore[,] _before = New();

        private static ColdBefore[,] New()
        {
            var all = new ColdBefore[NetManager.MaxSlots, InputState.Skills];
            for (int slot = 0; slot < all.GetLength(0); slot++)
                for (int skill = 0; skill < all.GetLength(1); skill++) all[slot, skill] = new ColdBefore();
            return all;
        }

        private static void OnSessionEnd() => _before = New();

        /// <summary>AttackDice: this cast begins; its cooldown does so after this.</summary>
        internal static void Begins(Player.SkillState arcana, int slot, int skill, ushort press)
        {
            if (NetManager.IsHost || arcana.cooldownRef == null || arcana.isChargeSkill) return;
            var cooldown = arcana.cooldownRef;
            _before[slot, skill].Begins(press, cooldown.Ready ? 0f : ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID), Time.time);
        }

        /// <summary>The host's wizard did not cast with this press, and its arcana rests for so long yet (s): so it does here, once the cast is taken back.</summary>
        internal static void HostRests(int slot, int skill, ushort press, float rest) => _before[slot, skill].Told(press, rest, Time.time);

        /// <summary>Not for arcana with charges: those are the host's (SkillCharges).</summary>
        internal static void GiveBack(Player.SkillState arcana, int slot, int skill)
        {
            var cooldown = arcana.cooldownRef;
            float rest = _before[slot, skill].Rest(Time.time);
            float shown = cooldown.Ready ? 0f : Mathf.Max(0.001f, ChaosStopwatch.GetRemainingTime(cooldown.remainingTimeStopwatchID));
            if (!ColdBefore.Differs(shown, rest)) return;
            cooldown.Reset();
            if (rest <= 0f) return;
            cooldown.remainingTimeStopwatchID = ChaosStopwatch.Begin(rest, false, 0f, 0, 0); // as CooldownManager.StartCooldownTimer
            cooldown.IsCharging = true;
            ThrottledLog.Info("cost-before", $"[Input] P{slot}: {arcana.skillID} rests {rest:F1} s more, as without the refused cast.");
        }
    }
}
