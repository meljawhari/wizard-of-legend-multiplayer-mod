namespace WolMultiplayer.Network
{
    internal enum ArmorFix { None, Quietly, Shown }

    /// <summary>
    /// Guest: whether the copy of a boss, large or small, has its armor off when the host's has. No Unity types: the unit tests link this file.
    /// </summary>
    internal struct ArmorWatch
    {
        // The copy's own state does the same as the host's a moment before or after the news. Only what stays different is put right.
        internal const float Grace = 0.2f;
        // Host: armor that fell so shortly before a death may still be on the copy: 0.05 s to the next message, the grace, and what the copy is behind.
        internal const float UntoldSec = 0.5f;

        private bool _knows;
        private float _agreed; // when the two were last alike, or could not be compared

        /// <summary>The host's armor was on again by the time its next state had begun. The game puts it on at the very end of a state, which the
        /// copy often does not reach: the host's next state cuts it short. A stun and a death do it themselves.</summary>
        internal static bool EndsWith(bool copyOff, bool hostOff, string next) => copyOff && !hostOff && !EnemyTrack.Interrupts(next);

        /// <summary>The host's armor is off as a blow stuns it, and the copy's is still on: it broke before the blow.</summary>
        internal static bool BreaksBefore(bool copyOff, bool hostOff, string next) => !copyOff && hostOff && EnemyTrack.Interrupts(next) && !next.Contains("Dead");

        /// <summary>It broke once more as the blow came, though it was off on both already: the host says so (EnemyStateEntry.ArmorGoal).</summary>
        internal static bool BreaksAgain(bool copyOff, bool told, string next) => copyOff && told && EnemyTrack.Interrupts(next) && !next.Contains("Dead");

        /// <summary>A large enemy that heals itself draws an outline of its own and takes it away at the end; only then the game puts the armor on, with its outline. In
        /// the other order that one is gone too, and the enemy looks as if it could be stunned. Also when the copy came to the end by itself: it
        /// stood there with armor and outline, and the change of state took the outline.</summary>
        /// <param name="endsOutline">The copy leaves that state.</param>
        internal static bool GoesOnAfter(bool endsOutline, bool hostOff, string next) => endsOutline && !hostOff && !EnemyTrack.Interrupts(next);

        /// <summary>
        /// A blow colours the body only while the armor is off, here and on the host. What the host's armor does is known here a tenth of a second before
        /// the copy's does it. Either alone flashed on the guests only: a shot that hit just after the host's had closed (last-boss-3, 73.9 s), and one
        /// that hit while the copy's was still to be seen (last-boss-3 2026-12-28_04-09-56, 67.4 s). If the host's flashed, HitLooks adds it.
        /// </summary>
        internal static bool ColoursABlow(bool copyOff, bool hostOff) => copyOff && hostOff;

        /// <summary>The host's died with its armor on. The copy, which still finishes its attack, does not show it breaking.</summary>
        /// <param name="hostOff">The last state message said that it was off.</param>
        /// <param name="fellUntold">It fell just before the death, which says so.</param>
        internal static bool StaysOn(bool hostOff, bool fellUntold) => !hostOff && !fellUntold;

        /// <param name="sameState">The copy is in the state that the news is about.</param>
        /// <param name="late">How much later than the host's its state runs, seconds.</param>
        internal ArmorFix Step(bool copyOff, bool hostOff, bool sameState, float late, float now)
        {
            if (!sameState)
            {
                _agreed = now;
                return ArmorFix.None;
            }
            bool first = !_knows;
            _knows = true;
            if (copyOff != hostOff && !first && now - _agreed < Grace + late) return ArmorFix.None;
            _agreed = now;
            // It broke before this copy was there.
            return copyOff == hostOff ? ArmorFix.None : first ? ArmorFix.Quietly : ArmorFix.Shown;
        }
    }
}
