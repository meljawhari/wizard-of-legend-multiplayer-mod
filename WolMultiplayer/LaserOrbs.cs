using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The last boss calls laser orbs. Those of his ultimate charge for 1 s and not for 0.75: he tells them after he has made them
    // (FinalBossChaosSummonState.SpawnLaserOrb), and a guest's boss makes none. So on guests the lasers came and went a quarter of a second
    // before they could hurt (last-boss-3 2026-12-28_03-39-25, 53.5 s). The host says with each orb which kind it is.
    // An orb makes its four lasers in the second frame of its attack, by a note and no clock. One was killed in the first, and a guest that had the number of the blow already
    // still made them, with their sound, 3 ms before the death was there (playthrough-fire 2026-12-29_21-30-33, 1110.2 s). They wait for the death now, which says whether
    // the host's had them. It is the only attack of an enemy that makes something in its wind-up without a clock.
    [ModFeature]
    internal static class LaserOrbs
    {
        internal const float SlowSec = 1f; // as in SpawnLaserOrb

        /// <summary>Host: the boss is calling the orbs of his ultimate.</summary>
        internal static bool CallsSlow { get; private set; }

#if DEBUG
        /// <summary>Guest, for attack-meets: frames in which an orb held its lasers back.</summary>
        internal static int Held;
#endif

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(FinalBoss.FinalBossChaosSummonState), nameof(FinalBoss.FinalBossChaosSummonState.SpawnLaserOrb)),
                    prefix: new HarmonyMethod(typeof(LaserOrbs), nameof(CallBegins)),
                    finalizer: new HarmonyMethod(typeof(LaserOrbs), nameof(CallEnds)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LaserOrb.LaserOrbAttackState), nameof(LaserOrb.LaserOrbAttackState.WindupUpdate)), prefix: new HarmonyMethod(typeof(LaserOrbs), nameof(MayCharge)));
        }

        private static bool MayCharge(LaserOrb.LaserOrbAttackState __instance)
        {
            if (!NetManager.SessionActive || NetManager.IsHost || !(EnemyStateSync.IdOf(__instance.fsm)?.Beats is AttackBeats beats)) return true;
            if (beats.IsOf(__instance) && beats.MayBeDead) return false; // for one frame
            if (!beats.WaitsForDeath(__instance)) return true;
#if DEBUG
            Held++;
#endif
            return false;
        }

        private static void CallBegins(FinalBoss.FinalBossChaosSummonState __instance) => CallsSlow = __instance.isUltimate;

        private static void CallEnds() => CallsSlow = false;

        /// <summary>Guest: one of those.</summary>
        internal static void Arm(LaserOrb orb) => orb.attackTime = SlowSec;
    }
}
