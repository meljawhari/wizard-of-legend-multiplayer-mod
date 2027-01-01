namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// For the recorder: how long ago on the clock something was that the mod knows by the game's time. Slow motion stretches that, and the rows go by the clock: a healing
    /// orb that a guest had not got after all "was shown for 1.51 s" and had been for 2.2 (moments-random 2026-12-29_11-49-32, 58.5 s). Makes no garbage.
    /// </summary>
    internal sealed class GameClock
    {
        internal const int Frames = 1024; // over 7 s at 144 a second
        private readonly float[] _game = new float[Frames], _clock = new float[Frames];
        private int _count;

        /// <summary>Once in each frame.</summary>
        internal void Note(float game, float clock)
        {
            if (_count > 0 && game < _game[(_count - 1) % Frames]) _count = 0;
            _game[_count % Frames] = game;
            _clock[_count % Frames] = clock;
            _count++;
        }

        /// <param name="since">So long ago in the game's time.</param>
        /// <returns>So long ago on the clock; the same if the frame is not known any more.</returns>
        internal float Ago(float since, float gameNow, float clockNow)
        {
            const float Rounding = 0.0005f;
            float at = gameNow - since;
            for (int i = _count - 1; i >= 0 && i > _count - 1 - Frames; i--)
                if (_game[i % Frames] <= at + Rounding) return clockNow - _clock[i % Frames] - (i == _count - 1 ? 0f : System.Math.Max(0f, at - _game[i % Frames]));
            return since;
        }
    }
}
