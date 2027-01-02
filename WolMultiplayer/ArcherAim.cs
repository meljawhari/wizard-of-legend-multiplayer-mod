using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An archer draws for about a second and follows its target with the bow, then holds still for a moment and
    // shoots. A guest's archer does that a little later than the host's, and when its target runs past at close
    // range, it held still in quite another direction. So the host sends where its archer holds, and the
    // guest's holds and shoots there too. Until that has come, the guest's own aim counts.
    // The frost archer holds its aim for 0.2 s before the first of its five shards flies, and until the last has. The super archer has
    // two such shots, an arrow and a fan of five.
    [ModFeature]
    internal static class ArcherAim
    {
        private const float WorthTelling = 10f; // degrees

        /// <summary>The line that shows where its one arrow, or its row of them, will go.</summary>
        internal static TargetLine? LineOf(Enemy archer) =>
            archer is SuperArcher super ? super.mainTargetLine : archer is Archer usual ? usual.targetLine : null;

        private static void Patch(Harmony h)
        {
            foreach (var shot in new[] { typeof(Archer.ArcherAttackSkillState), typeof(FrostArcher.FrostArcherAttackState),
                         typeof(SuperArcher.SuperArcherAttackState), typeof(SuperArcher.SuperArcherSpreadShotState) })
                h.Patch(AccessTools.DeclaredMethod(shot, nameof(SuperArcher.SuperArcherSpreadShotState.Update)),
                    prefix: new HarmonyMethod(typeof(ArcherAim), nameof(TakeHostsAim)),
                    postfix: new HarmonyMethod(typeof(ArcherAim), nameof(TellAim)));
        }

        /// <summary>Guest: the host's fan has flown, so in its next step the copy's does too, the way the host held it.</summary>
        internal static void LetFly(SuperArcher.SuperArcherSpreadShotState fan)
        {
            ChaosStopwatch.Stop(fan.chargeStopwatchID);
            ChaosStopwatch.Stop(fan.chargeDelayStopwatchID);
            fan.lineLocked = true;
        }

        /// <summary>It follows its target no more and has not shot everything yet. aim: which way it holds its bow.</summary>
        internal static bool Holds(Enemy.SkillState shot, out Vector2 aim)
        {
            switch (shot)
            {
                case FrostArcher.FrostArcherAttackState frost: // "created" is true once it has all five
                    aim = frost.aimVector;
                    return frost.projectileCreated && !frost.projectileReleased && ChaosStopwatch.Check(frost.chargeDelayStopwatchID);
                case Archer.ArcherAttackSkillState bow:
                    aim = bow.aimVector;
                    return bow.lineLocked && !bow.projectileReleased;
                case SuperArcher.SuperArcherAttackState bow:
                    aim = bow.aimVector;
                    return bow.lineLocked && !bow.projectileReleased;
                case SuperArcher.SuperArcherSpreadShotState fan:
                    aim = fan.aimVector;
                    return fan.lineLocked && !fan.projectileReleased;
                default:
                    aim = Vector2.zero;
                    return false;
            }
        }

        private static void TellAim(Enemy.SkillState __instance)
        {
            if (NetManager.IsHost && Holds(__instance, out var aim)) EnemyStateSync.HostHolds(__instance.parent, aim);
        }

        private static void TakeHostsAim(Enemy.SkillState __instance)
        {
            if (!NetManager.IsConnected || NetManager.IsHost || !Holds(__instance, out var own)) return;
            var archer = __instance.parent;
            if (!EnemyStateSync.HostHeld(archer, out var aim)) return;
            float off = Vector2.Angle(own, aim);
            if (off > WorthTelling)
                ThrottledLog.Info("archer-aim", $"[EnemySync] {archer.name} aimed {off:F0} degrees off; it shoots as on the host.");
            // The rest is what the game does with an aim (AimTowardsTarget).
            var arm = Globals.GetRotationVector(aim);
            if (!archer.isFacingRight) arm.z = -arm.z;
            arm.z += 90f;
            switch (__instance)
            {
                case Archer.ArcherAttackSkillState bow:
                    bow.aimVector = aim;
                    bow.armVector = arm;
                    bow.parent.bowArm.localEulerAngles = arm;
                    bow.parent.targetLine.aimVector = aim;
                    break;
                case SuperArcher.SuperArcherAttackState bow:
                    bow.aimVector = aim;
                    bow.armVector = arm;
                    bow.parent.bowArm.localEulerAngles = arm;
                    bow.parent.mainTargetLine.aimVector = aim;
                    break;
                case SuperArcher.SuperArcherSpreadShotState fan:
                    fan.aimVector = aim;
                    fan.armVector = arm;
                    fan.parent.bowArm.localEulerAngles = arm;
                    fan.parent.SetTargetLineVector(aim);
                    break;
            }
        }
    }
}
