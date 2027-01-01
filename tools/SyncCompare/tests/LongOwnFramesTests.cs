using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SyncCompare.Tests
{
    // LongOwnFrames.cs: each case as recorded, and beside it those that stay faults.
    internal static class LongOwnFramesTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static List<string> Found(Session s, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load())
                .Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
        }

        private static void Check(string what, bool clean, List<string> found) => T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");

        // spells-water 2026-12-29_12-09-08, 136.9 s
        [Test]
        private static void AnOwnDashThatALongFrameCutShortEndsEarlier()
        {
            foreach (var (what, frame, frameEnds, arcana, endX, clean) in new[]
            {
                ("as recorded", 400, 50.421, "WaterDash", 5.57, true), ("no long frame", 0, 0.0, "WaterDash", 5.57, false), ("the frame was before it", 400, 49.9, "WaterDash", 5.57, false),
                ("no dash", 400, 50.421, "WaterArc", 5.57, false), ("the other way", 400, 50.421, "WaterDash", 0.5, false),
            })
            {
                Session Made()
                {
                    var s = new Session();
                    foreach (var side in new[] { s.Host, s.Guest })
                        side.RemoveAll(e => (e.Kind is "wiz" or "wst" or "move" && e.Key == "1" || e.Kind == "pic" && e.Key == "w1") && e.T > Session.T0 + 48500 && e.T < Session.T0 + 52000);
                    void Goes(List<Ev> side, params (double T, double X)[] way)
                    {
                        foreach (var (t, x) in way) side.Add(New(t, "wiz", "1", x.ToString("0.00", CultureInfo.InvariantCulture), "0.00", "100", "Run", "1"));
                    }
                    var before = Enumerable.Range(0, 14).Select(i => (48.6 + i * 0.1, 4.4)).ToArray();
                    var after = Enumerable.Range(0, 11).Select(i => (50.8 + i * 0.1, 11.5)).ToArray();
                    Goes(s.Host, before.Concat(new[] { (50.0, 4.4), (50.1, 8.3), (50.15, 9.46), (50.3, 10.6), (50.5, 11.2), (50.7, 11.5) }).Concat(after).ToArray());
                    Goes(s.Guest, before.Concat(new[] { (50.0, 4.4), (50.42, endX), (50.47, 8.8), (50.6, 10.6), (50.7, 11.5) }).Concat(after).ToArray());
                    foreach (var (side, ends, x) in new[] { (s.Host, 50.15, 9.46), (s.Guest, 50.42, endX) })
                    {
                        side.Add(New(50, "wst", "1", arcana, arcana));
                        side.Add(New(ends, "wst", "1", "PlayerSlide", "-"));
                        side.Add(New(50, "atk", "900", "w1", arcana, "4.40", "0.90"));
                        side.Add(New(ends, "atk", "901", "w1", arcana, x.ToString("0.00", CultureInfo.InvariantCulture), "0.90"));
                    }
                    if (frame > 0) s.Guest.Add(New(frameEnds, "feel", "-", "hitchMs", frame.ToString()));
                    return s;
                }
                Check(what + ", its strike", clean, Found(Made(), "atk").FindAll(m => m.Contains(arcana)));
                Check(what + ", its place", clean, Found(Made(), "wiz").FindAll(m => m.Contains(endX.ToString("(0.00", CultureInfo.InvariantCulture))));
            }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 779.3 s (683 ms, the own wizard) and 1235.9 s (403 ms, a friend's): a blow threw the host's five units away while the guest's game stood
        // still, and it showed where the host's had been before that.
        [Test]
        private static void AWizardIsBehindByTheFrameThatItsGameStoodStillIn()
        {
            foreach (string slot in new[] { "1", "0" })
                foreach (var (what, frame, frameEnds, guestAt, guestX, clean) in new[]
                {
                    ("as recorded, just after the frame", 683, 50.7, 50.71, "0.00", true), ("drawn in the frame", 683, 50.7, 50.69, "0.00", true), ("0.2 s after it", 683, 50.7, 50.9, "0.00", true),
                    ("no long frame", 0, 0.0, 50.71, "0.00", false), ("a short one", 200, 50.7, 50.71, "0.00", false), ("the frame was long over", 683, 50.7, 51.1, "0.00", false),
                    ("before the frame", 683, 51.8, 50.95, "0.00", false), ("it went on in the frame", 683, 50.7, 50.71, "1.20", false), ("where the host's never was", 683, 50.7, 50.71, "-3.00", false),
                })
                {
                    var s = new Session();
                    foreach (var side in new[] { s.Host, s.Guest })
                        side.RemoveAll(e => (e.Kind is "wiz" or "wst" or "move" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T > Session.T0 + 48500 && e.T < Session.T0 + 52500);
                    void Is(List<Ev> side, double t, string x) => side.Add(New(t, "wiz", slot, x, "0.00", "100", "Idle", "1"));
                    for (double t = 48.6; t < 52.4; t += 0.05) Is(s.Host, t, t < 50.08 ? "0.00" : "5.00");
                    for (double t = 48.6; t < 50.0; t += 0.05) Is(s.Guest, t, "0.00");
                    if (guestAt > 50.72) Is(s.Guest, 50.71, guestX); // the first picture after the frame
                    Is(s.Guest, guestAt, guestX);
                    for (double t = guestAt + 0.01; t < 52.4; t += 0.05) Is(s.Guest, t, "5.00");
                    if (frame > 0) s.Guest.Add(New(frameEnds, "feel", "-", "hitchMs", frame.ToString()));
                    Check($"slot {slot}, {what}", clean, Found(s, "wiz").FindAll(m => m.Contains($"({guestX},")));
                }
        }

        // no-aim 2026-12-30_14-22-01, 18.9 s: 0.3 s after a frame of 361 ms, of which another one of 134 ms showed nothing. The copy cast 354 ms after the host's, so it was not later
        // than the frame was long.
        [Test]
        private static void ASecondLongFrameDoesNotUseUpWhatTheFirstAllows()
        {
            foreach (var (what, second, secondEnds, guestAt, leapt, clean) in new[]
            {
                ("as recorded", 134, 50.89, 50.94, 50.58, true), ("no second one", 0, 0.0, 50.94, 50.58, false), ("a short second one", 60, 50.89, 50.94, 50.58, false),
                ("before the first", 134, 50.2, 50.94, 50.58, false), ("after the picture", 134, 51.2, 50.94, 50.58, false),
                ("too late for both", 134, 50.89, 51.10, 50.58, false), ("later than the frame was long", 134, 50.89, 50.94, 50.20, false),
                ("no more than once again: four in a row", 140, 51.18, 51.22, 50.80, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                    side.RemoveAll(e => (e.Kind is "wiz" or "wst" or "move" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0") && e.T > Session.T0 + 48500 && e.T < Session.T0 + 52500);
                void Is(List<Ev> side, double t, string x) => side.Add(New(t, "wiz", "0", x, "0.00", "100", "Idle", "1"));
                for (double t = 48.6; t < 52.4; t += 0.05) Is(s.Host, t, t < leapt ? "0.00" : "5.00");
                for (double t = 48.6; t < 50.24; t += 0.05) Is(s.Guest, t, "0.00");
                Is(s.Guest, 50.61, "0.00"); // the first picture after the frame
                Is(s.Guest, guestAt, "0.00");
                for (double t = guestAt + 0.01; t < 52.4; t += 0.05) Is(s.Guest, t, "5.00");
                s.Guest.Add(New(50.6, "feel", "-", "hitchMs", "361"));
                for (int i = what.EndsWith("four in a row") ? 3 : 0; second > 0 && i >= 0; i--) s.Guest.Add(New(secondEnds - i * second / 1000.0, "feel", "-", "hitchMs", second.ToString()));
                Check(what, clean, Found(s, "wiz").FindAll(m => m.Contains("(0.00,")));
            }
        }

        // spells-air 2026-12-29_12-08-30, 180.3 s
        [Test]
        private static void HealthOfJustBeforeTheHostStoodStillNeedsNoNews()
        {
            foreach (var (what, frame, at, next, shown, clean) in new[]
            {
                ("as recorded", 990, 47.0, 48.05, "15", true), ("no long frame", 0, 47.0, 48.05, "15", false), ("told long before the frame", 990, 46.8, 48.05, "15", false),
                ("it stayed", 990, 47.0, 48.6, "15", false), ("the guest showed another one", 990, 47.0, 48.05, "14", false),
            })
            {
                var s = new Session();
                s.Host.Add(New(at, "hp", "e4", "20"));
                s.Host.Add(New(next, "hp", "e4", "15"));
                s.Guest.Add(New(next + 0.02, "hp", "e4", shown));
                if (frame > 0) s.Host.Add(New(48.05, "feel", "-", "hitchMs", frame.ToString()));
                Check(what, clean, Found(s, "hp").FindAll(m => m.Contains("host hp 20")));
            }
        }

        // spells-fire 2026-12-30_20-52-59, 201.6 s
        [Test]
        private static void ASwingMayBeHeardOnTheWayToWhereTheTestPutTheKnight()
        {
            foreach (var (what, put, after, x, clean) in new[]
            {
                ("as recorded", "4", 0.018, 6.88, true), ("the test put none", "", 0.018, 6.88, false), ("it put another one", "3", 0.018, 6.88, false), ("long after the swing", "4", 0.300, 6.88, false),
                ("not on its way", "4", 0.018, 12.5, false)
            })
            {
                const string Swing = "KnightAttack";
                string At(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "ene" && e.Key == "4" && e.T > Session.T0 + 46000 && e.T < Session.T0 + 50000);
                    foreach (var (t, place) in new[] { (47.0, 9.11), (47.9, 9.11), (48.0 + after + 0.001, 5.75), (49.9, 5.75) }) side.Add(New(t, "ene", "4", At(place), "38.00", "142", "Attack", "3"));
                    side.Add(New(40, "snd", "900", Swing, "3.00", "4.00", "1", "0"));
                }
                if (put != "") s.Host.Add(New(48.0 + after, "apart", "put", put, "1"));
                s.Host.Add(New(48, "snd", "901", Swing, "9.11", "38.00", "1", "0"));
                s.Guest.Add(New(48.024, "snd", "901", Swing, At(x), "38.00", "1", "0"));
                Check(what, clean, Found(s, "snd").FindAll(m => m.Contains(Swing)));
            }
        }

        // spells-fire 2026-12-30_23-02-56, 236.0 s: the fire that burned it was heard after it was put on the host and before that on the guest.
        [Test]
        private static void AnEnemyThatBurnsAsTheTestPutsItMayBeHeardAtTheOldPlace()
        {
            foreach (var (what, put, putAgo, x, clean) in new[]
            {
                ("as recorded", "4", 0.014, 8.60, true), ("the test put none", "", 0.014, 8.60, false), ("it put another one", "3", 0.014, 8.60, false), ("long before", "4", 0.300, 8.60, false),
                ("where it never was", "4", 0.014, 14.0, false)
            })
            {
                const string Burns = "FlameLight";
                string At(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "ene" && e.Key == "4" && e.T > Session.T0 + 46000 && e.T < Session.T0 + 50000);
                    foreach (var (t, place) in new[] { (47.0, 8.60), (47.6, 8.60), (48.0 - putAgo + 0.001, 4.00), (49.9, 4.00) }) side.Add(New(t, "ene", "4", At(place), "38.00", "142", "Attack", "3"));
                    side.Add(New(40, "snd", "900", Burns, "3.00", "4.00", "1", "0"));
                }
                if (put != "") s.Host.Add(New(48.0 - putAgo, "apart", "put", put, "1"));
                s.Host.Add(New(48, "snd", "901", Burns, "4.00", "38.00", "1", "0"));
                s.Guest.Add(New(47.975, "snd", "901", Burns, At(x), "38.00", "1", "0"));
                Check(what, clean, Found(s, "snd").FindAll(m => m.Contains(Burns)));
            }
        }

        // spells-water 2026-12-29_12-16-41, 145.8 s
        [Test]
        private static void ADragonMayCryAtAnEnemyThatGlidesToWhereTheTestPutIt()
        {
            foreach (var (what, sound, put, at, x, clean) in new[]
            {
                ("as recorded", "AquaWhoosh", "4", 48.05, "35.20", true), ("the test put none", "AquaWhoosh", "", 48.05, "35.20", false), ("it put another one", "AquaWhoosh", "3", 48.05, "35.20", false),
                ("later", "AquaWhoosh", "4", 48.5, "35.20", false), ("not on its way", "AquaWhoosh", "4", 48.05, "44.00", false), ("another sound", "WaterExplode", "4", 48.05, "35.20", false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(40, "snd", "900", sound, "3.00", "4.00", "1", "0"));
                    foreach (var e in side.Where(e => e.Kind == "ene" && e.Key == "4" && e.T > Session.T0 + 48000 && e.T < Session.T0 + 60000))
                        e.F[0] = (double.Parse(e.F[0], CultureInfo.InvariantCulture) - 5).ToString("0.00", CultureInfo.InvariantCulture);
                }
                if (put != "") s.Host.Add(New(48, "apart", "put", put, "1"));
                s.Guest.Add(New(at, "snd", "901", sound, x, "-1.28", "1", "0"));
                Check(what, clean, Found(s, "snd").FindAll(m => m.Contains(sound)));
            }
        }
    }
}
