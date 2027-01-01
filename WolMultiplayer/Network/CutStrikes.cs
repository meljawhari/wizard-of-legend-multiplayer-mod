namespace WolMultiplayer.Network
{
    /// <summary>
    /// What the next press says of a cast that strikes at its end, such as a leap: how many strikes it had made on its player's own screen (InputState.Casts, as for the shots of a volley).
    /// Also when the cast was over by itself a moment before that press: another screen whose copy is behind is still in it, and the press cuts it there.
    /// </summary>
    internal sealed class CutStrikes
    {
        internal const float LagSec = 0.3f; // a copy that is further behind has lost its presses anyway

        private int _strikes, _frame = -1;
        private float _endedAt;
        private bool _follows; // no cast has begun since

        /// <summary>The own wizard's cast ends. strikes: 0 = it had made none, or is none of these.</summary>
        internal void Ends(int strikes, int frame, float now)
        {
            _strikes = strikes;
            _frame = frame;
            _endedAt = now;
            _follows = strikes > 0;
        }

        /// <summary>Its next cast begins.</summary>
        internal void Begins(int frame, float now)
        {
            if (_follows && now - _endedAt < LagSec) _frame = frame;
            _follows = false;
        }

        /// <summary>What the press of this frame says: 0 = nothing, else one more than the strikes, for 1 is the word of a cast that has only done its first work (CutCasts).</summary>
        internal int Said(int frame) => _frame == frame ? Say(_strikes) : 0;

        internal static int Say(int strikes) => strikes > 0 ? 1 + strikes : 0;

        /// <summary>The copy here has made fewer strikes than its player's own wizard had.</summary>
        internal static bool IsBehind(int said, int strikesHere) => strikesHere < said - 1;
    }
}
