using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Whether a blow is evaded: a number from 0 up to 1 that every screen has for the same blow at the same target. The game compares it with the target's own chance, as it
    /// did with a number of its own, so the chance stays the game's. An attack that strikes the same one again rolls again, as in the game: the nth strike there has the nth
    /// number. Uses no Unity type.
    /// </summary>
    internal sealed class EvadeRolls
    {
        // Only blows at somebody who may evade are counted. Many more than a floor has: what is forgotten costs one blow its shared number at most.
        internal const int Most = 4096;

        private readonly Dictionary<long, int> _struck = new Dictionary<long, int>();

        /// <summary>The number of the next strike of this blow at that target.</summary>
        internal float Next(int blow, int target)
        {
            if (_struck.Count >= Most) _struck.Clear();
            long key = (long)blow << 32 | (uint)target;
            _struck.TryGetValue(key, out int before);
            _struck[key] = before + 1;
            return AttackRolls.StrikeShare(blow, target, before);
        }

        internal void Forget() => _struck.Clear();
    }
}
