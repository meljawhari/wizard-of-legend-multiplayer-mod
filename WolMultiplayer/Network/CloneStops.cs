namespace WolMultiplayer.Network
{
    /// <summary>
    /// Where a clone of the Chaos Clone Dash stops: at the end of each dash, and of the slide after it (CloneDashes.cs). The stops are counted, so a word says which one it is about.
    /// Two screens whose clones began alike, a few hundredths of a unit apart, stop alike, but not at the corner of a rock: one is held on top of it and the other slides past
    /// (clear-view-versus-who 2027-01-02_02-11-32, 60.2 s: 2.0 units apart, after the slide 4.7). Uses no Unity type.
    /// </summary>
    internal static class CloneStops
    {
        internal const float Beside = 0.15f;  // units to each side of its way: further apart the same dash of two screens never was
        private const float SameFace = 0.98f; // cosine of 11 degrees between what the two meet
        private const float SameDepth = 1f;   // units: the faces of two rocks, one behind the other

        /// <summary>The round of the host's word where a clone was made and which way it slides first. Its dashes are counted from 1.</summary>
        internal const byte AsItIsMade = 0;

        private const int Pictures = 6; // at 50 ms each a slide of 0.3 s takes as many

        /// <summary>
        /// Guest: its first slide is over within so few pictures, and the host's word where it was made is not here. The game stood still at the cast, and the press went out only after that. In the
        /// ordinary case the word is here, or is late by the line alone: then nothing waits.
        /// </summary>
        internal static bool CameInALongPicture(byte stop, bool isTold, int pictures) => stop == 0 && !isTold && pictures < Pictures;

        internal struct Met
        {
            public bool Any;    // something is in the way
            public bool Inside; // it was there from the beginning: the clone runs along it
            public float Far, NormalX, NormalY;
        }

        /// <summary>The number of the stop. The slide with which it comes is 0, then a dash and a slide in turn.</summary>
        internal static byte Number(int dashes, bool slide) => (byte)(slide ? 2 * dashes : 2 * dashes - 1);

        /// <summary>
        /// Guest: the clone was put right by (offX, offY), as its stop was elsewhere than the host's. After a slide it is on its next dash by now, and that began where the slide stopped: its beginning
        /// goes along, or the host's word of that dash would put the clone right a second time (clear-view-versus-who 2027-01-02_03-09-16, 49.5 s: 0.7 units too far, after a picture of 90 ms).
        /// </summary>
        internal static void BeginsThere(byte stop, float offX, float offY, ref float fromX, ref float fromY)
        {
            if (stop % 2 != 0) return; // a dash stopped: it slides, and the next one has not begun
            fromX += offX;
            fromY += offY;
        }

        /// <summary>Its way goes by a corner: a little to the left of it a clone meets something else than a little to the right, so the host's may have gone on where this one is held.</summary>
        internal static bool IsInDoubt(Met left, Met right)
        {
            if (left.Inside || right.Inside || !left.Any && !right.Any) return false;
            return left.Any != right.Any || left.NormalX * right.NormalX + left.NormalY * right.NormalY < SameFace || System.Math.Abs(left.Far - right.Far) > SameDepth;
        }
    }
}
