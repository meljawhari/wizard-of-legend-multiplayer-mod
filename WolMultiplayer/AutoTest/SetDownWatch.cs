#if DEBUG
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Host: how the second wizard is set down as it joins, and all as a level begins or as one enters a boss room (SetDownBeside). The game's own draw is the unlucky one each time: the first wizard's
    // place at the first try, the one a unit to the left at the second. Without the mod's own choice the ring comes each time, and a third wizard on the left is met.
    internal static class SetDownWatch
    {
        private const float Apart = 0.5f;

        private static readonly List<Vector2> Portals = new List<Vector2>(), Rings = new List<Vector2>();
        private static int _draws;
        private static byte _moves; // of wizard 1, as the host counts them for its guest (WizardMoves)
        private static bool _now;

        internal static int Joined { get; private set; }
        internal static int Begun { get; private set; }
        internal static int Called { get; private set; }
        internal static string Wrong { get; private set; } = "";

        internal static void Arm()
        {
            Joined = Begun = Called = 0;
            Wrong = "";
            _now = false;
            var h = F4Patches.Harmony;
            h.Patch(AccessTools.DeclaredMethod(typeof(PlayerCharacterSelectUI), nameof(PlayerCharacterSelectUI.SpawnPlayer)), prefix: Own(nameof(Begins)), postfix: Own(nameof(Joins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(LoadingScreen), nameof(LoadingScreen.Disable)), prefix: Own(nameof(Begins)), postfix: Own(nameof(LevelBegins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(BossRoomEventHandler), nameof(BossRoomEventHandler.OnTriggerEnter2D)), prefix: Own(nameof(Begins)), postfix: Own(nameof(RoomCalls)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.GetAvailableNearbyLocation)), prefix: Own(nameof(Draw)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SpawnAllyPortal)), prefix: Own(nameof(PortalOpens)));
            h.Patch(AccessTools.Method(typeof(AnimEffect), nameof(AnimEffect.Play)), prefix: Own(nameof(RingShows)));
        }

        private static HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SetDownWatch), name);

        private static void Begins()
        {
            _now = NetManager.IsConnected && NetManager.IsHost;
            _draws = 0;
            _moves = WizardMoves.CountOf(1);
            Portals.Clear();
            Rings.Clear();
        }

        private static bool Draw(Vector2 __0, ref Vector2 __result)
        {
            if (!_now) return true;
            __result = _draws++ == 0 ? __0 : __0 + Vector2.left;
            return false;
        }

        private static void PortalOpens(Vector3 __0) { if (_now) Portals.Add(__0); }

        private static void RingShows(AnimEffect __instance, Vector3 __0) { if (_now && __instance.name.StartsWith("TeleportEffect")) Rings.Add(__0); }

        private static void Joins(PlayerCharacterSelectUI __instance)
        {
            bool now = _now;
            _now = false;
            if (!now || __instance.playerID != 1) return;
            Joined++;
            if (Portals.Count != 1 || Rings.Count != 0) Wrong += $" wizard 1 came with {Portals.Count} portal(s) and {Rings.Count} ring(s);";
            if (WizardMoves.CountOf(1) == _moves) Wrong += " wizard 1 was moved and its guest is not told;";
            AskPlaces("as wizard 1 joined");
        }

        private static void LevelBegins()
        {
            bool now = _now;
            _now = false;
            if (!now || !NextLevelLoader.InTierScene(string.Empty)) return;
            Begun++;
            AskPlaces("as the level began");
        }

        // Whatever touches the strip comes here; only if a wizard was called there is a portal.
        private static void RoomCalls()
        {
            bool now = _now;
            _now = false;
            if (!now || Portals.Count == 0) return;
            Called++;
            AskPlaces("as the boss room called them");
        }

        private static void AskPlaces(string when)
        {
            var wizards = GameController.activePlayers;
            for (int i = 0; i < wizards.Length; i++)
                for (int k = i + 1; k < wizards.Length; k++)
                    if (wizards[i] != null && wizards[k] != null && Vector2.Distance(wizards[i].transform.position, wizards[k].transform.position) is var far && far < Apart)
                        Wrong += $" wizards {wizards[i].playerID} and {wizards[k].playerID} stood {far:F2} units apart {when};";
        }
    }
}
#endif
