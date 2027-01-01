using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The super summoner sends the orbs around it out in three waves. It goes by its list of orbs, which it fills as it
    // calls them; on a guest the host calls them, so the list was empty and the attack was over at once: no cast, no
    // dust, no flash where an orb leaves and arrives, and its armor seemed to be gone three seconds early. So a guest
    // fills the list before each wave. Where the orbs are and what they do still comes from the host.
    // An ordinary summoner in the same room calls orbs of the same kind. The host says which are the super summoner's: a guest
    // gave every orb the super one's attack, and sent them all out with its waves (playthrough-earth, version 363, 264.7 s).
    [ModFeature]
    internal static class SummonerOrbs
    {
        private static readonly AccessTools.FieldRef<SuperSummoner, List<Entity>> Orbs =
            AccessTools.FieldRefAccess<SuperSummoner, List<Entity>>("orbChList");

        /// <summary>Host: the super summoner is calling an orb.</summary>
        internal static bool Calls { get; private set; }

        /// <summary>Host: a super summoner is putting its orbs somewhere else. Each then begins to stand anew (EnemyStateEntry.PutGoal). last-moments does the same.</summary>
        internal static bool Puts;

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(SuperSummoner.SuperSummonerSummonState), "SummonOrbFamiliar"),
                    prefix: new HarmonyMethod(typeof(SummonerOrbs), nameof(CallBegins)),
                    finalizer: new HarmonyMethod(typeof(SummonerOrbs), nameof(CallEnds)));
            foreach (string wave in new[] { "FireMinions", "RecallMinions" })
                h.Patch(AccessTools.DeclaredMethod(typeof(SuperSummoner.SuperSummonerBlastState), wave),
                        prefix: new HarmonyMethod(typeof(SummonerOrbs), nameof(WavePrefix)),
                        finalizer: new HarmonyMethod(typeof(SummonerOrbs), nameof(WaveIsOut)));
        }

        private const string SummonState = "SuperSummonerOrbMinion";

        // The host's summoner tells each orb its attack after it has made it (SuperSummonerSummonState.SummonOrbFamiliar), as with MetalOrbs. The orbs
        // of a guest come with the host's news, so theirs was that of any orb. The skill is the name that the state gives itself.
        internal static void Arm(OrbFamiliar orb)
        {
            if (orb.attack == null) return;
            foreach (var pair in EnemyStateSync.SnapshotIds())
                if (pair.Value is SuperSummoner summoner && summoner.transform.parent == orb.transform.parent
                    && EnemyStateSync.StateOf(summoner.fsm, SummonState) is Enemy.SkillState state)
                {
                    orb.attack.SetAttackInfo(summoner.skillCategory, state.skillID, 1, false);
                    return;
                }
        }

        private static void CallBegins() => Calls = true;

        private static void CallEnds() => Calls = false;

        private static void WaveIsOut() => Puts = false;

        private static void WavePrefix(SuperSummoner ___parent)
        {
            Puts = NetManager.IsHost;
            if (!NetManager.IsConnected || NetManager.IsHost) return;
            var orbs = Orbs(___parent);
            orbs.Clear();
            // By id, which is the order in which the host called them: their places in the line go by it.
            foreach (var pair in EnemyStateSync.SnapshotIds().OrderBy(p => p.Key))
                if (pair.Value is OrbChargeFamiliar && pair.Value.GetComponent<EnemyNetId>().CalledOrb && pair.Value.transform.parent == ___parent.transform.parent) orbs.Add(pair.Value);
        }
    }
}
