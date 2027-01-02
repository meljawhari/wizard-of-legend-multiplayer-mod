using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A round's countdown goes by the host's clock, and the host says when it began to count, once, in the picture after "ready". A guest whose line is silent just then cannot know: it keeps
        // "ready" on the screen, and goes on with the host's count as soon as that word is there (fault-dropout-2s-on-mid-load-versus+fps120 2027-01-02_08-22-55: cut for 2 s, 0.5 s before
        // the host began; back at 12.64 s, the number of the round at 12.83 and 12.95 s instead of 12.13, "fight" and the bell with the host's again).
        // Only by the guest's own record of its socket: nothing at all came while the host began. The usual record of a silent line is not written behind a loading screen, and that is where a
        // first round begins. Only until the word must be there: what was due later is judged as ever, and so is a guest that is early.
        private const int CountedBeforeTheNumberMs = 1000; // RoundCountdown.Moments: the number of the round comes so long after the beginning
        // A lost message is sent again after 25 ms and 2.1 round trips, and the library counts each lost ping as a round trip of 250 ms (UdpTransport.PingInterval): after a break 550 ms at most.
        private const int SentAgainAfterABreakMs = 550;

        private long? HeardOfTheCountAt(RoundStart host)
        {
            if (!host.Words.TryGetValue(NumberOfTheRound, out long number)) return null;
            long began = number - CountedBeforeTheNumberMs;
            return _guest.Feel("lineSocketMs")
                .Where(r => r.Num(1) - _host.StoodStill(r.T - (long)r.Num(1), r.T) >= BreakMs && began >= r.T - (long)r.Num(1) && began <= r.T)
                .Select(r => (long?)(r.T + SentAgainAfterABreakMs + (long)RoundTrip(r.T) / 2)).FirstOrDefault();
        }

        private static bool CountBeganInTheSilence(long? heard, long due, long guest) => heard > due && guest > due + ByTheClockMs;
    }
}
