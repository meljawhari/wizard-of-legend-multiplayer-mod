using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Tells the waves of rocks, ice and fire apart, alike on every screen: by who made it, in which attack, and which one of that attack it is.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class WaveNumbers
    {
        internal const float SameAttackSec = 10f; // an enemy's states are counted up to 255 and then from the start

        private struct Attack
        {
            public int Made;
            public float Last;
        }

        private readonly Dictionary<int, Attack> _attacks = new Dictionary<int, Attack>();

        internal static int OfCast(int slot, int skill, ushort press, byte cast) => Mix(Mix(Mix(Mix(1, slot), skill), press), cast);
        internal static int OfState(int enemy, byte state) => Mix(Mix(2, enemy), state);
        /// <summary>Of an ice seeker, which makes one wave as it goes off.</summary>
        internal static int OfSeeker(int seeker) => Mix(4, seeker);
        /// <summary>Of the wave of ice that comes back once this one is over.</summary>
        internal static int Returning(int wave) => Mix(3, wave);

        /// <summary>The number of the next wave of this attack. Never 0.</summary>
        internal int Next(int attack, float now)
        {
            _attacks.TryGetValue(attack, out var known);
            if (known.Made > 0 && now - known.Last > SameAttackSec) known.Made = 0;
            int number = Nth(attack, known.Made);
            known.Made++;
            known.Last = now;
            _attacks[attack] = known;
            return number;
        }

        /// <summary>The number of the nth wave of this attack, from 0. Never 0.</summary>
        internal static int Nth(int attack, int nth) => Mix(attack, nth) is var number && number != 0 ? number : 1;

        internal void Forget(int attack) => _attacks.Remove(attack);

        internal void Clear() => _attacks.Clear();

        private static int Mix(int hash, int with)
        {
            uint mixed = unchecked(((uint)hash ^ (uint)with) * 0x9E3779B1 + 0x85EBCA6B);
            mixed ^= mixed >> 15;
            mixed = unchecked(mixed * 0xC2B2AE35);
            return unchecked((int)(mixed ^ mixed >> 13));
        }
    }
}
