// RoundStarts.cs: "ready", the number, "fight", the bell and the first steps of a versus round, also right after loading.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class RoundStartsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // The floor is there from 28.5 s on: all this lies in the time that is left out as loading. Seconds of the guest after the host's.
        private static string Told(double ready, double number, double fight, double bell, double step, double longPicture = 0, bool longOnGuest = false, bool joinedLate = false, string longRow = "hitchMs", double lifts = 0, bool hostLoadsToo = false)
        {
            var s = new Session(0);
            foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
            {
                double Late(double by) => guest ? by : 0;
                if (!(guest && joinedLate)) list.Add(New(29.2 + Late(ready), "cos", "901", "RoundTitle.ready", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(30.2 + Late(number), "cos", "902", "RoundTitle.1", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(32.2 + Late(fight), "cos", "903", "FightTitle", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(32.45 + Late(bell), "snd", "904", "MetalBell", "0.00", "0.00", "0", "0", "0", "-1.00"));
                list.RemoveAll(e => e.Kind == "wst" && e.T >= Session.T0 + 29000 && e.T <= Session.T0 + 37500);
                list.Add(New(32.6 + Late(step), "wst", "1", "Run", "-"));
                if (longPicture > 0 && guest == longOnGuest) list.Add(New(32.45 + Late(bell), "feel", "-", longRow, Session.N(longPicture * 1000)));
                if (lifts > 0 && (guest || hostLoadsToo))
                {
                    list.Add(New(29.15, "veil", "-", "1"));
                    list.Add(New(lifts, "veil", "-", "0"));
                }
                list.ByTime();
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            return string.Join(" | ", c.Mismatches.Where(m => m.Text.StartsWith("a round begins", StringComparison.Ordinal)).Select(m => m.Text));
        }

        private static void Clean(string told, string what) => T.Check(told == "", $"{what}: {told}");

        [Test]
        private static void TheWordsOfARoundAreJudgedRightAfterLoading()
        {
            Clean(Told(0.03, 0.01, 0.01, 0.01, 0.05), "as it should be");
            Clean(Told(0.4, -0.09, 0.09, -0.09, 0.25), "each just within its limit");
            string old = Told(0.03, -0.64, -0.64, -0.65, 0.03);
            foreach (string what in new[] { "the number of the round came 0.64 s earlier", "\"fight\" came 0.64 s earlier", "the bell came 0.65 s earlier on the guest (limit 0.10)" })
                T.Check(old.Contains(what), $"versus-match+fps120 2026-12-31_22-23-26: {what}: {old}");
            T.Check(!old.Contains("ready") && !old.Contains("step"), $"and nothing else: {old}");
            T.Check(Told(0, 0, 0, 0.13, 0).Contains("the bell came 0.13 s later"), "the other way round");
            T.Check(Told(0.8, 0, 0, 0, 0).Contains("\"ready\" came 0.80 s later"), "ready");
            T.Check(Told(0, 0, 0, 0, -0.7).Contains("the first step of the wizard in slot 1 came 0.70 s earlier"), "a head start");
        }

        [Test]
        private static void ALongPictureCountsOnlyAsLongAsItWas()
        {
            Clean(Told(0, 0, 0, 0.35, 0, 0.3, true), "the guest's bell was due in its picture of 0.3 s");
            Clean(Told(0, 0, 0, 0.35, 0, 0.3, true, longRow: "loadingMs"), "the same behind the loading screen");
            T.Check(Told(0, 0, 0, 0.35, 0, 0.3, true, longRow: "frameP99Ms").Contains("the bell"), "any other row says nothing");
            T.Check(Told(0, 0, 0, 0.55, 0, 0.3, true).Contains("the bell came 0.55 s later"), "later than that picture explains");
            T.Check(Told(0, 0, 0, 0.35, 0).Contains("the bell"), "no such picture");
            T.Check(Told(0, 0, -0.65, 0, 0, 0.3, true).Contains("\"fight\""), "a long picture elsewhere says nothing");
        }

        // versus-tokens 2027-01-01_10-59-58 and, at 120, 10-59-45: the guest's line had dropped, and it came back while the host's countdown ran.
        [Test]
        private static void ReadyOfAGuestThatComesBackIsDueAsItsLoadingScreenLifts()
        {
            Clean(Told(1.10, 0.117, -0.005, 0.011, 0, lifts: 30.24), "as recorded, with the number a picture after it");
            Clean(Told(0.9, 0.01, 0, 0, 0, lifts: 30.24), "shown before the screen had lifted");
            T.Check(Told(1.10, 0.117, 0, 0, 0).Contains("\"ready\" came 1.10 s later"), "without a loading screen");
            T.Check(Told(1.10, 0.117, 0, 0, 0, lifts: 29.5).Contains("\"ready\""), "the screen had lifted long before");
            T.Check(Told(1.10, 0.117, 0, 0, 0, lifts: 30.24, hostLoadsToo: true).Contains("\"ready\""), "the host loads too: they begin the round together");
            T.Check(Told(1.10, 0.35, 0, 0, 0, lifts: 30.24).Contains("the number of the round"), "the number comes right after \"ready\"");
            T.Check(Told(1.10, 0.117, 0.3, 0, 0, lifts: 30.24).Contains("\"fight\""), "\"fight\" goes by the clock all the same");
            T.Check(Told(1.10, 0.117, 0, -0.3, 0, lifts: 30.24).Contains("the bell"), "and so does the bell");
        }

        // The host's wizard gets its health back at 40 s, and the guest hears of it so much later.
        private static bool HealthMissed(double heard, double longPicture, double ended)
        {
            var s = new Session(0);
            foreach (var (list, late) in new[] { (s.Host, 0), (s.Guest, heard) })
            {
                list.RemoveAll(e => e.Kind == "hp" && e.Key == "w0");
                list.Add(New(30, "hp", "w0", "500"));
                list.Add(New(38, "hp", "w0", "0"));
                list.Add(New(40 + late, "hp", "w0", "480"));
            }
            if (longPicture > 0) s.Host.Add(New(ended, "feel", "-", "hitchMs", Session.N(longPicture * 1000)));
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            return c.Mismatches.Any(m => m.Kind == "hp" && m.Text.Contains("host hp 480"));
        }

        [Test]
        private static void HealthThatTheHostCouldNotTellOfInItsLongPicture()
        {
            T.Check(!HealthMissed(1.08, 0.906, 40.902), "round-bell 2027-01-01_01-43-27: told as that picture was over");
            T.Check(HealthMissed(1.08, 0, 0), "without that picture it is late");
            T.Check(HealthMissed(1.08, 0.906, 39.9), "a long picture that was over before says nothing");
            T.Check(HealthMissed(1.08, 0.906, 41.9), "nor one that began afterwards");
            T.Check(HealthMissed(2.1, 0.906, 40.902), "and later than that picture and the usual second is late all the same");
        }

        [Test]
        private static void WhoComesInTheMiddleIsNotJudged() => Clean(Told(0, -0.6, -0.6, -0.6, 0, joinedLate: true), "it saw no \"ready\"");
    }
}
