using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // An enemy right below the wizard it hunts, which the game turns in every frame (StoodAsItTurned.cs), as recorded in clear-view-cost 2027-01-01_22-27-26 at 123.1 s and 22-48-29 at 161.3 s.
    internal static class StoodAsItTurnedTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };
        private static string N(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

        private static Ev Run(double over, double rounds, double ms, double left, string clip = "RunRight", string key = "e900") =>
            New(over, "pic", key, clip, "0.00", N(rounds), N(ms), N(ms + 17), N(left), "983");

        private static void Check(string what, bool clean, string rule, string row, double steps, Ev[] host, Ev[] guest, string side = "")
        {
            var s = new Session(0);
            foreach (var (list, its) in new[] { (s.Host, host), (s.Guest, guest) })
            {
                list.Add(New(-3000, "esp", "900", "EarthMage", "11.75", "37.50"));
                list.Add(New(-3000, "est", "900", "Chase"));
                for (int i = -25; i <= 20; i++) list.Add(New(i * 116, "ene", "900", N(11.75 + (i % 2 == 0 ? steps : 0)), "37.50", "165", "Chase", side != "" ? side : i % 2 == 0 ? "1" : "3", "RunRight"));
                list.AddRange(its);
                list.ByTime();
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            T.Check(c.Mismatches.Any(m => m.Text.Contains(row)) != clean, $"{what}: clean should be {clean}; {string.Join(" / ", c.Mismatches.Select(m => m.Text))}");
            T.Check(c.Excused.Any(e => e.Rule.Contains(rule)) == clean, what + ": counted");
        }

        [Test]
        private static void LegsThatStoodWhileItWasTurnedInEveryFrame()
        {
            void Pace(string what, bool clean, Ev host, Ev guest, double steps = 0.01) => Check(what, clean, "TheHostsStoodAsItTurned", "times through in a second", steps, new[] { host }, new[] { guest });
            Ev guest = Run(10, 0.34, 331, 1);
            Pace("as recorded", true, Run(0, 0.20, 381, 0.78), guest);
            Pace("the run after it to the right", true, Run(0, 0.20, 381, 0.24), guest);
            Pace("turned all the time", true, Run(0, 0.03, 348, 0.46), guest);
            Pace("it looked one way: its legs were slow", false, Run(0, 0.20, 381, 1), guest);
            Pace("and the other", false, Run(0, 0.20, 381, 0), guest);
            Pace("mirrored for another part than the turning explains", false, Run(0, 0.20, 381, 0.50), guest);
            Pace("it went on its way meanwhile", false, Run(0, 0.20, 381, 0.78), guest, steps: 0.5);
            Pace("the guest's legs went too fast", false, Run(0, 0.20, 381, 0.78), Run(10, 0.60, 331, 1));
            Pace("the guest's stood", false, guest, Run(0, 0.20, 381, 0.78));
            Pace("another picture", false, Run(0, 0.20, 381, 0.78, "DashRight"), Run(10, 0.34, 331, 1, "DashRight"));
        }

        [Test]
        private static void ASideThatLastedWhileTheHostsWasTurnedInEveryFrame()
        {
            void Side(string what, bool clean, double rounds, double left) => Check(what, clean, "TurnedEachTime", "to another side", 0.01,
                new[] { Run(-820, 1.20, 1180, 0), Run(0, rounds, 803, left), Run(400, 0.39, 383, 0) },
                new[] { Run(-820, 1.20, 1180, 0), Run(-420, 0.39, 383, 0), Run(-20, 0.39, 383, 1), Run(400, 0.41, 403, 0) }, "1");
            Side("turned all the time", true, 0.03, 0.49);
            Side("it looked one way all the time", false, 0.82, 0);
            Side("its legs stood, but it was not turned", false, 0.03, 0);
        }

        // clear-view 2027-01-01_23-09-04, 45.7 s: one run of the guest's in 746 ms, and eighteen on the host, which looked both ways.
        [Test]
        private static void ARunThatLookedOneWayWhileTheHostsBeganAgainAndAgain()
        {
            void Part(string what, bool clean, double steps, params Ev[] host) => Check(what, clean, "TurnedEachTime", "another side for", steps, host, new[] { Run(763, 0.74, 729, 0) });
            Ev[] Runs(double share, double lasts)
            {
                var all = new List<Ev>();
                for (double t = -100; t <= 900; t += lasts) all.Add(Run(t, (lasts - 17) / 983, lasts - 17, share));
                return all.ToArray();
            }
            Part("as recorded", true, 0.01, Runs(0.5, 50));
            Part("it went on its way meanwhile", false, 0.5, Runs(0.5, 50));
            Part("each run of the host's lasted", false, 0.01, Runs(0.5, 250));
        }
    }
}
