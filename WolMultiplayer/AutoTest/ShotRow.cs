#if DEBUG
namespace WolMultiplayer.AutoTest
{
    // last-shots, "turns": what of the two screens' shots a player can notice. Without the game, for a unit test.
    internal static class ShotRow
    {
        internal const float ExtraSec = 0.05f;

        /// <summary>As many flown; drawn as many, or one more on the guest that was gone within 50 ms.</summary>
        /// <param name="extraLived">Seconds that the guest's last drawn shot was there, below 0: it was not seen to go.</param>
        internal static bool Alike(int drawnHost, int flownHost, int drawnGuest, int flownGuest, float extraLived) =>
            flownGuest == flownHost
            && (drawnGuest == drawnHost || drawnGuest == drawnHost + 1 && extraLived >= 0f && extraLived <= ExtraSec);
    }
}
#endif
