using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// The dice of one use of an attack: seeds that depend only on whose attack it is, which use, which part
    /// of it rolls and how often that part has rolled before. Uses no Unity type.
    /// </summary>
    internal sealed class AttackRolls
    {
        private readonly int _seed;
        private readonly Dictionary<string, int> _rolled = new Dictionary<string, int>();

        internal AttackRolls(int seed) { _seed = seed; }

        /// <summary>Of a thing: the same on every screen, and no other thing's.</summary>
        internal int Seed => _seed;

        internal static AttackRolls OfEnemy(int id, byte stateSeq, string state) =>
            new AttackRolls(Mix(Mix(Mix(1, id), stateSeq), state));

        /// <param name="cast">How many casts the wizard has begun since that press.</param>
        internal static AttackRolls OfWizard(int slot, ushort press, int cast, string skill) =>
            new AttackRolls(Mix(Mix(Mix(Mix(2, slot), press), cast), skill));

        /// <summary>Of what the blows of one cast leave on a practice dummy, which is known by the place where it belongs.</summary>
        internal static AttackRolls OnDummy(int slot, ushort press, int casts, string skill, int place) =>
            new AttackRolls(Mix(Mix(OfWizard(slot, press, casts, skill)._seed, "dummy"), place));

        /// <summary>Of a signature that a relic may leave charged: 0 to 1, the same on every screen for the same use.</summary>
        internal static float SignatureShare(int slot, ushort press, int casts) => (uint)OfWizard(slot, press, casts, "signature").SeedFor("raffle") / 4294967296f;

        /// <summary>
        /// Of the nth strike of a blow at a target: from 0 up to 1, without 1, so that a chance of 100 % always holds. 24 bits, as many as a float has there.
        /// </summary>
        internal static float StrikeShare(int blow, int target, int nth) => ((uint)Mix(Mix(Mix(4, blow), target), nth) >> 8) / 16777216f;

        /// <summary>The same until <see cref="Rolled"/>.</summary>
        internal int SeedFor(string part)
        {
            _rolled.TryGetValue(part, out int before);
            return Mix(Mix(_seed, part), before);
        }

        internal void Rolled(string part)
        {
            _rolled.TryGetValue(part, out int before);
            _rolled[part] = before + 1;
        }

        /// <summary>The next use of this part is its nth. Returns which it would have been.</summary>
        internal int GoTo(string part, int nth)
        {
            _rolled.TryGetValue(part, out int before);
            _rolled[part] = nth;
            return before;
        }

        /// <summary>
        /// Of the next shot that this use takes from a pool: a number of its own, the same on every screen. The pool's item
        /// does not count: each screen's pool hands them out in its own order.
        /// </summary>
        internal AttackRolls OfNextTaken()
        {
            int seed = SeedFor("taken from a pool");
            Rolled("taken from a pool");
            return OfThing(seed, 0);
        }

        /// <summary>
        /// The dice of what a cast leaves as it ends, apart from those of its steps. A blow cuts a cast after other numbers of steps on each screen. Counted on from those, the six
        /// bubbles that a Bubble Dash leaves had other numbers on a guest that had made two too many, and the host's word about one of them meant the next but one there.
        /// </summary>
        internal static string AsItEnds(string part) => part + " as it ends";

        /// <summary>The part begins from its first roll again.</summary>
        internal void Again(string part) => _rolled.Remove(part);

        /// <summary>For a thing that an attack creates and that rolls later: the nth of that roll.</summary>
        internal static AttackRolls OfThing(int seed, int nth) => new AttackRolls(Mix(Mix(seed, "thing"), nth));

        /// <summary>
        /// For the nth random pick of a wizard in one state of an enemy: the one with the highest rank. A screen
        /// that misses one of the others still picks the same.
        /// </summary>
        internal static int RankOf(int id, byte stateSeq, int nth, int slot) => Mix(Mix(Mix(Mix(3, id), stateSeq), nth), slot);

        /// <summary>The same for the pick of a target by something with a seed of its own.</summary>
        internal static int RankOf(int seed, int target) => Mix(Mix(seed, "target"), target);

        private static int Mix(int seed, string text)
        {
            foreach (char c in text) seed = Mix(seed, c);
            return seed;
        }

        // Neighbours must not get similar seeds: the game's generator starts out similar for those.
        private static int Mix(int seed, int value)
        {
            unchecked
            {
                uint hash = ((uint)seed ^ (uint)value) * 16777619 + 0x9E3779B9;
                hash ^= hash >> 16;
                hash *= 0x85EBCA6B;
                hash ^= hash >> 13;
                hash *= 0xC2B2AE35;
                hash ^= hash >> 16;
                return (int)hash;
            }
        }
    }
}
