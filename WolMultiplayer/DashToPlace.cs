using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    // Four attacks of the lightning boss begin at a certain place. If he is not there, the attack leaves in the moment it begins, he dashes
    // there, and it begins once more (LightningBoss.DashToPosition). A copy stands a little beside or behind the host's boss, and somebody who
    // joins finds him in the middle of an attack: asked itself, it would leave an attack that goes on on the host. So it goes by the host's.
    // The end of the dash looks as on the host, too (Lands).
    [ModFeature]
    internal static class DashToPlace
    {
        private static readonly AccessTools.FieldRef<LightningBoss, LightningBoss.LightningBossDashState> Dash =
            AccessTools.FieldRefAccess<LightningBoss, LightningBoss.LightningBossDashState>("dashState");
        private static readonly AccessTools.FieldRef<LightningBoss.LightningBossDashState, Vector3?> Place =
            AccessTools.FieldRefAccess<LightningBoss.LightningBossDashState, Vector3?>("targetPosOverride");
        private static readonly AccessTools.FieldRef<LightningBoss.LightningBossDashState, string> Next =
            AccessTools.FieldRefAccess<LightningBoss.LightningBossDashState, string>("queuedStateName");
        private static readonly AccessTools.FieldRef<LightningBoss.LightningBossDashState, float> Takes =
            AccessTools.FieldRefAccess<LightningBoss.LightningBossDashState, float>("dashTime");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss), "DashToPosition"), prefix: new HarmonyMethod(typeof(DashToPlace), nameof(AsOnHost)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LightningBoss.LightningBossDashState), "OnExit"), prefix: new HarmonyMethod(typeof(DashToPlace), nameof(Lands)));
        }

        // He dashes as a statue, which breaks as he goes on to the attack. The host's word of that attack can come a frame before the copy is as far: it left
        // the dash without the debris and the sound (playthrough-loop 2026-12-28_08-48-59, 1796.2 s, on both guests). Not when a blow or his death ends the dash.
        private static void Lands(LightningBoss.LightningBossDashState __instance, LightningBoss ___parent, bool ___dashEndAnimDone, Vector3 ___targetPos)
        {
            if (___dashEndAnimDone || Network.EnemyStateSync.PuppetOf(___parent) == null) return;
            string attack = Next(__instance);
            if (string.IsNullOrEmpty(attack) || ___parent.fsm.nextStateName != attack) return;
            LightningBoss.EmitStatueMetalBreak(___targetPos);
            Network.ThrottledLog.Info("dash-lands", $"[EnemySync] {___parent.name} goes on to {attack} before its copy's dash is over: the statue breaks now.");
        }

        // __result: he dashes first, and the attack that asks leaves. The dash itself comes with the host's news.
        private static bool AsOnHost(LightningBoss __instance, string __0, Vector3? __1, float __2, ref bool __result)
        {
            var copy = Network.EnemyStateSync.PuppetOf(__instance);
            if (copy == null) return true;
            __result = Network.EnemyStateSync.LeftAtOnce(copy);
            if (!__result) return false;
            var dash = Dash(__instance);
            Next(dash) = __0;
            Place(dash) = __1;
            Takes(dash) = __2;
            return false;
        }
    }
}
