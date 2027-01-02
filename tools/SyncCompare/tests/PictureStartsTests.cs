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

        // clear-view-versus-4p+fps120 2027-01-01_23-15-03, 52.0 s, and clear-view-versus-4p 23-42-21, 50.1 s: the own wizard cast before the host's, one blow ended both, and the own one had just been put on. "ends": when that was, in ms after the host's cast.
        [Test]
        private static void TheOwnNovaWasHeldForLongerByItsLead()
        {
            foreach (var (what, slot, skill, blow, from, to, lead, hostHeld, ownMs, ends, clean) in new[]
            {
                ("as in the run", 1, "UseShockNova", "Hurt", "0.30", "0.30", 27, 26, 61, 73, true), ("50.1 s", 1, "UseShockNova", "Hurt", "0.30", "0.30", 34, 0, 50, 75, true), ("hit later, but cast at the same time", 1, "UseShockNova", "Hurt", "0.30", "0.30", 0, 15, 65, 100, false), ("another one that is held", 1, "UseFrostBlock", "Hurt", "0.35", "0.35", 27, 26, 61, 73, true), ("a swing", 1, "UseLightningFistBasic", "Hurt", "0.20", "0.20", 27, 26, 61, 73, false),
                ("held for over 50 ms, then put on", 1, "UseShockNova", "Hurt", "0.00", "0.33", 27, 210, 252, 254, true), ("the same beyond its lead", 1, "UseShockNova", "Hurt", "0.00", "0.33", 0, 210, 252, 254, false),
                ("no blow", 1, "UseShockNova", "Idle", "0.30", "0.30", 27, 26, 61, 73, false), ("it cast no sooner", 1, "UseShockNova", "Hurt", "0.30", "0.30", 0, 26, 61, 66, false),
                ("longer than its lead", 1, "UseShockNova", "Hurt", "0.30", "0.30", 27, 26, 81, 73, false), ("further in", 1, "UseShockNova", "Hurt", "0.30", "0.60", 27, 26, 211, 223, false),
                ("put elsewhere", 1, "UseShockNova", "Hurt", "0.50", "0.50", 27, 26, 61, 73, false),
                ("somebody else's wizard", 0, "UseShockNova", "Hurt", "0.30", "0.30", 27, 26, 61, 73, false), ("another arcana", 1, "UseWaterArcBasic", "Hurt", "0.30", "0.30", 27, 26, 61, 73, false),
            })
            {
                var s = With("GroundSlamUp");
                string w = slot.ToString(), body = "w" + slot;
                s.Host.Add(New(50, "wst", w, skill, skill));
                s.Guest.Add(New(50 - lead / 1000.0, "wst", w, skill, skill));
                s.Host.Add(New(50.04 + hostHeld / 1000.0, "pic", body, "GroundSlamUp", "0.00", "0.00", hostHeld.ToString(), hostHeld.ToString(), "0.00", "500"));
                s.Host.Add(New(50.04 + hostHeld / 1000.0, "wst", w, blow, "-"));
                s.Guest.Add(New(50 + ends / 1000.0, "pic", body, "GroundSlamUp", from, to, ownMs.ToString(), ownMs.ToString(), "0.00", "500"));
                s.Guest.Add(New(50 + ends / 1000.0, "wst", w, blow, "-"));
                Check(what, clean, s, from == "0.00" ? "LetGoAsItWasHit" : "HitAsAChargedOneWasPutOn");
            }
        }

        // clear-view-versus-4p+fps120 2027-01-02_04-33-56, 71.8 s: somebody else's nova, and one blow that came just before or just after it was drawn as put on. Times as on the host's clock, in ms after
        // the cast of the one that was put on. cast, ends: of the one that was still held; first: how long its first drawing was a piece of its own (0: it is one piece from the cast on).
        [Test]
        private static void OneBlowEndedBothAndTheHoldCountsFromTheCast()
        {
            foreach (var (what, skill, blow, puts, cast, ends, first, heldMs, clean) in new[]
            {
                ("the guest in slot 1", "UseShockNova", "Hurt", "0.30", 14, 82, 29, 18, true), ("the guest in slot 2", "UseShockNova", "Hurt", "0.30", 11, 94, 0, 68, true),
                ("another that is charged", "UseFrostBlock", "Hurt", "0.35", 11, 94, 0, 68, true), ("cast 40 ms later", "UseShockNova", "Hurt", "0.30", 40, 84, 0, 20, true),
                ("held for 30 ms longer and not put on", "UseShockNova", "Hurt", "0.30", 11, 125, 0, 99, false), ("the blow came 40 ms sooner", "UseShockNova", "Hurt", "0.30", 0, 44, 0, 20, false),
                ("no blow", "UseShockNova", "Idle", "0.30", 14, 82, 29, 18, false), ("put elsewhere", "UseShockNova", "Hurt", "0.50", 14, 82, 29, 18, false),
                ("a swing", "UseLightningFistBasic", "Hurt", "0.20", 11, 94, 0, 68, false), ("another arcana", "UseWaterArcBasic", "Hurt", "0.30", 14, 82, 29, 18, false),
                ("a gap after the cast", "UseShockNova", "Hurt", "0.30", 14, 82, -1, 18, false),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = With("GroundSlamDown");
                    var (held, struck) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    void Add(List<Ev> side, double ms, string kind, string key, params string[] f) => side.Add(New(50 + ms / 1000, kind, key, f));
                    Add(struck, 0, "wst", "0", skill, skill);
                    Add(struck, 31, "pic", "w0", "GroundSlamDown", "0.00", "0.04", "18", "27", "0.00", "500");
                    Add(struck, 84, "pic", "w0", "GroundSlamDown", puts, puts, "42", "53", "0.00", "500");
                    Add(struck, 82, "wst", "0", blow, "-");
                    Add(held, cast, "wst", "0", skill, skill);
                    if (first > 0) Add(held, cast + 2 + first, "pic", "w0", "GroundSlamDown", "0.00", "0.03", "15", first.ToString(), "0.00", "500");
                    int wall = first == 0 ? ends - cast - 2 : 37;
                    Add(held, ends, "pic", "w0", "GroundSlamDown", "0.00", "0.00", heldMs.ToString(), wall.ToString(), "0.00", "500");
                    Add(held, ends - 1, "wst", "0", blow, "-");
                    Check($"{what}, held on the {(onHost ? "host" : "guest")}", clean, s, "HitAsAChargedOneWasPutOn");
                }
        }

        // clear-view-versus-4p 2027-01-02_05-06-31, 73.6 s: the guest's own nova went off and was taken back; the host's was hit before it had, in a long frame. Times in ms, from the guest's cast on.
        [Test]
        private static void TheGuestsOwnWentOffAndWasTakenBack()
        {
            foreach (var (what, slot, goneMs, was, of, frameMs, hostEnds, clean) in new[]
            {
                ("73.6 s", "1", 168, "1", "UseShockNova", 81, 178, true), ("another wizard's", "2", 168, "1", "UseShockNova", 81, 178, false), ("its nova stayed", "1", -1, "1", "UseShockNova", 81, 178, false),
                ("there was none to take back", "1", 168, "0", "UseShockNova", 81, 178, false), ("another cast was taken back", "1", 168, "1", "UseWaterBall", 81, 178, false),
                ("taken back long before the blow", "1", 110, "1", "UseShockNova", 81, 178, false), ("no long frame on the host", "1", 168, "1", "UseShockNova", 0, 178, false),
                ("held for longer than that frame", "1", 168, "1", "UseShockNova", 81, 260, false),
            })
            {
                var s = With("Idle");
                string body = "w" + slot;
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    side.RemoveAll(e => e.Kind == "wst" && e.Key == slot || e.Kind == "pic" && e.Key == body);
                    for (int i = 0; i < 8; i++) side.Add(New(43.5 + i * 0.6, "pic", body, "GroundSlamDown", "0.00", "1.00", "500", "500", "0.00", "500"));
                }
                void Add(List<Ev> side, double ms, string kind, string key, params string[] f) => side.Add(New(50 + ms / 1000, kind, key, f));
                Add(s.Guest, 0, "wst", slot, "UseShockNova", "UseShockNova");
                Add(s.Guest, 35, "pic", body, "GroundSlamDown", "0.00", "0.03", "17", "32", "0.00", "500");
                if (goneMs >= 0) Add(s.Guest, goneMs, "gone", body, "ShockNova", of, "0.17", was);
                Add(s.Guest, 168, "wst", slot, "Hurt", "-");
                Add(s.Guest, 169, "pic", body, "GroundSlamDown", "0.30", "0.43", "117", "134", "0.00", "500");
                Add(s.Host, 42, "wst", slot, "UseShockNova", "UseShockNova");
                Add(s.Host, 144, "pic", body, "GroundSlamDown", "0.00", "0.03", "17", "99", "0.00", "500");
                Add(s.Host, hostEnds - 6, "wst", slot, "Hurt", "-");
                Add(s.Host, hostEnds, "pic", body, "GroundSlamDown", "0.00", "0.00", (hostEnds - 97).ToString(), (hostEnds - 144).ToString(), "0.00", "500");
                if (frameMs > 0) Add(s.Host, 172, "feel", "-", "hitchMs", frameMs.ToString());
                Check(what, clean, s, "HitAsAChargedOneWasPutOn");
            }
        }

        // clear-view-4p+fps120 2027-01-01_23-23-04, 63.1 s: the picture went for some frames before the cast put it back and held it.
        [Test]
        private static void WhatWentOnBeforeAHoldIsNoHold()
        {
            foreach (var (what, before, beforeMs, to, ms, frameMs, clean) in new[]
            {
                ("63.1 s", "0.05", 27, "1.05", 457, 0, true), ("51.4 s", "0.09", 45, "1.05", 457, 0, true), ("it had stood before already", "0.00", 27, "1.05", 457, 0, false),
                ("63.3 s", "0.05", 24, "0.87", 345, 59, true), ("no long frame at its end", "0.05", 24, "0.87", 345, 0, false), ("further off than that frame", "0.05", 24, "0.80", 310, 59, false),
                ("it was not held here", "0.05", 27, "1.05", 375, 0, false), ("held for 62 ms longer", "0.05", 27, "1.05", 520, 0, false),
            })
            {
                var s = With("GroundSlamDown");
                foreach (var side in new[] { s.Host, s.Guest }) side.Add(New(49.95, "wst", "0", "UseShockNova", "UseShockNova"));
                s.Host.Add(Picture(49.96, "GroundSlamDown", "0.00", "0.07", 36));
                s.Guest.Add(Picture(50 - beforeMs / 1000.0, "GroundSlamDown", "0.00", before, beforeMs));
                s.Host.Add(Picture(50, "GroundSlamDown", "0.00", "1.00", 433));
                s.Guest.Add(Picture(50, "GroundSlamDown", "0.30", to, ms));
                s.Host.Add(New(50.433, "wst", "0", "Idle", "-"));
                s.Guest.Add(New(50 + ms / 1000.0, "wst", "0", "Idle", "-"));
                if (frameMs > 0) s.Guest.Add(New(50 + ms / 1000.0, "feel", "-", "hitchMs", frameMs.ToString()));
                Check(what, clean, s, "HeldAsLong");
            }
        }

        // clear-view-versus-4p+fps120 2027-01-02_02-21-00, 50.2 s: the own first drawing lasted 8 ms, too short for the recorder to tell that the cast put the picture back, so there it is one picture.
        // after: ms from the cast to the picture on the guest; letGo: ms from its cast until it was put on. The host's: 82.
        [Test]
        private static void APictureFromTheCastOnWasPutBackUnseen()
        {
            foreach (var (what, skill, after, letGo, to, clean) in new[]
            {
                ("as in the run", "UseShockNova", 4, 118, 1.02, true), ("another that is charged", "UseCoiledVine", 4, 118, 1.02, true), ("held for 58 ms longer", "UseShockNova", 4, 140, 1.02, false),
                ("held for 200 ms longer", "UseShockNova", 4, 282, 1.02, false), ("it came long after the cast", "UseShockNova", 40, 118, 1.02, false), ("it ended elsewhere", "UseShockNova", 4, 118, 0.80, false),
                ("one that is not held", "UseWaterArcBasic", 4, 118, 1.02, false),
            })
                foreach (bool onHost in new[] { false, true })
                {
                    var s = With("GroundSlamDown");
                    var (one, two) = onHost ? (s.Host, s.Guest) : (s.Guest, s.Host);
                    one.Add(New(49.942, "wst", "0", skill, skill));
                    two.Add(New(50, "wst", "0", skill, skill));
                    double over = 49.942 + (letGo + (to - 0.3) * 500) / 1000;
                    int ms = (int)Math.Round((over - 49.942) * 1000) - after;
                    one.Add(Picture(49.942 + after / 1000.0, "GroundSlamDown", "0.00", Session.N(to), ms));
                    one.Add(New(over, "wst", "0", "Idle", "-"));
                    two.Add(New(50.061, "pic", "w0", "GroundSlamDown", "0.00", "0.03", "13", "56", "0.00", "500"));
                    two.Add(New(50.437, "pic", "w0", "GroundSlamDown", "0.30", "1.01", "364", "376", "0.00", "500"));
                    two.Add(New(50.437, "wst", "0", "Idle", "-"));
                    Check($"{what}, in one piece on the {(onHost ? "host" : "guest")}", clean, s, "PutOnAsItWasLetGo");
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
