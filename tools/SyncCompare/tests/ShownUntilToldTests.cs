using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What a cast showed that the word of a blow met as it began (ShownUntilTold.cs), and beside it those that stay faults.
    internal static class ShownUntilToldTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        // Of these kinds nothing may be left, and the rule must have been counted, if clean; and the other way round.
        private static void Check(string what, bool clean, Session s, string rule, params string[] kinds)
        {
            foreach (var list in new[] { s.Host, s.Guest }) list.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => kinds.Contains(m.Kind)).Select(m => m.Kind + " " + m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        [Test]
        private static void ThunderDropShowsItsFieldBeforeTheWordOfTheBlow()
        {
            foreach (var (what, blow, theirs, shown, hostCasts, cast, effect, x, y, clean) in new[]
            {
                ("as recorded", "Hurt", 50.004, 50.002, false, "UseThunderDrop", "LightningField", -3.09, 42.89, true),
                ("its mark", "Hurt", 50.004, 50.003, false, "UseThunderDrop", "BurnMarkXSmallEmitter", 1.0, 39.22, true),
                ("no blow", "Idle", 50.004, 50.002, false, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("the blow came later", "Hurt", 50.200, 50.002, false, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("shown long after it", "Hurt", 50.004, 50.120, false, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("the host cast it too", "Hurt", 50.004, 50.002, true, "UseThunderDrop", "LightningField", -3.09, 42.89, false),
                ("another cast", "Hurt", 50.004, 50.002, false, "ChaosDash", "ChaosPortal", 1.0, 39.22, false),
                ("further than it leaps", "Hurt", 50.004, 50.002, false, "UseThunderDrop", "LightningField", -12.0, 42.89, false),
                ("a mark elsewhere", "Hurt", 50.004, 50.003, false, "UseThunderDrop", "BurnMarkXSmallEmitter", 4.0, 39.22, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest }) side.RemoveAll(e => e.T >= Session.T0 + 48500 && e.T <= Session.T0 + 52500 && (e.Kind is "wst" or "wiz" && e.Key == "1" || e.Kind is "pic" or "move" && e.Key == "w1"));
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48.5, "wst", "1", "Idle", "-"));
                    for (double at = 48.55; at < 52.5; at += 0.1) side.Add(New(at, "wiz", "1", "1.00", "39.22", "100", "Idle", "1"));
                    side.Add(New(50.6, "wst", "1", "Idle", "-"));
                }
                if (hostCasts) s.Host.Add(New(49.98, "wst", "1", cast, cast));
                s.Host.Add(New(blow == "Hurt" ? 49.991 : 50.004, "wst", "1", blow, "-"));
                s.Guest.Add(New(50, "wst", "1", cast, cast));
                s.Guest.Add(New(theirs, "wst", "1", blow, "-"));
                s.Guest.Add(New(shown, "cos", "9000", effect, Session.N(x), Session.N(y), "2.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "OfACastThatTheBlowMetAsItBegan", "cos");
            }
        }

        [Test]
        private static void AFriendsThunderDropShowsItsFieldBeforeTheWordOfTheBlow()
        {
            foreach (var (what, state, number, ended, shown, struckAt, hostCasts, takenBack, cast, effect, x, clean) in new[]
            {
                ("as recorded", "Hurt", "324", 50.002, 50.0, 49.996, false, true, "UseThunderDrop", "LightningField", -3.09, true),
                ("no blow", "Idle", "324", 50.002, 50.0, 49.996, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("another blow than the host's", "Hurt", "325", 50.002, 50.0, 49.996, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("the host struck later", "Hurt", "324", 50.002, 50.0, 50.060, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("it went on for long before the blow", "Hurt", "324", 50.120, 50.0, 49.996, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("shown long after it", "Hurt", "324", 50.002, 50.120, 49.996, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("the host cast it too", "Hurt", "324", 50.002, 50.0, 49.996, true, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("its bolt stayed", "Hurt", "324", 50.002, 50.0, 49.996, false, false, "UseThunderDrop", "LightningField", -3.09, false),
                ("another cast", "Hurt", "324", 50.002, 50.0, 49.996, false, true, "UseChaosDrop", "LightningField", -3.09, false),
                ("another effect", "Hurt", "324", 50.002, 50.0, 49.996, false, true, "UseThunderDrop", "ChaosPortal", -3.09, false),
                ("further than it leaps", "Hurt", "324", 50.002, 50.0, 49.996, false, true, "UseThunderDrop", "LightningField", -12.0, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48.5, "wst", "2", "Idle", "-"));
                    for (double at = 48.55; at < 52.5; at += 0.1) side.Add(New(at, "wiz", "2", "1.00", "39.22", "100", "Idle", "1"));
                    side.Add(New(50.6, "wst", "2", "Idle", "-"));
                }
                if (hostCasts) s.Host.Add(New(49.98, "wst", "2", cast, cast));
                s.Host.Add(New(struckAt, "blow", "2", "324", "stuns"));
                s.Host.Add(New(struckAt, "wst", "2", state, "-"));
                s.Guest.Add(New(50, "wst", "2", cast, cast));
                s.Guest.Add(New(ended, "blow", "2", number, "stuns"));
                s.Guest.Add(New(ended, "wst", "2", state, "-"));
                if (takenBack) s.Guest.Add(New(ended + 0.01, "gone", "w2", "LightningStrike", cast, "0.01", "1"));
                s.Guest.Add(New(shown, "cos", "9000", effect, Session.N(x), "42.89", "2.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "FieldOfAFriendsCastThatTheBlowMet", "cos");
            }
        }

        [Test]
        private static void AnOwnThunderDropThatTheBlowMetOnItsWay()
        {
            foreach (var (what, state, number, ended, struckAt, hostCasts, takenBack, cast, effect, x, clean) in new[]
            {
                ("as recorded", "Hurt", "8", 50.030, 50.024, false, true, "UseThunderDrop", "LightningField", -3.09, true),
                ("no blow", "Idle", "8", 50.030, 50.024, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("another blow than the host's", "Hurt", "9", 50.030, 50.024, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("longer than the word takes", "Hurt", "8", 50.120, 50.024, false, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("the host cast it too", "Hurt", "8", 50.030, 50.024, true, true, "UseThunderDrop", "LightningField", -3.09, false),
                ("its bolt stayed", "Hurt", "8", 50.030, 50.024, false, false, "UseThunderDrop", "LightningField", -3.09, false),
                ("another cast", "Hurt", "8", 50.030, 50.024, false, true, "UseChaosDrop", "LightningField", -3.09, false),
                ("another effect", "Hurt", "8", 50.030, 50.024, false, true, "UseThunderDrop", "ChaosPortal", -3.09, false),
                ("further than it leaps", "Hurt", "8", 50.030, 50.024, false, true, "UseThunderDrop", "LightningField", -12.0, false),
            })
            {
                var s = new Session(0) { TripMs = 20 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.T >= Session.T0 + 48500 && e.T <= Session.T0 + 52500 && (e.Kind is "wst" or "wiz" && e.Key == "1" || e.Kind is "pic" or "move" && e.Key == "w1"));
                    side.Add(New(48.5, "wst", "1", "Idle", "-"));
                    for (double at = 48.55; at < 52.5; at += 0.1) side.Add(New(at, "wiz", "1", "1.00", "39.22", "100", "Idle", "1"));
                    side.Add(New(50.6, "wst", "1", "Idle", "-"));
                }
                if (hostCasts) s.Host.Add(New(50.01, "wst", "1", cast, cast));
                s.Host.Add(New(struckAt, "blow", "1", "8", "stuns"));
                s.Host.Add(New(struckAt, "wst", "1", state, "-"));
                s.Guest.Add(New(50, "wst", "1", cast, cast));
                s.Guest.Add(New(ended, "blow", "1", number, "stuns"));
                s.Guest.Add(New(ended, "wst", "1", state, "-"));
                if (takenBack) s.Guest.Add(New(ended + 0.014, "gone", "w1", "LightningStrike", cast, "0.02", "1"));
                s.Guest.Add(New(50.004, "cos", "9000", effect, Session.N(x), "42.89", "2.00", "90", "4-4-4-4", "Actor"));
                Check(what, clean, s, "FieldOfAnOwnCastThatTheBlowMet", "cos");
            }
        }

        // clear-view-versus-4p 2027-01-02_05-06-31, 47.9 s: the own wizard of such a cast had leapt 2.08 units as the blow was there, and was led back in 0.2 s.
        [Test]
        private static void TheLeapOfAThunderDropThatNeverWas()
        {
            foreach (var (what, cast, number, ended, hostCasts, takenBack, x, back, clean) in new[]
            {
                ("as recorded", "UseThunderDrop", "11", 50.078, false, true, 3.92, true, true), ("not led back", "UseThunderDrop", "11", 50.078, false, true, 3.92, false, false),
                ("another cast", "UseChaosDrop", "11", 50.078, false, true, 3.92, true, false), ("another blow", "UseThunderDrop", "12", 50.078, false, true, 3.92, true, false),
                ("the host cast it too", "UseThunderDrop", "11", 50.078, true, true, 3.92, true, false), ("its bolt stayed", "UseThunderDrop", "11", 50.078, false, false, 3.92, true, false),
                ("further than it leaps", "UseThunderDrop", "11", 50.078, false, true, 9.5, true, false),
            })
            {
                var s = new Session(0) { TripMs = 45 };
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.T >= Session.T0 + 48500 && e.T <= Session.T0 + 52500 && (e.Kind is "wst" or "wiz" && e.Key == "1" || e.Kind is "pic" or "move" && e.Key == "w1"));
                    side.Add(New(48.5, "wst", "1", "Idle", "-"));
                    for (double at = 48.55; at < 52.5; at += 0.1) side.Add(New(at, "wiz", "1", "1.86", "4.25", "100", "Idle", "1"));
                    side.Add(New(50.6, "wst", "1", "Idle", "-"));
                }
                if (hostCasts) s.Host.Add(New(50.01, "wst", "1", cast, cast));
                s.Host.Add(New(50.048, "blow", "1", "11", "stuns"));
                s.Host.Add(New(50.048, "wst", "1", "Hurt", "-"));
                s.Guest.Add(New(50, "wst", "1", cast, cast));
                s.Guest.Add(New(ended, "blow", "1", number, "stuns"));
                s.Guest.Add(New(ended, "wst", "1", "Hurt", "-"));
                if (takenBack) s.Guest.Add(New(ended + 0.018, "gone", "w1", "LightningStrike", cast, "0.06", "1"));
                s.Guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + 50078 && e.T < Session.T0 + (back ? 50200 : 51000));
                if (back) s.Guest.Add(New(50.171, "wiz", "1", "2.51", "4.25", "100", "Hurt", "3"));
                else for (double at = 50.201; at < 51; at += 0.1) s.Guest.Add(New(at, "wiz", "1", Session.N(x), "4.25", "100", "Hurt", "1"));
                s.Guest.Add(New(50.101, "wiz", "1", Session.N(x), "4.25", "100", "Hurt", "1"));
                Check(what, clean, s, "OnTheWayOfALeapThatTheBlowMet", "wiz");
            }
        }
    }
}
