using HarmonyLib;
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A chest falls from 1.5 units above the floor as it appears, clanks and glitters. Who comes into a world that the host's pause menu holds builds chests that have lain there for long:
    // they hung in the air until the pause was over, and glittered then on that screen alone (pause-alone 2026-12-30_11-25-12, 5.5 s after the sound). So these lie there at once, in silence.
    [ModFeature]
    internal static class ChestsAtRest
    {
        private const float FallsSec = 1f; // it glitters after 0.34 s
        private const int Steps = 20;

        /// <summary>Guest: nothing appears in a world that stands, so this chest was there before.</summary>
        internal static bool AreOld => NetManager.IsConnected && !NetManager.IsHost && PauseSync.HostHolds;

        private static void Patch(Harmony h)
        {
            foreach (var type in new[] { typeof(TreasureChest), typeof(TreasureChestElemental), typeof(TreasureChestParty) })
                h.Patch(AccessTools.DeclaredMethod(type, nameof(TreasureChestParty.Start)), prefix: new HarmonyMethod(typeof(ChestsAtRest), nameof(Begins)), postfix: new HarmonyMethod(typeof(ChestsAtRest), nameof(Lies)),
                    finalizer: new HarmonyMethod(typeof(ChestsAtRest), nameof(IsOver)));
        }

        private static void Begins(out bool __state)
        {
            __state = PropSync.IsQuiet;
            if (AreOld) PropSync.IsQuiet = true;
        }

        private static void IsOver(bool __state) => PropSync.IsQuiet = __state;

        private static void Lies(TreasureChest __instance)
        {
            var body = __instance.anim;
            if (!AreOld || __instance.opened || body == null || !body.isActiveAndEnabled) return;
            bool speaks = body.fireEvents;
            body.fireEvents = false; // the glitter
            for (int i = 0; i < Steps; i++) body.Update(FallsSec / Steps);
            body.fireEvents = speaks;
        }
    }
}
