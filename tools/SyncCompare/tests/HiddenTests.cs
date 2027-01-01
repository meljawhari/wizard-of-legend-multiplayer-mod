// What nobody sees: thrown and taken back in one frame, a hand let go as the blow fell, and the ending's own dice and dialogues.
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class HiddenTests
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
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
        }

        // rooms-fire-1 2026-12-29_14-31-05, 111.2 s; rooms-fire-2 14-35-42, 183.8 s
        // moments-random 2026-12-30_16-17-16, 61.5 s: the host's flight ended 7 ms before the sixth beat after the touch, the guests' after it.
        [Test]
        private static void TheLastBeatOfAWaterBallMayComeOnOneScreenOnly()
        {
            // beats: with the touch, without the burst of four at the end. fliesMs: from the touch to the end of the flight
            void Ball(List<Ev> side, string id, int beats, int fliesMs)
            {
                const double touch = 50;
                side.Add(Hid(touch - 1, "prj", id, "w0", "WaterBall", "-1.00", "41.40", "4-4-4-3", "Effect"));
                side.Add(Hid(touch - 1 + (id == "943" ? 0 : -0.001), "atk", "799", "w0", "UseWaterBall", "-1.00", "41.40")); // as it is made, before or after the ball's own line
                for (int i = 0; i < beats; i++) side.Add(Hid(touch + i * 0.0625, "atk", (800 + i).ToString(), "w0", "UseWaterBall", "11.5" + i, "44.10"));
                for (int i = 0; i < 4; i++) side.Add(Hid(touch + fliesMs / 1000.0, "atk", (820 + i).ToString(), "w0", "UseWaterBall", "1" + i + ".70", "44.20"));
                side.Add(Hid(touch + fliesMs / 1000.0 + 0.001, "went", "p" + id, "11.69", "44.19"));
            }
            bool Clean(int hosts, int hostMs, int guests, int guestMs)
            {
                var s = new Session(0);
                Ball(s.Host, "943", hosts, hostMs);
                Ball(s.Guest, "944", guests, guestMs);
                s.Host.ByTime();
                s.Guest.ByTime();
                return !new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Any(m => m.Text.Contains("UseWaterBall"));
            }
            T.Check(Clean(6, 368, 7, 379), "as recorded");
            T.Check(Clean(7, 379, 6, 368), "the other way round");
            T.Check(!Clean(6, 368, 8, 441), "two more");
            T.Check(!Clean(6, 368, 7, 520), "its flight lasts much longer than that beat");
            T.Check(!Clean(5, 379, 6, 379), "a beat is missing that was due long before the end");
        }

        // moments-random-fight 2026-12-30_17-05-15, 255.9 s: an Earth Jump that came down on its player's screen just before the host's wizard fell.
        [Test]
        private static void TheCircleUnderALeapThatWasOverOnTheHost()
        {
            foreach (var (what, x, fellThere, fellHere, clean) in new[]
            {
                ("as recorded", "0.55", 50.031, 50.115, true), ("the host's fell much later", "0.55", 51.5, 51.6, false), ("another circle", "3.55", 50.031, 50.115, false), ("nobody fell", "0.55", 0.0, 0.0, false),
            })
            {
                var s = new Session(0);
                string own = s.Guest.Find(e => e.Kind == "hdr") is { } header ? header.F[1] : "1";
                foreach (var (side, cast, fell) in new[] { (s.Host, 49.65, fellThere), (s.Guest, 49.62, fellHere) })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == own && e.T >= Session.T0 + 49000 && e.T <= Session.T0 + 52000);
                    side.Add(Hid(cast, "wst", own, "UseEarthJump", "UseEarthJump"));
                    if (fell > 0) side.Add(Hid(fell, "wst", own, "Fall", "-"));
                }
                s.Guest.Add(Hid(50, "atk", "990", "w" + own, "UseEarthJump", "0.55", "33.33"));
                s.Guest.Add(Hid(50, "warn", "990", "-", "CastingCircle", x, "33.33"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var rows = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load()).Mismatches.Where(m => m.Text.Contains("CastingCircle")).ToList();
                T.Check(rows.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", rows.Select(m => m.Text))}");
            }
        }

        private static Ev Hid(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)System.Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        [Test]
        private static void TheCircleOfABallThatWasTakenBackAsItWasThrown()
        {
            foreach (var (what, ball, shown, circleX, wentMs, name, clean) in new[]
            {
                ("as recorded", true, "0.00", "300.00", 8, "CastingCircle", true), ("the ball was not taken back", false, "0.00", "300.00", 8, "CastingCircle", false),
                ("the circle stayed", true, "0.00", "300.00", 700, "CastingCircle", false), ("a circle that never went", true, "0.00", "300.00", -1, "CastingCircle", false),
                ("elsewhere", true, "0.00", "304.00", 8, "CastingCircle", false), ("another warning", true, "0.00", "300.00", 8, "GroundCrack", false),
                ("the ball was there for a second", true, "1.00", "300.00", 8, "CastingCircle", false),
            })
            {
                var s = new Session();
                s.Guest.Add(New(50, "atk", "7000", "-", "ThrownFireball", "300.00", "300.00"));
                s.Guest.Add(New(50.001, "warn", "8000", "-", name, circleX, "300.00"));
                if (ball) s.Guest.Add(New(50.001 + double.Parse(shown, System.Globalization.CultureInfo.InvariantCulture), "gone", "-", "ThrownFireball", "-", shown, "1"));
                if (wentMs >= 0) s.Guest.Add(New(50.001 + wentMs / 1000.0, "went", "w8000", circleX, "300.00"));
                Check(what, clean, s, "warn");
            }
        }

        // cast-back-flak-early 2026-12-29_19-18-50, 12.6 s
        [Test]
        private static void TheStrikeOfAShotThatWasTakenBackInASlowFrame()
        {
            foreach (var (what, shotAt, between, x, back, clean) in new[]
            {
                ("as recorded", 50.006, 50.004, "1.00", true, true), ("a frame later", 50.017, 50.004, "1.00", true, false),
                ("elsewhere", 50.006, 50.004, "2.50", true, false), ("never taken back", 50.006, 50.004, "1.00", false, false),
            })
            {
                var s = new Session();
                foreach (var e in s.Guest.Where(e => e.Kind == "feel" && e.F[0] == "frameMs")) e.F = new[] { "frameMs", "16.70" }; // as in that run
                s.Guest.Add(New(50, "atk", "7000", "w1", "UseFlakField", "1.00", "2.00"));
                if (between > 0) s.Guest.Add(New(between, "feel", "-", "offDist", "1.02"));
                s.Guest.Add(New(shotAt, "prj", "7000", "w1", "FlakFieldProjectile", x, "2.00"));
                if (back) s.Guest.Add(New(50.406, "back", "w1", "FlakFieldProjectile", "0.40", "there"));
                s.Guest.ByTime();
                Check(what, clean, s, "atk");
            }
        }

        // rooms-earth-2 2026-12-29_14-25-36, 257.7 s
        [Test]
        private static void AMageThatIsKilledAsItsBallsFly()
        {
            foreach (var (what, state, theirs, theirMs, ours, ms, clean) in new[]
            {
                ("as recorded", "NeutralMageAttack", "1.07", 729, "0.00", 699, true), ("the other way round", "NeutralMageAttack", "0.00", 699, "1.07", 729, true),
                ("a frost mage's", "FrostMageIceShard", "1.07", 729, "0.00", 699, true), ("an earth mage's rock", "EarthMageShootRock", "1.07", 729, "0.00", 699, true), ("another attack", "EarthMageThrowBoulder", "1.07", 729, "0.00", 699, false),
                ("the hand came down on one screen only", "NeutralMageAttack", "0.50", 729, "0.00", 699, false),
                ("long after they flew", "NeutralMageAttack", "1.40", 899, "0.00", 699, false), ("held for longer", "NeutralMageAttack", "1.07", 729, "0.00", 620, false),
            })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.Add(New(48, "esp", "900", "SkeletonMage", "1.00", "2.00"));
                    side.Add(New(48.5, "est", "900", "Stand"));
                    side.Add(New(49.5, "est", "900", state));
                    for (double t = 48.1; t < 52; t += 0.1) side.Add(New(t, "ene", "900", "1.00", "2.00", "31", t < 49.5 ? "Stand" : state));
                }
                s.Host.Add(New(50.5, "pic", "e900", "Backhand", "0.00", theirs, $"{theirMs}", $"{theirMs}", "0.00", "500"));
                s.Guest.Add(New(50.5, "pic", "e900", "Backhand", "0.00", ours, $"{ms}", $"{ms}", "0.00", "500"));
                Check(what, clean, s, "pic");
            }
        }

        private static Session InScene(string scene)
        {
            var s = new Session();
            foreach (var events in new[] { s.Host, s.Guest })
                foreach (var one in events.Where(e => e.Kind == "scene")) one.F[0] = scene;
            return s;
        }

        // host-leaves-credits 2026-12-29_14-32-21, 35.1 s
        [Test]
        private static void TheCrowdOfTheEndingHumsAsEachScreenRollsIt()
        {
            foreach (var (what, scene, name, clean) in new[]
            {
                ("as recorded", "Ending", "MusicNoteEmitter", true), ("notes in the hub", "PlayerRoom", "MusicNoteEmitter", false), ("a flame in the ending", "Ending", "Flame", false),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = InScene(scene);
                    var side = onHost ? s.Host : s.Guest;
                    side.Add(New(50, "lit", name, "1"));
                    side.Add(New(58, "lit", name, "0"));
                    Check(what + (onHost ? ", on the host" : ", on the guest"), clean, s, "lit");
                }
        }

        // host-leaves-ending 2026-12-29_14-33-10, 41.3 s
        [Test]
        private static void AnEffectAfterADialogueGoesOnOnceItIsRead()
        {
            foreach (var (what, y, readAt, clean) in new[]
            {
                ("still reading at the end", "74.50", -1.0, true), ("not reading at all", "74.50", 0.0, false), ("a sparkle elsewhere", "101.00", -1.0, false),
            })
            {
                var s = InScene("Ending");
                foreach (var events in new[] { s.Host, s.Guest }) events.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + 45000);
                s.Host.Add(New(50, "cos", "901", "SparkleEffect", "0.00", y));
                s.Host.Add(New(50.5, "lit", "SparkleEffect", "1"));
                s.Guest.Add(New(48, "wst", "1", readAt < 0 ? "Paused" : "Idle", "-"));
                Check(what, clean, s, "lit");
            }
        }

        // drop-ending 2026-12-29_15-43-51, 76.0 s
        [Test]
        private static void WhoComesBackSeesTheSpeechAnew()
        {
            foreach (var (what, hostAt, hostLasts, y, clean) in new[]
            {
                ("as recorded", 32.0, 8.0, "74.50", true), ("the host never had it", 0.0, 0.0, "74.50", false), ("there for much longer", 32.0, 1.0, "74.50", false),
                ("elsewhere", 32.0, 8.0, "101.00", false),
            })
            {
                var s = InScene("Ending");
                s.ConnectedAt = 44;
                s.Guest.RemoveAll(e => e.Kind == "scene" && e.T < Session.T0 + 45000);
                s.Guest.Add(New(45, "scene", "-", "Ending"));
                if (hostAt > 0)
                {
                    s.Host.Add(New(hostAt - 0.5, "cos", "901", "SparkleEffect", "0.00", y));
                    s.Host.Add(New(hostAt, "lit", "SparkleEffect", "1"));
                    s.Host.Add(New(hostAt + hostLasts, "lit", "SparkleEffect", "0"));
                }
                else s.Host.Add(New(32, "lit", "SparkleEffect", "0"));
                s.Guest.Add(New(49, "cos", "901", "SparkleEffect", "0.00", y));
                s.Guest.Add(New(49.5, "lit", "SparkleEffect", "1"));
                s.Guest.Add(New(58.5, "lit", "SparkleEffect", "0"));
                Check(what, clean, s, "lit");
            }
        }
    }
}
