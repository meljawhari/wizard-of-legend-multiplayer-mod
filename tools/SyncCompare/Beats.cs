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
    // The next throw can come before the pair is home. Its player's screen threw 13 ms after the host, and the fourth line, 88 ms late behind a long frame, came after that throw on the
    // guest and before it on the host: counted until the next throw, the flight had four beats there and three here, and the host's line was let off as the one more, so the guest's
    // stood alone (spells-versus-lightning-host at 120 pictures, 2027-01-01_15-45-05, 154.2 s). So a pair that is on its way back has its beats until it is home (Until).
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
                    found.UnionWith(LastOfEachOfTheTwo(h, g, host, guest));
                    if (System.Math.Abs(host.Count - guest.Count) != 1 || System.Math.Min(host.Count, guest.Count) < LeastBeats) continue;
                    var (more, less, screen) = host.Count > guest.Count ? (host, guest, _host) : (guest, host, _guest);
                    var last = more[^1];
                    // Each of the others has its partner, and nothing is missing in between: then this one is simply one more.
                    if (last.T <= less[^1].T || Enumerable.Range(0, less.Count).Any(i => System.Math.Abs(more[i].T - less[i].T) > (last.T - more[0].T) / less.Count)) continue;
                    if (AnEarlierOneIsMissing(more, less)) continue;
                    found.Add(last);
                    found.UnionWith(StrikesAt(screen, last));
                }
            }
            return found;
        }

        // On a screen that runs late the times alone hide it: from there on each of its lines is where the other's next one was.
        private static bool AnEarlierOneIsMissing(List<Rec> more, List<Rec> less) =>
            Enumerable.Range(0, less.Count).Any(i => Off(less[i], 2, more[i], 2) > Off(less[i], 2, more[i + 1], 2));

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
            if (lines.Count < others.Count || lines.Count > others.Count && AnEarlierOneIsMissing(lines, others)) return none;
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
            var flights = Flights(screen, flight.F[0]);
            var next = flights.Find(r => r.T > flight.T);
            var (from, until) = BeatsIn(screen, flight, flights);
            // The next throw is an attack of its own from its first moment on, at the wizard's hand.
            bool OfTheNext(Rec strike) => next != null && until > next.T && screen.SameFrame(strike.T, next.T) && Off(strike, 2, next, 2) < 0.1;
            return screen.Of("atk").Where(r => r.F[0] == flight.F[0] && r.F[1] == BoomerangStrike && r.T > flight.T + OneBeatMs && r.T >= from && r.T < until && !OfTheNext(r)).ToList();
        }

        // A line comes by the clock of its flight, the next throw as its player presses: which of the two is first says nothing. Only a line of the pair that is still on its way back as that
        // throw is made, on both screens, and only if less than a beat lies between them on each.
        private bool BeatBesideTheNextThrow((Rec Host, Rec Guest) one, (Rec Host, Rec Guest) other)
        {
            var (line, thrown) = one.Host.F[1] == Beat ? (one, other) : (other, one);
            return line.Host.F[1] == Beat && thrown.Host.F[1] == Boomerang && Beside(_host, line.Host, thrown.Host) && Beside(_guest, line.Guest, thrown.Guest);

            static bool Beside(Recording screen, Rec line, Rec thrown)
            {
                var flights = Flights(screen, thrown.F[0]);
                var back = OnTheWayBack(screen, flights);
                var pair = flights.FindLast(r => r.T < thrown.T);
                if (back.Contains(thrown) || pair == null || !back.Contains(pair)) return false;
                var beats = BeatsOf(screen, pair);
                return beats.Contains(line) && beats.Count >= LeastBeats && System.Math.Abs(line.T - thrown.T) < beats.Zip(beats.Skip(1), (a, b) => b.T - a.T).Min();
            }
        }

        // The time of a flight's beats. Until the next throw, as far as nothing else is known. A pair on its way back whose end is known has them until then, also if the next throw came
        // before, but not once that one is on its way back too; and the throw has none of them as its own.
        private static (long From, long Until) BeatsIn(Recording screen, Rec flight, List<Rec> flights)
        {
            var back = OnTheWayBack(screen, flights);
            var before = flights.FindLast(r => r.T < flight.T && back.Contains(r));
            return (before == null ? flight.T : System.Math.Max(flight.T, Until(before)), Until(flight));

            long Until(Rec one)
            {
                long next = flights.Find(r => r.T > one.T)?.T ?? long.MaxValue;
                if (!back.Contains(one) || next == long.MaxValue || EndOf(screen, one) is not { } end || end.T < next) return next;
                return System.Math.Min(end.T + 1, flights.Find(r => r.T > one.T && back.Contains(r))?.T ?? long.MaxValue);
            }
        }

        // One is thrown, and where it turns the second of the pair begins while the first is still in the air.
        private static HashSet<Rec> OnTheWayBack(Recording screen, List<Rec> flights)
        {
            var back = new HashSet<Rec>();
            Rec? thrown = null;
            foreach (var one in flights)
            {
                if (thrown != null && EndOf(screen, thrown) is { } end && end.T >= one.T)
                {
                    back.Add(one);
                    thrown = null;
                }
                else thrown = one;
            }
            return back;
        }

        private static List<Rec> Flights(Recording screen, string wizard) => screen.Of("prj").Where(r => r.F[0] == wizard && r.F[1] == Boomerang).ToList();

        // A dash of lightning draws the same line, without these strikes.
        private static List<Rec> BeatsOf(Recording screen, Rec flight)
        {
            var (from, until) = BeatsIn(screen, flight, Flights(screen, flight.F[0]));
            return screen.Of("prj").Where(r => r.F[0] == flight.F[0] && r.F[1] == Beat && r.T >= from && r.T < until && StrikesAt(screen, r).Count > 0).ToList();
        }

        private static List<Rec> StrikesAt(Recording screen, Rec beat) =>
            screen.Of("atk").Where(r => r.F[0] == beat.F[0] && r.F[1] == BoomerangStrike && System.Math.Abs(r.T - beat.T) <= OneBeatMs).ToList();
    }
}
