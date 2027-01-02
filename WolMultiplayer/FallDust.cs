using System.Collections.Generic;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // A wizard that falls raises dust twice: as its knees meet the floor, and as its body does. The game asks the picture how far it is, and a new picture
    // only counts from the end of the frame on. On the host a wizard falls in its own update, so its next one reads the picture of the fall. On a guest it falls with
    // the news, just before its update: that one read the picture before it, which had long been shown to its end, and both puffs came at once, with the wizard still
    // upright (every fall of every recording: 0.33 and 0.88 s on the host, 0.01 s on the guest).
    // The same states of enemies, props and helpers leave out their first update for this reason (Entity.DeadState.firstFrame). So does this one now.
    [ModFeature]
    internal static class FallDust
    {
        private static readonly HashSet<Player.DeadState> _begun = new HashSet<Player.DeadState>();

        private static void Patch(Harmony h)
        {
            GoneThings.Sweep(_begun, GoneThings.IsGone);
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.DeadState), nameof(Player.DeadState.OnEnter)), prefix: new HarmonyMethod(typeof(FallDust), nameof(Begins)));
            h.Patch(AccessTools.DeclaredMethod(typeof(Player.DeadState), nameof(Player.DeadState.Update)), prefix: new HarmonyMethod(typeof(FallDust), nameof(NotInFirst)));
        }

        private static void Begins(Player.DeadState __instance)
        {
            if (NetManager.IsConnected) _begun.Add(__instance);
        }

        private static bool NotInFirst(Player.DeadState __instance) => _begun.Count == 0 || !_begun.Remove(__instance);

        private static void OnSceneLoaded(string scene) => _begun.Clear();
        private static void OnSessionEnd() => _begun.Clear();
    }
}
