#if DEBUG
using System.Globalization;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: what recording costs the game, one line in the log for each recording. The turn is the recorder's stage in a frame;
    /// the looks (BodySigns, four times a second) are part of it. What its patches write in the middle of the game's own methods is
    /// counted from the moment on at which they write. Uses no Unity type.
    /// </summary>
    internal sealed class RecorderCost
    {
        private struct Part
        {
            internal long All, Longest;
            internal int Times;

            internal void Add(long ticks)
            {
                All += ticks;
                Times++;
                if (ticks > Longest) Longest = ticks;
            }
        }

        private readonly double _perMs;
        private Part _turns, _looks, _between;
        private long _bytes;

        internal RecorderCost(double ticksPerSecond) { _perMs = ticksPerSecond / 1000.0; }

        internal void Turn(long ticks) => _turns.Add(ticks);

        /// <summary>made: how much more memory is in use than before. It is told in blocks, so only the sum of many looks means something.</summary>
        internal void Look(long ticks, long made)
        {
            _looks.Add(ticks);
            if (made > 0) _bytes += made; // less than before: it was collected meanwhile
        }

        internal void Between(long ticks) => _between.Add(ticks);

        public override string ToString()
        {
            string Ms(double ticks) => (ticks / _perMs).ToString("0.000", CultureInfo.InvariantCulture);
            double Each(double all, int times) => times == 0 ? 0 : all / times;
            return $"{_turns.Times} frames, {Ms(Each(_turns.All, _turns.Times))} ms each (longest {Ms(_turns.Longest)}); of it {_looks.Times} looks, "
                + $"{Ms(Each(_looks.All, _looks.Times))} ms each (longest {Ms(_looks.Longest)}), {Ms(Each(_looks.All, _turns.Times))} ms for each frame, "
                + $"{Each(_bytes / 1024.0, _looks.Times).ToString("0.0", CultureInfo.InvariantCulture)} KB each; "
                + $"besides {_between.Times} records from the game's own methods, {Ms(Each(_between.All, _turns.Times))} ms for each frame";
        }
    }
}
#endif
