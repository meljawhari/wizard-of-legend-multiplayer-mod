using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A super archer dashes sideways past its target and shoots five arrows from that line. It rolls the side, but takes the
    // other one when a wall is in the way, and with a target close by it backs off instead. A few centimetres decide
    // that, and a guest's archer then shot from the other side while its body followed the host's.
    // So the host sends which way its archer goes, and its own goes by what it has sent.
    [ModFeature]
    internal static class SuperArcherStrafe
    {
        private const byte Sideways = 1, ToTheRight = 2;
        private const float WorthTelling = 20f; // degrees

        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherStrafeState, bool> UseStrafe =
            AccessTools.FieldRefAccess<SuperArcher.SuperArcherStrafeState, bool>("useStrafe");
        private static readonly AccessTools.FieldRef<SuperArcher.SuperArcherStrafeState, bool> StrafeRight =
            AccessTools.FieldRefAccess<SuperArcher.SuperArcherStrafeState, bool>("strafeRight");

        // The guest's archer rolls all the same, so that its dice stay with the host's.
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(SuperArcher.SuperArcherStrafeState), "GetStrafeVector"),
                postfix: new HarmonyMethod(typeof(SuperArcherStrafe), nameof(SameWay)));

        private static void SameWay(SuperArcher.SuperArcherStrafeState __instance, SuperArcher ___parent, ref Vector2 __result)
        {
            if (NetManager.IsHost)
            {
                __result = EnemyStateSync.HostStrafes(___parent, __result,
                    (byte)((UseStrafe(__instance) ? Sideways : 0) | (StrafeRight(__instance) ? ToTheRight : 0)));
                return;
            }
            if (!NetManager.IsConnected || !EnemyStateSync.HostStrafed(___parent, out var way, out byte kind)) return;
            float off = Vector2.Angle(__result, way);
            if (off > WorthTelling)
                ThrottledLog.Info("super-archer", $"[EnemySync] {___parent.name} would have gone {off:F0} degrees off; it goes as on the host.");
            UseStrafe(__instance) = (kind & Sideways) != 0;
            StrafeRight(__instance) = (kind & ToTheRight) != 0;
            __result = way;
        }
    }
}
