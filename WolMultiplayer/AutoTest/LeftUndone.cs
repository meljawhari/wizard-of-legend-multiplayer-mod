#if DEBUG
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.AutoTest
{
    /// <summary>
    /// What a test left undone because nothing was there to do it with: no enemy to fight, nobody alive to buy. It returned without a word, and the lap looked like the others.
    /// It is no fault by itself, but it is said, and how often. Uses no Unity type.
    /// </summary>
    internal sealed class LeftUndone
    {
        private readonly SortedDictionary<string, int> _all = new SortedDictionary<string, int>(System.StringComparer.Ordinal);

        internal bool Any => _all.Count > 0;

        /// <summary>For the note of this one time.</summary>
        internal string Add(string what, string why)
        {
            string key = $"{what}: {why}";
            _all.TryGetValue(key, out int before);
            _all[key] = before + 1;
            return $"{key}, time {before + 1}";
        }

        /// <summary>For the note at the end.</summary>
        internal string All() => string.Join("; ", _all.Select(one => $"{one.Key}, {one.Value} times").ToArray());
    }
}
#endif
