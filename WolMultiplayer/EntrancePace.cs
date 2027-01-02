using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The air boss laughs twice as he comes in, the second time at 1.25 times the pace, and only the picture after that sets the pace back (AirBossIntroState.Update, iltool). His entrance ends when the
    // room says so, not when he is through with it. Where that came in the second laugh he kept the pace: every picture of his went a quarter faster until his next blow or rest, and with them
    // whatever he does by his pictures. The host's word ended the entrance 30 ms after the second laugh had begun on both guests and just before it on the host: the guests' boss was too fast
    // for 7 s (fault-wan-200 at 120 frames 2027-01-02_08-28-29, 82.0 s). So the pace ends with the entrance, on every screen of a session, as it does with his rest and his vortex in the game's own code.
    // No other state of an enemy or wizard leaves its body a pace: tools/PatchCheck/Paces.cs.
    [ModFeature]
    internal static class EntrancePace
    {
        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(AirBoss.AirBossIntroState), nameof(AirBoss.AirBossIntroState.OnExit)), postfix: new HarmonyMethod(typeof(EntrancePace), nameof(Ends)));

        private static void Ends(AirBoss.AirBossIntroState __instance)
        {
            if (NetManager.SessionActive) __instance.parent.anim.speed = 1f;
        }
    }
}
