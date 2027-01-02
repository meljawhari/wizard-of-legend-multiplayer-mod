namespace WolMultiplayer.Network
{
    /// <summary>What the word of a touch means where the one that was touched cannot be named: a pot, which has no number, or an enemy that is gone here.</summary>
    internal static class MeetsWhom
    {
        /// <summary>
        /// What follows the touch does not go by whom it was. Read in the game's code: they only ask whether it is somebody and no pot. So their wizard stands in for
        /// one that is gone (moments-random-fight 2026-12-29_14-46-28, 147.7 s: a pillar strikes on after a touch, twice as long, whoever it was).
        /// </summary>
        internal static bool AsksNobody(Catcher by) => by == Catcher.ChaosPillar || by == Catcher.ChaosBeam || by == Catcher.ChaosCircle || by == Catcher.Boulder
            || by == Catcher.WindBall || by == Catcher.VacuumFlame || by == Catcher.ChargedArrow;

        /// <summary>
        /// The host tells of a pot too, and a guest's touch of one waits for that word. The last strike of a sword, which is over then. And a ball that a pot stops:
        /// a hundredth of a unit decides whether it touches it, and on the guests it burst at an icicle that the host's flew past (same run, 251.2 s).
        /// And the Water Ball: from its first touch on, of a pot too, it beats once per charge and is over after the last beat. The host's grazed a crate beside its wizard as it was let go, a guest's
        /// 0.02 units beside it did not, and burst 4 units further (held-casts 2026-12-30_20-02-06, 62.2 s). Boulder, Chaos Ball, Current Burst and the charged arrow take no notice of pots.
        /// </summary>
        internal static bool TellsOfPots(Catcher by) => by == Catcher.StormSword || by == Catcher.WindBall || by == Catcher.VacuumFlame || by == Catcher.WaterBall;

        /// <summary>
        /// A ball that opens as its flight ends, just as at a touch. If the host ends it where its player's screen said that it ended, it is open on both, so a meeting there holds, whomever
        /// it was with (clear-view-4p 2027-01-02_02-32-46, 67.7 s). What the others make at a touch, such a ball of the host has not made: that is still taken back.
        /// </summary>
        internal static bool OpensAtItsEnd(Catcher by) => by == Catcher.WindBall || by == Catcher.VacuumFlame;

        /// <summary>No ball meets its own wizard: a word that names that one is about a pot.</summary>
        internal static bool MeansPot(int target, int caster) => target == caster;
    }
}
