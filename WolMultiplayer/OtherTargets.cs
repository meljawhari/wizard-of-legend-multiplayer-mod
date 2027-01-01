using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // Enemies also go for barricades, decoys, stone walls and turrets, but the enemy stream names only wizards.
    // A guest's enemy then kept the wizard it had before, and a thunder mage's ion spikes went another way than the
    // host's. So the host sends the direction of such an aim, and the guest's enemy aims that way too.
    // An aim at a wizard is told too, from wherever. Each screen used to aim by its own picture of the wizard: 3 to 8 degrees apart
    // for one that runs across (crossing 2026-12-27 22-45-43), and thrown past a thunder mage it was on his other side within a tenth of a second.
    // Nothing waits for it: an enemy aims as its state begins, and the stream tells of the state and of the aim in the same entry.
    // Few aim again later in a state. Then the last aim told can still be the one before: Aimed counts them, and a guest's enemy
    // keeps its own aim rather than an old one.
    // A mage looks twice for its volley, in two frames, and the message about the attack could leave between the two: the second look keeps the first aim (AimOfVolley).
    // Not for bosses, which have HostAims, nor for a dash, which sends where it goes.
    // The beam of a cyclops takes its way from the target's body as the attack begins and turns only slowly after it. With a wizard right beside
    // the cyclops it pointed 30 and 44 degrees elsewhere on two guests (playthrough-air 2026-12-28_10-42-22, 855.6 s).
    [ModFeature]
    internal static class OtherTargets
    {
        private static readonly AccessTools.FieldRef<FrostLancer.FrostLancerIceLanceState, Vector2> LanceWay =
            AccessTools.FieldRefAccess<FrostLancer.FrostLancerIceLanceState, Vector2>("throwVector");

        private static readonly AccessTools.FieldRef<Cyclops, Laser> BeamOf = AccessTools.FieldRefAccess<Cyclops, Laser>("currentLaser");
        private static readonly AccessTools.FieldRef<Laser, Vector3> BeamGoal = AccessTools.FieldRefAccess<Laser, Vector3>("targetVector");
        private static readonly AccessTools.FieldRef<Laser, TargetLine> BeamLine = AccessTools.FieldRefAccess<Laser, TargetLine>("targetLine0");
        private static readonly System.Reflection.MethodInfo AimBeam = AccessTools.DeclaredMethod(typeof(Laser), "InitAimVectors");

        private static void Patch(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(Enemy.SkillState), "UpdateTargetVector"),
                postfix: new HarmonyMethod(typeof(OtherTargets), nameof(SameAim)));
            h.Patch(AccessTools.DeclaredMethod(typeof(FrostLancer.FrostLancerIceLanceState), "CreateIceLance"),
                prefix: new HarmonyMethod(typeof(OtherTargets), nameof(SameLance)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Cyclops.CyclopsAttackState), "OnEnter"),
                postfix: new HarmonyMethod(typeof(OtherTargets), nameof(SameBeam)));
        }

        private static void SameAim(Enemy.SkillState __instance, ref Vector2 __result)
        {
            if (__instance.parent is Boss || __instance is Enemy.DashState) return;
            if (NetManager.IsHost && __instance is Mage.BaseSpreadShotState && __result != Vector2.zero)
            {
                EnemyStateSync.HostAimsVolley(__instance.parent, ref __result);
                __instance.targetVector = __result;
            }
            if (Same(__instance.parent, ref __result)) __instance.targetVector = __result;
        }

        // It aims its lance by a direction of its own, which is there when the lance is made.
        private static void SameLance(FrostLancer.FrostLancerIceLanceState __instance) => Same(__instance.parent, ref LanceWay(__instance));

        // ___targetTrans: null: it has nobody to aim at and makes no beam.
        private static void SameBeam(Cyclops ___parent, Transform ___targetTrans)
        {
            if (___targetTrans == null) return;
            var beam = BeamOf(___parent);
            Vector3 from = BeamLine(beam).transform.position;
            Vector2 goal = BeamGoal(beam) - from, way = goal;
            if (!Same(___parent, ref way)) return;
            BeamGoal(beam) = from + (Vector3)(way * goal.magnitude);
            AimBeam.Invoke(beam, null);
        }

        // True: this is a guest, and the aim is the host's now.
        private static bool Same(Enemy enemy, ref Vector2 way)
        {
            if (NetManager.IsHost)
            {
                if (enemy.closestTargetInfo != null && way != Vector2.zero) EnemyStateSync.HostPoints(enemy, way);
                return false;
            }
            if (!NetManager.IsConnected || !EnemyStateSync.HostPointed(enemy, out var aim)) return false;
            if (Vector2.Angle(way, aim) > 10f)
                ThrottledLog.Info("other-target", $"[EnemySync] {enemy.name} aims the way it does on the host.");
            way = aim;
            return true;
        }
    }
}
