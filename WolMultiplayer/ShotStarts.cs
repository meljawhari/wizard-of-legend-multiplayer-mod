using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A friend's volley left the hand of a copy that stood 0.5 to 1.7 units beside the host's wizard. Way and number of the shots were the host's, so they flew beside the
    // host's all along, and met other enemies: blasts up to 11 units apart (playthrough-hard 2026-12-29_21-17-38, 226.4, 424.9 and 883.0 s). Of three smooth
    // playthroughs 3 to 8 of 100 fire arcs began more than 0.4 units off. Now the shot begins where the host's wizard has its hand.
    // The far shots of a Vacuum Shot and of an Aero Ripple were left out at first, for they begin 3 to 6 units from the wizard: 0.54 units off, and the near ones of the same cast
    // 0.01 (moments-random-fight 2026-12-30_06-19-51, 233.4 s).
    [ModFeature]
    internal static class ShotStarts
    {
#if DEBUG
        internal static int Moved; // for crate-shot
#endif

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(Player.ProjectileAttackState), nameof(Player.ProjectileAttackState.CreateProjectile)),
            prefix: new HarmonyMethod(typeof(ShotStarts), nameof(FromTheHostsHand)));

        private static void FromTheHostsHand(Player.ProjectileAttackState __instance, ref Vector3? __1)
        {
            var wizard = __instance.parent;
            if (!NetManager.IsConnected || NetManager.IsHost || wizard == null || wizard.playerID == NetManager.OwnSlot) return;
            Vector2 off = WizardCopies.StillOff(wizard.playerID);
            if (off == Vector2.zero || __1 == null && wizard.attackOriginTrans == null) return;
            Vector3 from = __1 ?? wizard.attackOriginTrans.position;
            if (!ShotStart.Moves(off.magnitude, Vector2.Distance(from, wizard.transform.position), __instance is Player.ShootVacuumShot || __instance is Player.UseAeroRipple)) return;
            __1 = from + (Vector3)off;
#if DEBUG
            Moved++;
            AutoTest.CoverageProbe.Hit("feature.ShotStarts");
#endif
            ThrottledLog.Info("shot-start", $"[Shots] a shot of P{wizard.playerID} begins {off.magnitude:F1} units beside its copy, where the host's does.");
        }
    }
}
