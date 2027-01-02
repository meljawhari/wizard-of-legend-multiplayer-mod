using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare
{
    // An enemy that stands on the one it hunts is turned round by the game in nearly every picture, and each turn begins its run anew (TurnedToAndFro in Clips.cs: the tests take away the reach that stops it
    // in play). The guest hears its side 20 times a second. At 60 pictures a second that can be the same side many times on end: the guest then shows one run that looks one way, while the host's begins
    // again and again and looks both ways (spells-chaos 2027-01-01_10-36-43: for 295 ms at 196.3 s, limit 300, and for 125 ms at 197.7 s, limit 150).
    // TurnedAndBack knows the first of these only if the picture before it looked to one clear side, as the one after it does.
    internal sealed partial class Comparer
    {
        /// <summary>The host's enemy turned to and fro in its place from the one moment to the other: no picture of it lasted, both sides were shown about alike, and it stayed where it was.</summary>
        private bool TurnedEachTime(string key, string clip, long from, long to)
        {
            const int SendMs = 50, LastsMs = 120;
            const double InItsPlace = 0.3, Least = 0.2; // as TurnedToAndFro; of the time
            if (key[0] != 'e' || to <= from) return false;
            var shown = _host.InOrder("pic", key).Select(r => new Shown(r)).Where(p => p.R.T > from - SendMs && p.Began < to + SendMs && p.R.F.Length > LeftField).ToList();
            if (shown.Count == 0 || shown[0].Began > from || shown[^1].R.T < to) return false; // it was there all the time
            // What was over as that time began, or came after it, only tells more of the same.
            if (shown.Any(p => p.R.T - from > StillMs && p.Began < to && (p.Clip != clip || WentOn(p) > LastsMs))) return false;
            shown.RemoveAll(p => p.Clip != clip || WentOn(p) > LastsMs);
            if (shown.Count < 3 && !shown.Exists(p => StoodAsItTurned(key, p) > 0)) return false;
            double all = shown.Sum(p => p.GameMs), left = shown.Sum(p => p.GameMs * p.R.Num(LeftField));
            if (all <= 0 || left < Least * all || left > (1 - Least) * all) return false;
            // Of one that was turned in every frame only the run after that counts (clear-view-cost 2027-01-01_22-48-29, 161.3 s: 331 ms on record, 0.03 of the picture, half of it mirrored).
            double WentOn(Shown p) => p.R.T - p.Began - StoodAsItTurned(key, p);
            var places = Between(_host.InOrder("ene", key[1..]), from, to).ToList();
            return places.Count > 0 && places.Max(r => r.Num(0)) - places.Min(r => r.Num(0)) <= InItsPlace && places.Max(r => r.Num(1)) - places.Min(r => r.Num(1)) <= InItsPlace;
        }

        /// <summary>The run that the guest showed in one piece meanwhile, and that it began anew as soon as it heard of another side.</summary>
        private bool BeganAgainAsItTurnedEachTime(string key, Shown one, List<Shown> others)
        {
            var over = others.Find(o => o.Clip == one.Clip && o.Began < one.Began && o.R.T > one.Began);
            return over != null && others.Exists(o => o.Clip == over.Clip && o.Again && Math.Abs(o.Began - over.R.T) <= StillMs) && TurnedEachTime(key, one.Clip, one.Began, over.R.T);
        }
    }
}
