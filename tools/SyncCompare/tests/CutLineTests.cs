// --to: a guest whose line was cut has no word of the host from then on, and its screen goes on by itself until it notices. What came after the cut is not judged, by any rule.
// What was due before the cut is, however late it came. Found by spoiling the last seconds of kept recordings after a cut at a moment of our choice (package COUNTDOWNCUT).
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class CutLineTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static string Told(Session s, string about, double? cut)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load(), to: cut is { } at ? Session.T0 + (long)(at * 1000) : null);
            return string.Join(" | ", c.Mismatches.Where(m => m.Text.Contains(about)).Select(m => m.Text));
        }

        // The number comes at 30.2 s, "fight" at 32.2 and the bell at 32.45; on the guest each so much later.
        private static string Round(double late, double? cut)
        {
            var s = new Session(0);
            foreach (var (list, by) in new[] { (s.Host, 0), (s.Guest, late) })
            {
                list.RemoveAll(e => e.Kind == "wst" && e.T >= Session.T0 + 29000 && e.T <= Session.T0 + 37500); // no first step: RoundStartsTests
                list.Add(New(29.2, "cos", "901", "RoundTitle.ready", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(30.2 + by, "cos", "902", "RoundTitle.1", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(32.2 + by, "cos", "903", "FightTitle", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(32.45 + by, "snd", "904", "MetalBell", "0.00", "0.00", "0", "0", "0", "-1.00"));
            }
            return Told(s, "a round begins", cut);
        }

        [Test]
        private static void ARoundThatGoesOnAfterTheCut()
        {
            string whole = Round(1.42, null);
            T.Check(whole.Contains("the number") && whole.Contains("\"fight\"") && whole.Contains("the bell"), "without a cut all three are late: " + whole);
            T.Check(Round(1.42, 29.5) == "", "moments-random-menus-versus 2027-01-01_04-26-46: cut after \"ready\": " + Round(1.42, 29.5));
            string between = Round(1.42, 31);
            T.Check(between.Contains("the number") && !between.Contains("\"fight\"") && !between.Contains("the bell"), "cut after the number, which was late: " + between);
            T.Check(Round(1.42, 32.6).Contains("the bell came 1.42 s later"), "the bell was due before the cut and rang after it: " + Round(1.42, 32.6));
            T.Check(Round(0.3, 40).Contains("the bell came 0.30 s later"), "a late bell before the cut");
            T.Check(Round(0.02, 40) == "", "a round as it should be");
        }

        private static string Body(double rests, double? cut)
        {
            var s = PlacesTests.Newer();
            s.Host.Add(New(rests, "rest", "900", "1.00", "2.00"));
            s.Guest.Add(New(rests + 0.1, "rest", "900", "4.00", "2.00"));
            return Told(s, "the body of enemy 900", cut);
        }

        [Test]
        private static void ABodyThatComesToRestAfterTheCut()
        {
            T.Check(Body(51, null) != "", "without a cut");
            T.Check(Body(51, 50.5) == "", "after the cut: " + Body(51, 50.5));
            T.Check(Body(51, 51.05) != "", "before it");
        }

        // The friend's wizard stands from 50 s on, and on one screen it turns. A picture is written down as it ends.
        private static string Stands(string clip, double until, double turned, double? cut, bool hostTurns = false)
        {
            var s = new Session(0);
            foreach (var (list, wrong) in new[] { (s.Host, hostTurns), (s.Guest, !hostTurns) })
            {
                list.RemoveAll(e => e.Kind == "pic" && e.Key == "w0" && Math.Abs(e.T - Session.T0 - 51000) < 3000);
                void Shows(string side, double from, double to)
                {
                    string ms = Session.N((to - from) * 1000);
                    if (to > from) list.Add(New(to, "pic", "w0", clip + side, "0.00", "0.95", ms, ms, "0.00"));
                }
                Shows("Down", 50, wrong ? turned : until);
                if (wrong) Shows("Up", turned, until);
            }
            return Told(s, "to another side", cut);
        }

        [Test]
        private static void APictureToAnotherSideAfterTheCut()
        {
            T.Check(Stands("Idle", 52, 50.6, null) != "", "without a cut");
            T.Check(Stands("Idle", 52, 50.6, 50.5) == "", "it turned after the cut: " + Stands("Idle", 52, 50.6, 50.5));
            T.Check(Stands("Idle", 52, 50.6, 50.5, hostTurns: true) == "", "the host's turned after the cut, and the guest's stood on (last-boss-3 2027-01-01_03-47-26, spoiled): "
                + Stands("Idle", 52, 50.6, 50.5, hostTurns: true));
            T.Check(Stands("Idle", 52, 50.6, 51.5, hostTurns: true) != "", "the host's turned before the cut");
            T.Check(Stands("Idle", 52, 50.6, 51.9) != "", "it stood so long before the cut");
            T.Check(Stands("Attack", 50.6, 50, null) != "", "a stroke without a cut");
            T.Check(Stands("Attack", 50.6, 50, 51.5) != "", "a stroke before the cut");
        }
    }
}
