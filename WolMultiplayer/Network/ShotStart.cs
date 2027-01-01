namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: how far the start of a shot of another player's wizard is moved, so that it flies where the host's does. The copy can stand up to two units beside the
    /// host's while that is walked off bit by bit. Uses no Unity type.
    /// </summary>
    internal static class ShotStart
    {
        internal const float Seen = 0.3f;  // off by less: nobody sees it, and it may be the news that is a picture old
        // Measured in 1540 runs of 29 and 30 December 2026, 26,000 shots of friends that can be paired without doubt: half of the copies were off by 0.05, one in ten by 0.4, one in
        // a hundred by 0.8. The farthest that was being brought back was off by 2.8. Then there is nothing up to 4.2, and from there on somebody had put the host's wizard elsewhere.
        internal const float Most = 3f;    // further off, it is about to be put elsewhere
        // A shot at the hand begins up to 2.5 units from its wizard. Beyond 3 are those at a target (Chaos Eraser, Wind Falcon): they begin at one place on both screens anyway.
        // Two arcana count rows or circles from the hand and get farther, up to 6: the caller says so.
        internal const float Hand = 3f;    // begins further from its wizard: at a target or a place on the ground, not at the hand

        /// <param name="off">From the copy to the host's wizard, at the same input.</param>
        /// <param name="fromWizard">From the copy to where the shot begins.</param>
        /// <param name="fromHand">All shots of this arcana are counted from the hand, however far away they begin.</param>
        internal static bool Moves(float off, float fromWizard, bool fromHand = false) => off > Seen && off < Most && (fromHand || fromWizard < Hand);
    }
}
