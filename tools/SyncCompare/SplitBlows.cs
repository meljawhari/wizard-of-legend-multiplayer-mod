using System;
using System.Linq;

namespace SyncCompare
{
    // Several blows of one frame on the host, which reached a guest in two frames.
    internal sealed partial class Comparer
    {
        // The host tells each blow at once and does not wait for the end of its frame. Two rings of a super lancer struck both wizards within one frame of the host, the first from one side and the second from the
        // other, so it drew only where the last one turned them. The guest heard the first 3 ms before the end of a frame and the second in the next: it drew the first one's side for that one frame, then the host's,
        // and as the picture began again before it had moved on, the two are one record, to the wrong side for 51 % of it (leap-strike at 120 pictures a second 2027-01-02_10-02-45, 110.4 s: 21 ms of 58, both wizards).
        // By the numbers of the blows: the host's picture began with the last one of that frame, the guest's with an earlier one, the last one came in the guest's next frame, and it was wrong no longer than until then.
        private bool UntilTheLastBlowOfItsFrameCame(string key, Shown h, Shown g)
        {
            const int DrawnField = 3, WrittenMs = StillMs / 4; // ms that it was drawn for; what the rows of one moment lie apart
            if (key[0] != 'w' || !g.R.F[0].StartsWith("Hurt", StringComparison.Ordinal) || g.R.F[0] != h.R.F[0]
                || h.R.F.Length <= LeftField || g.R.F.Length <= LeftField || h.R.Num(LeftField) is not (0 or 1)) return false;
            var here = _guest.InOrder("blow", key[1..]);
            var there = _host.InOrder("blow", key[1..]);
            int first = here.FindLastIndex(b => b.T <= g.Began + WrittenMs);
            if (first < 0 || g.Began - here[first].T > StillMs) return false;
            if (there.Find(b => b.F[0] == here[first].F[0]) is not { } drawnNever) return false;
            var last = _host.OfItsFrame(there, drawnNever.T).LastOrDefault();
            if (last == null || last.F[0] == drawnNever.F[0] || last.T < drawnNever.T || h.Began < last.T - WrittenMs || h.Began - last.T > StillMs) return false;
            var word = here.Find(b => b.F[0] == last.F[0]);
            if (word == null || word.T <= g.Began || word.T >= g.R.T || !_guest.AtMostAFrame(here[first].T, word.T)) return false;
            return Math.Abs(g.R.Num(LeftField) - h.R.Num(LeftField)) * g.R.Num(DrawnField) <= word.T - here[first].T + WrittenMs;
        }
    }
}
