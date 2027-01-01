using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The minions of a summoner (BasicMinion, Seeker). They are not Enemies, so Enemy.Spawn never
    // sees them. The host gives each one an id and announces it with EntitySpawn (MinionSpawn).
    //   summoner id 0xFF00 + slot: a wizard's helper (WizardHelpers)
    // The guest takes the prefab from its own copy of the summoner. From then on a minion is
    // driven like an enemy: EnemyState and EnemyDied (EnemyStateSync).
    internal static class EntitySpawnSync
    {
        private const float SummonedScale = 1.25f;  // as in the game's SummonEnemy methods
        private const float SeekerDuration = 2.5f;

        private static readonly System.Reflection.FieldInfo StatesField = AccessTools.Field(typeof(FSM), "states");

        // -- Host -----------------------------------------------------------------------------

        internal static void HostRelay(Enemy summoner, Entity minion, GameObject prefab, Vector2 at, int hp)
        {
            if (!NetManager.IsHost) return;
            var summonerId = summoner.GetComponent<EnemyNetId>();
            if (summonerId != null) HostRelay(summonerId.Id, minion, prefab.name, at, hp);
        }

        internal static void HostRelay(int summonerId, Entity minion, string prefab, Vector2 at, int hp, bool signature = false, bool upgraded = false)
        {
            var netId = EnemyStateSync.HostAddMinion(minion);
            netId.MinionSpawn = new MinionSpawn { Id = netId.Id, SummonerId = summonerId, Prefab = prefab, X = at.x, Y = at.y, Hp = hp, Signature = signature, Upgraded = upgraded }.Write();
            EnemyStateSync.HostTell(MsgType.EntitySpawn, netId.MinionSpawn);
        }

        // -- Guest ----------------------------------------------------------------------------

        internal static void ClientSpawn(byte[] data)
        {
            var news = MinionSpawn.Read(data);
            int id = news.Id, summonerId = news.SummonerId, hp = news.Hp;
            string prefab = news.Prefab;
            var at = new Vector2(news.X, news.Y);
            if (EnemyStateSync.IsKnown(id)) return;
            if (summonerId >= WizardHelpers.SummonerBase)
            {
                WizardHelpers.Name(id, summonerId - WizardHelpers.SummonerBase, news);
                return;
            }
            // Also one that has died since: its minion lives on, and would be seen by the host alone.
            if (EnemyStateSync.EntityOrFallen(summonerId) is Enemy summoner && summoner != null && summoner.fsm != null)
                foreach (var state in ((Dictionary<string, IState>)StatesField.GetValue(summoner.fsm)).Values)
                {
                    if (state is Summoner.SummonerMinionState minions && minions.minionPrefab.name == prefab)
                    {
                        EnemyStateSync.Bind(CreateMinion(summoner, minions, at, hp), id);
                        return;
                    }
                    if (state is Summoner.SummonerSeekerState seekers && seekers.seekerPrefab.name == prefab)
                    {
                        EnemyStateSync.Bind(CreateSeeker(summoner, seekers, at, hp), id);
                        return;
                    }
                }
            Plugin.Log.LogWarning($"[EntitySpawn] minion {id} not created: no summoner {summonerId} here");
        }

        // As in Summoner.SummonerMinionState.SummonEnemy.
        private static Entity CreateMinion(Enemy summoner, Summoner.SummonerMinionState state, Vector2 at, int hp)
        {
            var minion = Create(state.minionPrefab, summoner, at).GetComponent<BasicMinion>();
            minion.parentTrans = summoner.transform;
            minion.isEnemy = true;
            minion.SetSkillInfo(summoner.skillCategory, state.skillID, 1, false);
            minion.useSummonDuration = false;
            minion.useBurst = summoner.DifficultyValue > 0f;
            minion.startingHealth = hp;
            return minion;
        }

        // As in Summoner.SummonerSeekerState.SummonEnemy.
        private static Entity CreateSeeker(Enemy summoner, Summoner.SummonerSeekerState state, Vector2 at, int hp)
        {
            var from = summoner.transform;
            SoundManager.PlayAudioWithDistance("StandardThrow", at);
            var seeker = Create(state.seekerPrefab, summoner, from.position).GetComponent<Seeker>();
            seeker.SetTransforms(from, from, null);
            seeker.SetThrowPosition(at);
            seeker.isEnemy = true;
            seeker.attack.SetAttackInfo(summoner.skillCategory, state.skillID, 1, false);
            seeker.startingHealth = hp;
            seeker.SetDuration(SeekerDuration);
            return seeker;
        }

        private static GameObject Create(GameObject prefab, Enemy summoner, Vector2 at)
        {
            var created = (GameObject)UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
            created.name = prefab.name + summoner.skillCategory;
            created.transform.localScale *= SummonedScale;
            return created;
        }
    }
}
