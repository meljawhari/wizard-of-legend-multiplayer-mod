using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // The metal orbs of the lightning boss do not know their attack themselves: he tells them after he has made them
    // (LightningBossShockBlenderState.SummonMetalOrb). A guest's boss makes none, they come with the host's news, so
    // their blades and bursts were no attack there.
    internal static class MetalOrbs
    {
        internal const string Skill = "LightningBossShockBlender"; // the harness asks for it on guests
        private const string SelfDestructState = "SelfDestruct";

        private static readonly AccessTools.FieldRef<OrbMetalFamiliar, float> Delay =
            AccessTools.FieldRefAccess<OrbMetalFamiliar, float>("burstDelay");
        private static readonly AccessTools.FieldRef<OrbMetalFamiliar, float> Radius =
            AccessTools.FieldRefAccess<OrbMetalFamiliar, float>("burstRadius");

        // How he told it to burst (OrbMetalFamiliar.QueueBurst): after how long and how wide.
        internal static Vector2 Burst(OrbMetalFamiliar orb) => new Vector2(Delay(orb), Radius(orb));

        // Guest: his word to the orb, as on the host. It comes with the strike and the spark of the burst, which the state
        // does not make itself; an orb that destroys itself shows no spark.
        internal static void Queue(OrbMetalFamiliar orb, string state, Vector2 burst)
        {
            bool destroyed = state == SelfDestructState;
            orb.QueueBurst(burst.y, burst.x, destroyed, !destroyed);
        }

        internal static void Arm(OrbMetalFamiliar orb)
        {
            orb.attack.SetAttackInfo(orb.skillCategory, Skill, 1, false);
            orb.attackSkillID = Skill;
        }
    }
}
