// What a long frame or a blow in the very moment makes look different: the turn of a strike, a picture put on as it strikes, and flights by the game.
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class LongFrameTests
    {
        private static Ev New(double at, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + (long)System.Math.Round(at * 1000), Kind = kind, Key = key, F = fields };

        private static void Check(string what, bool clean, Session s, string kind)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var rules = Rules.Load();
            (rules["pic"].StartMs, rules["pic"].SpeedPercent) = (50, 20);
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), rules);
            var found = c.Mismatches.Where(m => m.Kind == kind).Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}; left out: {string.Join(", ", c.Excused.Select(e => e.Rule).Distinct())}");
        }

        // swing-turn-versus 2026-12-30_00-48-33, 126.1 s
        [Test]
        private static void AGameThatStoodStillInACastIsThroughWithItLater()
        {
            foreach (var (what, cast, begun, later, still, at, clean) in new[]
            {
                ("as recorded", "ShootFireArc", 0.033, 1.193, "1246.06", 1.276, true), ("no standstill", "ShootFireArc", 0.033, 1.193, "17.00", 1.276, false),
                ("much later than that explains", "ShootFireArc", 0.033, 2.200, "1246.06", 1.276, false), ("sooner than that explains", "ShootFireArc", 0.033, 0.700, "1246.06", 1.276, false),
                ("it stood still before the cast", "ShootFireArc", 0.033, 1.193, "1246.06", -0.500, false),
                ("no cast", "Run", 0.033, 1.193, "1246.06", 1.276, false),
            })
                foreach (bool onGuest in clean ? new[] { false, true } : new[] { false }) // a guest is given more time after a standstill (DueAfterStall)
                {
                    var s = new Session(0);
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.RemoveAll(e => e.Kind == "wst" && e.Key == "0");
                        bool stands = side == (onGuest ? s.Guest : s.Host);
                        double from = 60 + (stands ? begun : 0);
                        side.Add(New(50, "wst", "0", "Idle", "-"));
                        side.Add(New(from, "wst", "0", cast, "-"));
                        side.Add(New(61.213 + (stands ? later : 0), "wst", "0", "Idle", "-"));
                        if (stands) side.Add(New(60 + at, "feel", "-", "hitchMs", still));
                    }
                    Check($"{what}, on the {(onGuest ? "guest" : "host")}", clean, s, "wst");
                }
        }

        // helpers-2 2026-12-29_17-27-24, 117.8 s
        [Test]
        private static void AStrikeLookedAtAgainOnlyAfterALongFrame()
        {
            foreach (var (what, looked, frame, frameAt, clean) in new[]
            {
                ("as recorded", 0.490, "444.43", 0.470, true), ("no long frame, looked at late", 0.490, "17.00", 0.470, false), ("looked at at once", 0.033, "17.00", 0.020, false),
                ("the long frame came after the look", 0.033, "444.43", 0.500, false), ("later than the frame explains", 0.700, "444.43", 0.470, false),
                ("a frame of 60 ms", 0.090, "60.00", 0.070, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(45, "esp", "900", "Knight", "1.00", "2.00"));
                    for (int i = 0; i < 3; i++)
                    {
                        side.Add(New(50 + 3 * i, "atk", "900" + i, "e900", "NeutralKnightAttack", "1.00", "2.00"));
                        bool odd = side == s.Guest && i == 0;
                        side.Add(New(50 + 3 * i + (odd ? looked : 0.033), "turn", "a900" + i, odd ? "-" : "90", "1.00"));
                    }
                }
                s.Guest.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= Session.T0 + 49900 && e.T <= Session.T0 + 50800);
                s.Guest.Add(New(50 + frameAt, "feel", "-", "frameMs", frame));
                Check(what, clean, s, "atk");
            }
        }

        // rooms-earth-2 2026-12-29_19-35-30, 125.1 s
        [Test]
        private static void AStrikeFirstLookedAtInFullSwingAfterALongFrame()
        {
            foreach (var (what, looked, frame, onGuest, others, guestsLook, who, clean) in new[]
            {
                ("as recorded", 0.202, "171.93", false, "90", 0.032, "e900", true), ("the other way round", 0.202, "171.93", true, "90", 0.032, "e900", true),
                ("no long frame", 0.202, "17.00", false, "90", 0.032, "e900", false), ("looked at in time", 0.033, "17.00", false, "90", 0.032, "e900", false),
                ("later than the frame explains", 0.300, "171.93", false, "90", 0.032, "e900", false), ("a frame of 60 ms", 0.090, "60.00", false, "90", 0.032, "e900", false),
                ("both looked late", 0.202, "171.93", false, "90", 0.202, "e900", false), ("others of its kind lie another way", 0.202, "171.93", false, "0", 0.032, "e900", false),
                ("a wizard's", 0.202, "171.93", false, "90", 0.032, "w0", false),
            })
            {
                var s = new Session();
                var odd = onGuest ? s.Guest : s.Host;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(45, "esp", "900", "Ghoul", "1.00", "2.00"));
                    for (int i = 0; i < 4; i++)
                    {
                        side.Add(New(50 + 3 * i, "atk", "900" + i, who, "NeutralGhoulAttack", "1.00", "2.00"));
                        // The last one of the others lies elsewhere on both screens, so nothing but the proof changes.
                        side.Add(New(50 + 3 * i + (i > 0 ? 0.033 : side == odd ? looked : guestsLook), "turn", "a900" + i, i == 0 && side == odd ? "0" : i == 3 ? others : "90", "1.00"));
                    }
                }
                odd.RemoveAll(e => e.Kind == "feel" && e.F[0] == "frameMs" && e.T >= Session.T0 + 49900 && e.T <= Session.T0 + 50500);
                odd.Add(New(50 + (looked > 0.1 ? 0.183 : 0.02), "feel", "-", "frameMs", frame));
                Check(what, clean, s, "atk");
            }
        }

        // rooms-lightning-2 2026-12-29_17-33-28, 313.0 s
        [Test]
        private static void AnEnemyThatIsKilledAsItsHeldPictureIsPutOn()
        {
            foreach (var (what, state, clip, theirs, theirMs, ours, ms, clean) in new[]
            {
                ("as recorded", "ThunderKnightThunderBoom", "Forehand", "0.00", 464, "0.88", 480, true), ("held from the first on", "ThunderKnightThunderBoom", "Forehand", "0.00", 464, "0.88", 480, true), ("the other way round", "ThunderKnightThunderBoom", "Forehand", "0.88", 480, "0.00", 464, true),
                ("a flame archer's, put on to the middle", "FlameArcherThrowFlame", "Throw", "0.00", 464, "0.58", 480, true),
                ("no blow", "ThunderKnightThunderBoom", "Forehand", "0.00", 464, "0.88", 480, false), ("another part than it puts on", "ThunderKnightThunderBoom", "Forehand", "0.00", 464, "0.60", 480, false),
                ("long after it struck", "ThunderKnightThunderBoom", "Forehand", "0.00", 464, "1.10", 510, false),
                ("held for longer", "ThunderKnightThunderBoom", "Forehand", "0.00", 510, "0.88", 480, false),
                ("another picture", "ThunderKnightThunderBoom", "Backhand", "0.00", 464, "0.88", 480, false), ("another attack", "ThunderKnightThunderCharge", "Forehand", "0.00", 464, "0.88", 480, false),
            })
            {
                var s = new Session();
                // The attack puts the picture on once before it holds it, for two frames.
                foreach (var (side, heldMs) in new[] { (s.Host, theirMs), (s.Guest, ms) })
                {
                    double held = 50.5 - heldMs / 1000.0, began = held - 0.036;
                    side.Add(New(48, "esp", "900", "ThunderKnight", "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Stand"));
                    side.Add(New(began, "est", "900", state));
                    if (what != "no blow") side.Add(New(50.5, "est", "900", "Dead"));
                    if (what != "held from the first on") side.Add(New(held, "pic", "e900", clip, "0.00", "0.04", "17", "33", "0.00", "417"));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < began ? "Stand" : state));
                }
                s.Host.Add(New(50.5, "pic", "e900", clip, "0.00", theirs, $"{theirMs}", $"{theirMs}", "0.00", "417"));
                s.Guest.Add(New(50.5, "pic", "e900", clip, "0.00", ours, $"{ms}", $"{ms}", "0.00", "417"));
                Check(what, clean, s, "pic");
            }
        }

        // rooms-lightning-2 2026-12-29_17-33-28: a dozen flights of 63 to 153 units, and 6 units of walking.
        [Test]
        private static void AFlightByTheGameSaysNothingAboutHowEvenlySomebodyWalks()
        {
            foreach (var (what, hostWay, guestWay, hostJump, guestJump, walkUneven, says, clean) in new[]
            {
                ("the same way on both", "67.91", "67.91", "17.10", "45.40", "44", true, true), ("the copy alone flew", "4.00", "67.91", "0.00", "45.40", "44", true, false),
                ("another way", "67.91", "66.00", "17.10", "45.40", "44", true, false), ("as far as a dash", "20.00", "20.00", "0.00", "0.00", "44", true, false),
                ("the copy alone jumps", "67.91", "67.91", "0.00", "45.40", "44", true, false), ("no step that a dash cannot do", "43.00", "43.00", "4.00", "7.12", "44", true, false),
                ("the walk itself is uneven", "67.91", "67.91", "17.10", "45.40", "95", true, false), ("too few seconds that say it", "67.91", "67.91", "17.10", "45.40", "95", false, true),
            })
            {
                var s = new Session(0);
                foreach (var (side, way, jump, flight, walk) in new[] { (s.Host, hostWay, hostJump, "118", "44"), (s.Guest, guestWay, guestJump, "300", walkUneven) })
                {
                    side.RemoveAll(e => e.Kind == "move");
                    for (int i = 0; i < 30; i++) side.Add(New(45 + i * 0.5, "move", "w0", "2.00", "0", "0.00", "0.00", says || i < 5 ? walk : "-1", "0", "0", "0"));
                    for (int i = 0; i < 6; i++) side.Add(New(45.2 + i * 2, "move", "w0", way, "0", "0.00", jump, flight, "0", "0", "0"));
                }
                Check(what, clean, s, "move");
            }
        }

        // rooms-air-2 2026-12-29_16-33-04, 266.2 s: the flight is cut by the end of the second, and the part in it is shorter than a dash.
        [Test]
        private static void AFlightThatTheEndOfASecondCutsSaysNothingEither()
        {
            foreach (var (what, onHost, onGuest, state, later, clean) in new[]
            {
                ("both screens carry it", true, true, "TeleToLoc", 0.0, true), ("only the copy's", false, true, "TeleToLoc", 0.0, false), ("only where it is played", true, false, "TeleToLoc", 0.0, false),
                ("neither", false, false, "TeleToLoc", 0.0, false), ("a dash on both", true, true, "Dash", 0.0, false), ("another flight than the host's", true, true, "TeleToLoc", 0.8, false),
            })
            {
                var s = new Session(0);
                foreach (var (side, way, jump, uneven) in new[] { (s.Host, "13.24", "11.23", "-1"), (s.Guest, "12.83", "6.83", "1063") })
                {
                    side.RemoveAll(e => e.Kind == "move" || e.Kind == "wst" && e.Key == "0");
                    for (int i = 0; i < 30; i++) side.Add(New(45 + i * 0.5, "move", "w0", "2.00", "0", "0.00", "0.00", "44", "0", "0", "0"));
                    side.Add(New(62, "move", "w0", way, "0", "0.00", jump, uneven, "0", "0", "0"));
                    if (!(side == s.Host ? onHost : onGuest)) continue;
                    double at = 61.98 + (side == s.Host ? later : 0);
                    side.Add(New(at, "wst", "0", state, "-"));
                    side.Add(New(at + 0.2, "wst", "0", "Idle", "-"));
                }
                Check(what, clean, s, "move");
            }

            // rooms-earth-2 2026-12-29_19-43-17, 30.2 s: the same way, but the longest steps are 0.6 apart and shorter than 10 units.
            foreach (bool carried in new[] { true, false })
            {
                var s = new Session(0);
                foreach (var (side, jump, uneven) in new[] { (s.Host, "9.20", "91"), (s.Guest, "8.60", "354") })
                {
                    side.RemoveAll(e => e.Kind == "move" || e.Kind == "wst" && e.Key == "0");
                    for (int i = 0; i < 30; i++) side.Add(New(45 + i * 0.5, "move", "w0", "2.00", "0", "0.00", "0.00", "44", "0", "0", "0"));
                    side.Add(New(62, "move", "w0", "35.20", "0", "0.00", jump, uneven, "0", "0", "0"));
                    if (!carried) continue;
                    side.Add(New(61.9, "wst", "0", "TeleToLoc", "-"));
                    side.Add(New(62.1, "wst", "0", "Idle", "-"));
                }
                Check($"longest steps apart, carried {carried}", carried, s, "move");
            }
        }
    }
}
