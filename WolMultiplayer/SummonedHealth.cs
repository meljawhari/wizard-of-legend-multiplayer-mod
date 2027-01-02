using System;
using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Host: who calls an enemy gives it its health only after Enemy.Spawn, where guests are told of it: a clone of the super rogue has 5, one that a summoner calls 25.
    // The guest's copy had the health of its kind until the stream told of it, and the stream can be late: 140 for 180 ms (last-shots-2+fps120 2026-12-31_19-51-39, 303.2 s).
    // So the news waits until the caller is done, in the same moment, and carries the health.
    [ModFeature]
    internal static class SummonedHealth
    {
        private static readonly NewsAfterCall<KeyValuePair<Enemy, byte[]>> _news = new NewsAfterCall<KeyValuePair<Enemy, byte[]>>(); // one may call another

        // Those whose guests' copies are stopped by GuestSummonBlock: everything that calls enemies during play, but factories and chests, which leave the health as it is.
        private static void Patch(Harmony h)
        {
            Of(h, typeof(Enemy.SummonState), nameof(Enemy.SummonState.SummonEnemy));
            Of(h, typeof(SuperSummoner.SuperSummonerSummonState), nameof(SuperSummoner.SuperSummonerSummonState.SummonOrbFamiliar));
            Of(h, typeof(SuperRogue), nameof(SuperRogue.SummonClone));
            Of(h, typeof(FinalBoss.FinalBossChaosSummonState), nameof(FinalBoss.FinalBossChaosSummonState.SpawnLaserOrb));
            Of(h, typeof(LightningBoss.LightningBossShockBlenderState), nameof(LightningBoss.LightningBossShockBlenderState.SummonMetalOrb));
        }

        private static void Of(Harmony h, Type type, string method) =>
            h.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(SummonedHealth), nameof(Begins)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(SummonedHealth), nameof(IsDone)));

        private static void OnSessionEnd() => _news.Clear();

        private static void Begins(out bool __state) => __state = _news.Begins(NetManager.IsConnected && NetManager.IsHost);

        private static void IsDone(bool __state) =>
            _news.IsDone(__state, NetManager.IsConnected, one => EnemyStateSync.HostTell(MsgType.EnemySpawn, EnemyStateSync.WithHealthOf(one.Key, one.Value)));

        /// <summary>Host: guests hear of an enemy that came during play.</summary>
        internal static void Tell(Enemy enemy, byte[] spawn)
        {
            if (_news.Runs) _news.Waits(new KeyValuePair<Enemy, byte[]>(enemy, spawn));
            else EnemyStateSync.HostTell(MsgType.EnemySpawn, EnemyScaling.GivesHealthNow(enemy) ? EnemyStateSync.WithHealthOf(enemy, spawn) : spawn);
        }
    }
}
