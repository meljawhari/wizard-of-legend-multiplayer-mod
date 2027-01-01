// Falls into a pit (Falls.cs), and the dust of a slide that ends there.
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class FallsTests
    {
        private static Ev New(double at, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + (long)System.Math.Round(at * 1000), Kind = kind, Key = key, F = fields };

        private static Comparer Compared(Session s)
        {
            s.Host.ByTime();
            s.Guest.ByTime();
            return new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
        }

        private static Session Falling(params (bool OnHost, string Slot, double At)[] falls)
        {
            var s = new Session();
            foreach (var side in new[] { s.Host, s.Guest })
            {
                side.RemoveAll(e => e.Kind is "wst" or "pic" && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                foreach (var (onHost, slot, at) in falls.Where(f => f.OnHost == (side == s.Host)))
                {
                    side.Add(New(at, "wst", slot, "Fall", "-"));
                    side.Add(New(at, "snd", "9" + slot + at, "Fall", "3.00", slot == "0" ? "4.00" : "4.30", "1", "0", "0", "-1.00", "1.00"));
                }
            }
            return s;
        }

        // relics-duel-11 2026-12-29_22-56-13, 18.9 s
        [Test]
        private static void AFallThatALongPictureEndsNeverGoesBelowTheFloor()
        {
            foreach (var (what, picture, ends, hostState, sign, clean) in new[]
            {
                ("as recorded", 193, 0.395, "Fall", "Layer.SubFloor", true), ("no long picture", 17, 0.395, "Fall", "Layer.SubFloor", false), ("it did not fall there", 193, 0.395, "Idle", "Layer.SubFloor", false),
                ("the picture began when it was below", 100, 0.395, "Fall", "Layer.SubFloor", false), ("the picture was over before the fall", 150, 0.300, "Fall", "Layer.SubFloor", false),
                ("another layer", 193, 0.395, "Fall", "Layer.Air", false),
            })
            foreach (bool guestStood in new[] { false, true })
            {
                var s = Falling((!guestStood, "1", 50), (guestStood, "1", 50.057));
                var (without, with) = guestStood ? (s.Guest, s.Host) : (s.Host, s.Guest);
                if (hostState != "Fall")
                {
                    without.RemoveAll(e => e.Kind is "wst" or "snd" && e.F[0] == "Fall");
                    without.Add(New(50, "wst", "1", hostState, "-"));
                }
                without.Add(New(50 + ends, "feel", "-", "hitchMs", picture.ToString()));
                with.Add(New(50.424, "sign", "w1", sign, "1.00"));
                with.Add(New(51.9, "sign", "w1", sign, "0.00"));
                var c = Compared(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "sign") != clean, $"{what}, {(guestStood ? "guest" : "host")}: clean should be {clean}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "sign").Select(m => m.Text))}");
                T.Check(c.Excused.Any(e => e.Rule == "FellInOneLongPicture") == clean, $"{what}: by its own rule");
            }
        }

        // memory-floors 2026-12-30_06-20-16, 132.67 s of the recording. Until FALLENASKILLED only the host's wizard fell once more, and the comparison let that be.
        [Test]
        private static void WhoDiesAsItFallsFallsOnceMoreOnBoth()
        {
            foreach (bool guestToo in new[] { true, false })
            {
                var s = Falling((true, "1", 50), (true, "1", 50.389));
                s.Host.RemoveAll(e => e.Kind == "snd" && e.F[0] == "Fall");
                s.Host.Add(New(50.388, "wst", "1", "Dead", "-"));
                s.Host.Add(New(50.754, "wst", "1", "Dead", "-"));
                s.Guest.Add(New(50.033, "wst", "1", "Fall", "-"));
                if (guestToo) s.Guest.Add(New(50.42, "wst", "1", "Dead", "-"));
                if (guestToo) s.Guest.Add(New(50.421, "wst", "1", "Fall", "-"));
                s.Guest.Add(New(50.763, "wst", "1", "Dead", "-"));
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                T.Check(c.Mismatches.Any(m => m.Kind == "wst") != guestToo, $"the guest's fell once more: {guestToo}: {string.Join(" | ", c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text))}");
            }
        }

        // memory-floors 2027-01-01_08-22-13, 33.5 s
        [Test]
        private static void TheStickLetGoAsItLandsIsAStepOnTheHostOnly()
        {
            foreach (var (what, slot, began, ended, guestLanded, clean) in new[]
            {
                ("as recorded", "1", 50.215, 50.265, 50.212, true), ("a walk", "1", 50.215, 50.5, 50.212, false), ("later than the landing", "1", 50.3, 50.35, 50.212, false),
                ("the host's own wizard", "0", 50.215, 50.265, 50.212, false), ("the guest's landed much later", "1", 50.215, 50.265, 50.35, false),
                ("the guest's never flew", "1", 50.215, 50.265, 0, false),
            })
            {
                var s = Falling();
                s.Host.Add(New(50, "wst", slot, "TeleToLoc", "-"));
                s.Host.Add(New(50.199, "wst", slot, "Idle", "-"));
                s.Host.Add(New(began, "wst", slot, "Run", "-"));
                s.Host.Add(New(ended, "wst", slot, "Idle", "-"));
                if (guestLanded > 0) s.Guest.Add(New(50.003, "wst", slot, "TeleToLoc", "-"));
                s.Guest.Add(New(guestLanded > 0 ? guestLanded : 50.212, "wst", slot, "Idle", "-"));
                var c = Compared(s);
                T.Check(c.Excused.Any(e => e.Rule == "SteppedAsItLanded") == clean, $"{what}: by its own rule");
                T.Check(c.Mismatches.Any(m => m.Kind == "wst") != clean, what + ": " + string.Join(" | ", c.Mismatches.Select(m => m.Text)));
            }
        }

        // relics-duel-16 2026-12-29_23-03-28, 64.4 s: two fell 50 ms after one another on the host, whose game played one sound for both, and 66 ms on the guest.
        [Test]
        private static void TwoWizardsThatFallAreNoSoundPlayedTwice()
        {
            var two = Falling((true, "0", 50), (true, "1", 50.05), (false, "0", 50.013), (false, "1", 50.079));
            two.Host.RemoveAll(e => e.Kind == "snd" && e.Key.StartsWith("91"));
            var c = Compared(two);
            T.Check(!c.Warnings.Any(w => w.Contains("sound Fall")) && !c.Mismatches.Any(m => m.Kind == "snd"), "two wizards, one sound on the host: " + string.Join(" / ", c.Warnings));

            var one = Falling((true, "1", 50), (false, "1", 50.013), (false, "1", 50.2));
            c = Compared(one);
            T.Check(c.Mismatches.Any(m => m.Kind == "snd" && m.Text.Contains("wizard in slot 1 fell into a pit twice")), "one wizard that fell twice here: " + string.Join(" / ", c.Mismatches.Select(m => m.Text)));

            c = Compared(Falling((true, "1", 50), (true, "1", 50.2), (false, "1", 50.013), (false, "1", 50.213)));
            T.Check(!c.Mismatches.Any(m => m.Text.Contains("twice")), "it fell twice on both");

            c = Compared(Falling((true, "1", 50), (true, "1", 51.4), (false, "1", 50.013), (false, "1", 51.413)));
            T.Check(!c.Mismatches.Any(m => m.Text.Contains("twice")), "a fall after it was back");
        }

        // relics-duel-14 2026-12-29_23-03-07, 82.4 s: the copy was 0.8 units past the edge for one picture, and then where the host's had fallen.
        [Test]
        private static void ACopyThatFlewPastTheEdgeForAPictureFellAtTheSameSpot()
        {
            foreach (var (what, settles, clean) in new[] { ("as recorded", 9.5, true), ("it stayed past the edge", 10.3, false) })
            {
                var s = new Session();
                foreach (var side in new[] { s.Host, s.Guest })
                {
                    bool guests = side == s.Guest;
                    side.RemoveAll(e => e.Kind == "cos" && e.F[0] == "DustEmitter" || e.Kind is "wiz" or "wst" or "pic" && e.Key.TrimStart('w') == "0" && e.T > Session.T0 + 49900 && e.T < Session.T0 + 51500);
                    foreach (var (ms, x, state) in guests ? new[] { (-50, 5.0, "Idle"), (0, 5.0, "Dash"), (140, 8.6, "Dash"), (162, 10.3, "Fall"), (180, settles, "Fall"), (600, settles, "Fall"), (900, settles, "Idle") }
                        : new[] { (-50, 5.0, "Idle"), (0, 5.0, "Dash"), (130, 9.5, "PlayerSlide"), (147, 9.5, "Fall"), (600, 9.5, "Fall"), (900, 9.5, "Idle") })
                        side.Add(New(50 + ms / 1000.0, "wiz", "0", Session.N(x), "5.00", "100", state, "1"));
                    foreach (var (ms, state) in guests ? new[] { (12, "Dash"), (160, "Fall"), (900, "Idle") } : new[] { (0, "Dash"), (130, "PlayerSlide"), (147, "Fall"), (900, "Idle") })
                        side.Add(New(50 + ms / 1000.0, "wst", "0", state, "-"));
                }
                s.Host.Add(New(50.14, "cos", "901", "DustEmitter", "9.50", "5.00"));
                var c = Compared(s);
                T.Check(c.Mismatches.Any(m => m.Kind == "cos") != clean, $"{what}: clean should be {clean}");
            }
        }
    }
}
