using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The shards of a Frost Wing Dash hang on the wizard and fly off as its dash ends. They follow it at the end of each frame (FollowTransform.LateUpdate), so they flew off
    // from where it had been a frame before: up to 2 units, by how long that frame was. Their ends lay 1.6 units apart, and another shard touched the
    // enemy on their way (spells-water 2026-12-29_01-36-27, 175.8 and 173.4 s). In a session they are put to where the wizard is as they fly off, on every screen.
    // A friend's dash can last a frame or two longer here than on the host, whose shards have flown off and hit somebody by then. Ended by that word while they still hung on
    // the copy, two shards were gone as its dash ended; the game asks for none, threw, and never came to the next state: the friend stood in the picture of the dash for the rest
    // of the run (playthrough-earth 2026-12-29_05-41-22, client3, from 386.9 s on). The word waits now until they fly (PropSync.IsHeld), and one that is gone all the same is left out.
    [ModFeature]
    internal static class FrostWings
    {
        private static readonly AccessTools.FieldRef<FrostWingProjectile, FollowTransform> Hangs = AccessTools.FieldRefAccess<FrostWingProjectile, FollowTransform>("followTrans");

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(FrostWingProjectile), "Release"), prefix: new HarmonyMethod(typeof(FrostWings), nameof(FliesOff)));

        /// <summary>It is not on its way yet: it goes along with its wizard and strikes nobody.</summary>
        internal static bool HangsOn(FrostWingProjectile shard) => Hangs(shard) is FollowTransform hangs && hangs != null && hangs.followTransform != null;

        private static bool FliesOff(FrostWingProjectile __instance)
        {
            if (__instance == null) return false; // gone
            if (!NetManager.SessionActive) return true;
            var hangs = Hangs(__instance);
            if (hangs == null || hangs.followTransform == null) return true;
            Vector3 at = hangs.followTransform.position + hangs.followOffset; // as its LateUpdate
            __instance.transform.position = at;
            if (__instance.rigidbody2D != null) __instance.rigidbody2D.position = at;
            return true;
        }
    }
}
