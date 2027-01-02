using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The game sets a wizard down beside another: the second as it joins, all others as a level begins or as one of them enters a boss room, and one that gets up again.
    // It draws one of nine places: the eight around the other wizard and that one's own, and does not ask whether another wizard stands there. Two of three friends stood
    // inside each other so. And it takes a draw of exactly 0,0, where the host stands in the hub, for "no place": it draws again and adds a small ring to the portal, which
    // guests know nothing of (guest-leaves-3p 2027-01-01_12-41-14, 25.4 s: the sound of that ring on the host only). In a session the free place furthest from everybody is taken.
    // Nothing free around that wizard: the game's own way, which then shares that one's place.
    [ModFeature]
    internal static class SetDownBeside
    {
        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), "TeleportToPartner"), prefix: new HarmonyMethod(typeof(SetDownBeside), nameof(Beside)));

        // __0: beside whom, -1 for anybody. __1: with a portal.
        private static bool Beside(Player __instance, int __0, bool __1, ref bool __result)
        {
            if (!NetManager.IsConnected || __instance.fsm != null && __instance.fsm.currentStateName.Contains("Dead")) return true;
            Player? partner = null;
            var wizards = new List<Vector2>();
            foreach (var other in GameController.activePlayers)
            {
                if (other == null || other == __instance) continue;
                wizards.Add(other.transform.position);
                if (partner == null && (__0 == -1 || other.playerID == __0)) partner = other;
            }
            if (partner == null) return true;
            Vector2 created = __instance.transform.position;
            List<Vector2> free = Entity.GetAvailableNearbyLocations(partner.transform.position, true);
            // Guests show the portal by the same question.
            if (__1) free.RemoveAll(at => !Arrivals.ThroughPortal(created.x, created.y, at.x, at.y));
            if (!(FairPlaces.Furthest(free, wizards) is Vector2 place)) return true;
            if (__1) Player.SpawnAllyPortal(place, 1f, true);
            __instance.transform.position = place;
            SurvivalRoomSync.PulledTo.SetValue(__instance, place); // as TeleportToArea
            WizardMoves.Moved(__instance, true); // TeleportToArea did not run: the host counts the move all the same, and a guest waits for its news
            __result = true;
            return false;
        }
    }
}
