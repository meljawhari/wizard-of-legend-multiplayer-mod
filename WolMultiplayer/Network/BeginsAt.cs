namespace WolMultiplayer.Network
{
    /// <summary>Guest: whether what stops a wizard, ice or a flight, begins at the place that the host names. No Unity types.</summary>
    internal static class BeginsAt
    {
        /// <summary>The copy of a friend's wizard always goes there. The own one is a little ahead of the host's all the time, and only what the news would not leave to it either (limit)
        /// is a wrong place: anything less is walked off as ever. Ice does not end a leap: the wizard flies on in it, on each screen by itself. So nobody is taken out of a flight that goes on
        /// on the host (hostFlies), and one that flies here alone comes down at the host's place (flies).</summary>
        internal static bool GoesThere(bool own, float off, float limit, bool hostFlies = false, bool flies = false) => !hostFlies && (!own || flies || off > limit);

        /// <summary>The game begins the ice in the wizard's next picture. One that has not come by then was ended by something else, and its place must not count for the next.</summary>
        internal static bool IsThisIce(int pictureOfTheBlow, int picture) => picture >= pictureOfTheBlow && picture - pictureOfTheBlow <= 1;
    }
}
