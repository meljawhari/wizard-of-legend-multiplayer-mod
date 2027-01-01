using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The rock of Grasping Earth closes around whom it holds. Every screen decided by itself whom the arcana reached, so somebody
    // could be held without anything to see, or walk about with a rock around them. Now the host says who is in one
    // (TargetCaught 0x3D, like the bubble of Aqua Prison), and a guest makes a rock only then.
    // Whether it is an upgraded one the host says too. A guest took that from its own copy of the wave, and with an enemy close by the word can come first: its rock then struck
    // every 0.5 s and not every 0.375, and broke 1.1 s early (spells-earth+fps120 2026-12-31_21-10-11, 203.6 s).
    // The lances and the vacuum shot need nothing: they fly on as if they had touched nobody, and drag along by speed alone.
    // The game's code also has a Frost Punch with ice of its own, but no wizard can have it: nothing creates it.
    [ModFeature]
    internal static class GripSync
    {
        private static readonly AccessTools.FieldRef<GraspingEarthWave, bool> HasRock = AccessTools.FieldRefAccess<GraspingEarthWave, bool>("targetHit");

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(GripSync), name);
            h.Patch(AccessTools.DeclaredMethod(typeof(GraspingEarthWave), "GrabTarget"), prefix: Own(nameof(MayGrab)), postfix: Own(nameof(Grabbed)));
        }

        private static bool IsGuest => NetManager.IsConnected && !NetManager.IsHost;

        // A dummy that only this screen has is its own.
        private static bool IsShared(Entity target) => target is Player || target.GetComponent<EnemyNetId>() != null;

        private static Player? WizardOf(string? category)
        {
            foreach (var wizard in GameController.playerScripts)
                if (wizard != null && wizard.skillCategory == category) return wizard;
            return null;
        }

        private static void Tell(Player by, Entity target, bool upgraded)
        {
            if (!NetManager.SessionActive || !NetManager.IsHost || !IsShared(target)) return;
            Vector2 at = target.transform.position;
            var enemy = target.GetComponent<EnemyNetId>();
            NetManager.SendMsg(MsgType.TargetCaught, TargetCaughtWire.Write(new TargetCaught
            {
                Caster = (byte)by.playerID, By = Catcher.Rock, Target = target is Player wizard ? (byte)wizard.playerID : TargetCaught.Enemy,
                EnemyId = target is Player ? (ushort)0 : (ushort)enemy.Id, X = at.x, Y = at.y, Upgraded = upgraded
            }));
        }

        /// <summary>Guest: the host's news.</summary>
        internal static void Hear(TargetCaught touch)
        {
            var by = TargetCaughtSync.WizardAt(touch.Caster);
            var target = TargetCaughtSync.TargetOf(touch);
            if (by != null && target != null) MakeRock(by, target, touch.Upgraded);
        }

        private static bool MayGrab(GraspingEarthWave __instance, Entity __0, out bool __state)
        {
            __state = HasRock(__instance);
            bool may = !IsGuest || __0 == null || !IsShared(__0) || WizardOf(__instance.waveSkillCategory) == null;
#if DEBUG
            if (!may) TargetCaughtSync.TouchedHere++;
#endif
            return may;
        }

        private static void Grabbed(GraspingEarthWave __instance, Entity __0, bool __state)
        {
            if (__state || !HasRock(__instance) || !NetManager.IsHost) return;
            var by = WizardOf(__instance.waveSkillCategory);
            if (by != null) Tell(by, __0, __instance.isEmpowered);
        }

        // As GraspingEarthWave.GrabTarget does it.
        private static void MakeRock(Player by, Entity target, bool upgraded)
        {
            Vector3 at = target.transform.position;
            var rock = ((GameObject)Object.Instantiate(GraspingEarth.Prefab, at + GraspingEarth.SpawnOffset, Quaternion.identity)).GetComponent<GraspingEarth>();
            rock.attack.SetAttackInfo(by.skillCategory, Player.UseGraspingEarth.staticID, 1, false);
            rock.targetEntity = target;
            rock.isEmpowered = upgraded;
            SoundManager.PlayWithDistAndSPR("BoulderShield", by.transform.position, 1f); // where its wave begins, as in the game, and not at the target
        }
    }
}
