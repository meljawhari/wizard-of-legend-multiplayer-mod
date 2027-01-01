using System.Collections.Generic;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: what the host said about one Air Sentry. It shoots when a word is here, at whom the word says, and never by a look of its own. Both screens used to look ten
    /// times a second, but a guest knows a thrown enemy's place 50 ms late and more, 1 unit and more: at the same look it was in reach on one screen only, and from
    /// there on each arrow left from another side and for another enemy (spells-air 2026-12-29_04-18-39, 123.1 s and 258.8 s). Uses no Unity type.
    /// </summary>
    internal sealed class SentryWords
    {
        internal const byte Shoots = 1, Over = 2; // Rebound.Way

        // The word's place is taken for the orb's if it is no further away. They circle at 0.75, so it can be on the other side here, and the own sentry of a guest is
        // ahead of the host's: at 7.4 units a second, 2.2 in 0.3 s. With 1.5 its arrows left 1.5 units further on, time and again (spells-air 2026-12-29_12-08-30).
        private const float OrbReach = 2f * 0.75f + 2.2f;

        /// <summary>The host's arrow left from this orb, whose own place is that far from the word's.</summary>
        internal static bool IsOfThatOrb(float apart) => apart <= OrbReach;

        private readonly List<Rebound> _shots = new List<Rebound>();
        private int _left = -1;

        internal bool Any => _shots.Count > 0;

        /// <summary>Nth of a shot: how many it held before; of the end: how many it throws in all directions.</summary>
        internal void Hear(Rebound word)
        {
            if (word.Way == Over) _left = word.Nth;
            else _shots.Add(word);
        }

        /// <summary>The shots that are due, the first first.</summary>
        internal List<Rebound> Take()
        {
            var due = new List<Rebound>(_shots);
            due.Sort((a, b) => b.Nth - a.Nth);
            _shots.Clear();
            return due;
        }

        /// <summary>How many it throws at its end, once the host's is over and every shot before that is made; -1: not yet.</summary>
        internal int Ends => Any ? -1 : _left;
    }
}
