using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // An enemy whose pictures go at another pace than on the host (PaceOfPictures.cs). The times are those of the air boss's slide in fault-wan-200 at 120 frames 2027-01-02_08-28-29, from 82.7 s on.
    internal static class PaceOfPicturesTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        // clip, when it ended, how long it was there in the game's time and in real time, how long it is at its own pace
        private static readonly (string Clip, int Ends, int Ms, int Real, int Whole)[] Slide =
        {
            ("ReadyCast", 0, 399, 406, 283), ("FlyingCharge", 328, 226, 227, 683), ("FlyingBackhandAlt", 565, 228, 237, 683), ("PointUp", 1165, 579, 590, 683),
        };

        private static IEnumerable<Ev> Boss(double pace, int first, int last, string key)
        {
            string N(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; i < Slide.Length; i++)
            {
                var one = Slide[i];
                double whole = i >= first && i <= last ? one.Whole / pace : one.Whole;
                yield return New(one.Ends, "pic", key, one.Clip, "0.00", N(one.Ms / whole), one.Ms.ToString(), one.Real.ToString(), "0.00", Math.Round(whole).ToString());
            }
        }

        private static List<string> Told(double hosts, double guests, int first = 0, int last = 3, string key = "e900")
        {
            var s = new Session(0);
            foreach (var (side, pace) in new[] { (s.Host, hosts), (s.Guest, guests) })
            {
                if (key[0] == 'e') side.Add(New(-5000, "esp", key[1..], "AirBoss", "100.00", "100.00"));
                side.AddRange(Boss(pace, first, last, key));
                side.ByTime();
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Select(m => m.Text).Where(text => text.Contains("the host's pace")).ToList();
        }

        [Test]
        private static void AnEnemyAtAnotherPaceIsTold()
        {
            var told = Told(1, 1.25);
            T.Check(told.Count == 1 && told[0].Contains("4 pictures in a row, from ReadyCast on, went at 1.25 times"), "as recorded: " + string.Join(" | ", told));
            T.Check(Told(1.25, 1).Count == 1, "the host's is the quick one");
            T.Check(Told(1, 0.8).Count == 1, "a slower one");
            T.Check(Told(1, 1.25, 1).Count == 1, "three pictures, for a second");
        }

        [Test]
        private static void AMomentAtAnotherPaceIsNot()
        {
            T.Check(Told(1, 1).Count == 0, "the same pace");
            T.Check(Told(1.25, 1.25).Count == 0, "quick on both");
            T.Check(Told(1, 1.25, 2).Count == 0, "two pictures only, as a slow that ends later");
            T.Check(Told(1, 1.25, 0, 2).Count == 0, "three pictures, for less than a second");
            T.Check(Told(1, 1.03).Count == 0, "rounded numbers");
        }
    }
}
