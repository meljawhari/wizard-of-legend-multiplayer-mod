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

        // While a guest waits the title screen goes on: 10 ms of a frame and one part, 25 after six seconds (PatchQueue.Share). Windows counts the work of a thread in steps of 16 ms, so 25 can be
        // told as 31. With the 60 ms of before the middle frame was told as 62.
        private const double MiddleMs = 40;

        internal static void Guest(IScenarioHost host)
        {
            string how = $"longest frame {Plugin.LongestPatchWorkMs:F0} ms of work (limit {LimitMs:F0}), {Plugin.LongestPatchFrameMs:F0} ms by the clock, " +
                         $"{Plugin.PatchesLeft} left, last ones {Plugin.PatchedWhere}";
            if (Plugin.PatchesLeft == 0 && Plugin.PatchedWhere == "at the title screen" && Plugin.LongestPatchWorkMs <= LimitMs)
                host.Pass("patches-before-joining", how);
            else host.Fail("patches-before-joining", how);
            Even(host);
            string once = $"{Plugin.MethodsPut} methods were put together, {PatchOnce.Light} of them without a copy for other mods' hooks";
            if (Plugin.MethodsPut > 1000 && PatchOnce.Light >= Plugin.MethodsPut * 9 / 10) host.Pass("patches-once", once);
            else host.Fail("patches-once", once);
            if (LobbyScreen.SaidGettingReady) host.Pass("told-getting-ready", "the window said why nothing happens yet");
            else host.Fail("told-getting-ready", "the window never said that the game is getting ready");
        }

        /// <summary>A guest that has joined: its picture went on evenly while it waited. A test in a hurry (StartTogether) takes 60 ms of each picture on purpose, no player does: it is not
        /// asked. Each way to join has a test at the pace of players, which is (HarnessTests.EachWayToJoinIsLookedAtAtThePaceOfPlayers).</summary>
        internal static void Even(IScenarioHost host)
        {
            string even = $"the middle frame worked {Plugin.MiddlePatchWorkMs:F0} ms (limit {MiddleMs:F0}), {Plugin.PatchPictures} pictures";
            if (StartTogether.HostHurries) host.Note("patches-in-small-steps", "not asked, this test is in a hurry: " + even);
            else if (Plugin.PatchesLeft == 0 && Plugin.PatchPictures > 10 && Plugin.MiddlePatchWorkMs <= MiddleMs) host.Pass("patches-in-small-steps", even);
            else host.Fail("patches-in-small-steps", even);
        }
    }
}
#endif
