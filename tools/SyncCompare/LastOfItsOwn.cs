using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // Four rows of moments-random-versus 2026-12-31_15-08-59 (O470, O847) in which every screen had the same thing, and one of them a little more of it at the very end.
    internal sealed partial class Comparer
    {
        // The two boomerangs of a pair keep their beats each by itself, in physics steps, and each is home by itself, in frames. The second one burst once more and was home 23 ms later on
        // the host; on both guests it was home before that burst (347.0 s). The first one still struck after it, so it was not the last strike of the pair, as LastStrikes wants it.
        // Only one strike, if it was the last thing of its own boomerang, in the place where that one ended, and the same boomerang of the other screen ended there too, within a beat.
        private Rec? BurstOfOneThatWasHome(Rec h, Rec g, List<Rec> host, List<Rec> guest)
        {
            const double AtItsEnd = 1; // units: it was 0.4 from its end, which a beat later would have been some five
            if (host.Count != guest.Count || host.Count < 2) return null;
            long beat = new[] { host, guest }.Min(lines => lines.Zip(lines.Skip(1), (a, b) => b.T - a.T).Min());
            List<Rec> there = StrikesOf(_host, h), here = StrikesOf(_guest, g);
            if (Math.Abs(there.Count - here.Count) != 1) return null;
            bool onHost = there.Count > here.Count;
            var left = (onHost ? there : here).ToList();
            foreach (var one in onHost ? here : there)
            {
                int i = left.FindIndex(r => Apart(r, one) <= _rules["atk"].Distance && Math.Abs(r.T - one.T) <= beat + SlowBetween(r.T, one.T));
                if (i < 0) return null;
                left.RemoveAt(i);
            }
            var burst = left.Single();
            bool Within(long a, long b) => Math.Abs(a - b) <= beat + SlowBetween(a, b);
            Rec? First(Recording screen, Rec second) => Flights(screen, second.F[0]).FindLast(r => r.T < second.T);
            foreach (var (its, others) in new[] { (h, g), (First(_host, h), First(_guest, g)) })
            {
                if (its == null || others == null) continue;
                Rec? ended = EndOf(_host, its), endedThere = EndOf(_guest, others);
                if (ended == null || endedThere == null || Off(ended, 0, endedThere, 0) > AtItsEnd) continue;
                var (with, without) = onHost ? (ended, endedThere) : (endedThere, ended);
                if (with.T >= burst.T && Within(burst.T, with.T) && Off(burst, 2, with, 0) <= AtItsEnd && Within(burst.T, without.T)) return burst;
            }
            return null;
        }

        // Both of a pair can lack their last one. In versus another player's shots put out the second boomerang 2 ms after the last line on the host, and the first one 1 ms after its burst, a beat
        // later. One guest heard of both ends within 11 ms, and that was 20 ms before its own next beat was due: no line, no burst (moments-random-versus 2027-01-01_22-12-56, 337.9 s).
        // Let off are that line with its two strikes and the one burst after it. On the screen with them each must be right before the end of its boomerang, on the other each boomerang
        // must have ended, in the same place, before its next beat was due. One that flew on for a beat and struck nothing is a fault.
        private List<Rec> LastOfEachOfTheTwo(Rec h, Rec g, List<Rec> host, List<Rec> guest)
        {
            const int BeatMs = 150; // ShockBoomerang.atkStopwatch
            const double AtItsEnd = 1;
            var none = new List<Rec>();
            if (Math.Abs(host.Count - guest.Count) != 1 || Math.Min(host.Count, guest.Count) < LeastBeats) return none;
            bool onHost = host.Count > guest.Count;
            var (lines, others) = onHost ? (host, guest) : (guest, host);
            if (AnEarlierOneIsMissing(lines, others)) return none;
            var (with, without) = onHost ? (_host, _guest) : (_guest, _host);
            var (its, other) = onHost ? (h, g) : (g, h);
            var left = StrikesOf(with, its);
            foreach (var one in StrikesOf(without, other))
            {
                int i = left.FindIndex(r => Apart(r, one) <= _rules["atk"].Distance && Math.Abs(r.T - one.T) <= BeatMs + SlowBetween(r.T, one.T));
                if (i < 0) return none;
                left.RemoveAt(i);
            }
            Rec line = lines[^1], before = others[^1];
            if (left.Count != 3 || left.Count(r => Math.Abs(r.T - line.T) <= OneBeatMs && Off(r, 2, line, 2) <= AtItsEnd) != 2) return none;
            var burst = left[^1];
            long later = burst.T - line.T - SlowBetween(line.T, burst.T);
            if (Math.Abs(later - BeatMs) > OneBeatMs) return none;
            Rec? First(Recording screen, Rec second) => Flights(screen, second.F[0]).FindLast(r => r.T < second.T);
            bool Ended(Rec? here, Rec? there, Rec last, int beats)
            {
                if (here == null || there == null || EndOf(with, here) is not { } end || EndOf(without, there) is not { } sooner) return false;
                long due = before.T + beats * BeatMs + SlowBetween(before.T, sooner.T);
                // An end is written down with the next picture.
                return end.T >= last.T && end.T - last.T <= OneBeatMs && Off(end, 0, sooner, 0) <= AtItsEnd
                    && (sooner.T <= due || without.AtMostAFrame(due, sooner.T));
            }
            var firstOfIts = First(with, its);
            if (!Ended(its, other, line, 1) || !Ended(firstOfIts, First(without, other), burst, 2) || Off(burst, 2, EndOf(with, firstOfIts!)!, 0) > AtItsEnd) return none;
            left.Add(line);
            return left;
        }

        // A new cast of the Sword Storm makes the game forget the swords of the one before. This screen cast it 31 ms later than the other, and two swords of the old storm fell in that time
        // (337.7 s; the 243 others were on both in the same places). So as many as fell after the other screen's cast and before this one's, not one alone.
        private bool BetweenTheTwoCasts(Rec sword, bool onHost)
        {
            if (NewStorm(sword, onHost) is not { } hosts) return false;
            var (shown, other) = onHost ? (_host, _guest) : (_guest, _host);
            Rec? Near(Recording game) => game.InOrder("wst", sword.F[0][1..]).Where(r => r.F[0] == hosts.F[0] && Math.Abs(r.T - hosts.T) <= _rules["wst"].WithinMs).MinBy(r => Math.Abs(r.T - hosts.T));
            return Near(shown) is { } its && Near(other) is { } others && others.T < its.T && sword.T >= others.T && shown.NotAfter(sword.T, its.T);
        }

        // An Air Trap's wind flew into a blade. On the host it was taken after 18 ms, before its first puff. A guest's is taken by the host's word: it lived 24 ms, and its first puff came in the
        // frame in which it went (158.9 s). Only a puff at the very end of such a wind, and only if the host's was taken in the same way after a shorter life.
        private bool PuffAsTheWordTookItsWind(string name, Rec puff)
        {
            const string Wind = "VacuumShot", Taken = "ImpactNegate";
            const double SamePlace = 0.5;
            if (name != "WindSwirlMed") return false;
            bool WasTaken(Recording game, Rec wind, Rec end) => Between(game.InOrder("snd"), wind.T, end.T).Any(s => s.F[0] == Taken);
            foreach (var wind in Between(_guest.InOrder("prj"), puff.T - _rules["cos"].WithinMs, puff.T).Where(p => p.F[1] == Wind))
            {
                if (EndOf(_guest, wind) is not { } end || end.T < puff.T || !_guest.AtMostAFrame(puff.T, end.T) || Off(puff, 1, end, 0) > SamePlace || !WasTaken(_guest, wind, end)) continue;
                var its = Between(_host.InOrder("prj"), wind.T - _rules["prj"].WithinMs, wind.T + _rules["prj"].WithinMs)
                    .Where(p => p.F[0] == wind.F[0] && p.F[1] == Wind && Off(p, 2, wind, 2) <= SamePlace).MinBy(p => Math.Abs(p.T - wind.T));
                if (its != null && EndOf(_host, its) is { } over && WasTaken(_host, its, over) && over.T - its.T < end.T - wind.T) return true;
            }
            return false;
        }

        // A blow began the host's picture again to the same side, so two drawings on end, of 115 and 17 ms, lay where the guest's one of 33 ms was (39.3 s). LookedThereAllTheWhile asks for a
        // single one. Then the guest's own wizard went into its signature, and the next blow, which turned the host's, came too late for it. All drawings must be to the known side of the guest's,
        // each from where the one before ended, from before its beginning to its end; a single drawing's time may be missing there.
        private bool LookedThereInDrawingsOnEnd(string key, Shown g)
        {
            bool Certain(Shown p) => p.R.F.Length > LeftField && p.R.Num(LeftField) is 0 or 1;
            if (!Certain(g)) return false;
            string side = SideOf(_guest, g);
            var all = _host.InOrder("pic", key).Select(r => new Shown(r)).ToList();
            bool Same(Shown p) => p.Clip == g.Clip && Certain(p) && SideOf(_host, p) == side;
            int i = all.FindLastIndex(p => p.Began <= g.Began);
            if (i < 0 || !Same(all[i])) return false;
            while (i + 1 < all.Count && Same(all[i + 1]) && _host.SameFrame(all[i].R.T, all[i + 1].Began)) i++;
            return g.R.T - all[i].R.T <= StillMs;
        }
    }
}
