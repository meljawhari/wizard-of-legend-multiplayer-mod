namespace WolMultiplayer.Network
{
    /// <summary>
    /// A cast made a thing that goes off by a clock of its own. Up to a moment in between, the end of its wizard's cast takes it back; from then on nothing does. So that moment counts among what
    /// the cast has made, and the word of a blow, a fall or a dash tells it with the rest (LateStrikes, StepShots). No Unity types: the unit tests link this file.
    /// </summary>
    internal static class GoesOffAlone
    {
        /// <summary>From here on it goes off, whatever becomes of its wizard. made: this very cast has made it. castIsDone: then the game leaves it alone too, even if its own clock is late.</summary>
        internal static bool Certain(bool made, bool castIsDone, bool due) => made && (castIsDone || due);

        internal enum Back { Nothing, Quietly, WithItsBlast }

        /// <summary>The wizard whose word holds was stopped before that moment, and here it has passed. On the host a blast that went off has struck, and stays.</summary>
        internal static Back Takes(bool isOver, bool wentOff, bool isHost) =>
            isOver || wentOff && isHost ? Back.Nothing : wentOff ? Back.WithItsBlast : Back.Quietly;
    }
}
