namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a blow at an enemy comes in two words, its number and the message of the stream with the health that it left and the state that it brought. Which of the two is here first
    /// is chance. In one frame the stream is read first (PluginPump: 620, and the numbers at 650), and what waits for "other health" after the number then waited for nothing: an earth mage
    /// that had thrown its rock was hit 17 ms later, and the throw came up on no guest's screen (moments-random-fight 2026-12-31_01-03-25, 264.6 s). Uses no Unity type.
    /// </summary>
    internal struct ToldBlows
    {
        internal const float TogetherSec = BeatCount.StruckSec; // longer apart they are not of one blow
        private const int Rounded = 1; // the stream says whole numbers

        private int _open; // above 0: taken from the health, and no number said so yet; below 0: numbers whose health is not here
        private float _at;

        /// <summary>The stream has other health than this screen had.</summary>
        internal void HealthIs(int before, int now, float time)
        {
            if (before > now) Add(before - now, time);
        }

        /// <summary>A number has come.</summary>
        /// <returns>True: what the blow left and brought is here already.</returns>
        internal bool Number(int damage, float time)
        {
            if (damage <= 0) return false;
            if (time - _at >= TogetherSec) _open = 0;
            bool fell = _open > 0; // only then: a blow of 1 is no more than the rounding, and one that nothing had told of was taken for known (last-shots-1 2026-12-31_02-06-37, 96.9 s)
            Add(-damage, time);
            return fell && _open >= -Rounded;
        }

        private void Add(int health, float time)
        {
            if (time - _at >= TogetherSec) _open = 0;
            _open += health;
            _at = time;
        }
    }
}
