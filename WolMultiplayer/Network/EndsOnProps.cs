using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: which shots ended on a crate, a statue or an icicle. The word that it broke has room for one, the last. A second one of the same moment was not told: on a guest's
    /// screen the thing was gone by then and that shot flew on (spells-earth 2026-12-29_00-43-43, 128.8 s: two rocks at one icicle, one ended 2.4 units further on).
    /// Such a one is told by itself. Uses no Unity type.
    /// </summary>
    internal sealed class EndsOnProps
    {
        internal const float TogetherSec = 0.1f;

        internal struct End
        {
            public int Id; // the seed of its dice; 0: none
            public float X, Y, At;
            public bool AtWall; // inside a tree
        }

        private readonly Dictionary<int, End> _last = new Dictionary<int, End>(); // by the prop's instance id

        /// <summary>This shot ended there.</summary>
        /// <param name="told">The prop's own word has gone out.</param>
        /// <returns>The one that has to be told by itself. Id 0: none.</returns>
        internal End Note(int prop, End shot, bool told)
        {
            if (told) return shot;
            _last.TryGetValue(prop, out var before);
            _last[prop] = shot;
            return before.Id != 0 && before.Id != shot.Id && shot.At - before.At <= TogetherSec ? before : default(End);
        }

        /// <summary>For the prop's word. Id 0: no shot.</summary>
        internal End LastOn(int prop) => _last.TryGetValue(prop, out var last) ? last : default(End);

        internal void Clear() => _last.Clear();
    }
}
