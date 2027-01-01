using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The host's game stood in long frames while a player ran. What that player pressed went on to the other guests meanwhile, so a friend's copy ran on, in versus 2.7 units, and was
        // back as soon as the host's game went on: nothing was lost (versus-match-chaos 2026-12-30_00-37-58, 110.7 s; soak-versus-4p 2026-12-30_08-25-10, 1250.3 s, 228 ms).
        // Both must have run, the copy must have been at its place before those frames and back within 0.3 s of their end, and no further than one runs in them.
        // One that was beside it before (835.3 s of that soak) is a fault, and so is one that stays there.
        private bool RanOnWhileTheHostsStood(List<Rec> hs, List<Rec> gs, Rec g, double beyond, double limit)
        {
            const int BackMs = 300, HurtMs = 100, AroundMs = 700;
            var frames = _host.Feel("hitchMs").FindAll(f => f.Num(1) >= LongMs && f.T > g.T - AroundMs && f.T - f.Num(1) < g.T);
            if (frames.Count == 0) return false;
            double from = frames.Min(f => f.T - f.Num(1)), stood = frames.Sum(f => Math.Min(f.T, g.T) - (f.T - f.Num(1)));
            long end = frames.Max(f => f.T);
            if (g.T > end + BackMs || beyond > UnitsPerMs * stood) return false;
            if (!RunsAt(_guest, g.T, HurtMs) || !RunsAt(_host, (long)from, 0) && !frames.Exists(f => RunsAt(_host, (long)(f.T - f.Num(1)), 0))) return false;
            bool AtItsPlace(Rec r) => DistanceToPath(hs, r, _rules["wiz"].WithinMs, _rules["wiz"].WithinMs, limit) <= limit;
            if (RunsAt(_guest, end + BackMs, 0) && !RunsAt(_host, end + BackMs, 0)) return false; // it runs on although the host's has stopped
            var before = gs.FindLast(r => r.T <= from);
            return before != null && AtItsPlace(before) && gs.Exists(r => r.T > g.T && r.T <= end + BackMs && AtItsPlace(r)) && !gs.Exists(r => r.T > end + BackMs && r.T <= end + 2 * BackMs && !AtItsPlace(r));

            // In its run, or hit out of it just now.
            bool RunsAt(Recording game, long t, int hurtMs)
            {
                var steps = game.InOrder("wst", g.Key);
                int i = steps.FindLastIndex(s => s.T <= t + OneFrameMs);
                return i >= 0 && (steps[i].F[0] == "Run" || i > 0 && steps[i].F[0] == "Hurt" && steps[i - 1].F[0] == "Run" && t - steps[i].T <= hurtMs);
            }
        }

        // The same with a run that ends in a cast. The run had gone on to the other guests when the host's game stood still for 119 ms, and the cast could go only after that: on two screens the copy ran
        // for 135 and 154 ms, the host's wizard for 14, and it was back 0.1 s later (versus-match-air 2027-01-01_11-24-57, 103.9 s: 1.6 units in one look, and the same hits on all four screens).
        // The same cast must end both runs, the host's just after that frame (one that cast as such a frame began stays told: FireLeftTests). The copy's run may be longer by that frame and the way of the news, and it may be off by no more than one runs in
        // the time by which its run was longer. One that does not come back is a fault.
        private bool RanOnUntilItsCastWasTold(List<Rec> hs, List<Rec> gs, Rec g, double off, double limit)
        {
            const int BackMs = 300;
            List<Rec> here = _guest.InOrder("wst", g.Key), there = _host.InOrder("wst", g.Key);
            int cast = here.FindLastIndex(s => _guest.NotBefore(g.T, s.T));
            if (cast >= 0 && here[cast].F[0] == "Run") cast++;
            if (!EndsARun(here, cast) || g.T > here[cast].T && !_guest.AtMostAFrame(here[cast].T, g.T)) return false;
            int its = there.FindLastIndex(s => s.T <= here[cast].T);
            if (!EndsARun(there, its) || there[its].F[0] != here[cast].F[0] || here[cast - 1].T > there[its].T) return false;
            var (frame, over) = _host.LongestFrameAround(there[its].T - (long)TwoFramesMs);
            double longer = here[cast].T - here[cast - 1].T - (there[its].T - there[its - 1].T);
            if (frame < LongMs || over > there[its].T + OneFrameMs || longer > frame + RoundTrip(g.T) + TwoFramesMs || off > UnitsPerMs * longer) return false;
            long end = here[cast].T + BackMs;
            bool AtItsPlace(Rec r) => DistanceToPath(hs, r, _rules["wiz"].WithinMs, _rules["wiz"].WithinMs, limit) <= limit;
            return gs.Exists(r => r.T > g.T && r.T <= end && AtItsPlace(r)) && !gs.Exists(r => r.T > end && r.T <= end + BackMs && !AtItsPlace(r));

            static bool EndsARun(List<Rec> steps, int i) => i > 0 && i < steps.Count && steps[i - 1].F[0] == "Run" && steps[i].F[0] is not ("Run" or "Idle" or "Hurt" or "Dead" or "Fall" or "Paused" or "Frozen");
        }
    }
}
