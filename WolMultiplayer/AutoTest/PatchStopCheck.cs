#if DEBUG
namespace WolMultiplayer.AutoTest
{
    // A guest that joins without typing an address (an invite, a join at the start) must not stand still while
    // the patches go in: they are spread over frames, and it connects only after the last one.
    internal static class PatchStopCheck
    {
        // Measured on the test computer on 2026-12-27, when AttackDice was still one part: everything in
        // one frame took a guest 1500 ms and more, and a host at the title stopped for 462 to 1027 ms.
        // With AttackDice split it was 126 to 320 ms on ten hosts. The aim is about 100 ms.
        // Judged by what the main thread ran, not by the clock: with other games beside it one part that takes some ms took 812
        // (refused-sweep-fire 2026-12-28_12-24-59). Over 1198 starts the same parts were long in one game and short in the next.
        internal const double LimitMs = 450;

        internal static void Guest(IScenarioHost host)
        {
            string how = $"longest frame {Plugin.LongestPatchWorkMs:F0} ms of work (limit {LimitMs:F0}), {Plugin.LongestPatchFrameMs:F0} ms by the clock, " +
                         $"{Plugin.PatchesLeft} left, last ones {Plugin.PatchedWhere}";
            if (Plugin.PatchesLeft == 0 && Plugin.PatchedWhere == "at the title screen" && Plugin.LongestPatchWorkMs <= LimitMs)
                host.Pass("patches-before-joining", how);
            else host.Fail("patches-before-joining", how);
            if (LobbyScreen.SaidGettingReady) host.Pass("told-getting-ready", "the window said why nothing happens yet");
            else host.Fail("told-getting-ready", "the window never said that the game is getting ready");
        }
    }
}
#endif
