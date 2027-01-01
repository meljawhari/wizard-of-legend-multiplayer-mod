#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// For SyncWatch, which holds a guest's screen against what the host showed within the last second. The host's wizard was hit, and 81 ms later its whole game stood still for 6.5 s:
    /// the guest had the 499 health of that blow, the newest view of the host was from before it, and the watch told of a difference (landing-cut-versus 2026-12-31_23-35-05).
    /// </summary>
    internal static class HostsView
    {
        internal const float LastsSec = 1f; // the views come ten times a second

        /// <summary>The newest view is too old to say anything. Then nothing is compared, and what differed before has to last anew.</summary>
        internal static bool IsOld(float now, float newestAt) => now - newestAt > LastsSec;
    }
}
#endif
