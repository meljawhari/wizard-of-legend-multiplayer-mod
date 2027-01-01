// versus-match 2026-12-30_14-17-43 (O568): a cast that its player pressed between two blows, just before the host's next one, and near ones that must still be told.
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class StunRhythmTests
    {
        private static Ev New(int ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 90000 + ms, Kind = kind, Key = key, F = f };

        // 175.9 s: the blows of slot 2 in the order of both recordings.
        private static readonly (int At, string What)[] Hosts =
        {
            (532, "Hurt"), (584, "Idle"), (882, "Hurt"), (932, "Idle"), (1011, "Hurt"), (1067, "Idle"), (1222, "Hurt"), (1271, "Idle"), (1377, "Hurt"), (1431, "Idle"), (2095, "Hurt"), (2162, "Idle"),
        };
        private static readonly (int At, string What)[] Guests =
        {
            (538, "Hurt"), (586, "Idle"), (886, "Hurt"), (935, "Idle"), (951, "AirSpinBasic"), (1007, "Hurt"), (1049, "Idle"), (1221, "Hurt"), (1269, "Idle"), (1408, "Hurt"), (1434, "Idle"),
            (2090, "Hurt"), (2154, "Idle"),
        };

        [Test]
        private static void ACastPressedBetweenTwoBlowsChangesNoPair()
        {
            foreach (var (what, hosts, guests, clean) in new[]
            {
                ("as in the run", Hosts, Guests, true),
                ("without the cast", Hosts, Guests.Where(g => g.What != "AirSpinBasic").ToArray(), true),
                ("the guest was never struck a third time", Hosts, Guests.Where(g => g.At is not (1007 or 1049)).ToArray(), false),
                ("a stun of the guest's alone", Hosts, Guests.Concat(new[] { (1600, "Hurt"), (1700, "Idle") }).OrderBy(g => g.Item1).ToArray(), false),
                ("the cast went on for 0.25 s before the host's blow", Hosts.Select(h => h.At > 1000 ? (h.At + 200, h.What) : h).ToArray(), Guests.Select(g => g.At > 1000 ? (g.At + 200, g.What) : g).ToArray(), false),
            })
            {
                var s = new Session(0);
                foreach (var (side, all) in new[] { (s.Host, hosts), (s.Guest, guests) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 88000);
                    side.Add(New(-1000, "wst", "1", "Idle", "-"));
                    foreach (var (at, state) in all) side.Add(New(at, "wst", "1", state, state == "AirSpinBasic" ? state : "-"));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
                if (what == "as in the run") T.Check(c.Excused.Any(e => e.Rule == "PreventedBetweenTwoBlows"), what + ": by that rule: " + string.Join(" ", c.Excused.Select(e => e.Rule).Distinct()));
            }
        }

        // playthrough-air 2026-12-30_15-03-18, client3, 1074.4 to 1076.9 s: a cast that the next blow prevented, and stands of 35 to 77 ms beside it.
        [Test]
        private static void APreventedCastBetweenBlowsInAFight()
        {
            (int At, string What)[] hosts =
            {
                (126, "Hurt"), (409, "Idle"), (458, "ShootFireArc"), (490, "Hurt"), (763, "Idle"), (798, "Hurt"), (1088, "Idle"), (1176, "Hurt"), (1450, "Idle"), (1918, "Hurt"), (2017, "Hurt"), (2298, "Idle"), (2316, "Run"),
                (2431, "AirSpinBasic"), (2912, "Idle"),
            };
            (int At, string What)[] guests =
            {
                (130, "Hurt"), (412, "Idle"), (427, "ShootFireArc"), (489, "Hurt"), (775, "Idle"), (888, "AirSpinBasic"), (965, "Hurt"), (1125, "Idle"), (1187, "Hurt"), (1450, "Idle"), (1908, "ShootFireArc"), (1926, "Hurt"), (2026, "Hurt"),
                (2305, "Idle"), (2322, "Run"), (2406, "AirSpinBasic"), (2887, "Idle"),
            };
            foreach (var (what, shown, clean) in new[]
            {
                ("as in the run", guests, true), ("the blow after the cast is the host's alone", guests.Where(g => g.At is not (965 or 1125)).ToArray(), false),
                ("a stun of the guest's alone", guests.Concat(new[] { (1600, "Hurt"), (1700, "Idle") }).OrderBy(g => g.Item1).ToArray(), false),
            })
            {
                var s = new Session(0);
                foreach (var (side, all) in new[] { (s.Host, hosts), (s.Guest, shown) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 88000);
                    side.Add(New(-1000, "wst", "1", "Idle", "-"));
                    foreach (var (at, state) in all) side.Add(New(at, "wst", "1", state, state is "AirSpinBasic" or "ShootFireArc" ? state : "-"));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
            }
        }

        // versus-match 2026-12-31_00-43-53, 249.7 s: every state of the one is on the other, at most 14 ms apart but for the first cast.
        [Test]
        private static void AStandOfAMomentDoesNotPassOverTheBlowAfterIt()
        {
            (int At, string What)[] hosts =
            {
                (902, "Hurt"), (951, "Idle"), (1001, "Hurt"), (1051, "Idle"), (1103, "Hurt"), (1160, "Idle"), (1248, "Hurt"), (1303, "Idle"), (1600, "AirSpinBasic"), (1646, "Hurt"), (1680, "Idle"), (2244, "Hurt"), (2295, "Idle"),
                (2328, "Hurt"), (2377, "Idle"), (2436, "Hurt"), (2478, "Idle"), (2542, "Hurt"), (2590, "Idle"), (2673, "Hurt"), (2723, "Idle"), (2806, "AirSpinBasic"), (3145, "Hurt"), (3171, "Idle"),
            };
            (int At, string What)[] guests =
            {
                (912, "Hurt"), (974, "Idle"), (1006, "Hurt"), (1050, "Idle"), (1128, "Hurt"), (1170, "Idle"), (1257, "Hurt"), (1303, "Idle"), (1382, "AirSpinBasic"), (1667, "Hurt"), (1711, "Idle"), (2258, "Hurt"), (2309, "Idle"),
                (2338, "Hurt"), (2377, "Idle"), (2443, "Hurt"), (2493, "Idle"), (2543, "Hurt"), (2600, "Idle"), (2686, "Hurt"), (2731, "Idle"), (2781, "AirSpinBasic"), (3164, "Hurt"), (3180, "Idle"),
            };
            foreach (var (what, shown, clean) in new[]
            {
                ("as in the run", guests, true), ("the second cast is missing", guests.Where(g => g.At != 2781).ToArray(), false),
                ("a stun of the guest's alone", guests.Concat(new[] { (1850, "Hurt"), (1960, "Idle") }).OrderBy(g => g.Item1).ToArray(), false),
                ("a run of the guest's alone", guests.Concat(new[] { (1850, "Run"), (2000, "Idle") }).OrderBy(g => g.Item1).ToArray(), false),
            })
            {
                var s = new Session(0);
                foreach (var (side, all) in new[] { (s.Host, hosts), (s.Guest, shown) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 88000);
                    side.Add(New(-1000, "wst", "1", "Idle", "-"));
                    foreach (var (at, state) in all) side.Add(New(at, "wst", "1", state, state == "AirSpinBasic" ? state : "-"));
                    foreach (var (at, stood) in side == s.Host ? new[] { (1576, "153.31"), (1610, "94.75"), (1825, "56.82") } : new[] { (1572, "59.90"), (2493, "60.32") })
                        side.Add(New(at, "feel", "-", "hitchMs", stood));
                    // The longest frame of each tenth of a second.
                    foreach (var (at, frame) in side == s.Host
                        ? new[] { (1577, "153.31"), (1648, "94.75"), (1745, "32.54"), (1881, "56.82"), (2236, "27.06"), (2330, "23.63"), (2438, "24.43"), (2554, "25.37"), (2644, "32.18"), (2758, "17.07") }
                        : new[] { (1481, "40.10"), (1609, "59.90"), (1711, "46.35"), (2153, "39.50"), (2259, "26.05"), (2360, "25.61"), (2493, "60.32"), (2601, "19.81"), (2718, "17.88") })
                        side.Add(New(at, "feel", "-", "frameMs", frame));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.Rule).Distinct())}");
                if (what == "as in the run") T.Check(c.Excused.Any(e => e.Rule == "StandGoesOnWithoutTheStun"), what + ": by that rule");
            }
        }

        // versus-match 2026-12-31_02-09-03, 217.2 s, slot 0 on client3: a row of five blows. The last one came out of a frame of 35 ms, and its stun lasted 16 ms there instead of 51: over in the very millisecond in which the host's was.
        [Test]
        private static void TheLastBlowOfARowIsShortAfterALongFrame()
        {
            (int At, string What)[] hosts =
            {
                (723, "Hurt"), (774, "Idle"), (823, "Hurt"), (873, "Idle"), (922, "Hurt"), (972, "Idle"), (1022, "Hurt"), (1072, "Idle"), (1156, "Hurt"), (1207, "Idle"),
                (1240, "Run"), (1356, "Idle"), (1472, "UseIceChakram"), (1853, "Run"),
            };
            (int At, string What)[] guests =
            {
                (733, "Hurt"), (781, "Idle"), (832, "Hurt"), (881, "Idle"), (932, "Hurt"), (987, "Idle"), (1036, "Hurt"), (1087, "Idle"), (1191, "Hurt"), (1207, "Idle"),
                (1258, "Run"), (1356, "Idle"), (1505, "UseIceChakram"), (1888, "Run"),
            };
            (int, string)[] With((int At, string What)[] all, params (int, string)[] more) => all.Concat(more).OrderBy(x => x.Item1).ToArray();
            (int, string)[] Without((int At, string What)[] all, params int[] at) => all.Where(x => !at.Contains(x.At)).ToArray();
            foreach (var (what, there, here, frame, clean) in new[]
            {
                ("as in the run", hosts, guests, "34.68", true),
                ("the run after it is missing", hosts, Without(guests, 1258, 1356), "34.68", false),
                ("a stand of the guest's alone in the cast", hosts, With(guests, (1650, "Idle"), (1760, "UseIceChakram")), "34.68", false),
                ("a stun of the guest's alone after it", hosts, With(Without(guests, 1356), (1300, "Hurt"), (1360, "Idle")), "34.68", false),
                ("the run after it is the guest's alone", Without(hosts, 1240, 1356), guests, "34.68", false),
                ("the cast is missing", hosts, Without(guests, 1505), "34.68", false),
            })
            {
                var s = new Session(0);
                foreach (var (side, all) in new[] { (s.Host, there), (s.Guest, here) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" && e.T > Session.T0 + 88000);
                    side.Add(New(-1000, "wst", "0", "Idle", "-"));
                    foreach (var (at, state) in all) side.Add(New(at, "wst", "0", state, state == "UseIceChakram" ? state : "-"));
                    if (side == s.Guest)
                        foreach (var (at, slow) in new[] { (-44, "68.55"), (517, "29.82"), (1190, frame) }) side.Add(New(at, "feel", "-", at < 0 ? "hitchMs" : "slowMs", slow));
                    side.ByTime();
                }
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; {string.Join(" ", c.Excused.Select(e => e.ToString()).Distinct())}");
            }
        }
    }
}
