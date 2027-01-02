using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Two effects of one name close to each other, the second of which came so late in slow motion that only the first was near the host's second (LooksOfTheSame.cs).
    internal static class IsOfTheOneBeforeTests
    {
        private static readonly Dictionary<string, Rule> Default = Rules.Load();

        private static Ev New(double t, string kind, string key, params string[] f) =>
            new Ev { T = Session.T0 + (long)(t * 1000), Kind = kind, Key = key, F = f };

        private static Ev Burst(double t, string key, string x, string y, string turn) => New(t, "cos", key, "SpinningAirBurst", x, y, "2.00", turn, "4-4-4-2", "Effect");

        // As fault-wan-200 at 120 had it, 2027-01-02_12-22-05, 95.0 to 96.6 s, taken to 53 s, behind the slow motion that every Session has.
        private static List<string> Found(bool hostsFirst = true, string secondHere = "172", double secondAt = 54.595, bool slow = true, string y = "42.27", bool secondIsHere = true)
        {
            var s = new Session();
            if (hostsFirst) s.Host.Add(Burst(53.071, "1012", "-6.31", y, "148"));
            s.Host.Add(Burst(53.838, "1023", "-9.51", "45.43", "172"));
            s.Guest.Add(Burst(53.241, "1093", "-6.31", y, "148"));
            if (secondIsHere) s.Guest.Add(Burst(secondAt, "1105", "-9.51", "45.43", secondHere));
            if (slow)
            {
                s.Host.Add(New(53.845, "slow", "-", "1"));
                s.Host.Add(New(54.700, "slow", "-", "0"));
                s.Guest.Add(New(53.965, "slow", "-", "1"));
                s.Guest.Add(New(54.815, "slow", "-", "0"));
            }
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null).Mismatches.Where(m => m.Kind == "cos").Select(m => m.Text).ToList();
        }

        private static bool Turn(List<string> found) => found.Any(t => t.Contains("had the turn"));

        [Test]
        private static void TheGuestsFirstIsNotTakenForTheHostsSecond()
        {
            var found = Found();
            T.Check(found.Count == 0, "as recorded: " + string.Join(" | ", found));
        }

        [Test]
        private static void ItsOwnOneIsJudgedThoughItCameLate()
        {
            var found = Found(secondHere: "90");
            T.Check(found.Any(t => t.Contains("had the turn 172 on the host and 90 on the guest")), "its own one is turned another way: " + string.Join(" | ", found));
        }

        // Loudness and pitch: the guest's second sound came 0.7 s late, so its first was the only one near the host's second.
        [Test]
        private static void ASoundIsNotJudgedByTheOneBeforeIt()
        {
            static bool Told(bool hostsFirst)
            {
                var s = new Session();
                Ev Sound(double t, string key, string loud) => New(t, "snd", key, "ImpactAir", "-6.31", "42.27", "1", "0", "0", loud, "1.00");
                if (hostsFirst) s.Host.Add(Sound(53.071, "1439", "0.20"));
                s.Host.Add(Sound(53.838, "1451", "0.90"));
                s.Guest.Add(Sound(53.241, "1445", "0.20"));
                s.Guest.Add(Sound(54.595, "1459", "0.90"));
                return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Default, null).Mismatches.Any(m => m.Text.Contains("had the loudness"));
            }
            T.Check(!Told(true), "the guest's only one near is that of the host's first");
            T.Check(Told(false), "the host had no first one");
        }

        [Test]
        private static void WhatIsNoPairOfAnotherOneStaysTold()
        {
            T.Check(Turn(Found(hostsFirst: false)), "the host has no first one");
            T.Check(Turn(Found(secondHere: "148", secondAt: 53.95, slow: false, hostsFirst: true, y: "52.00")), "the second came in time with the turn of the first");
        }
    }
}
