using HarmonyLib;
using UnityEngine;

namespace WolMultiplayer
{
    internal static class EntitySpawnHostHooks
    {
        [HarmonyPatch(typeof(Summoner.SummonerMinionState), nameof(Summoner.SummonerMinionState.SummonEnemy))]
        internal static class SummonerMinionRelay
        {
            [HarmonyPrefix]
            static bool Prefix() => GuestSummonBlock.Prefix(); // guests get it from the host

            [HarmonyPostfix]
            static void Postfix(Summoner.SummonerMinionState __instance, Vector2 givenPosition,
                                BasicMinion ___currentMinion)
            {
                if (___currentMinion != null)
                    EntitySpawnSync.HostRelay(__instance.parent, ___currentMinion, __instance.minionPrefab,
                        givenPosition, __instance.healthValue);
            }
        }

        [HarmonyPatch(typeof(Summoner.SummonerSeekerState), nameof(Summoner.SummonerSeekerState.SummonEnemy))]
        internal static class SummonerSeekerRelay
        {
            [HarmonyPrefix]
            static bool Prefix() => GuestSummonBlock.Prefix(); // guests get it from the host

            [HarmonyPostfix]
            static void Postfix(Summoner.SummonerSeekerState __instance, Vector2 givenPosition,
                                Seeker ___currentSeeker)
            {
                if (___currentSeeker != null)
                    EntitySpawnSync.HostRelay(__instance.parent, ___currentSeeker, __instance.seekerPrefab,
                        givenPosition, __instance.healthValue);
            }
        }
    }
}
