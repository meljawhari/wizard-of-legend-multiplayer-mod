using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // wall-places has the guest take the places of its attacks wrongly and says so each time (kind "apart", "lied"): what a wizard's attack shows until the
    // host's word has put it right is not judged.
    internal sealed partial class Comparer
    {
        private const int LieBeforeMs = 100, LieUntilToldMs = 600;

        private bool WhileLied(long t, int before, int until) => _guest.InOrder("apart").Exists(s => s.Key == "lied" && t >= s.T - before && t <= s.T + until);

        // Only what has no partner at its place on the other screen is left out. Once all of that time was, on each screen by its own clock: of the hundreds of strikes of a meteor
        // storm some fell just before its end on one screen and just after it on the other, and those were then missing (wall-places 2026-12-29_15-02-53, 17.35 s).
        private (List<Rec> Host, List<Rec> Guest) NotWhileLied(string who, List<Rec> allHost, List<Rec> allGuest, Rule rule)
        {
            // A storm strikes in steps of 0.1 s, each of which lasts whole pictures: 6 on one screen and 7 on the other, and at its end the two were 0.37 s apart. With 0.15 s here three pairs
            // lost the guest's half at the edge of the lied time (wall-places 2026-12-29_19-40-32, 53.3, 53.4 and 58.4 s; named were others, 55.3, 55.4 and 60.5 s).
            const int TogetherMs = 600, LongestSlowMs = 1500;
            const double SamePlace = 0.2; // two screens' wizards stand some hundredths apart: of several strikes at one place the nearest in time is meant, not the nearest by such a hundredth
            if (!who.StartsWith('w') || !_guest.InOrder("apart").Exists(s => s.Key == "lied")) return (allHost, allGuest);
            List<Rec> About(List<Rec> all) => all.FindAll(one => WhileLied(one.T, LieBeforeMs + 2 * LongestSlowMs, LieUntilToldMs + 2 * LongestSlowMs));
            // Twice as far as two of a pair can be apart: everything that could be a partner of what is left out has its own partner among these, and none takes another's.
            var guests = About(allGuest);
            // The last strikes of a storm fall as the next signature begins and slows the time down, 30 ms earlier on one screen than on the other: three came 0.6 s later there, and
            // were left out as strikes of the lied time while their partners stayed (wall-places-versus 2026-12-29_17-19-32, 22.1 and 22.7 s; named were two others, 15.3 and 20.5 s).
            // Only what the comparison takes for a pair as well: one that points another way is none.
            // The best pairs first: one whose partner lies beyond the edge must not take another's.
            var hosts = About(allHost);
            var pairs = hosts.SelectMany(h => guests.Where(g => (Math.Abs(g.T - h.T) <= TogetherMs || PutOffBySlowMotion(h.T, g.T)) && Apart(h, g) <= rule.Distance && SameTurn(h, g, rule)).Select(g => (h, g)))
                .OrderBy(p => Math.Floor(Apart(p.h, p.g) / SamePlace)).ThenBy(p => Math.Abs(p.g.T - p.h.T)).ThenBy(p => Apart(p.h, p.g)).ToList();
            var partner = new Dictionary<Rec, Rec>();
            foreach (var (h, g) in pairs)
            {
                if (partner.ContainsKey(h) || partner.ContainsKey(g)) continue;
                partner[h] = g;
                partner[g] = h;
            }
            // One beyond the lied time that found all its partners taken moves the others on. Of thirteen blows of a Water Blast each took its neighbour's, 0.15 units off, until the last two had none:
            // two more were then left out on one screen than on the other (84.3 s of wall-places-versus 2026-12-29_19-05-55, tried with 0.6 s). Not one within it: that is left out,
            // and else the strike at the lied place itself stood for its neighbour (62.7 s of 19-40-32).
            var fits = pairs.Select(p => (One: p.h, Other: p.g)).Concat(pairs.Select(p => (One: p.g, Other: p.h))).ToLookup(p => p.One, p => p.Other);
            foreach (var one in hosts.Concat(guests).Where(one => !WhileLied(one.T, LieBeforeMs, LieUntilToldMs)))
                if (!partner.ContainsKey(one)) MoveOn(one, new HashSet<Rec>());
            var paired = new HashSet<Rec>(partner.Keys);
            return (Rest(allHost), Rest(allGuest));

            bool MoveOn(Rec one, HashSet<Rec> tried)
            {
                foreach (var other in fits[one])
                {
                    if (!tried.Add(other) || (partner.TryGetValue(other, out var had) && !MoveOn(had, tried))) continue;
                    partner[one] = other;
                    partner[other] = one;
                    return true;
                }
                return false;
            }

            List<Rec> Rest(List<Rec> all) => all.FindAll(one =>
            {
                if (paired.Contains(one) || !WhileLied(one.T, LieBeforeMs, LieUntilToldMs)) return true;
                HeldBackByTheTest.Add(one.T);
                return false;
            });
        }

        // The look, sound or shot with which the attack began: noted in the frame of the lie, and moved with the attack at the word. Nothing notes that. What comes later is judged.
        private bool BeganAtALie(Rec one)
        {
            const int SameFramesMs = 50;
            return WhileLied(one.T, SameFramesMs, SameFramesMs);
        }
    }
}
