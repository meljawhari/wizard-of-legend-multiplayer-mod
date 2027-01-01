using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class HostStoodRunTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // Of this kind nothing may be left, and the rule must have been counted, if clean; and the other way round.
        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        // versus-match-air 2027-01-01_11-24-57, 103.9 s: the host's wizard ran for 14 ms after a picture of 119 ms and cast, the copy ran for 154 ms. Offs in units, at the cast and 0.1 s and more later.
        [Test]
        private static void AFriendsCopyThatRanOnUntilItsCastWasTold()
        {
            foreach (var (what, frame, ran, off, later, hosts, copys, clean) in new[]
            {
                ("as recorded", 119, 0.154, 1.6, 0.5, "AirSpinBasic", "AirSpinBasic", true),
                ("no long picture", 20, 0.154, 1.6, 0.5, "AirSpinBasic", "AirSpinBasic", false),
                ("it ran no longer than the host's", 119, 0.014, 1.6, 0.5, "AirSpinBasic", "AirSpinBasic", false),
                ("it ran for longer than that picture explains", 119, 0.4, 1.6, 0.5, "AirSpinBasic", "AirSpinBasic", false),
                ("further than one runs in that time", 119, 0.154, 2.2, 0.5, "AirSpinBasic", "AirSpinBasic", false),
                ("it stays there", 119, 0.154, 1.6, 1.6, "AirSpinBasic", "AirSpinBasic", false),
                ("another cast", 119, 0.154, 1.6, 0.5, "AirSpinBasic", "ShockTouchBasic", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool host = side == s.Host;
                    side.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "0");
                    double casts = host ? 50 : 50.038, runs = casts - (host ? 0.014 : ran);
                    string cast = host ? hosts : copys;
                    side.Add(New(47, "wst", "0", "Idle", "-"));
                    side.Add(New(runs, "wst", "0", "Run", "-"));
                    side.Add(New(casts, "wst", "0", cast, cast));
                    side.Add(New(50.5, "wst", "0", "Idle", "-"));
                    foreach (double t in Enumerable.Range(0, 70).Select(i => 47.04 + i * 0.1).Where(t => t < 49.8 || t > 50.1).Append(casts + 0.002).OrderBy(t => t))
                        side.Add(New(t, "wiz", "0", "100.00", Session.N(50 - (host || t < 49.9 ? 0 : t < 50.1 ? off : t < 50.9 ? later : 0)), "100", t >= casts && t < 50.5 ? cast : "Idle", "3", "IdleRight"));
                }
                s.Host.Add(New(49.987, "feel", "-", "hitchMs", frame + ".00"));
                Check(what, clean, s, "RanOnUntilItsCastWasTold", "wiz");
            }
        }

        // versus-match-chaos 2026-12-30_00-37-58, 110.7 s, and soak-versus-4p 2026-12-30_08-25-10, 1250.3 s.
        [Test]
        private static void AFriendsCopyThatRanOnWhileTheHostsGameStood()
        {
            foreach (var (what, frame, further, back, before, state, clean) in new[]
            {
                ("as recorded", 254, 2.7, 0.2, 0.0, "Run", true),
                ("no long frame", 20, 2.7, 0.2, 0.0, "Run", false),
                ("further than one runs in it", 150, 12.0, 0.2, 0.0, "Run", false),
                ("it stays there", 254, 2.7, 3.0, 0.0, "Run", false),
                ("it was beside the host's before", 254, 2.7, 0.2, 2.0, "Run", false),
                ("it did not run", 254, 2.7, 0.2, 0.0, "Idle", false),
            })
            {
                var s = new Session();
                s.Host.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "0");
                s.Guest.RemoveAll(e => e.Kind is "wiz" or "wst" && e.Key == "0");
                double begins = 50 - frame / 1000.0;
                Side(s.Host, _ => 0);
                Side(s.Guest, t => t < begins ? before : t <= 50 ? Math.Max(before, further * (t - begins) / (50 - begins)) : Math.Max(0, further * (1 - (t - 50) / back)));
                s.Host.Add(New(50, "feel", "-", "hitchMs", frame + ".00"));
                // On the way back from too far it comes through places that are near enough, so what counts is that something stays.
                if (further > 10) T.Check(new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Any(m => m.Kind == "wiz"), what);
                else Check(what, clean, s, "RanOnWhileTheHostsStood", "wiz");

                void Side(List<Ev> side, Func<double, double> off)
                {
                    side.Add(New(47, "wst", "0", state, "-"));
                    for (double t = 47.05; t < 54; t += 0.05) side.Add(New(t, "wiz", "0", Session.N(100 + off(t)), "50.00", "100", state, "1", state + "Right"));
                }
            }
        }
    }
}
