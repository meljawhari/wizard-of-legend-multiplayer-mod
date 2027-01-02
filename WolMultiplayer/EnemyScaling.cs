using System.Linq;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The health that an enemy has more than the game gives it: Group Balance (GroupBalance.cs, Network/BalanceTable.cs). The option "Tougher Enemies"
    // (id 17), which did only this, is one of its values now.
    //
    // Only the host does this. A guest shows the health and the maximum it is sent (EnemyState), also when its copy starts.
    [ModFeature]
    internal static class EnemyScaling
    {
        private const string ModId = "MultiplayerEnemyHealth";

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Enemy), "ApplyGlobalStats"),
                postfix: new HarmonyMethod(typeof(EnemyScaling), nameof(AfterGlobalStats)));
        }

        /// <summary>Host: guests cannot know the health of this new enemy. It has it now, and not only as it starts; that changes nothing then, as each mod is there once.</summary>
        internal static bool GivesHealthNow(Enemy enemy)
        {
            if (GroupBalance.HealthFactor(enemy) <= 1f) return false;
            GlobalStats.Invoke(enemy, null);
            return true;
        }

        private static readonly System.Reflection.MethodInfo GlobalStats = AccessTools.Method(typeof(Enemy), "ApplyGlobalStats");

        // Runs in Enemy.Start. An enemy in a room nobody has entered yet starts later, with the
        // number of wizards at that time.
        private static void AfterGlobalStats(Enemy __instance)
        {
            if (NetManager.IsConnected && !NetManager.IsHost) EnemyStateSync.KeepHostsHealth(__instance);
            float factor = GroupBalance.HealthFactor(__instance);
            if (factor <= 1f) return;
            if (__instance is Boss || __instance is MiniBoss)
            {
                __instance.health.healthStat.AddMod(new OfABoss(factor));
                return;
            }
            // LateMultiplicative comes after everything the game adds, now or later (boss phases).
            // fillToNewMax like the game's own health modifier: recalculating must not leave a gap.
            __instance.health.healthStat.AddMod(new NumVarStatMod(ModId, factor - 1f, 0,
                VarStatModType.LateMultiplicative, true));
        }

        // The game sets a boss's health by a modifier of the kind Override, and then it asks no other one: multiplied like any enemy's it stayed as it was, in every release with "Tougher
        // Enemies" too (group-balance 2027-01-01_20-09-38). The first Override is the one that counts, and this one is always first. It takes the one that would have counted without
        // it, also one that a later form of the last boss brings, and multiplies that.
        private sealed class OfABoss : NumVarStatMod
        {
            private readonly float _factor;

            internal OfABoss(float factor) : base(ModId, factor, int.MinValue, VarStatModType.Override, false) => _factor = factor;

            public override void Apply(VarStat<float> stat)
            {
                var games = stat.modifiers.Where(mod => mod != this).ToList();
                var sets = games.FirstOrDefault(mod => mod.modType == VarStatModType.Override);
                if (sets != null) sets.Apply(stat);
                else games.ForEach(mod => mod.Apply(stat)); // the last boss's first form
                stat.ModifiedValue *= _factor;
                if (sets == null || sets is NumVarStatMod { fillToNewMax: true }) stat.CurrentValue = stat.ModifiedValue;
            }
        }
    }
}
