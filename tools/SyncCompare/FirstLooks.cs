using System;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A Bolt Claymore hums from its first frame on. The host's, cast right beside an enemy, went off in the physics step before that frame and never hummed. The guest's holds
        // its touch until the host's word is there (ArcanaMeets), so it hummed once, 4 to 35 ms before its strike (spells-lightning 2026-12-29_14-41-11, 60.9, 205.1 and 208.3 s;
        // 07-16-56, four times). Only the hum of the first frame, only if the strike came as soon as the word can, and only if the host's went off in its first frame.
        // The word can come only once the host's went off. The guest's own wizard is ahead of the host's: one cast 46 ms before the host's went off 66 ms after it was made, which was 4 ms after the host's
        // (2027-01-01_21-37-41, 222.4 s). So for the own one the time counts from the host's strike; a friend's is made after the host's, and for it the time since it was made is the longer one.
        private bool HumOfAClaymoreThatWaitedForTheWord(string name, Rec hum)
        {
            const int FirstFrameMs = 40, SameCastMs = 500;
            const double SamePlace = 1.5;
            const string Claymore = "BoltClaymore";
            if (name != HeldLightning) return false;
            bool At(Rec sound, Rec shot) => Math.Abs(sound.Num(1) - shot.Num(2)) <= SamePlace && Math.Abs(sound.Num(2) - shot.Num(3)) <= SamePlace;
            Rec? Strike(Recording game, Rec shot, double within) => Between(game.InOrder("snd"), shot.T, shot.T + (long)within).FirstOrDefault(s => s.F[0] == Claymore && At(s, shot));
            var mine = Between(_guest.InOrder("prj"), hum.T - FirstFrameMs, hum.T).LastOrDefault(p => p.F[1] == Claymore && At(hum, p));
            if (mine == null) return false;
            var hosts = Between(_host.InOrder("prj"), mine.T - SameCastMs, mine.T + SameCastMs).Where(p => p.F[0] == mine.F[0] && p.F[1] == Claymore).OrderBy(p => Math.Abs(p.T - mine.T)).FirstOrDefault();
            if (hosts == null || Strike(_host, hosts, FirstFrameMs) is not { } there) return false;
            long sinceWhen = mine.F[0] == "w" + _guest.Slot ? Math.Max(hum.T, there.T) : hum.T;
            return Strike(_guest, mine, sinceWhen - mine.T + RoundTrip(hum.T) + FirstFrameMs) is { } struck && struck.T >= hum.T
                && !Between(_host.InOrder("snd"), hosts.T, there.T + FirstFrameMs).Any(s => s.F[0] == HeldLightning && At(s, hosts));
        }

        // A helper of the host's that went from one state through another to a third within one sending (20 a second): the guest is told the third and never has the one between, whose
        // picture is the one it shows already, begun anew (spells-lightning 2026-12-29_14-41-11, 284.8 s: a minion that follows, stands for 16 ms and goes for an enemy).
        // Only for the state that began that picture, and only if the guest went on to the next one without it. Two can lie between (helpers-1 2026-12-30_06-37-20, 83.1 s: it stood for
        // 18 ms, went for an enemy for 15 ms and struck); the guest is told of one in which the host's was before that sending was over.
        private bool BegunByAStateBetweenTwoSendings(string helper, long began, int withinMs)
        {
            const int SendMs = 50;
            var states = _host.InOrder("hst", helper);
            int i = states.FindLastIndex(s => s.T <= began);
            if (i < 1 || i + 1 >= states.Count || began - states[i].T > StillMs || states[i + 1].T - states[i].T >= SendMs) return false;
            string between = states[i].F[0];
            var next = states.Skip(i + 1).TakeWhile(s => s.T - states[i].T < SendMs).Select(s => s.F[0]).ToList();
            var there = Between(_guest.InOrder("hst", helper), states[i].T - withinMs, states[i].T + withinMs).ToList();
            int then = there.FindIndex(s => s.T >= states[i].T - StillMs && next.Contains(s.F[0]));
            return then >= 0 && !next.Contains(between) && !there.Exists(s => s.F[0] == between);
        }
    }
}
