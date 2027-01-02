using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // Shots of one kind and one owner are paired in the order of time. Two phantom archers that let go at nearly the same time do so by the clock of each screen: the host's shot in one picture,
        // from (-2.16, 40.55) and (1.73, 41.97), the guest's from (1.73, 41.98) and 84 ms later from (-2.03, 40.44). Each arrow was compared with its sister and "flew 132 degrees another way", while each
        // flew as its own on the other screen: -158 and -157, -27 and -26 (spells-chaos 2027-01-02_07-09-17, 72.5 s). The same can be with sentries, minions, clones and whatever else one wizard has
        // several of. So where shots of one moment stand crosswise by where they began, each goes with the one from its own place; how it flew is judged after that, as of any other.
        // Only whole exchanges: every one of them comes clearly nearer, and to within the limit. A shot that began elsewhere on one screen takes no sister's, and those from one hand keep their order.
        private List<(Rec Host, Rec Guest)> EachFromItsPlace(List<(Rec Host, Rec Guest)> pairs)
        {
            const int TogetherMs = 200; // at most so far apart on each of the two screens
            const double Nearer = 0.75, Never = 1e6;
            double limit = _rules["prj"].Distance;
            var aside = pairs.FindAll(p => Apart(p.Host, p.Guest) >= Nearer);
            if (aside.Count < 2) return pairs;
            var guestOf = Pairing.ByPlace(aside, aside, p => p.Host.T, (p, of) => Math.Abs(p.Guest.T - of.Guest.T) <= TogetherMs ? Apart(p.Host, of.Guest) : Never, TogetherMs)
                .ToDictionary(x => x.Host, x => x.Guest);

            var now = new Dictionary<(Rec, Rec), Rec>();
            foreach (var first in aside)
            {
                if (now.ContainsKey(first)) continue;
                var round = new List<(Rec Host, Rec Guest)>();
                for (var p = first; !round.Contains(p) && guestOf.TryGetValue(p, out var next); p = next) round.Add(p);
                if (round.Count < 2 || guestOf[round[^1]] != first) continue;
                if (!round.TrueForAll(p => Apart(p.Host, guestOf[p].Guest) is var off && off <= limit && Apart(p.Host, p.Guest) - off >= Nearer)) continue;
                foreach (var p in round) now[p] = guestOf[p].Guest; // nothing is excused by it, so it is not counted there
            }
            return pairs.ConvertAll(p => now.TryGetValue(p, out var own) ? (p.Host, own) : p);
        }
    }
}
