using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // An earth minion leaps up and is thrown down again by a second throw from where it is in the air (EarthMinionAttackState.SetThrowVars). The original game gives that throw the
    // place of the wrong part, the rock within the body that the throw moves, so for the first step of the fall the rock is under the ground, 5.5 units below. A minion that ended
    // in just that step left its rubble there on one screen, and in the air on the others (moments-3 2026-12-29_03-41-30, 44.7 s, and 03-25-04, 249.6 s).
    [ModFeature]
    internal static class MinionFall
    {
        private static readonly AccessTools.FieldRef<ThrownItem, Transform?> Moves = AccessTools.FieldRefAccess<ThrownItem, Transform?>("spriteTrans");
        private static readonly AccessTools.FieldRef<ThrownItem, Vector3> From = AccessTools.FieldRefAccess<ThrownItem, Vector3>("spriteStartPosition");

        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(EarthMinion.EarthMinionAttackState), "SetThrowVars"),
            postfix: new HarmonyMethod(typeof(MinionFall), nameof(FallsFromWhereItIs)));

        private static void FallsFromWhereItIs(EarthMinion.EarthMinionAttackState __instance, bool __0)
        {
            if (!__0 || !NetManager.IsConnected) return;
            var thrown = __instance.parent.thrownItem;
            var moves = thrown != null ? Moves(thrown) : null;
            if (moves != null) From(thrown!) = moves.localPosition;
        }
    }
}
