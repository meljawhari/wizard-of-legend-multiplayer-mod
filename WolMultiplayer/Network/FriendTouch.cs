namespace WolMultiplayer.Network
{
    /// <summary>
    /// Guest: a shot that the own wizard did not fire touches somebody at whom it would end. Whether it does, and where, the host says. Uses no Unity type.
    /// </summary>
    internal static class FriendTouch
    {
        internal enum Turn
        {
            Strikes,    // it ends here, at the host's place
            StandsStill, // the host has not said yet
            GoesOn      // the host's touched nobody here
        }

        /// <summary>
        /// The copy is as late as the news, so the word is mostly here already or comes with one of the next frames. Longer, and one that the host's
        /// missed would be seen standing in the air.
        /// </summary>
        internal const float WaitSec = 0.12f;
        // Both screens show the same body up to that far apart. The word of an end further on is about somebody else.
        internal const float SameBody = 1.5f;

        /// <summary>told: the host has said where this shot ends, so far from here, and ahead: further on its way. passed: it has waited for this one before, in vain.</summary>
        internal static Turn At(bool told, float away, bool ahead, bool passed)
        {
            if (told) return away <= SameBody || !ahead ? Turn.Strikes : Turn.GoesOn;
            return passed ? Turn.GoesOn : Turn.StandsStill;
        }

        /// <summary>
        /// An own shot that has met another one here and then touches somebody. It is a round trip ahead of the news of the host's, so it waits that much longer than a
        /// friend's, but no longer than the word of the meeting can take (doubtSec).
        /// </summary>
        internal static float OwnWaitSec(float doubtSec, int rttMs) => System.Math.Max(0f, System.Math.Min(doubtSec, WaitSec + System.Math.Max(0, rttMs) / 1000f));

        /// <summary>
        /// Another shot of the same attack has just ended at the one that this shot stands at. For a while the game lets that attack touch the same one no more (immuneSec, 0: it has no such
        /// time), so the host's passes and no word will come: it flies on at once. Not if its own end is told already.
        /// </summary>
        internal static bool IsSpared(bool sameAttack, bool sameTarget, float immuneSec, bool told) => sameAttack && sameTarget && immuneSec > 0f && !told;

        internal enum Unanswered
        {
            FliesOn,     // the host's news came, and no word with them: its shot touched nobody here
            StandsStill, // nothing comes just now, so that says nothing
            EndsHere     // the host cannot have said it: the touch on this screen counts, as an own shot's
        }

        /// <summary>A running game sends sixty times a second. Uneven lines had pauses of 100 to 195 ms, about ten in a run (moments-4 2026-12-31_11-31-00 and 15-02-33).</summary>
        internal const int QuietMs = 50, SilentMs = 250;

        /// <summary>
        /// The time to wait is over without a word. While the host's game stands still, or the line is gone, there is none about anything: the arrows of a friend's Phantom Archers flew
        /// through their knight and burst at the wall (moments-4 2026-12-31_15-02-33, 324.9 s). A cast that was under way then comes later on the host by as long as the silence was.
        /// </summary>
        /// <param name="quietMs">So long nothing has come from the host's game.</param>
        /// <param name="gapMs">How long its last silence was, 0: none.</param>
        /// <param name="sinceGapMs">How long ago that ended.</param>
        /// <param name="flownMs">So long this shot has been there.</param>
        internal static Unanswered WhenOver(int quietMs, int gapMs, int sinceGapMs, int flownMs)
        {
            if (quietMs >= SilentMs) return Unanswered.EndsHere;
            if (quietMs >= QuietMs) return Unanswered.StandsStill;
            return gapMs >= SilentMs && sinceGapMs - flownMs < gapMs ? Unanswered.EndsHere : Unanswered.FliesOn;
        }

        /// <summary>The word came after the touch: is it about whom the shot touched here, so far from the word's place? Else it is about a prop or somebody further on.</summary>
        internal static bool IsAboutIt(float fromTheTouch) => fromTheTouch <= SameBody;
    }
}
