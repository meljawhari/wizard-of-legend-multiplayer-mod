using Chaos.AnimatorExtensions;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An enemy that roams, flees or changes its place rolls a few places as the state begins, and takes the first that it can reach. If there is none, it plays no picture,
    // and the state is over in the next frame. A laser orb then begins it anew at once: one that floats in a wall does so in every frame, for seconds. Each screen
    // rolled for itself. A guest's orb found a way where the host's had none, and stood there in the picture Idle while the host's still showed its attack
    // (attack-meets-2 2026-12-29_11-49-34, 367.1 s). So the host says with the state that there was no way (EnemyStateEntry.Choice).
    [ModFeature]
    internal static class RoamWays
    {
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Enemy.RoamState), nameof(Enemy.RoamState.OnEnter)),
                prefix: new HarmonyMethod(typeof(RoamWays), nameof(MayLook)), postfix: new HarmonyMethod(typeof(RoamWays), nameof(HasLooked)));

        private static EnemyNetId? CopyOf(Enemy enemy) => NetManager.IsConnected && !NetManager.IsHost ? EnemyStateSync.PuppetOf(enemy) : null;

        // Guest: the host's found none.
        private static bool MayLook(Enemy ___parent, ref bool ___isRoaming)
        {
            if (!(CopyOf(___parent) is EnemyNetId copy) || !copy.Choice) return true;
            ___isRoaming = false;
            return false;
        }

        private static void HasLooked(Enemy ___parent, ref bool ___isRoaming, ref int ___maxStopwatchID, float ___maxTime, string ___animName, bool ___updateFacingDirection)
        {
            if (NetManager.IsHost)
            {
                if (EnemyStateSync.IdOf(___parent.fsm) is EnemyNetId its) its.Choice = !___isRoaming;
                return;
            }
            if (___isRoaming || !(CopyOf(___parent) is EnemyNetId copy) || copy.Choice) return;
            // The host's found one. The place is no matter: the body goes where the host's does.
            ___isRoaming = true;
            ___maxStopwatchID = ChaosStopwatch.Begin(___maxTime, false, 0f, 0, 0);
            ___parent.anim.PlayDirectional(___animName + (___updateFacingDirection ? ___parent.facingDirection.ToString() : string.Empty), -1, 0f);
        }
    }
}
