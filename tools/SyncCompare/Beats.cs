using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // The pair of a Shock Boomerang strikes in time as it flies back, until it is home. The game counts that time in whole frames and each beat from the one
    // before, so 0.12 s are 0.116 or 0.133 s, each screen its own. After six beats that is up to a tenth of a second, and the last one comes before the end of
    // the flight on one screen and not on the other (spells-lightning 2026-12-28_09-32-50, 56.9 s, and 08-04-12, 56.7 s: 2 of 30 flights). It is the original
    // game's, and only the host's strikes hurt. Left out is that one beat with its strikes: all others must be there, and it must be the last.
    // The two of the pair are home each by itself, and each strikes for itself as well as along the line between them. So it can also be only the last strike of one of
    // them that comes before its end on one screen and not on the other (LastStrikes; moments-random-versus 2026-12-30_18-10-31, 347.5 s, and moments-random
    // 2026-12-29_09-07-32, 121.7 s).
    internal sealed partial class Comparer
    {
        private const string Boomerang = "ShockBoomerang", Beat = "ShockLine", BoomerangStrike = "UseShockBoomerang";
        private const int LeastBeats = 3, StrikesOfABeat = 3; // its line strikes twice, and every other time one of the two
        private const int OneBeatMs = 40;       // its line and its strikes are written down within two frames, 33 ms at 60 a second
        private HashSet<Rec>? _lastBeats;

        private bool LastBeatOnOneScreen(Rec one)
        {
            _lastBeats ??= FindLastBeats();
            return _lastBeats.Contains(one);
        }

        private HashSet<Rec> FindLastBeats()
        {
            var found = new HashSet<Rec>();
            foreach (string wizard in _host.Of("prj").Where(r => r.F[1] == Boomerang).Select(r => r.F[0]).Distinct().ToList())
            {
                var pairs = Pairing.InOrder(Flights(_host, wizard), Flights(_guest, wizard), r => r.T, _rules["prj"].WithinMs);
                foreach (var (h, g) in pairs)
                {
                    List<Rec> host = BeatsOf(_host, h), guest = BeatsOf(_guest, g);
                    found.UnionWith(LastStrikes(h, g, host, guest));
                    if (BurstOfOneThatWasHome(h, g, host, guest) is { } burst) found.Add(burst);
                    if (System.Math.Abs(host.Count - guest.Count) != 1 || System.Math.Min(host.Count, guest.Count) < LeastBeats) continue;
                    var (more, less, screen) = host.Count > guest.Count ? (host, guest, _host) : (guest, host, _guest);
                    var last = more[^1];
                    // Each of the others has its partner, and nothing is missing in between: then this one is simply one more.
                    if (last.T <= less[^1].T || Enumerable.Range(0, less.Count).Any(i => System.Math.Abs(more[i].T - less[i].T) > (last.T - more[0].T) / less.Count)) continue;
                    found.Add(last);
                    found.UnionWith(StrikesAt(screen, last));
                }
            }
            return found;
        }

        // The strikes that only one screen has, if they are the last thing that this flight did there: one, or with a line more on that screen all of that beat. Each of the
        // others has its partner in the place where the other screen's was, within a beat of it. Slow motion can begin before a beat on one screen and after it on the other,
        // so what lay in it is let off. Both boomerangs of the screen without them must have been home within a beat: one that flew on and struck nothing is a fault.
        private List<Rec> LastStrikes(Rec h, Rec g, List<Rec> host, List<Rec> guest)
        {
            var none = new List<Rec>();
            if (System.Math.Abs(host.Count - guest.Count) > 1 || System.Math.Min(host.Count, guest.Count) < LeastBeats) return none;
            long beat = new[] { host, guest }.Min(lines => lines.Zip(lines.Skip(1), (a, b) => b.T - a.T).Min());
            List<Rec> there = StrikesOf(_host, h), here = StrikesOf(_guest, g);
            if (there.Count == here.Count) return none;
            bool onHost = there.Count > here.Count;
            var (more, less) = onHost ? (there, here) : (here, there);
            var (lines, others) = onHost ? (host, guest) : (guest, host);
            if (lines.Count < others.Count) return none;
            if (more.Count - less.Count > (lines.Count > others.Count ? StrikesOfABeat : 1)) return none;
            var left = more.ToList();
            foreach (var one in less)
            {
                int i = left.FindIndex(r => Apart(r, one) <= _rules["atk"].Distance && System.Math.Abs(r.T - one.T) <= beat + SlowBetween(r.T, one.T));
                if (i < 0) return none;
                left.RemoveAt(i);
            }
            if (left.Any(r => more[^1].T - r.T > OneBeatMs + SlowBetween(r.T, more[^1].T))) return none;
            var (screen, flight) = onHost ? (_guest, g) : (_host, h);
            var first = Flights(screen, flight.F[0]).FindLast(r => r.T < flight.T);
            bool Home(Rec? boomerang) => boomerang != null && EndOf(screen, boomerang) is { } end && end.T <= left[^1].T + beat + SlowBetween(left[^1].T, end.T);
            if (!Home(flight) || !Home(first)) return none;
            if (lines.Count > others.Count) left.Add(lines[^1]);
            return left;
        }

        // How much of the time between two moments one of the two games was slowed down, the longer of the two.
        private long SlowBetween(long a, long b)
        {
            long from = System.Math.Min(a, b), to = System.Math.Max(a, b);
            return new[] { _slowHost, _slowGuest }.Max(slow => slow.Value.Sum(s => System.Math.Max(0, System.Math.Min(to, s.Item1 + s.Item2) - System.Math.Max(from, s.Item1))));
        }

        private static List<Rec> StrikesOf(Recording screen, Rec flight)
        {
            var next = Flights(screen, flight.F[0]).Find(r => r.T > flight.T);
            return screen.Of("atk").Where(r => r.F[0] == flight.F[0] && r.F[1] == BoomerangStrike && r.T > flight.T + OneBeatMs && (next == null || r.T < next.T)).ToList();
        }

        private static List<Rec> Flights(Recording screen, string wizard) => screen.Of("prj").Where(r => r.F[0] == wizard && r.F[1] == Boomerang).ToList();

        // A dash of lightning draws the same line, without these strikes.
        private static List<Rec> BeatsOf(Recording screen, Rec flight)
        {
            var next = Flights(screen, flight.F[0]).Find(r => r.T > flight.T);
            return screen.Of("prj").Where(r => r.F[0] == flight.F[0] && r.F[1] == Beat && r.T >= flight.T && (next == null || r.T < next.T) && StrikesAt(screen, r).Count > 0).ToList();
        }

        private static List<Rec> StrikesAt(Recording screen, Rec beat) =>
            screen.Of("atk").Where(r => r.F[0] == beat.F[0] && r.F[1] == BoomerangStrike && System.Math.Abs(r.T - beat.T) <= OneBeatMs).ToList();
    }
}
