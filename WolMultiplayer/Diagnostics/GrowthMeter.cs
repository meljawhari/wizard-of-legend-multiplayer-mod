#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: how much memory stays after each time that the same floors were played (memory-growth). A floor is compared with the same
    /// area in the lap before, as areas differ. The first lap does not count: there the game reads things in that it keeps on purpose.
    /// Uses no Unity type.
    /// </summary>
    internal sealed class GrowthMeter
    {
        private struct Point { public int Lap; public string Floor; public double Minute, Mb; }

        private readonly List<Point> _points = new List<Point>();

        /// <param name="lap">From 1 on.</param>
        /// <param name="mb">In use right after a collection, at the same moment of every floor.</param>
        internal void Add(int lap, string floor, double minute, double mb) =>
            _points.Add(new Point { Lap = lap, Floor = floor, Minute = minute, Mb = mb });

        /// <summary>False: no area was played in two laps after the first.</summary>
        internal bool Result(out double perMinute, out double perFloor, out int pairs)
        {
            double mb = 0, minutes = 0;
            pairs = 0;
            foreach (var now in _points)
                foreach (var before in _points.Where(p => p.Lap == now.Lap - 1 && p.Lap >= 2 && p.Floor == now.Floor))
                {
                    mb += now.Mb - before.Mb;
                    minutes += now.Minute - before.Minute;
                    pairs++;
                }
            int floorsALap = _points.Where(p => p.Lap == 2).Select(p => p.Floor).Distinct().Count();
            bool any = pairs > 0 && minutes > 0;
            perMinute = any ? mb / minutes : 0;
            perFloor = any ? mb / pairs / Math.Max(1, floorsALap) : 0;
            return any;
        }
    }
}
#endif
