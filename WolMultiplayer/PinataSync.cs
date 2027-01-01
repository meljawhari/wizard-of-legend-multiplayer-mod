using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A pinata that nobody has the token for gets up again: its stars go, it is back at its place through a portal, whole,
    // and says something. The game does that when the pinata's own stun clock runs out. A guest's clock ends at another
    // time than the host's: the pinata got up half a second early, or not at all when the host's news came first. So
    // only the host's counts, and a guest shows it when the news is here.
    [ModFeature]
    internal static class PinataSync
    {
        private const float PortalSize = 0.75f; // Pinata.Reset

        private static readonly AccessTools.FieldRef<Entity.HurtState, StunEffect> Stars =
            AccessTools.FieldRefAccess<Entity.HurtState, StunEffect>("stunEffect");

        private static void Patch(Harmony h) =>
            h.Patch(AccessTools.DeclaredMethod(typeof(Pinata.PinataHurtState), "ExitTransition"),
                prefix: new HarmonyMethod(typeof(PinataSync), nameof(GetUpPrefix)));

        private static bool GetUpPrefix(Pinata ___parent)
        {
            var puppet = NetManager.IsHost ? null : EnemyStateSync.PuppetOf(___parent);
            if (puppet == null) return true;
            EnemyStateSync.EndState(puppet);
            return false;
        }

        /// <summary>Guest: as Pinata.Reset, without the health and the place, which come with every message.</summary>
        internal static void GetUp(Pinata pinata, Vector2 from, Vector2 to)
        {
            if (pinata.fsm.GetState("Hurt") is Entity.HurtState hurt && Stars(hurt) != null)
            {
                Stars(hurt).Stop(true);
                Stars(hurt) = null!;
            }
            Player.SpawnAllyPortal(from, PortalSize, true);
            Player.SpawnAllyPortal(to, PortalSize, true);
        }
    }
}
