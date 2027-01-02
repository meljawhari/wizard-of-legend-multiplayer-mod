using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Which way an enemy turns as a state begins the game works out from the two bodies. Near a diagonal a few centimeters decide between the
    // picture to the side and the one downwards, and each screen had its own for the whole swing (spells-earth 2026-12-28_05-02-54, 52.0 s: a knight
    // swung to the right on the host and downwards on the guest). A copy that enters a state of the host's looks the way that the host's did.
    // And the sound that comes with an attack's picture stays away where the host's enemy had died before it (EnemyStateSync.DiedBeforeItsPicture).
    [ModFeature]
    internal static class EnemySwings
    {
        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.FaceTarget)), postfix: new HarmonyMethod(typeof(EnemySwings), nameof(FacesAsOnHost)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MecanimEvents), nameof(MecanimEvents.PlayAudioWithDistance)), prefix: new HarmonyMethod(typeof(EnemySwings), nameof(MaySound)));
        }

        private static bool MaySound(MecanimEvents __instance)
        {
            if (!NetManager.IsConnected || !(__instance.GetComponentInParent<EnemyNetId>() is EnemyNetId enemy) || enemy == null) return true;
            if (!NetManager.IsHost) return !EnemyStateSync.DiedBeforeItsPicture(enemy);
            enemy.SoundedSeq = enemy.StateSeq;
            return true;
        }

        // __1: among how many directions it chooses; 2 = left and right.
        private static void FacesAsOnHost(Entity __instance, int __1, ref FacingDirection __result)
        {
            if (!(EnemyStateSync.EntersNow(__instance) is FacingDirection host) || host == __result) return;
            bool sideways = host == FacingDirection.Left || host == FacingDirection.Right;
            if (__1 == 2 && !sideways) return; // it has no such picture: the host's has turned since
            __instance.isFacingRight = host != FacingDirection.Left; // as the game sets it
            __instance.facingDirection = __result = host;
        }
    }
}
