namespace WolMultiplayer.Network
{
    /// <summary>
    /// The third swing of some basic arcana charges for 0.3 s: whoever holds the button that long strikes with more. Each screen found that out by its own clock, so
    /// a button let go at about that time gave a charged swing on one and a plain one on the other. No Unity types: the unit tests link this file.
    /// </summary>
    internal static class ChargeRule
    {
        internal enum Verdict { Game, Wait, Charged, Plain }

        // A held arcana says one of the two (HoldTells), never both, and a swing is none.
        private const AimOptions Both = AimOptions.WindsUp | AimOptions.Holds;

        /// <summary>For the input: what the own wizard's swing does that can be charged. The last stays until its next swing.</summary>
        internal static AimOptions Word(bool charges, bool wentOffCharged) => charges ? AimOptions.Holds : wentOffCharged ? Both : AimOptions.None;

        /// <summary>
        /// What a copy does that has such a swing in its hand. isThis: the newest input is of this very swing, and word is what it says. isPast: its player's own
        /// wizard has swung again since, or nobody can tell which swing this is. overdue: it has waited long enough.
        /// </summary>
        internal static Verdict Of(bool isThis, bool isPast, AimOptions word, bool overdue)
        {
            if (isThis && (word & Both) == Both) return Verdict.Charged;
            if (isThis && (word & Both) == 0) return Verdict.Plain;
            return isPast || overdue ? Verdict.Game : Verdict.Wait;
        }

        internal const float LongFrameSec = 0.05f;

        /// <summary>
        /// A copy strikes when its picture is far enough, and the picture has not got the time of the frame that has just passed yet. After a long one the next blow came before the
        /// swing that had been due for 0.1 s. played, due: shares of the picture, which takes lengthSec at this speed. frameSec: that frame.
        /// </summary>
        internal static bool IsOverdue(float played, float due, float lengthSec, float speed, float frameSec) =>
            frameSec > LongFrameSec && speed > 0f && (due - played) * lengthSec <= frameSec * speed;
    }
}
