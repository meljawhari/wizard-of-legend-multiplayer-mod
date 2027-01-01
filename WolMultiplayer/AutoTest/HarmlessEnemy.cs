#if DEBUG
using System.Collections.Generic;
using HarmonyLib;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// An enemy that comes closer and strikes only when the test orders an attack. A reach of 0 alone did not do that: one that surrounds its target strikes as soon as it
    /// stands on its place around it, and with a reach of 0 that place is the target itself. So whoever could be walked into was struck (moments-2 2026-12-28_18-57-05).
    /// About sixty tests had it so. PatchCheck (Scripted.cs) keeps this the only way.
    /// </summary>
    [ModFeature]
    internal static class HarmlessEnemy
    {
        private const float NoReach = 0.0001f; // 0: the game puts it onto its target in the last step, and it has arrived
        private const float AlsoNoReach = 100f * NoReach; // an archer's attack looks a little further than its reach

        // Its reach before, by instance: some attacks make something as wide as it. The guest's copy keeps its own.
        private static readonly Dictionary<int, float> _reach = new Dictionary<int, float>();

        internal struct Ways
        {
            internal float Reach;
            internal bool Surrounds;
        }

        private static readonly AccessTools.FieldRef<Enemy.ChaseState, float> ChasesTo = AccessTools.FieldRefAccess<Enemy.ChaseState, float>("chaseRadius");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Enemy), "UpdateTargetInfo"), prefix: Own(nameof(SeesAsUsual)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Enemy), "HandleExtraSkills"), prefix: Own(nameof(NoSpecials)));
            h.Patch(AccessTools.DeclaredMethod(typeof(ThunderMage.ThunderMageIonSpreadState), "CreateIonSpike"), prefix: Own(nameof(SpikeBegins)), finalizer: Own(nameof(Made)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FlameZoneEnemy.FlameZoneAttackState), "ExecuteAttack"), prefix: Own(nameof(FireBegins)), finalizer: Own(nameof(Made)));
        }

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(HarmlessEnemy), name);

        // Attacks of archers, of the turret and of the plant look for their target within their reach. With 0 the game looks as far as the enemy sees; with next to
        // nothing it found nobody, and the attack that the test had ordered was over in its next update (attack-meets-1 2026-12-28_21-24-42).
        // Only in an attack: an orb asks the same to decide whether to rush.
        private static void SeesAsUsual(Enemy __instance, ref float __0)
        {
            if (__0 > 0f && __0 <= AlsoNoReach && __instance.fsm != null && IsAttack(__instance.fsm.currentState)) __0 = 0f;
        }

        private static bool IsAttack(IState state) => state is Enemy.SkillState || state is EnemyTurret.TurretAttackState || state is PoisonPlant.PoisonPlantAttackState;

        // Its special attacks have a reach of their own: a wind lancer used one 0.3 s after it was there, and a super lancer was in the middle of one when the test
        // ordered another (leap-strike 2026-12-28_21-56-55). last-shots decides this by itself.
        private static bool NoSpecials(Enemy __instance, ref bool __result, bool __runOriginal)
        {
            if (!__runOriginal || __instance.attackRadius != NoReach) return true;
            __result = false;
            return false;
        }

        // The spikes fly as far as its reach and one unit more, and the fire falls anywhere within it.
        private static void SpikeBegins(ThunderMage.ThunderMageIonSpreadState __instance, out Enemy? __state) => __state = Reaches(__instance.parent);

        private static void FireBegins(FlameZoneEnemy.FlameZoneAttackState __instance, out Enemy? __state) => __state = Reaches(__instance.parent);

        private static Enemy? Reaches(Enemy enemy)
        {
            if (enemy.attackRadius != NoReach || !_reach.TryGetValue(enemy.GetInstanceID(), out float reach)) return null;
            enemy.attackRadius = reach;
            return enemy;
        }

        private static void Made(Enemy? __state)
        {
            if (!ReferenceEquals(__state, null)) __state.attackRadius = NoReach;
        }

        /// <returns>How it was, for <see cref="Restore"/>.</returns>
        internal static Ways Make(Enemy enemy)
        {
            var was = new Ways { Reach = enemy.attackRadius, Surrounds = enemy.surroundTarget };
            if (was.Reach != NoReach) _reach[enemy.GetInstanceID()] = was.Reach; // some tests do it twice
            enemy.attackRadius = NoReach;
            enemy.surroundTarget = false;
            if (enemy.fsm == null) return was;
            // A chase that has begun goes as far as was right then, and one that no longer surrounds would strike there.
            if (enemy.fsm.HasState("Chase") && enemy.fsm.GetState("Chase") is Enemy.ChaseState chase) ChasesTo(chase) = NoReach;
            if (enemy.fsm.currentStateName == "Surround") enemy.fsm.ChangeState(enemy.fsm.HasState("Chase") ? "Chase" : enemy.fsm.defaultStateName);
            return was;
        }

        internal static void Restore(Enemy enemy, Ways was)
        {
            enemy.attackRadius = was.Reach;
            enemy.surroundTarget = was.Surrounds;
            if (enemy.fsm != null && enemy.fsm.HasState("Chase") && enemy.fsm.GetState("Chase") is Enemy.ChaseState chase)
                ChasesTo(chase) = was.Surrounds ? enemy.surroundRadius : was.Reach; // as the state itself does when it begins
        }
    }
}
#endif
