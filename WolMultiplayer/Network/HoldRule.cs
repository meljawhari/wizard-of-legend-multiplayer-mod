namespace WolMultiplayer.Network
{
    /// <summary>
    /// An arcana that charges looks at its button only when the wizard has raised its arm. Whoever lets go before that and presses
    /// again finds it held or not, by which came first. No Unity types: the unit tests link this file.
    /// </summary>
    internal static class HoldRule
    {
        // Both together are the word of a swing that went off charged (ChargeRule), and it stays until that player's next swing. It was read as "its arm is not up yet": after one charged
        // swing each held arcana of that wizard stayed in its hand on all other screens, 25 s for 1 s (spells-water 2026-12-30_06-33-00, 75.3 s).
        private const AimOptions Both = AimOptions.WindsUp | AimOptions.Holds;

        /// <summary>The wizard on its player's own screen has a held arcana in its hand and has not raised its arm yet.</summary>
        internal static bool WindsUp(AimOptions word) => (word & Both) == AimOptions.WindsUp;

        /// <summary>It holds or charges it there.</summary>
        internal static bool Holds(AimOptions word) => (word & Both) == AimOptions.Holds;

        /// <summary>One of the two.</summary>
        internal static bool IsInHand(AimOptions word) => WindsUp(word) || Holds(word);

        /// <summary>
        /// So long a copy whose button is up holds an arcana because its player's own wizard has not raised its arm, in the game's time. The arm is up within 0.3 s, and the slow motion
        /// of a signature, seen there and not here, puts that off by 0.9 s more. Whatever the word says, nobody stands there for good.
        /// </summary>
        internal const float LongestWaitSec = 1.5f;

        /// <summary>
        /// So long a copy whose button is up holds an arcana that is not full yet, for the last charge. The game gives a charge in the same look in which it finds the button up, and the input with that
        /// button was read before it: it still says "charges", and one charge too few. The next input says that it was let go, and has them all. On time, the copy made up for it as it went off; that input
        /// a little late, a friend's Ball Lightning flew with one charge too few (spells-lightning 2026-12-30_10-44-02, 51.1 s).
        /// </summary>
        internal const float LastChargeWaitSec = AwaitWord.WaitSec;

        /// <summary>
        /// Whether the copy of another player's wizard lets go now. down: its button is held. letGoSince: it has been up since this cast began here.
        /// word: what its player's own screen says of it. waitedSec: so long it has waited with its button up (Waits).
        /// </summary>
        /// <param name="takesMore">It is not fully charged here by what was told so far.</param>
        internal static bool LetsGo(bool down, bool letGoSince, AimOptions word, float waitedSec, bool takesMore = false) =>
            down ? letGoSince && !IsInHand(word) // there it went off with the first press
                 : !Waits(down, word, takesMore) || waitedSec >= (WindsUp(word) ? LongestWaitSec : LastChargeWaitSec);

        /// <summary>There it will look at the button only later, or it has not said yet what that look gave.</summary>
        internal static bool Waits(bool down, AimOptions word, bool takesMore = false) => !down && (WindsUp(word) || takesMore && Holds(word));

        /// <summary>
        /// Whether the way beside this word (InputState.ShotWay) is the one in which the player's own charging arcana went off (HeldWays). word: InputState.Shot.
        /// isInHand: it still winds up or charges there, and the way is that of the press.
        /// </summary>
        internal static bool WayIsBesideTheBeats(byte word, bool isInHand) => (word & OwnBeats.Mark) != 0 && !isInHand;
    }
}
