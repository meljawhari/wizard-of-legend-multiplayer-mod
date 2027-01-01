using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare
{
    // Where a shot ended on the guest, and where the same one did on the host. Aspects.cs counts that too, with the shot that is nearest at its birth, so of a quick series some are
    // compared with their neighbours. Here the shots of one owner and name are paired in their order, and only those that are surely the same are asked. Measured over 68 runs of
    // 2026-12-30: of 750 that ended over 3 units apart 173 were not sure and 57 had changed places within one cast; 322 of the rest were held on the guest and not made up for (O488).
    // Not judged yet: what that repair, the missiles at walls (O487) and the rest (O489) leave decides what is usual.
    internal sealed partial class Comparer
    {
        private const double EndsApart = 3;

        private sealed class EndedShot
        {
            public Rec Host = null!, Guest = null!, HostsEnd = null!, GuestsEnd = null!;
            public double Apart => Far(HostsEnd, 0, GuestsEnd, 0);
        }

        private void WhereShotsEnded()
        {
            const double SameBirth = 1.5, OutOfTheRoom = 40;
            if (_host.Of("went").Count == 0 || _guest.Of("went").Count == 0) return;
            var found = new Differences();
            int unsure = 0, swapped = 0, ownTouch = 0, moved = 0, slow = 0;
            foreach (var (name, host, guest) in Groups("prj", r => r.F[0] + " " + r.F[1]))
            {
                var all = new List<EndedShot>();
                foreach (var (h, g) in InTheirOrder(host, guest))
                {
                    if (!Time.Steady(h.T, OneMomentMs) || EndOf(_host, h) is not { } there || EndOf(_guest, g) is not { } here) continue;
                    if (_host.WithinAFrameOf(host, h.T).Count() != _guest.WithinAFrameOf(guest, g.T).Count() || Far(h, 2, g, 2) > SameBirth) unsure++;
                    else all.Add(new EndedShot { Host = h, Guest = g, HostsEnd = there, GuestsEnd = here });
                }
                found.Pairs += all.Count;
                foreach (var one in all.Where(s => s.Apart > EndsApart))
                {
                    if (Far(one.HostsEnd, 0, one.Host, 2) > OutOfTheRoom && Far(one.GuestsEnd, 0, one.Guest, 2) > OutOfTheRoom) continue; // it left the room on both
                    if (ChangedPlaces(one, all)) swapped++;
                    else if (TouchedHereOnly(one)) ownTouch++;
                    else if (TheTestMoved(one)) moved++;
                    else
                    {
                        bool besideALongFrame = BesideALongFrame(one);
                        if (besideALongFrame) slow++;
                        found.Add(name, string.Format(CultureInfo.InvariantCulture, "{0:0.0} units apart at {1}, after {2} here and {3} there{4}", one.Apart, Clock(one.Host.T),
                            Words.Sec(one.HostsEnd.T - one.Host.T), Words.Sec(one.GuestsEnd.T - one.Guest.T), (besideALongFrame ? ", beside a long frame" : "") + (InAStepApart(one) ? ", in a step that sets the screens apart" : "")));
                    }
                }
            }
            Tell(found, $"shots in their order some ended over {EndsApart:0} units from the host's ({slow} beside a long frame; left out: {unsure} not surely the same, "
                + $"{swapped} that changed places in one cast, {ownTouch} that touched somebody here only, {moved} while the test moved somebody)");
        }

        // As many pairs as there can be without one crossing another, and of those the ones that lie nearest in time.
        internal static IEnumerable<(Rec Host, Rec Guest)> InTheirOrder(List<Rec> host, List<Rec> guest)
        {
            const int Apart = 250;
            int h = 0, g = 0;
            while (h < host.Count && g < guest.Count)
            {
                // Between two parts there is so long a silence that no pair can reach across it: a long run has thousands of one name.
                int endH = h, endG = g;
                long last = Math.Min(host[h].T, guest[g].T);
                while (true)
                {
                    if (endH < host.Count && host[endH].T <= last + Apart) last = Math.Max(last, host[endH++].T);
                    else if (endG < guest.Count && guest[endG].T <= last + Apart) last = Math.Max(last, guest[endG++].T);
                    else break;
                }
                foreach (var pair in Part(host.GetRange(h, endH - h), guest.GetRange(g, endG - g))) yield return pair;
                (h, g) = (endH, endG);
            }

            static List<(Rec, Rec)> Part(List<Rec> hosts, List<Rec> guests)
            {
                int n = hosts.Count, m = guests.Count;
                var best = new (int Pairs, long Off)[n + 1, m + 1];
                for (int i = n - 1; i >= 0; i--)
                    for (int j = m - 1; j >= 0; j--)
                    {
                        best[i, j] = Better(best[i + 1, j], best[i, j + 1]);
                        if (With(i, j) is { } both) best[i, j] = Better(both, best[i, j]);
                    }
                var pairs = new List<(Rec, Rec)>();
                for (int i = 0, j = 0; i < n && j < m;)
                    if (With(i, j) is { } both && both == best[i, j]) pairs.Add((hosts[i++], guests[j++]));
                    else if (best[i, j] == best[i + 1, j]) i++;
                    else j++;
                return pairs;

                (int Pairs, long Off)? With(int i, int j)
                {
                    long off = Math.Abs(hosts[i].T - guests[j].T);
                    return off > Apart ? null : (best[i + 1, j + 1].Pairs + 1, best[i + 1, j + 1].Off + off);
                }
            }

            static (int Pairs, long Off) Better((int Pairs, long Off) a, (int Pairs, long Off) b) => a.Pairs != b.Pairs ? a.Pairs > b.Pairs ? a : b : a.Off <= b.Off ? a : b;
        }

        // Two of one cast, each of which ended where the other one did: both screens show the same.
        private static bool ChangedPlaces(EndedShot one, List<EndedShot> all)
        {
            const int SameCastMs = 150, SameEndMs = 200;
            const double SamePlace = 1;
            return all.Exists(s => !ReferenceEquals(s, one) && Math.Abs(s.Host.T - one.Host.T) <= SameCastMs && Math.Abs(s.HostsEnd.T - one.GuestsEnd.T) <= SameEndMs && Far(s.HostsEnd, 0, one.GuestsEnd, 0) < SamePlace)
                && all.Exists(s => !ReferenceEquals(s, one) && Math.Abs(s.Guest.T - one.Guest.T) <= SameCastMs && Math.Abs(s.GuestsEnd.T - one.HostsEnd.T) <= SameEndMs && Far(s.GuestsEnd, 0, one.HostsEnd, 0) < SamePlace);
        }

        // The guest's own shot, which is ahead of the host's, touched somebody here and ended there, and the host's missed him and flew on. In the measured runs such a touch lay
        // up to 48 ms from the end; the next ones, of earlier touches that ended nothing, 76 ms and more. One that the host's screen ended first has another cause.
        private bool TouchedHereOnly(EndedShot one)
        {
            const int AtItsEndMs = 50;
            string own = "w" + _guest.Slot;
            return one.Guest.F[0] == own && one.HostsEnd.T - one.Host.T > one.GuestsEnd.T - one.Guest.T
                && HitsAt(_guest, one.GuestsEnd.T, AtItsEndMs).Any(r => r.F.Contains(own))
                && !HitsAt(_host, one.HostsEnd.T, AtItsEndMs).Any(r => r.F.Contains(own));
        }

        // The test put a wizard or an enemy elsewhere while it flew, or took everybody out of the room with one blow and one of the two ended with that: 62 ms from it at most in the
        // measured runs. A place that was changed before the shot was made is no reason: the playthroughs move somebody every few seconds.
        private bool TheTestMoved(EndedShot one)
        {
            const int WithTheBlowMs = 70;
            const string ClearsTheRoom = "9999";
            long first = Math.Min(one.HostsEnd.T, one.GuestsEnd.T), last = Math.Max(one.HostsEnd.T, one.GuestsEnd.T);
            return new[] { _host, _guest }.Any(game => Between(game.InOrder("apart"), Math.Min(one.Host.T, one.Guest.T), last).Any(r => r.Key is "wizard" or "put")
                || HitsAt(game, first, WithTheBlowMs).Any(r => r.F[0] == ClearsTheRoom));
        }

        // The blows around an end. Where one frame was longer than that, those from it to the next one: the recorder sees in the next frame that a shot is gone.
        private static IEnumerable<Rec> HitsAt(Recording game, long end, int aroundMs) =>
            Between(game.InOrder("hit"), end - aroundMs, end + aroundMs).Concat(game.WithinAFrameOf(game.InOrder("hit"), end));

        // A step says that it makes the screens differ (StepApart), but not in what: that is told with the shot and leaves none out.
        private bool InAStepApart(EndedShot one)
        {
            foreach (var game in new[] { _host, _guest })
                if (game.InOrder("apart", "step").FindLast(r => r.T <= one.Guest.T) is { } said && said.F.Length > 1 && said.F[1] == "1") return true;
            return false;
        }

        private bool BesideALongFrame(EndedShot one)
        {
            const int AroundMs = 100;
            return new[] { _host, _guest }.Any(game => Between(game.Feel("hitchMs"), one.Host.T - AroundMs, Math.Max(one.HostsEnd.T, one.GuestsEnd.T) + AroundMs).Any());
        }
    }
}
