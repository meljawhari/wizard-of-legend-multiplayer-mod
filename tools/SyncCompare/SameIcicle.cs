using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // A shot of ice and a wave of water reached one icicle in the same moment. The first of them breaks it, and only that one is heard: the wave on the host, the shot on a guest, 13 ms apart
        // (moments-random-fight 2026-12-31_16-34-20, 24.0 s). BrokenByAFootOnOneScreen knows that of a foot. Only beside things that broke on both screens in that moment, if another blow was heard
        // there on both, and if a shot of the same wizard and arcana ended near it in that moment on both.
        private bool BrokenByAnotherShotOnOneScreen(string name, Rec sound, bool onGuest)
        {
            const int MomentMs = 50, FliesMs = 3000;
            const double SamePlace = 0.1, AtTheThing = 1.3, NearIt = 2.25; // the shard ended 1.7 and 2.1 units from it
            if (!name.StartsWith("Impact", StringComparison.Ordinal)) return false;
            var (here, there) = onGuest ? (_guest, _host) : (_host, _guest);
            var broken = Broken(there);
            return Broken(here).Any(b => broken.Exists(o => o.F[0] == b.F[0] && Math.Abs(o.Num(1) - b.Num(1)) <= SamePlace && Math.Abs(o.Num(2) - b.Num(2)) <= SamePlace))
                && Others(here).Intersect(Others(there)).Any() && Ends(here).Intersect(Ends(there)).Any();

            double Off(Rec r, int place) => Math.Sqrt(Math.Pow(r.Num(place) - sound.Num(1), 2) + Math.Pow(r.Num(place + 1) - sound.Num(2), 2));
            List<Rec> Broken(Recording game) => new[] { "cos", "hid" }.SelectMany(kind => Between(game.InOrder(kind), sound.T - MomentMs, sound.T + MomentMs))
                .Where(c => c.F[0].EndsWith("BreakEffect", StringComparison.Ordinal) && Off(c, 1) <= AtTheThing).ToList();
            IEnumerable<string> Others(Recording game) => Between(game.InOrder("snd"), sound.T - MomentMs, sound.T + MomentMs)
                .Where(s => s.F[0].StartsWith("Impact", StringComparison.Ordinal) && s.F[0] != sound.F[0] && Off(s, 1) <= NearIt).Select(s => s.F[0]);
            IEnumerable<string> Ends(Recording game) => Between(game.InOrder("went"), sound.T - MomentMs, sound.T + MomentMs).Where(w => w.Key[0] == 'p' && Off(w, 0) <= NearIt)
                .Select(w => game.InOrder("prj", w.Key[1..]).FindLast(p => p.T <= w.T && w.T - p.T <= FliesMs)).Where(p => p != null && p.F[0].StartsWith('w')).Select(p => p!.F[0] + " " + p.F[1]);
        }
    }
}
