namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: the way of a thing that a wizard set down, from its place here to the host's. It is made in steps, so that the player does not see it jump. Uses no Unity type.
    /// </summary>
    internal sealed class SetDownShift
    {
        internal const float GlideSec = 0.15f; // as long as the word itself takes: no trap is primed sooner, and half a unit in that time looks like a slide
        internal const float MostGlide = 3f;   // units: in that time it would race, and no moving wizard is so far apart; as WallReach.Beside
        internal const float Same = 0.05f;     // units, about a pixel

        private float _x, _y, _left;

        /// <summary>There is a way left.</summary>
        internal bool Goes { get; private set; }

        /// <param name="atOnce">Nobody has seen it yet, or something stands between the two places.</param>
        internal void Begin(float x, float y, bool atOnce)
        {
            double far = System.Math.Sqrt(x * x + y * y);
            _x = x;
            _y = y;
            Goes = far > Same;
            _left = atOnce || far > MostGlide ? 0f : GlideSec;
        }

        /// <summary>The next step. The last one ends exactly there.</summary>
        internal void Step(float seconds, out float x, out float y)
        {
            float share = !Goes ? 0f : _left <= seconds ? 1f : System.Math.Max(0f, seconds) / _left;
            x = _x * share;
            y = _y * share;
            _x -= x;
            _y -= y;
            _left -= seconds;
            if (share >= 1f) Goes = false;
        }
    }
}
