// last-shots-2 at 120 pictures, 2027-01-01_01-57-58, 23.7 to 24.9 s: a wind spirit whose copy a step made shoot late, and near ones that must still be told.
using System;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LateShotsTests
    {
        private static Ev New(double s, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(s * 1000), Kind = kind, Key = key, F = f };

        private static Session Spirit(double hostWalks, double copyWalks, string order = "late", bool shot = true, string nextHere = "Attack", string noise = "WindAmbience", double y = 4.02, bool heard = false)
        {
            var s = new Session();
            foreach (var side in new[] { s.Host, s.Guest })
            {
                bool host = side == s.Host;
                double shoots = host ? 50.317 : 50.581, walks = shoots + 0.011, goes = walks + (host ? hostWalks : copyWalks);
                side.Add(New(49.21, "esp", "900", "WindZoneEnemy", "0.00", "4.00"));
                side.Add(New(host ? 49.215 : 49.25, "est", "900", "Idle"));
                side.Add(New(host ? 49.714 : 49.775, "est", "900", "Attack"));
                if (host || shot) side.Add(New(shoots - 0.001, "prj", host ? "57" : "58", "e900", "Arrow", "0.17", "5.47", "4-4-4-2", "Actor"));
                side.Add(New(shoots, "est", "900", "Idle"));
                side.Add(New(walks, "est", "900", "Reposition"));
                if (host || heard) side.Add(New(walks + 0.007, "snd", host ? "77" : "78", host ? noise : "WindAmbience", "0.00", y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "1", "0"));
                side.Add(New(goes, "est", "900", host ? "Attack" : nextHere));
                side.Add(New(51.31, "est", "900", "Dead"));
                for (double t = 49.3; t < 51.3; t += 0.1) side.Add(New(t, "ene", "900", "0.00", "4.00", "50", side.Last(e => e.Kind == "est" && e.Key == "900" && e.T <= Session.T0 + t * 1000).F[0]));
                side.ByTime();
            }
            if (order != "") s.Guest.Add(New(49.708, "apart", "step", "1", "1", order));
            s.Guest.ByTime();
            return s;
        }

        private static string Found(Session s) => string.Join(" | ", new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load())
            .Mismatches.Where(m => m.Kind is "est" or "snd" or "cos").Select(m => m.Text));

        [Test]
        private static void WhatTheHostsDidUntilTheCopyHadCaughtUpIsLetOff()
        {
            foreach (var (what, s, clean) in new[]
            {
                ("as recorded", Spirit(0.072, 0.009), true),
                ("with a standstill", Spirit(0.072, 0.009, "late-still"), true),
                ("a walk of 155 ms", Spirit(0.155, 0.042), true),
                ("no step held it back", Spirit(0.072, 0.009, ""), false),
                ("another step", Spirit(0.072, 0.009, "hold"), false),
                ("the copy never shot", Spirit(0.072, 0.009, shot: false), false),
                ("the host's still walked as the copy began to: its sound is judged", Spirit(0.5, 0.236), false),
                ("the same, and it is heard", Spirit(0.5, 0.236, heard: true), true),
                ("not at its body", Spirit(0.072, 0.009, y: 9), false),
                ("the copy did something that the host's never did", Spirit(0.072, 0.2, nextHere: "Chase"), false),
            })
            {
                string found = Found(s);
                T.Check(found == "" == clean, $"{what}: clean should be {clean}: {found}");
            }
        }
    }
}
