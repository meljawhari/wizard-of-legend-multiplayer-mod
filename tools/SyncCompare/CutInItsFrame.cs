using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // ReadAFrameBefore asks the row inputDelayMs whether the press was made in the frame of its cast. That row is written as the frame ends, and only if the wizard is still in the cast.
        // A frame of 74 ms began with the guest's dash, and the word of the host's blow was there before it ended: the wizard was struck in the very frame in which it had dashed, and there was no
        // such row. Its input left at the end of that frame and reached the host 10 ms after the blow (relics-duel-3 2027-01-02_10-58-21, 26.7 s).
        // The host's answer to a press tells the same: it says how long ago the frame of the press began, and is measured only for a wizard that was free as it was pressed.
        // Returns when the blow came, or null if it did not come in that frame, or nobody knows when the press was made.
        private long? CutInItsFrame(long press)
        {
            var own = _guest.InOrder("wst", _guest.Slot);
            int cut = own.FindIndex(r => r.T > press);
            if (cut < 2 || !(IsStruck(own[cut]) || own[cut].F[0] == Parries) || !InThatLongFrame(press, own[cut].T)) return null;
            // A free wizard answers in the frame of the press. One that only just got free can have waited with a press from before.
            var before = own[cut - 2];
            if (own[cut - 1].T != press || before.F[0] is not ("Idle" or "Run") || _guest.AtMostAFrame(before.T, press)) return null;
            if (AnswerTo(press, out _) is not Rec answer) return null;
            long began = answer.T - (long)answer.Num(1);
            return began <= own[cut].T && _guest.NotBefore(began, press) ? own[cut].T : null;
        }

        // Recording.Feel puts a long frame at the end of its silence, and what the mod did then, still in that frame, comes after it: the blow was written 1 ms later, so SameFrame took it for the next
        // one's. Here it is asked of the rows as they were written. The frame after the long one tells of it, once the game has done its part. So the long one ended with the first entry of that one.
        private bool InThatLongFrame(long from, long to)
        {
            const int OneCallMs = 2, TellsMs = 200;
            return Between(_guest.InOrder("feel"), to, to + TellsMs).Where(f => f.F[0] is "hitchMs" or "slowMs").Any(f => _guest.WroteOnSince(f.T) is var end
                && end > to && end - f.Num(1) <= from + OneCallMs);
        }
    }
}
