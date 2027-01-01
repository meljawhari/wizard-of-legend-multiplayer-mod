using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // "The picture began at another place of its length": each case as recorded that is no fault of the mod, and what must still be told.
    internal static class PictureStartsTests
    {
        private static Ev New(double t, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)Math.Round(t * 1000), Kind = kind, Key = key, F = f };

        private static Ev Picture(double begins, string clip, string from, string to, int ms) =>
            New(begins + ms / 1000.0, "pic", "w0", clip, from, to, ms.ToString(), ms.ToString(), "0.00", "500");

        private static Session With(string clip)
        {
            var s = new Session(0);
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.RemoveAll(e => e.Kind == "wst" && e.Key == "0" || e.Kind == "pic" && e.Key == "w0");
                for (int i = 0; i < 8; i++) side.Add(Picture(43.5 + i * 0.6, clip, "0.00", "1.00", 500)); // tells how long it is
            }
            return s;
        }

        private static void Check(string what, bool clean, Session s, string rule)
        {
            foreach (var list in new[] { s.Host, s.Guest })
            {
                var sorted = list.OrderBy(e => e.T).ToList();
                list.Clear();
                list.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "pic").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            if (clean) T.Check(c.Excused.Any(e => e.Rule == rule), $"{what}: {rule} counted");
        }

        // no-aim-versus 2026-12-30_10-20-06, 38.0 s, and swing-turn 2026-12-30_06-14-23, 142.6 s.
        [Test]
        private static void AThunderDropLandsInAsManyPiecesAsItsFramesTell()
        {
            foreach (var (what, first, firstTo, second, secondMs, slow, end, clean) in new[]
            {
                ("as in the run", "0.20", "0.44", "0.38", 314, 45, "1.00", true), ("it lasted shorter", "0.20", "0.44", "0.38", 200, 45, "1.00", false),
                ("no slow frame", "0.20", "0.44", "0.38", 314, 17, "1.00", false), ("it ended elsewhere", "0.20", "0.44", "0.38", 314, 45, "0.80", false),
                ("set back by more than one sees", "0.20", "0.50", "0.38", 314, 45, "1.00", false), ("set on", "0.20", "0.30", "0.38", 314, 45, "1.00", false), ("it began elsewhere", "0.05", "0.44", "0.38", 314, 45, "1.00", false),
            })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = With("GroundSlamDown");
                    var (one, other) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.45, "wst", "0", "UseThunderDrop", "UseThunderDrop"));
                    one.Add(Picture(49.709, "GroundSlamDown", first, firstTo, 163));
                    one.Add(Picture(49.872, "GroundSlamDown", second, end, secondMs));
                    other.Add(Picture(49.705, "GroundSlamDown", "0.20", "0.62", 276));
                    other.Add(New(49.859, "feel", "-", "slowMs", slow.ToString()));
                    one.Add(New(50.018, "feel", "-", "slowMs", Math.Min(slow, 31).ToString()));
                    other.Add(Picture(49.981, "GroundSlamDown", "0.60", "1.01", 215));
                    Check($"{what}, set back to 0.38 on the {(onHost ? "host" : "guest")}", clean, s, "SetBackALittle");
                }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 1766.4 s. A Tumble Fist has StruckInItsFirstDrawings.
        [Test]
        private static void OneDrawingDoesNotTellWhereAPictureBegan()
        {
            foreach (var (what, from, ms, other, otherMs, blow, clean) in new[]
            {
                ("a blow before it was held", "0.20", 0, "0.00", 52, "Hurt", true), ("no blow", "0.20", 0, "0.00", 52, "Idle", false), ("it did not go back to 0", "0.60", 0, "0.45", 52, "Hurt", false),
                ("the other went on", "0.20", 0, "0.00", 120, "Hurt", false), ("three drawings", "0.20", 50, "0.00", 52, "Hurt", false),
            })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = With("BackhandRight");
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(50, "wst", "0", "UseLightningFistBasic", "UseLightningFistBasic"));
                    (onHost ? s.Host : s.Guest).Add(New(50.017 + ms / 1000.0, "pic", "w0", "BackhandRight", from, from, ms.ToString(), Math.Max(17, ms).ToString(), "0.00", "500"));
                    (onHost ? s.Guest : s.Host).Add(New(50.017 + otherMs / 1000.0, "pic", "w0", "BackhandRight", other, other, otherMs.ToString(), Math.Max(17, otherMs).ToString(), "0.00", "500"));
                    foreach (var (side, end) in new[] { (onHost ? s.Host : s.Guest, 50.017 + ms / 1000.0), (onHost ? s.Guest : s.Host, 50.017 + otherMs / 1000.0) }) side.Add(New(end, "wst", "0", blow, "-"));
                    Check($"{what}, on the {(onHost ? "host" : "guest")}", clean, s, "SeenForOneDrawing");
                }
        }

        // soak-versus-4p 2026-12-29_22-02-09, 72.6 s.
        [Test]
        private static void AVineJumpsKickIsPutOnAsItHits()
        {
            foreach (var (what, skill, to, ms, clean) in new[]
            {
                ("as in the run", "UseVineJump", "0.57", 132, true), ("never put on", "UseVineJump", "0.36", 132, false), ("it went on for 90 ms first", "UseVineJump", "0.55", 165, false),
                ("another arcana", "UseTornadoKick", "0.57", 132, false),
            })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = With("KickDown");
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.65, "wst", "0", skill, skill));
                    (onHost ? s.Host : s.Guest).Add(Picture(50.02, "KickDown", "0.40", "0.63", 132));
                    (onHost ? s.Guest : s.Host).Add(Picture(50.0, "KickDown", "0.10", to, ms));
                    Check($"{what}, put on at once on the {(onHost ? "host" : "guest")}", clean, s, "PutOnSoonAfter");
                }
        }

        // soak-versus-4p 2026-12-29_07-31-13, 57.8 s, and moments-random-versus 2026-12-29_08-32-19, 241.8 s.
        [Test]
        private static void ANovaWasHitAsItWasPutOn()
        {
            foreach (var (what, skill, blow, to, ms, clean) in new[]
            {
                ("as in the run", "UseShockNova", "Hurt", "0.33", 66, true), ("ice", "UseShockNova", "Frozen", "0.33", 67, true), ("no blow", "UseShockNova", "Idle", "0.33", 66, false),
                ("put on long before", "UseShockNova", "Hurt", "0.50", 134, false), ("hardly held", "UseShockNova", "Hurt", "0.33", 24, false), ("another arcana", "UseWaterArcBasic", "Hurt", "0.33", 66, false),
            })
                foreach (bool onHost in new[] { true, false })
                {
                    var s = With("GroundSlamDown");
                    var (held, struck) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.95, "wst", "0", skill, skill));
                    held.Add(Picture(50, "GroundSlamDown", "0.00", "0.00", 34));
                    held.Add(New(50.034, "wst", "0", blow, "-"));
                    struck.Add(Picture(49.99, "GroundSlamDown", "0.30", to, ms));
                    struck.Add(New(49.99 + ms / 1000.0, "wst", "0", blow, "-"));
                    Check($"{what}, held on the {(onHost ? "host" : "guest")}", clean, s, "HitAsAChargedOneWasPutOn");
                }
        }

        // soak-versus-4p 2026-12-29_22-02-09: 74.9, 488.4, 740.7 and 1337.3 s. Each side: from, to, ms of the picture; frame: a long one of the host's, which ends that many ms after the beginning.
        [Test]
        private static void AHeldPictureIsJudgedByHowLongItWasHeld()
        {
            foreach (var (what, cast, there, here, frameMs, frameEnds, clean) in new[]
            {
                ("a Shock Nova, 74.9 s", "UseShockNova", ("0.30", "0.30", 144), ("0.00", "0.45", 163), 88, 114, true),
                ("without the long frame", "UseShockNova", ("0.30", "0.30", 144), ("0.00", "0.45", 163), 0, 0, false),
                ("a Lightning Fist, 488.4 s", "UseLightningFistBasic", ("0.20", "1.34", 606), ("0.00", "1.03", 501), 0, 0, true),
                ("held for longer here", "UseLightningFistBasic", ("0.20", "1.34", 606), ("0.00", "1.03", 541), 0, 0, false),
                ("put elsewhere", "UseLightningFistBasic", ("0.30", "1.34", 606), ("0.00", "1.03", 501), 0, 0, false),
                ("one that is not held", "UseWaterArcBasic", ("0.20", "1.34", 606), ("0.00", "1.03", 501), 0, 0, false),
                ("let go in a long frame, 740.7 s", "UseLightningFistBasic", ("0.00", "0.71", 752), ("0.00", "1.01", 704), 398, 577, true),
                ("the frame was over before", "UseLightningFistBasic", ("0.00", "0.71", 752), ("0.00", "1.01", 704), 200, 250, false),
                ("no long frame", "UseLightningFistBasic", ("0.00", "0.71", 752), ("0.00", "1.01", 704), 0, 0, false),
                ("an Earth Axe, 1337.3 s", "UseEarthAxeBasic", ("0.00", "0.20", 514), ("0.00", "0.10", 480), 0, 0, true),
                ("the axe was held for longer", "UseEarthAxeBasic", ("0.00", "0.20", 514), ("0.00", "0.10", 520), 0, 0, false),
            })
            {
                var s = With("ForehandDown");
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    var (from, to, ms) = side == s.Host ? there : here;
                    side.Add(New(49.98, "wst", "0", cast, cast));
                    if (cast == "UseShockNova") side.Add(Picture(49.981, "ForehandDown", "0.00", "0.04", 19)); // the first frame of the cast, on both screens
                    side.Add(Picture(50, "ForehandDown", from, to, ms));
                    side.Add(New(50 + ms / 1000.0, "wst", "0", "Hurt", "-"));
                }
                if (frameMs > 0) s.Host.Add(New(50 + frameEnds / 1000.0, "feel", "-", "hitchMs", frameMs.ToString()));
                Check(what, clean, s, "HeldAsLong");
            }
        }
    }
}
