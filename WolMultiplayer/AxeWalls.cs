using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer
{
    // The axe of a charged UseEarthAxeBasic flies for 0.3 s and strikes the ground where it ends. It ends sooner if a wall is within one unit, but it looks for one only every 0.125 s, and
    // in that time it flies 2.4 units. Two wizards that stood 0.1 units apart threw at a wall: one axe saw it at its first look and struck there, the other just missed it, flew on into the wall
    // until its second look, and struck 2.4 units further (held-casts 2026-12-31_16-31-43, 142.5 s; the guest's was the nearer one).
    // So from its first look on it looks in every step of the physics, on every screen. Then both strike at the same wall, a step or two apart, and nobody has to be told.
    // The first look stays where the game has it: an axe that is thrown right at a wall still strikes what stands between.
    [ModFeature]
    internal static class AxeWalls
    {
        private static void Patch(Harmony h) => h.Patch(AccessTools.DeclaredMethod(typeof(EarthAxeBasic), nameof(EarthAxeBasic.FixedUpdate)),
            prefix: new HarmonyMethod(typeof(AxeWalls), nameof(MayLook)), postfix: new HarmonyMethod(typeof(AxeWalls), nameof(HasLooked)));

        private static void MayLook(bool ___throwStarted, ChaosQuickStopwatch ___throwStopwatch, out bool __state) => __state = ___throwStarted && !___throwStopwatch.IsRunning;

        private static void HasLooked(ChaosQuickStopwatch ___throwStopwatch, bool __state)
        {
            if (__state && NetManager.SessionActive) ___throwStopwatch.IsRunning = false;
        }
    }
}
