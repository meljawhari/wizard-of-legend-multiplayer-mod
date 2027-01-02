namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a clone of the Chaos Clone Dash as it was right before it dashed along with its wizard. If the host's wizard never did that dash, the host's clone slid on or stood there until its own
    /// clock was over (clear-view-versus-who 2027-01-02_06-37-15, 51.6 s), and the one here does so again (CloneDashes.NeverWas). Uses no Unity type.
    /// </summary>
    internal sealed class CloneBefore
    {
        internal const float SlideSpeed = 10f; // units a second, as the game has it
        internal const float LeastSec = 0.01f; // a clock of 0 s would be none

        public CastId Dash;      // of its wizard
        public int Dashes;       // how many it had done itself
        public int Stopped;      // CloneStops.Number of its last stop
        public bool Slides, FirstSlide;
        public float X, Y, WayX, WayY, FromX, FromY, StoppedX, StoppedY;
        public float At, LeftSec; // the time of the game, and what was left of its slide or rest
        public float Began;       // the time of the computer: what it has sounded since then ends
        public int Rolled;        // how often it had rolled how long it rests

        /// <summary>The cast that never was is the one it dashed along with. later: so are those after it with the same press.</summary>
        internal bool IsOf(CastId cast, bool later) => Dash.IsKnown && Dash.Skill == cast.Skill && Dash.Press == cast.Press && (Dash.Number == cast.Number || later && Dash.IsLaterThan(cast));

        /// <summary>
        /// It is taken back. Not if it has begun another dash since, and not if the host's has begun this one by its own clock: then it goes the host's way already.
        /// </summary>
        /// <param name="dashes">How many it has done by now.</param>
        /// <param name="told">The last one that the host has spoken of.</param>
        internal bool GoesBack(int dashes, int told) => dashes == Dashes + 1 && told <= Dashes;

        /// <summary>Where it would be by now, and what would be left of its slide or rest.</summary>
        internal void Now(float time, out float x, out float y, out float left)
        {
            float passed = System.Math.Max(0f, time - At), slid = Slides ? SlideSpeed * System.Math.Min(passed, System.Math.Max(0f, LeftSec)) : 0f;
            x = X + slid * WayX;
            y = Y + slid * WayY;
            left = System.Math.Max(LeastSec, LeftSec - passed);
        }
    }
}
