using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An arc of fire flies on through whom it touches and bursts there. On the host it is through before the wizard that it threw comes to rest. On a guest that wizard is thrown by the host's
    // word, and the guest's own arcs come up to a tenth of a second behind it: one that had burst at it caught up with it 0.17 to 0.2 s later and burst at it once more. No blow belonged to that,
    // for those are the host's. In 6 of 9 runs a guest saw two bursts more than the host (ground-aims 2026-12-31_22-10-11, 64.7 s). So on a guest an enemy's arc bursts once at each wizard.
    // Not the arcs of wizards, whose touches are looked at elsewhere, and not the burst that the word of a broken thing asks for (PropSync), which names nobody.
    [ModFeature]
    internal static class ArcBursts
    {
        private static readonly Dictionary<FireArc, int> _burstAt = new Dictionary<FireArc, int>(); // a bit for each wizard

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(FireArc), "Start"), postfix: new HarmonyMethod(typeof(ArcBursts), nameof(FliesAnew)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FireArc), "OnTargetHit"), prefix: new HarmonyMethod(typeof(ArcBursts), nameof(MayBurst)));
            GoneThings.Sweep(_burstAt, (arc, _) => arc == null);
        }

        private static void FliesAnew(FireArc __instance) => _burstAt.Remove(__instance); // one of a pool is used again

        private static bool MayBurst(FireArc __instance, Entity __0)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !(__0 is Player wizard) || !(EnemyShots.OwnerOf(__instance) is Enemy)) return true;
            _burstAt.TryGetValue(__instance, out int at);
            int one = 1 << wizard.playerID;
            _burstAt[__instance] = at | one;
            return (at & one) == 0;
        }

        private static void OnSceneLoaded(string scene) => _burstAt.Clear();

        private static void OnSessionEnd() => _burstAt.Clear();
    }
}
