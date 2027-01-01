// The slide at the end of a dash that only one screen comes to (Slides.cs), and when a long frame was over (Recording.HeldUp).
using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    internal static class SlidesTests
    {
        private static Ev New(double at, string kind, string key, params string[] fields) => new Ev { T = Session.T0 + (long)Math.Round(at * 1000), Kind = kind, Key = key, F = fields };

        private static void Check(string what, bool clean, string rule, string slot, (double At, string State)[] host, (double At, string State)[] guest, Action<Session> more)
        {
            var s = new Session();
            foreach (var (side, states) in new[] { (s.Host, host), (s.Guest, guest) })
            {
                side.RemoveAll(e => e.Kind == "slow" || (e.Kind == "wst" && e.Key == slot || e.Kind == "pic" && e.Key == "w" + slot) && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 53000);
                foreach (var (at, state) in states) side.Add(New(at, "wst", slot, state, state.EndsWith("Dash") ? state : "-"));
            }
            more(s);
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            var found = c.Mismatches.Where(m => m.Kind == "wst").Select(m => m.Text).ToList();
            T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
            T.Check(c.Excused.Any(e => e.Rule == rule) == clean, $"{what}: {rule} counted");
        }

        // relics-duel-10 2026-12-30_00-00-35, 143.0 s: the host's wizard slid for one frame of 51 ms and fell; the copy began its dash 231 ms late, behind a frame of 219, and fell out of it.
        [Test]
        private static void ASlideOfOneFrameIntoAPitMayBeMissing()
        {
            foreach (var (what, slot, slideMs, hostFrame, guestFrame, off, fellLate, clean) in new[]
            {
                ("as recorded", "0", 51, 51, 219, 0.0, 72, true), ("no long frame, seen for three", "0", 51, 0, 219, 0.0, 72, false), ("it fell elsewhere", "0", 51, 51, 219, 0.8, 72, false),
                ("it fell much later", "0", 51, 51, 219, 0.0, 180, false), ("the dash began as late without a long frame", "0", 51, 51, 0, 0.0, 72, false),
                ("the own wizard", "1", 51, 51, 219, 0.0, 72, false),
            })
                Check(what, clean, "SlideThatOneScreenSkipped", slot, new[] { (49.0, "Idle"), (50.0, "Dash"), (50.159, "PlayerSlide"), (50.159 + slideMs / 1000.0, "Fall"), (51.5, "Idle") },
                    new[] { (49.0, "Idle"), (50.231, "Dash"), (50.21 + fellLate / 1000.0, "Fall"), (51.5, "Idle") }, s =>
                {
                    foreach (var (side, x) in new[] { (s.Host, 5.0), (s.Guest, 5.0 + off) })
                    {
                        side.RemoveAll(e => e.Kind == "wiz" && e.Key == slot && e.T > Session.T0 + 50150 && e.T < Session.T0 + 51500);
                        side.Add(New(50.42, "wiz", slot, Session.N(x), "4.00", "100", "Fall", "1"));
                    }
                    if (hostFrame > 0) s.Host.Add(New(50.211, "feel", "-", "hitchMs", hostFrame.ToString()));
                    if (guestFrame > 0) s.Guest.Add(New(50.225, "feel", "-", "hitchMs", guestFrame.ToString()));
                });
        }

        // moments-random 2026-12-29_08-45-55, 64.6 s: slow motion began 35 ms into the slide on the host and 30 ms before the end of the dash on the guest, and lasted until the blow.
        [Test]
        private static void ADashThatSlowMotionHeldNeverCameToItsSlide()
        {
            foreach (var (what, onGuest, slow, dashFrom, blow, clean) in new[]
            {
                ("as recorded", false, true, 50.030, "Hurt", true), ("the other way round", true, true, 50.030, "Hurt", true), ("no slow motion", false, false, 50.030, "Hurt", false),
                ("it had dashed long enough", false, true, 49.940, "Hurt", false), ("something else came next", false, true, 50.030, "Fall", false),
            })
            {
                var slid = new[] { (49.0, "Idle"), (50.0, "FlameShieldDash"), (50.150, "PlayerSlide"), (50.548, "Hurt"), (51.5, "Idle") };
                var dashed = new[] { (49.0, "Idle"), (dashFrom, "FlameShieldDash"), (50.560, blow), (51.5, "Idle") };
                Check(what, clean, "SlideThatOneScreenSkipped", "0", onGuest ? dashed : slid, onGuest ? slid : dashed, s =>
                {
                    if (!slow) return;
                    foreach (var side in new[] { s.Host, s.Guest })
                    {
                        side.Add(New(side == s.Host == onGuest ? 50.150 : 50.185, "slow", "-", "1"));
                        side.Add(New(50.9, "slow", "-", "0"));
                    }
                });
            }
        }

        // relics-duel-10 2026-12-30_00-00-35, 142.9 s. The rows as they were written, the clock less 142 s.
        [Test]
        private static void ALongFrameWasOverBeforeTheNextOneBegan()
        {
            double Held(params (int At, double Ms)[] frames)
            {
                var s = new Session();
                s.Guest.RemoveAll(e => e.Kind == "feel" && e.F[0] == "hitchMs");
                foreach (var (at, ms) in frames) s.Guest.Add(New(50 + at / 1000.0, "feel", "-", "hitchMs", Session.N(ms)));
                s.Guest.ByTime();
                return Recording.Parse(s.GuestText(), "guest").HeldUp(Session.T0 + 50766, Session.T0 + 50910);
            }
            T.Check(Held((909, 74.87), (1038, 219.06), (1159, 78.94), (1184, 117.49), (1242, 53.02)) >= 140, "the picture lay in it with all but 3 of its 144 ms");
            T.Check(Held((1038, 219.06)) is > 90 and < 92, "nothing says that it was over sooner");
            T.Check(Held((909, 74.87), (1038, 219.06)) is > 140 and <= 144, "the row of the frame before it, 129 ms sooner, cannot lie in the middle of a frame of 219 ms: it was over by then");
            T.Check(Held((909, 74.87), (1159, 78.94), (1184, 117.49), (1242, 53.02)) < 76, "without that frame the others do not explain it");
            T.Check(Held() == 0, "no long frame");
        }

        // spells-lightning 2026-12-30_13-36-15, 276.5 s: the host's wizard was 35 ms into its Thunder Drop as the guest's Lightning Fist slowed the time down, on the guest it came 30 ms after that.
        [Test]
        private static void ALeapThatBeganAsTimeSlowedDownMayBeBehind()
        {
            foreach (var (what, leap, leapThere, whose, slowHost, slowGuest, ahead, landsOff, clean) in new[]
            {
                ("as recorded", "UseThunderDrop", "UseThunderDrop", "1", 35, -30, 1.76, 0.0, true),
                ("a run that ends in a stop", "Run", "Run", "1", 35, -30, 1.76, 0.0, false),
                ("another leap on the guest", "UseThunderDrop", "UseChaosDrop", "1", 35, -30, 1.76, 0.0, false),
                ("its own signature", "UseThunderDrop", "UseThunderDrop", "0", 35, -30, 1.76, 0.0, false),
                ("nobody's signature", "UseThunderDrop", "UseThunderDrop", "-", 35, -30, 1.76, 0.0, false),
                ("slow after the leap on both", "UseThunderDrop", "UseThunderDrop", "1", 35, 20, 1.76, 0.0, false),
                ("slow before the leap on both", "UseThunderDrop", "UseThunderDrop", "1", -10, -30, 1.76, 0.0, false),
                ("it lands elsewhere", "UseThunderDrop", "UseThunderDrop", "1", 35, -30, 1.76, 1.0, false),
                ("further than it can fly in that time", "UseThunderDrop", "UseThunderDrop", "1", 35, -30, 3.0, 0.0, false),
                ("less time at full pace", "UseThunderDrop", "UseThunderDrop", "1", 10, -30, 1.76, 0.0, false),
            })
            {
                var s = new Session();
                foreach (var (side, cast, slow, first, off) in new[] { (s.Host, leap, slowHost, ahead, 0.0), (s.Guest, leapThere, slowGuest, 0.02, landsOff) })
                {
                    side.RemoveAll(e => (e.Kind == "slow" || (e.Kind == "wst" || e.Kind == "wiz") && e.Key == "0") && e.T >= Session.T0 + 48000 && e.T < Session.T0 + 54000);
                    side.Add(New(48, "wst", "0", "Idle", "-"));
                    side.Add(New(50, "wst", "0", cast, cast));
                    side.Add(New(51.3, "wst", "0", "Idle", "-"));
                    if (whose != "-") side.Add(New(50 + slow / 1000.0 - 0.002, "wst", whose, "UseLightningFist", "UseLightningFist", "signature"));
                    side.Add(New(50 + slow / 1000.0, "slow", "-", "1"));
                    side.Add(New(50.88, "slow", "-", "0"));
                    void At(double t, double x, string state, double y = 38) => side.Add(New(t, "wiz", "0", Session.N(x), Session.N(y), "500", state, "1"));
                    for (int i = 0; i < 20; i++) At(48 + i * 0.1, -7.75, "Idle");
                    At(50.001, -7.75, cast);
                    for (int i = 0; i < 7; i++) At(50.05 + i * 0.1, -7.75 + first + i * 0.02, cast);
                    for (int i = 0; i < 5; i++) At(50.8 + i * 0.1, -2.25 + off, cast, i < 3 ? 38 : side == s.Host ? 37.5 : 37.9); // a body pushes it aside, on one screen sooner
                    for (int i = 0; i < 27; i++) At(51.31 + i * 0.1, -2.25, "Idle", 37.5);
                }
                s.Host.ByTime();
                s.Guest.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                var found = c.Mismatches.Where(m => m.Kind == "wiz").Select(m => m.Text).ToList();
                T.Check(found.Count == 0 == clean, $"{what}: clean should be {clean}: {string.Join(" | ", found)}");
                T.Check(c.Excused.Any(e => e.Rule == "LeaptAsTimeSlowedDown") == clean, $"{what}: LeaptAsTimeSlowedDown counted");
            }
        }
    }
}
