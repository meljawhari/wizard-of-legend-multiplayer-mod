// CountBeganInTheSilence.cs: the words of a round on a guest whose line was silent as the host began to count.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class CountBeganInTheSilenceTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // The times of fault-dropout-2s-on-mid-load-versus+fps120 2027-01-02_08-22-55, set on by 18 s: the host's "ready" at 29.05 s, the number at 30.125, "fight" at 32.126, the bell at 32.373.
        // Seconds of the guest after the host's; its line was silent for so many ms until "back".
        private static string Told(double number, double fight = 0.003, double bell = 0.001, double back = 30.646, double silentMs = 2015, string row = "lineSocketMs", bool onTheHost = false)
        {
            var s = new Session(0);
            foreach (var (list, guest) in new[] { (s.Host, false), (s.Guest, true) })
            {
                double Late(double by) => guest ? by : 0;
                list.Add(New(29.05 + Late(0.039), "cos", "901", "RoundTitle.ready", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(30.125 + Late(number), "cos", "902", "RoundTitle.1", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(32.126 + Late(fight), "cos", "903", "FightTitle", "640.00", "360.00", "-", "-", "-", "-"));
                list.Add(New(32.373 + Late(bell), "snd", "904", "MetalBell", "0.00", "0.00", "0", "0", "0", "-1.00"));
                list.RemoveAll(e => e.Kind == "wst" && e.T >= Session.T0 + 29000 && e.T <= Session.T0 + 37500);
                if (silentMs > 0 && guest != onTheHost) list.Add(New(back, "feel", "-", row, Session.N(silentMs)));
                list.ByTime();
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            return string.Join(" | ", c.Mismatches.Where(m => m.Text.StartsWith("a round begins", StringComparison.Ordinal)).Select(m => m.Text));
        }

        private static void Clean(string told, string what) => T.Check(told == "", $"{what}: {told}");

        [Test]
        private static void AGuestThatCouldNotHearOfTheCountShowsTheNumberOnceItsLineIsBack()
        {
            Clean(Told(0.701), "as recorded on client2");
            Clean(Told(0.821, back: 30.641), "as recorded on client3");
            Clean(Told(2.1, fight: 0.15, bell: 0.001, back: 32.0, silentMs: 3400), "back just before \"fight\", which waits for the same word");
        }

        [Test]
        private static void WhatTheSilenceDoesNotExplainIsStillTold()
        {
            const string Number = "the number of the round";
            T.Check(Told(0.701, silentMs: 0).Contains(Number + " came 0.70 s later"), "no silence");
            T.Check(Told(0.701, onTheHost: true).Contains(Number), "the host's socket says nothing of this guest's line");
            T.Check(Told(0.701, row: "linePollMs").Contains(Number), "nor does any other row");
            T.Check(Told(0.701, back: 29.0).Contains(Number), "the line was back before the host began to count");
            T.Check(Told(0.701, back: 31.3).Contains(Number), "the line was cut only after the host had begun to count: the word was there");
            T.Check(Told(0.701, silentMs: 900, back: 29.9).Contains(Number), "too short for a break");
            T.Check(Told(1.4).Contains(Number), "later than the word can have been");
            T.Check(Told(-0.5).Contains(Number + " came 0.50 s earlier"), "too early is no matter of the line");
            string late = Told(0.701, fight: 0.3, bell: 0.3);
            T.Check(late.Contains("\"fight\" came 0.30 s later") && late.Contains("the bell came 0.30 s later") && !late.Contains(Number), $"the line was back long before \"fight\" and the bell: {late}");
        }
    }
}
