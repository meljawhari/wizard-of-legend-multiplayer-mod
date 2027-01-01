using System;

namespace WolMultiplayer.Network
{
    /// <summary>
    /// A cast does its work while something else already ends it. The game's own code for that work asks first whether the player wants to dash out, and leaves the cast then:
    /// which ends it once more, and so on until the stack is full and the game is gone without a word (steps-cut-versus 2026-12-29_18-36-52, moments-random-fight 18-33-54).
    /// So while it works nobody leaves it, and it does not begin a second time.
    /// </summary>
    internal sealed class EarlyWork
    {
        internal bool Runs { get; private set; }

        internal void Do(Action work)
        {
            if (Runs) return;
            Runs = true;
            try { work(); }
            finally { Runs = false; }
        }
    }
}
