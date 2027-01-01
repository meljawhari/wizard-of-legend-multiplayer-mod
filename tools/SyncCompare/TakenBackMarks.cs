using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    internal sealed partial class Comparer
    {
        // The marks of a Chaos Lunge have a number of the game's own, which goes on counting. A guest's lunge touched an enemy that the host's did not, and its two marks were
        // taken back a quarter of a second later. All after them had numbers two higher than on the host (moments-3 2026-12-28_13-36-38, 106.5 s: 19 to 21
        // there, 21 to 23 here). A mark that was meant to stay is there for more than a second.
        // One that was as brief on the host was not taken back.
        private static List<Rec> WithoutTakenBack(List<Rec> numbers, List<Rec> host, int withinMs)
        {
            const int BriefMs = 400;
            const string Mark = "sts.ChaosLungeDotEffect.";
            static bool IsBrief(List<Rec> mark) => mark.Count == 2 && mark[0].Num(1) > 0 && mark[1].Num(1) == 0 && mark[1].T - mark[0].T <= BriefMs;
            var marks = numbers.Where(r => r.F[0].StartsWith(Mark, StringComparison.Ordinal) && int.TryParse(r.F[0].AsSpan(Mark.Length), out _))
                .GroupBy(r => int.Parse(r.F[0].AsSpan(Mark.Length))).OrderBy(m => m.Key).ToList();
            var gone = new HashSet<Rec>();
            var named = new Dictionary<Rec, Rec>();
            int taken = 0;
            foreach (var mark in marks)
            {
                if (IsBrief(mark.ToList()) && !(host.FindAll(r => r.F[0] == mark.First().F[0]) is var its && IsBrief(its) && Math.Abs(its[0].T - mark.First().T) <= withinMs))
                {
                    taken++;
                    gone.UnionWith(mark);
                }
                else if (taken > 0)
                    foreach (var r in mark) named[r] = new Rec { T = r.T, Index = r.Index, Kind = r.Kind, Key = r.Key, F = r.F.Skip(1).Prepend(Mark + (mark.Key - taken)).ToArray() };
            }
            return taken == 0 ? numbers : numbers.Where(r => !gone.Contains(r)).Select(r => named.TryGetValue(r, out var other) ? other : r).ToList();
        }
    }
}
