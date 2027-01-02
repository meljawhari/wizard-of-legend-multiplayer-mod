using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // Orbs at 120 pictures a second (AnewAtOnce.cs), as recorded, and what must still be told.
    internal static class AnewAtOnceTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Ev Picture(double begins, string clip, int ms) => New(begins + ms / 1000.0, "pic", "e900", clip, "0.00", (ms / 2000.0).ToString("0.00"), ms.ToString(), ms.ToString(), "0.00", "2000");

        private static void Orb(List<Ev> side, double made, params (double At, string State)[] states)
        {
            if (made > 0) side.Add(New(made, "esp", "900", "OrbChargeFamiliar", "1.00", "2.00"));
            foreach (var (at, state) in states) side.Add(New(at, "est", "900", state));
            for (double t = states[0].At + 0.05; t < 56; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", states.Last(x => x.At <= t).State));
        }

        private static void Check(string what, bool clean, Session s, string rule, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == kind && (m.Text.Contains("900") || kind == "snd")).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted, not only {string.Join(", ", c.Excused.Select(e => e.Rule).Distinct())}"); // else it may have been counted for the one at the waking, and the other is told
        }

        [Test]
        private static void AnOrbsFirstPictureComesAsLongAfterItWasMade()
        {
            foreach (var (what, guestMade, guestBegins, another, clean) in new[]
            {
                ("as recorded", 50.006, 51.001, false, true), ("the guest's came too early", 50.006, 50.9, false, false),
                ("it is not known when the guest's was made", 0.0, 51.001, false, false), ("the host's was in another state before", 50.006, 51.001, true, false),
            })
            {
                var s = new Session();
                Orb(s.Host, 50, (50, another ? "Attack" : "Idle"), (51.001, "Roam"), (51.009, "Idle"));
                Orb(s.Guest, guestMade, (50.006, "Idle"));
                s.Host.Add(Picture(50.994, "Idle", 1200));
                s.Guest.Add(Picture(guestBegins, "Idle", 1200));
                Check(what, clean, s, "AsLongAfterItWasMade", "pic");
            }
        }

        // last-moments 2027-01-02_06-30-29, 53.5 s: made late in a long frame, and brought up by the host's word.
        [Test]
        private static void AnOrbThatWasMadeLateGotUpAsSoon()
        {
            foreach (var (what, hostWoke, guestWoke, began, before, clean) in new[]
            {
                ("as recorded", 51.002, 51.049, 51.049, "Idle", true), ("it got up too late", 51.002, 51.075, 51.075, "Idle", false),
                ("the guest's had been up before its picture", 51.002, 50.95, 51.049, "Idle", false), ("the host's had been up before its picture", 50.9, 51.049, 51.049, "Idle", false),
                ("the guest's never got up", 51.002, 0.0, 51.049, "Idle", false), ("the guest's was in another state before", 51.002, 51.049, 51.049, "Attack", false),
                ("the picture came a while after it got up", 51.002, 51.02, 51.049, "Idle", false),
            })
            {
                var s = new Session();
                Orb(s.Host, 50, (50, "Idle"), (51.007, "Roam"), (51.015, "Idle"));
                Orb(s.Guest, 50.124, before == "Idle" ? new[] { (50.124, "Idle") } : new[] { (50.124, before), (50.5, "Idle") });
                s.Host.Add(New(hostWoke, "wake", "900"));
                if (guestWoke > 0) s.Guest.Add(New(guestWoke, "wake", "900"));
                s.Host.Add(Picture(51.007, "Idle", 1200));
                s.Guest.Add(Picture(began, "Idle", 1200));
                Check(what, clean, s, "GotUpAsSoon", "pic");
            }
        }

        // boss-sync 2027-01-01_09-36-05, 6.7 s: the host's orb had flown before, the guest's was new.
        [Test]
        private static void AnOrbThatIsNewHereAndUsedThere()
        {
            const string New3 = "4-4-4-3", Used = "4-4-4-4";
            foreach (var (what, hostsBefore, guestsBefore, before, there, here, clean) in new[]
            {
                ("as recorded", 2, 1, New3, Used, New3, true), ("the other way round", 1, 2, New3, New3, Used, true), ("as many before on both", 2, 2, New3, Used, New3, true),
                ("another colour", 2, 1, New3, "4-2-4-4", New3, false), ("paler than a new one", 2, 1, New3, Used, "4-4-4-1", false),
                ("the guest's were used ones already", 2, 2, Used, Used, New3, false), ("more than the boss has", 2, 35, New3, Used, New3, false),
            })
            {
                var s = new Session();
                int made = 77000;
                void Orb(List<Ev> side, double at, string colour)
                {
                    string number = (++made).ToString();
                    side.Add(New(at, "prj", number, "-", "WaterBarrage", "3.00", "3.00", colour, "Effect"));
                    side.Add(New(at + 1, "went", "p" + number, "5.00", "5.00"));
                }
                for (int i = 0; i < hostsBefore; i++) Orb(s.Host, 40 + 0.1 * i, New3);
                for (int i = 0; i < guestsBefore; i++) Orb(s.Guest, 40 + 0.1 * i, before);
                Orb(s.Host, 50, there);
                Orb(s.Guest, 50.02, here);
                foreach (var list in new[] { s.Host, s.Guest })
                {
                    var sorted = list.OrderBy(e => e.T).ToList();
                    list.Clear();
                    list.AddRange(sorted);
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Text.Contains("WaterBarrage had the colour")).Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                if (clean) T.Check(c.Excused.Any(e => e.Rule == "NewHereAndUsedThere"), $"{what}: counted");
            }
        }

        // A rehearsal of ground-aims 2027-01-01_09-06-05, 366.0 s: the ice was over in the same long frame as the next blow.
        [Test]
        private static void IceThatWasOverInTheLongFrameOfTheNextBlow()
        {
            foreach (var (what, hitch, blow, again, clean) in new[]
            {
                ("as recorded", 84.33, 50.446, 50.497, true), ("no long frame", 0.0, 50.446, 50.497, false), ("the host's blow came long before", 84.33, 50.3, 50.497, false),
                ("it was not frozen again", 84.33, 50.446, 51.2, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 48000 && e.T < Session.T0 + 53000);
                foreach (var (side, times) in new[] { (s.Host, new[] { (49.997, "Frozen"), (blow, "Frozen"), (51.5, "Idle") }), (s.Guest, new[] { (49.981, "Frozen"), (50.482, "Idle"), (again, "Frozen"), (51.5, "Idle") }) })
                    foreach (var (at, state) in times) side.Add(New(at, "wst", "1", state, "-"));
                // Both have the sound somewhere, or it is not compared.
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(54, "snd", "77701", "IceBreak", "3.00", "3.00", "1", "0"));
                s.Guest.Add(New(50.482, "snd", "77702", "IceBreak", "-1.48", "36.36", "1", "0"));
                if (hitch > 0) s.Guest.Add(New(50.483, "feel", "-", "hitchMs", "84.33"));
                Check(what, clean, s, "IceThatWasOverInTheFrameOfTheNextBlow", "snd");
            }
        }

        // attack-meets-4 2027-01-01_10-03-34, 182.8 to 185.1 s: how often each stood anew, and when, is nothing.
        [Test]
        private static void AnOrbThatStoodAnewAsOftenAsItLiked()
        {
            var host = new[] { 52.840, 52.873, 52.956, 53.006, 53.039, 55.051 };
            foreach (var (what, state, guest, next, clean) in new[]
            {
                ("as recorded", "Idle", new[] { 53.075, 53.109, 53.110, 53.191, 53.273, 55.078 }, "Attack", true), ("the copy only once", "Idle", new[] { 53.075 }, "Attack", true),
                ("the copy alone once more", "Idle", new[] { 53.075, 54.2, 54.9, 55.078 }, "Attack", true), ("the copy never stood", "Idle", new double[0], "Attack", false),
                ("the copy went on to something else", "Idle", new[] { 53.075 }, "Roam", false), ("it attacked as often", "Attack", new[] { 53.075 }, "Roam", false),
            })
            {
                var s = new Session();
                void Put(List<Ev> side, double[] stands, string then)
                {
                    side.Add(New(50, "esp", "900", "LaserOrb", "1.00", "2.00"));
                    var all = stands.Select(t => (At: t, State: state)).Prepend((51.0, "Chase")).Append((55.9, then)).ToList();
                    foreach (var (at, name) in all) side.Add(New(at, "est", "900", name));
                    for (double t = 51.05; t < 57; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", all.Last(x => x.Item1 <= t).Item2));
                }
                Put(s.Host, host, "Attack");
                Put(s.Guest, guest, next);
                Check(what, clean, s, "StandsAnew", "est");
            }
        }

        // An orb that stands on one screen while it does something else on the other, or is gone there, is told whichever screen it is.
        [Test]
        private static void AnOrbThatStandsOnOneScreenOnlyIsTold()
        {
            foreach (string other in new[] { "Attack", "Roam", "Dead" })
                foreach (bool onGuest in new[] { false, true })
                {
                    var s = new Session();
                    foreach (var (side, stands) in new[] { (s.Host, !onGuest), (s.Guest, onGuest) })
                    {
                        var all = stands ? new[] { (48.5, "Attack"), (50.0, "Idle"), (50.05, "Idle"), (51.5, "Idle"), (53.0, "Idle") }
                                         : new[] { (48.5, "Attack"), (50.0, "Idle"), (50.05, "Idle"), (51.5, other) };
                        side.Add(New(48, "esp", "900", "LaserOrb", "1.00", "2.00"));
                        foreach (var (at, state) in all) side.Add(New(at, "est", "900", state));
                        bool dies = !stands && other == "Dead";
                        for (double t = 48.55; t < (dies ? 51.5 : 56); t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", all.Last(x => x.Item1 <= t).Item2));
                        if (dies) side.Add(New(51.5, "edie", "900"));
                    }
                    var c = new Comparer(Recording.Parse(Sorted(s.Host, s.HostText), "host"), Recording.Parse(Sorted(s.Guest, s.GuestText), "guest"), Rules.Load());
                    T.Check(c.Mismatches.Any(m => m.Kind is "est" or "edie" or "ene" && m.Text.Contains("900")), $"{other} on the {(onGuest ? "host" : "guest")} only: told, not only {string.Join(" | ", c.Mismatches.Select(m => m.Text))}");
                }

            static string Sorted(List<Ev> side, Func<string> text)
            {
                var all = side.OrderBy(e => e.T).ToList();
                side.Clear();
                side.AddRange(all);
                return text();
            }
        }

        // The same run, 183.3 s: enough of the picture had passed on the guest to be seen beginning again.
        [Test]
        private static void ThePictureOfAnOrbThatStoodAnew()
        {
            foreach (var (what, prefab, guestAnew, hostAnew, clean) in new[]
            {
                ("as recorded", "LaserOrb", true, true, true), ("the copy's state never began again", "LaserOrb", false, true, false), ("the host's never stood anew", "LaserOrb", true, false, false),
                ("another enemy", "Knight", true, true, false),
            })
            {
                var s = new Session();
                foreach (var (side, stands) in new[] { (s.Host, hostAnew ? new[] { 50.956, 51.006, 51.039 } : new[] { 50.956 }), (s.Guest, guestAnew ? new[] { 51.0, 51.1, 51.42 } : new[] { 51.0 }) })
                {
                    side.Add(New(48, "esp", "900", prefab, "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Attack"));
                    foreach (double at in stands) side.Add(New(at, "est", "900", "Idle"));
                    for (double t = 48.55; t < 55; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < stands[0] ? "Attack" : "Idle"));
                }
                s.Host.Add(Picture(50.974, "Idle", 2079));
                s.Guest.Add(Picture(51.008, "Idle", 412));
                s.Guest.Add(Picture(51.43, "Idle", 1600));
                Check(what, clean, s, "BeganAgainAsItStoodAnew", "pic");
            }
        }

        // As it woke, and then twice at once; the copy stood anew once in all.
        [Test]
        private static void AnOrbThatStoodAnewAsItWokeAndThenTwiceAtOnce()
        {
            foreach (var (what, second, wakes, guest, clean) in new[]
            {
                ("as recorded", 52.740, 51.590, new[] { 52.796 }, true), ("a message lay between the two", 52.850, 51.590, new[] { 52.796 }, true), ("it had been awake for long", 52.740, 51.2, new[] { 52.796 }, true),
                ("the guest's never did", 52.740, 51.590, new double[0], true),
            })
            {
                var s = new Session();
                Orb(s.Host, 50.6, (50.6, "Idle"), (51.606, "Idle"), (52.723, "Idle"), (second, "Idle"), (54.027, "Attack"));
                Orb(s.Guest, 50.695, new[] { (50.695, "Idle") }.Concat(guest.Select(t => (t, "Idle"))).Append((54.086, "Attack")).ToArray());
                s.Host.Add(New(wakes, "wake", "900"));
                s.Guest.Add(New(51.65, "wake", "900"));
                Check(what, clean, s, "StandsAnew", "est");
            }
        }
    }
}
