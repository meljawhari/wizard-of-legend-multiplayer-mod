using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The game's own to and fro: Chase, Surround and GoBack each measure in another way, and at the edge each sends the enemy on to the other, every few pictures and for as long as the wizard stands there
        // (versus-match-chaos 2027-01-02_06-55-02, 54.4 and 55.5 s: a ghoul 19 and 17 times in half a second). Its state goes out 20 times a second, so a guest shows some of the turns, each time others, and
        // often the same state again and again under a new number. It is right if what it entered is a part of what the host's entered: in the same order, each no earlier than the host's and no later than a
        // message takes, none that the host's did not enter, and nothing left out but turns that were shorter than two sendings and a picture. The state after it has to come in time as ever.
        // Then those turns are left out on both sides, and the other rules judge the rest. If it does not fit, nothing is left out. Only these three, which are walking and nothing else:
        // an attack, a blow, a leap or a stand ends such a stretch and is never left out.
        private static bool OnlyWalks(Rec r) => r.F[0] is "Chase" or "Surround" or "GoBack";

        private (List<Rec> Host, List<Rec> Guest) WithoutTheHostsToAndFro(List<Rec> host, List<Rec> guest, string who)
        {
            HashSet<Rec> gone = new HashSet<Rec>(), told = new HashSet<Rec>();
            for (int from = 0; from < host.Count; from++)
            {
                if (!OnlyWalks(host[from])) continue;
                int to = from + 1;
                while (to < host.Count && OnlyWalks(host[to])) to++;
                var turns = TurnsToAndFro(host, from, to);
                if (turns.Count > 0 && ShownInOrder(host, from, to, guest, turns) is { } shown)
                {
                    foreach (var turn in turns) By(turn, gone.Add(turn), "TheHostsToAndFro");
                    gone.UnionWith(shown.Where(s => turns.Contains(s.Host)).Select(s => s.Guest));
                    WarnOfToAndFro(host, from, to, turns, who);
                }
                else if (turns.Count > 0) ReportAmongTurns(host, from, to, guest, turns, told, who);
                from = to;
            }
            return gone.Count == 0 ? (host, guest) : (host.FindAll(r => !gone.Contains(r)), guest.FindAll(r => !gone.Contains(r)));
        }

        // Shorter than this, a state can be over before a guest shows it: two sendings (one can be lost, or meet the state before), and a picture of each game.
        private double ShownForSure(long from, long to)
        {
            const int TwoSendingsMs = 100;
            return TwoSendingsMs + _host.LongestFrame(from, to) + _guest.LongestFrame(from, to);
        }

        // The short turns of one stretch of walking (from, and to without it), one after the other, among which the enemy comes back at least once to what it did before. One way forward is none.
        private HashSet<Rec> TurnsToAndFro(List<Rec> host, int from, int to)
        {
            bool Short(int i) => i + 1 < host.Count && host[i + 1].T - host[i].T < ShownForSure(host[i].T, host[i + 1].T);
            bool ComesBack(int i) => i > from && i + 1 < to && host[i - 1].F[0] == host[i + 1].F[0] && host[i].F[0] != host[i - 1].F[0];
            var turns = new HashSet<Rec>();
            for (int i = from; i < to; i++)
            {
                int first = i;
                while (i < to && Short(i)) i++;
                if (Enumerable.Range(first, i - first).Any(ComesBack)) turns.UnionWith(host.GetRange(first, i - first));
            }
            return turns;
        }

        // What the guest entered between the state before the stretch and the one after it, each with the host's that it shows; null if that cannot be. Of several ways the one where all came about as late
        // as news usually does.
        private List<(Rec Host, Rec Guest)>? ShownInOrder(List<Rec> host, int from, int to, List<Rec> guest, HashSet<Rec> turns)
        {
            const int ClockMs = 30;
            int tol = _rules["est"].WithinMs, before = from - 1;
            long usual = _usualLag.Value, trip = SameStepMs + Math.Max(0, usual), begins = host[from].T, ends = to < host.Count ? host[to].T : host[to - 1].T;
            long Late(long since, Rec here) => here.T - since - _guest.StoodStill(since, here.T);
            bool Fits(int i, Rec here) => here.F[0] == host[i].F[0] && here.T >= host[i].T - ClockMs
                && (turns.Contains(host[i]) ? Late(host[i + 1].T, here) <= trip : Late(host[i].T, here) <= (i < to ? trip : tol));
            // Not in the state before it all the while, or longer than any news may take.
            bool InIt(int i, Rec here) => (i < to || OnlyWalks(host[i]) || ends - begins < ShownForSure(begins, ends)) && (ends - begins <= tol || Late(begins, here) <= tol);

            // ways[j][i]: the guest's j-th shows the host's i-th; what it costs, and which one the guest's before it showed.
            int first = before < 0 ? 0 : guest.FindIndex(g => g.T >= host[before].T - ClockMs);
            if (first < 0) first = guest.Count;
            if (before >= 0 && first > 0) first--; // it may be in that state since before
            var ways = new Dictionary<int, Dictionary<int, (double Cost, int Last)>>();
            if (before < 0) ways[-1] = new Dictionary<int, (double, int)> { [before] = (0, before) };
            (double Cost, int Guest, int Host) best = (double.MaxValue, 0, 0);
            for (int j = first; j < guest.Count && Late(ends, guest[j]) <= tol; j++)
            {
                var here = new Dictionary<int, (double Cost, int Last)>();
                if (ways.TryGetValue(j - 1, out var last))
                    foreach (var (was, way) in last.Where(w => w.Key < to))
                        for (int i = was + 1; i <= to && i < host.Count; i++)
                        {
                            if (Fits(i, guest[j]) && (was != before || InIt(i, guest[j])))
                            {
                                double cost = way.Cost + Math.Abs(guest[j].T - host[i].T - usual);
                                if (!here.TryGetValue(i, out var other) || cost < other.Cost) here[i] = (cost, was);
                            }
                            if (i < to && !turns.Contains(host[i])) break; // that one has to be shown
                        }
                if (before >= 0 && guest[j].F[0] == host[before].F[0] && Late(host[before].T, guest[j]) <= tol) here[before] = (Math.Abs(guest[j].T - host[before].T - usual), before);
                ways[j] = here;
                if (here.TryGetValue(to, out var end) && end.Cost < best.Cost) best = (end.Cost, j, to);
            }
            // The recording, or the enemy, ends in it.
            if (to == host.Count && ways.TryGetValue(guest.Count - 1, out var atTheEnd))
                foreach (var (i, way) in atTheEnd)
                    if (way.Cost < best.Cost && i >= from && host.GetRange(i + 1, to - i - 1).TrueForAll(turns.Contains)) best = (way.Cost, guest.Count - 1, i);
            if (best.Cost == double.MaxValue) return null;

            var shown = new List<(Rec, Rec)>();
            for (var (j, i) = (best.Guest, best.Host); i > before; j--)
            {
                shown.Add((host[i], guest[j]));
                i = ways[j][i].Last;
            }
            return shown;
        }

        // What does not fit is left to the other rules, but they take one state for a glimpse, and the next of its kind for a late one. Two things are wrong among turns however short they are:
        // a walk that the host's was not in for as long as a message takes, and another walk than the host's when it has been in one of them for longer than that.
        private void ReportAmongTurns(List<Rec> host, int from, int to, List<Rec> guest, HashSet<Rec> turns, HashSet<Rec> told, string who)
        {
            const int ClockMs = 30;
            int tol = _rules["est"].WithinMs;
            long trip = SameStepMs + Math.Max(0, _usualLag.Value), ends = to < host.Count ? host[to].T + trip : long.MaxValue;
            long Until(int i) => i + 1 < host.Count ? host[i + 1].T : long.MaxValue;
            foreach (var here in guest.Where(g => OnlyWalks(g) && g.T >= host[from].T - ClockMs && g.T <= ends && !told.Contains(g) && Time.Steady(g.T, tol)))
                if (!Enumerable.Range(0, host.Count).Any(i => host[i].F[0] == here.F[0] && host[i].T - ClockMs <= here.T
                                                             && (Until(i) >= here.T || here.T - Until(i) - _guest.StoodStill(Until(i), here.T) <= trip)) && told.Add(here))
                    Report("est", here.T, $"{who}guest entered {here.F[0]}, which the host was not in between its short turns");
            for (int i = from; i < to; i++)
            {
                if (turns.Contains(host[i]) || !Time.Steady(host[i].T, tol)) continue;
                long due = host[i].T + (long)ShownForSure(host[i].T, host[i].T + trip) + trip;
                due += _guest.StoodStill(host[i].T, due);
                if (due < Until(i) && guest.FindLast(g => g.T <= due) is { } shown && OnlyWalks(shown) && shown.F[0] != host[i].F[0])
                    Report("est", host[i].T, $"{who}host entered {host[i].F[0]} between its short turns and stayed, guest was in {shown.F[0]}");
            }
        }

        // Longer ones are said all the same: it is the game's own fault, but one that the host sees.
        private void WarnOfToAndFro(List<Rec> host, int from, int to, HashSet<Rec> turns, string who)
        {
            const int TwoSendingsMs = 100;
            for (int i = from; i < to; i++)
            {
                int first = i;
                while (i < to && turns.Contains(host[i])) i++;
                if (i - first <= MostGlimpses || i >= host.Count || !Time.Steady(host[first].T, _rules["est"].WithinMs)) continue;
                var all = host.GetRange(first, i - first);
                bool back = all.Exists(r => r.F[0] == "GoBack");
                long ms = host[i].T - host[first].T;
                if (!back && ms <= TwoSendingsMs) continue;
                Warnings.Add($"{who}host changed between Chase and {(back ? "GoBack" : "Surround")} {i - first} times in {ms} ms at {Words.Sec(host[first].T - _host.First)}, which is the game's own fault and no guest can show");
            }
        }
    }
}
