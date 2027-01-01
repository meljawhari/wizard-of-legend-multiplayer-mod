namespace WolMultiplayer.Network
{
    /// <summary>
    /// A wizard that has run for a while (2 s, less with some relics) gets fast, and then slides on for a quarter of a second
    /// when its player lets go. No Unity types: the unit tests link this file.
    /// </summary>
    internal static class SlideRule
    {
        internal const float NearSec = 0.25f; // two screens are not further apart about the same run

        /// <summary>
        /// Whether a copy of another player's wizard slides now. here: what this screen's clock says. ranSec, neededSec: how long
        /// it ran here, and for how long it has to. told: whether the wizard on its player's own screen had got fast.
        /// Only near the limit does that count: anything else would be about another run, or not true.
        /// </summary>
        internal static bool Slides(bool here, float ranSec, float neededSec, bool told) => IsNear(ranSec, neededSec) ? told : here;

        internal static bool IsNear(float ranSec, float neededSec) => System.Math.Abs(ranSec - neededSec) <= NearSec;

        /// <summary>
        /// How long a copy that still runs takes until it gets fast: 0 = now, as its player's own did. Not before that, but
        /// by itself once this screen cannot be right any more. null = this screen's clock goes on as it is.
        /// </summary>
        internal static float? FastIn(bool here, float ranSec, float neededSec, bool told) =>
            here || !IsNear(ranSec, neededSec) ? (float?)null : told ? 0f : neededSec + NearSec - ranSec;
    }
}
