using System;
using System.Linq;

namespace SyncCompare
{
    // The game begins the run of an enemy anew each time that it turns it (Entity.PlayAnimOnFaceDirChange, for both sides one picture). One that is right above or below the wizard it hunts, or stands on it,
    // is turned in every frame: its legs stay at their first drawing. Each run is then a single frame long, less than the recorder takes for a new beginning (LookWatch.Back), so the whole is one
    // record whose picture seems to go slowly. A guest hears the side 20 times a second, turns it less often, and its legs go on between.
    // clear-view-cost 2027-01-01_22-27-26, 123.1 s: 0.20 of the picture in 381 ms, mirrored for 0.78 of them: 184 ms of turning, half of them mirrored, and 197 ms to the left, which makes 0.76.
    internal sealed partial class Comparer
    {
        private const double TurnFramesMs = 2 * StillMs; // how far what it was mirrored for may be off: a frame at either end

        /// <summary>For how long this picture stood at its beginning because the body was turned in every frame, by how long it was mirrored: half of that time, and all of the run after it or nothing of it.
        /// 0: that does not explain it. A picture that went slowly for another reason looked to one side, or to both in other parts.</summary>
        private static double StoodAsItTurned(string key, Shown one)
        {
            if (key[0] != 'e' || one.Clip != "Run" || one.WholeMs <= 0 || one.From != 0 || one.R.F.Length <= LeftField) return 0;
            double ran = one.Rounds * one.WholeMs, stood = one.GameMs - ran, left = one.R.Num(LeftField) * one.GameMs;
            if (stood <= 2 * TurnFramesMs) return 0; // too short to tell by its half
            return Math.Min(Math.Abs(left - stood / 2), Math.Abs(left - stood / 2 - ran)) <= TurnFramesMs ? stood : 0;
        }

        // Only if the host's enemy stayed where it was meanwhile, and the guest's legs went as fast as they should.
        private bool TheHostsStoodAsItTurned(string key, Shown h, Shown g)
        {
            const double InItsPlace = 0.3; // as TurnedEachTime
            double stood = StoodAsItTurned(key, h);
            if (stood <= 0 || g.Clip != h.Clip || g.From != 0 || Math.Abs(g.GameMs - g.Rounds * g.WholeMs) > TurnFramesMs) return false;
            var places = Between(_host.InOrder("ene", key[1..]), h.Began, h.Began + (long)stood).ToList();
            return places.Count > 0 && places.Max(r => r.Num(0)) - places.Min(r => r.Num(0)) <= InItsPlace && places.Max(r => r.Num(1)) - places.Min(r => r.Num(1)) <= InItsPlace;
        }
    }
}
