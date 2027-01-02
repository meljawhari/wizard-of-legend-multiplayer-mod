using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A mimic bites in the middle of its leap: its picture calls PlayChompEffect, and sparks fly. The attack itself notes nothing of it, and a mimic that was hit
    // 14 ms after that had bitten on no other screen than the host's: the copy, a little behind, had not come there (playthrough-loop on 588, 1998.7 s).
    // So the blow or the death that ends the attack says it (EnemyStateSync.CameOff), and the sparks fly then.
    [ModFeature]
    internal static class MimicBite
    {
        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(MimicEnemy.MimicAttackState), nameof(MimicEnemy.MimicAttackState.OnEnter)),
                prefix: new HarmonyMethod(typeof(MimicBite), nameof(Leaps)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MimicEnemy), nameof(MimicEnemy.PlayChompEffect)),
                postfix: new HarmonyMethod(typeof(MimicBite), nameof(HasBitten)));
        }

        private static void Leaps(MimicEnemy ___parent) => Note(___parent, false);
        private static void HasBitten(MimicEnemy __instance) => Note(__instance, true);

        private static void Note(MimicEnemy mimic, bool bitten)
        {
            if (NetManager.IsConnected && EnemyStateSync.IdOf(mimic.fsm) is EnemyNetId id) id.HasBitten = bitten;
        }

        /// <summary>Guest: the host's mimic had bitten before its attack was ended.</summary>
        internal static void BiteFirst(EnemyNetId copy)
        {
            if (copy.HasBitten || copy.StateDone || !(copy.Entity is MimicEnemy mimic) || !(mimic.fsm?.currentState is MimicEnemy.MimicAttackState)) return;
            PictureTwice.Make(copy, PictureTwice.Bite, "", mimic.PlayChompEffect);
            ThrottledLog.Info("mimic-bite", $"[EnemySync] The bite of {mimic.name} that a blow or a death ended comes with it");
        }
    }
}
