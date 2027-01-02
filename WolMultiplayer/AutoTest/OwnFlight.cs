#if DEBUG
namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// For WentAlong: is a thing that was in the air as a wizard was put back where its own flight takes it? Then it did not go along, however alike the two ways are.
    /// A thrown thing of the game is put in every step onto a line between two fixed places; one that somebody took along is off it, or has other places.
    /// </summary>
    internal static class OwnFlight
    {
        // A thrown thing is one step behind its line: half a unit for the fastest (a Chaos Ward's cluster has 0.2 s for some five units). A wizard counts as put back from 1.6 units on,
        // so whatever was really taken along is at least twice as far off, unless its own way was as long and the same.
        internal const float Off = 0.8f;

        internal static bool IsThere(float x, float y, float ownX, float ownY) => Near(x, y, ownX, ownY, Off);

        /// <summary>Its places are the ones from before: nobody began the throw anew from where the wizard is now.</summary>
        internal static bool IsTheSameThrow(float fromX, float fromY, float toX, float toY, float nowFromX, float nowFromY, float nowToX, float nowToY) =>
            Near(fromX, fromY, nowFromX, nowFromY, 0.01f) && Near(toX, toY, nowToX, nowToY, 0.01f);

        private static bool Near(float x, float y, float otherX, float otherY, float off) => (x - otherX) * (x - otherX) + (y - otherY) * (y - otherY) < off * off;
    }
}
#endif
