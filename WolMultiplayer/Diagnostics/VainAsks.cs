#if DEBUG
using System.Collections.Generic;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Things that go on sounding ask for their sound in every picture until they get a source. The game gives none within 0.05 s of the last sound of that name, and none for what is too far
    /// away. Each ask of the six Poison Bolas was written down as a sound, where that bola was by then: 98 of one cast, and one of a bola was set beside one of another
    /// (spells-earth 2027-01-01_01-20-34, 77.0 s: 2.2 to 5.0 units apart). So what has asked in vain counts again only after a while. Uses no Unity type.
    /// </summary>
    internal sealed class VainAsks
    {
        private const int Most = 256;
        private readonly float _againAfter;
        private readonly Dictionary<int, float> _since = new Dictionary<int, float>(); // who asked in vain, and when that was counted

        internal VainAsks(float againAfter) => _againAfter = againAfter;

        /// <summary>Whether this ask counts as a sound.</summary>
        internal bool Counts(int who, float now) => !_since.TryGetValue(who, out float at) || now - at >= _againAfter;

        /// <summary>After each ask.</summary>
        internal void Asked(int who, bool counted, bool gotOne, float now)
        {
            if (gotOne) _since.Remove(who);
            else if (counted)
            {
                if (_since.Count >= Most) _since.Clear(); // mostly things that are gone by now
                _since[who] = now;
            }
        }

        internal void Clear() => _since.Clear();
    }
}
#endif
