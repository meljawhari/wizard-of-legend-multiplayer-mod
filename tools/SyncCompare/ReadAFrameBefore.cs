using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // StillOnItsWay counts from the press. But a press leaves at the end of its frame, and the frame in which the guest's wizard dashed took 31 ms: its input left 20 ms after the
        // beginning of the dash, was there 20 ms later, and in the host's next frame, the first in which that press counts, a dash struck the wizard first. The blow came 55 ms after the
        // press, where 51 were allowed (relics-duel-16 2027-01-02_00-31-13, 18.4 s; the mod refused the dash and took it back after 66 ms, as it should).
        // So where both screens have the input by its number (a stick that changed with the press), that says it exactly: the blow came no later than a frame after the host had it.
        // Only if the press went out in the frame in which it was made, and only if the host had it as soon as the line allows: one that lay there is a fault.
        private bool ReadAFrameBefore(long press, long blow, int framesMs)
        {
            if ((AnsweredInItsFrame(press) ?? CutInItsFrame(press)) is not long end) return false;
            var sent = _guest.InOrder("stick", _guest.Slot).Find(r => r.T >= press && _guest.SameFrame(r.T, end));
            if (sent == null) return false;
            long latest = sent.T + (long)(RoundTrip(press) / 2) + framesMs;
            var read = Between(_host.InOrder("stick", _guest.Slot), sent.T - framesMs, latest).FirstOrDefault(r => r.F[2] == sent.F[2]);
            return read != null && (blow <= read.T || _host.AtMostAFrame(read.T, blow));
        }

        // Written as the frame of the cast ends: the press was answered in the frame in which it came. So it is this cast's, unless the wizard did something else before it.
        private long? AnsweredInItsFrame(long press)
        {
            var answered = _guest.InOrder("feel").Find(r => r.T >= press && r.F[0] == "inputDelayMs");
            return answered == null || answered.Num(1) != 0 || _guest.InOrder("wst", _guest.Slot).Exists(r => r.T > press && r.T <= answered.T) ? null : answered.T;
        }
    }
}
