namespace WolMultiplayer.Network
{
    /// <summary>
    /// Something that the game does at most once in a picture, though its clock asks for it more often in a long one (StormPace.cs). No Unity types.
    /// </summary>
    internal static class OverdueSteps
    {
        internal const int MostAtOnce = 6; // after a standstill they come within a few pictures, not all in one

        /// <summary>due: so many are, with the one that the game does itself. made: so many were made up for in this picture.</summary>
        internal static bool MakesAnother(int due, int made) => due > 1 && made < MostAtOnce;

        /// <summary>
        /// The clock is set on by lostSec, below 0: back. What it missed is due at once: nothing is left out, as each has a number that all screens share. Returns what is left until the next.
        /// </summary>
        internal static float SetOn(float lostSec, float everySec, float nextSec, ref int left, ref int due)
        {
            if (lostSec <= 0f) return nextSec - lostSec;
            int missed = LostTime.MissedTicks(lostSec, everySec, left, ref nextSec);
            left -= missed;
            due += missed;
            return nextSec;
        }
    }
}
