#if DEBUG
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: who makes the garbage. When enough has come together the engine collects it, and the game stands still for
    /// 50 to 130 ms. That falls into whatever runs just then, so a long stage beside a collection says little about that stage.
    /// The memory in use is told in blocks of some KB, so only sums over many frames mean something. Uses no Unity type.
    /// Given a clock in place of the memory in use, it says which stages take the time.
    /// </summary>
    internal sealed class GarbageMeter
    {
        private readonly Dictionary<string, long> _stages = new Dictionary<string, long>();
        private readonly double _unit;
        private long _used = -1, _all, _open, _games; // open: made in the stage that runs, before what was put aside; games: that
        private double _since;

        /// <summary>So many bytes, or ticks of the clock, are one in the result.</summary>
        internal GarbageMeter(double unit = 1024) { _unit = unit; }

        /// <summary>The mod's turn in a frame begins. What was made since the last one ended is the game's; the mod's patches
        /// inside its methods and the network thread are in it.</summary>
        internal void Turn(long used)
        {
            _all += _open + Grown(used);
            _open = 0;
        }

        /// <summary>From here to PutAside the game works because a stage told it to: a test lets a wizard fall, and the game makes a ghost of 1.8 MB.</summary>
        internal void GamesWork(long used) => _open += Grown(used);

        /// <summary>That is over. It gets a row of its own and is not counted as the mod's; the stage keeps what it makes before and after.</summary>
        internal void PutAside(string row, long used)
        {
            long made = Grown(used);
            _all += made;
            _games += made;
            Add(row, made);
        }

        /// <summary>A stage of the mod has run.</summary>
        internal void Ran(string stage, long used)
        {
            long made = _open + Grown(used);
            _open = 0;
            if (made == 0) return;
            _all += made;
            _stages.TryGetValue(stage, out long before);
            _stages[stage] = before + made;
        }

        /// <summary>Time or bytes that are not of the mod's turn: the mod's patches in the game's methods. A row of its own.</summary>
        internal void Add(string stage, long amount)
        {
            if (amount <= 0) return;
            _stages.TryGetValue(stage, out long before);
            _stages[stage] = before + amount;
        }

        // Less than before: it was collected meanwhile. What was made in that stage is lost to the count.
        private long Grown(long used)
        {
            long made = _used < 0 || used < _used ? 0 : used - _used;
            _used = used;
            return made;
        }

        internal struct Result
        {
            public float All, Mod; // KB (or ms) a second
            public string Most;    // the stages that made most, "name KB/s", separated by commas
        }

        /// <summary>True once so many seconds have passed since the last result.</summary>
        internal bool Due(double now, double everySec, out Result result)
        {
            result = default(Result);
            if (_since <= 0) _since = now;
            double seconds = now - _since;
            if (seconds < everySec) return false;
            float Rate(long made) => (float)(made / _unit / seconds);
            result.All = Rate(_all);
            result.Mod = Rate(_stages.Values.Sum() - _games);
            result.Most = string.Join(", ", _stages.OrderByDescending(s => s.Value).Take(8)
                .Select(s => s.Key + " " + Rate(s.Value).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).ToArray());
            _stages.Clear();
            _all = _games = 0;
            _since = now;
            return true;
        }
    }
}
#endif
