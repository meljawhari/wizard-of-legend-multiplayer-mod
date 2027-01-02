using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Host: the blows that were shown on a crate or an icicle in the frame in which it breaks. The word that it broke has room for one, and the game keeps only the last, which can be
    /// one that shows nothing: of a Chaos Weapon's blow and its burst the guests heard neither (spells-chaos 2026-12-30_19-32-57, 151.9 s); of ice and air in one frame only the air
    /// (moments-random-fight 2026-12-30_09-21-49, 29.3 s). So the first goes into the word, and each further one is told by itself.
    /// A word that a wizard's touch broke it names no blow: then the first is told by itself too (smooth 2027-01-02_00-28-27, 20.3 s). Uses no Unity type.
    /// </summary>
    internal sealed class DyingBlows
    {
        internal const float TogetherSec = 0.5f; // from the blow to the word: the next picture, however long that takes

        private struct Blow
        {
            public ushort Look;
            public int Slot;
            public float At;
        }

        private readonly Dictionary<int, Blow> _first = new Dictionary<int, Blow>(); // by the prop's instance id

        /// <summary>A blow was shown on one that breaks with the next picture.</summary>
        /// <returns>True: the word speaks of an earlier one, so this one has to be told by itself.</returns>
        internal bool IsFurther(int prop, ushort look, float now, int slot = -1)
        {
            if (_first.TryGetValue(prop, out var first) && now - first.At <= TogetherSec) return true;
            _first[prop] = new Blow { Look = look, At = now, Slot = slot };
            return false;
        }

        /// <summary>For the word: how the first of them looked.</summary>
        internal bool TryTake(int prop, float now, out ushort look) => TryTake(prop, now, out look, out _);

        /// <param name="slot">Whose blow it was, -1 = no wizard's.</param>
        internal bool TryTake(int prop, float now, out ushort look, out int slot)
        {
            bool known = _first.TryGetValue(prop, out var first) && now - first.At <= TogetherSec;
            look = known ? first.Look : (ushort)0;
            slot = known ? first.Slot : -1;
            _first.Remove(prop);
            return known;
        }

        internal void Clear() => _first.Clear();
    }
}
