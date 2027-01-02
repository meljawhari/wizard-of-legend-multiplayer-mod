using System;
using System.Collections.Generic;
using System.Linq;

namespace SyncCompare.Tests
{
    // What a refused cast leaves on the guest's screen (Refused.cs). The times are ms after the host began to hold the press; the guest pressed at 20.
    internal static class RefusedTests
    {
        private const int At = 50000, Press = 20, Blow = 600, Word = 620;
        private const string Skill = "UseWaterBall";

        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + At + (long)ms, Kind = kind, Key = key, F = f };

        // The guest's own wizard (slot 1) stands still for these seconds, casts at 20 and is stunned at 600.
        private static Comparer Run(Action<List<Ev>, List<Ev>> add, string scenario = "refused-sweep-water", bool blow = true, bool cast = true, int trip = 0)
        {
            var s = new Session(0) { TripMs = trip };
            foreach (var (screen, onHost) in new[] { (s.Host, true), (s.Guest, false) })
            {
                screen.RemoveAll(e => Math.Abs(e.T - Session.T0 - At) < 6000 && (e.Key is "1" or "w1" && e.Kind is "wiz" or "wst" or "pic" or "move" or "hp"
                    || e.Kind is "prj" && e.F[0] == "w1" || e.Kind is "cos" or "slow"));
                for (int ms = -5900; ms < 6000; ms += 100) screen.Add(New(ms, "wiz", "1", "0.00", "38.00", "100", "Idle", "1"));
                screen.Add(New(-5900, "wst", "1", "Idle", "-"));
                if (onHost)
                {
                    screen.Add(New(0, "apart", "press", "1", "1"));
                    screen.Add(New(Blow, "apart", "press", "1", "0"));
                }
                else if (cast) screen.Add(New(Press, "wst", "1", Skill, Skill));
                if (blow) screen.Add(New(onHost ? Blow : Blow + 5, "wst", "1", "Hurt", "-"));
                screen.Add(New(Blow + 300, "wst", "1", "Idle", "-"));
            }
            add(s.Host, s.Guest);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            string Named(string text) => string.Join("\n", text.Split('\n').Select(l =>
            {
                var p = l.Split('\t');
                if (p.Length > 7 && p[1] == "hdr") p[7] = scenario;
                return string.Join("\t", p);
            }));
            return new Comparer(Recording.Parse(Named(s.HostText()), "host"), Recording.Parse(Named(s.GuestText()), "guest"), Rules.Load());
        }

        private static List<string> Told(Comparer c) => c.Mismatches.Where(m => Math.Abs(m.T - Session.T0 - At) < 5500).Select(m => $"{m.Kind} {m.Text}").ToList();

        private static void None(string what, Comparer c) => T.Check(Told(c).Count == 0, $"{what}: {string.Join(" | ", Told(c))}");

        private static void Says(string what, Comparer c, params string[] parts)
        {
            var told = Told(c);
            T.Check(told.Count > 0 && Array.TrueForAll(parts, p => told.Exists(t => t.Contains(p))), $"{what}: {string.Join(" | ", told)}");
        }

        // One thing of each kind, as the cast makes it.
        private static readonly (string What, Func<double, Ev> Make)[] Things =
        {
            ("attack", t => New(t, "atk", "700", "w1", Skill, "0.00", "40.00")),
            ("projectile WaterBall", t => New(t, "prj", "700", "w1", "WaterBall", "0.00", "40.00")),
            ("effect WaterHitEffect", t => New(t, "cos", "700", "WaterHitEffect", "0.00", "39.00")),
            ("sound AquaWhoosh", t => New(t, "snd", "700", "AquaWhoosh", "0.00", "39.00", "1", "0", "0")),
            ("minion", t => New(t, "min", "16400", "WaterMinionPlayer1", "0.00", "39.00")),
            ("warning", t => New(t, "warn", "700", "-", "CastingCircle", "0.00", "41.00")),
        };

        private static Ev Heard(double t) => New(t, "snd", "9", "Step", "0.00", "0.00", "1", "0", "0"); // else sounds are not compared

        // moments-versus 2026-12-28_12-30-43, 72.2 and 210.3 s.
        [Test]
        private static void TheGridHoldsPressesTheSameWay()
        {
            var thing = Things[2];
            Comparer Thing(string scenario) => Run((host, guest) => guest.Add(thing.Make(Press + 5)), scenario);
            foreach (string scenario in new[] { "moments", "moments-3", "moments-rooms", "moments-versus", "moments-random-refused" }) None(scenario, Thing(scenario));
            foreach (string scenario in new[] { "moments-random", "moments-random-versus", "relics-water" }) Says(scenario, Thing(scenario), "WaterHitEffect");
        }

        [Test]
        private static void OverALongLineTheWordComesLater()
        {
            Comparer Late(double at, int trip) => Run((host, guest) => guest.Add(Things[2].Make(at)), "moments-versus", trip: trip);
            None("0.18 s after the blow, 200 ms there and back", Late(Blow + 180, 230));
            Says("the same on one computer", Late(Blow + 180, 30), "WaterHitEffect");
            Says("0.3 s after the blow", Late(Blow + 300, 230), "WaterHitEffect");
        }

        // moments 2026-12-28_12-33-32, 212.5 s: ice met the press.
        [Test]
        private static void IceDeathAndAFallRefuseAPressAsWell()
        {
            Comparer Met(string state) => Run((host, guest) =>
            {
                foreach (var screen in new[] { host, guest })
                    foreach (var e in screen.Where(e => e.Kind == "wst" && e.Key == "1" && e.F[0] == "Hurt" && Math.Abs(e.T - Session.T0 - At - Blow) < 50)) e.F[0] = state;
                guest.Add(Things[2].Make(Press + 5));
            }, "moments");
            foreach (string state in new[] { "Frozen", "Dead", "Fall" }) None(state, Met(state));
            Says("nothing took it out of its cast", Met("Run"), "WaterHitEffect");
        }

        [Test]
        private static void TheSecondPressOfACellIsRefusedWithoutABlow()
        {
            // The first one of the cell was held as well.
            Comparer Cell(string name, bool first) => Run((host, guest) =>
            {
                host.Add(New(-3000, "apart", "moment", "0", "1", name));
                if (first)
                {
                    host.Add(New(-2000, "apart", "press", "1", "1"));
                    host.Add(New(-1900, "apart", "press", "1", "0"));
                }
                host.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + At); // it stood all the time
                guest.Add(Things[2].Make(Press + 5));
            }, "moments-versus", blow: false);
            None("the test refused it", Cell("steps-signature.press.blow.then-refused.guest", true));
            Says("another cell", Cell("steps-signature.press.blow.guest", true), Skill);
            Says("its first press", Cell("steps-signature.press.blow.then-refused.guest", false), Skill);
        }

        // moments-3 2026-12-28_23-26-28, 150.6 s: the press was held while the wizard of both screens still cast its signature, and the dash was not cut short.
        [Test]
        private static void ADashThatWasRefusedDuringASignatureIsLedBackInTime()
        {
            Comparer Dash(double homeMs, bool signature = true, string skill = "IceDash", double fromMs = 530) => Run((host, guest) =>
            {
                host.Add(New(-3000, "apart", "moment", "0", "1", "steps-signature.press.blow.then-refused.guest"));
                host.Add(New(-2000, "apart", "press", "1", "1"));
                host.Add(New(-1900, "apart", "press", "1", "0"));
                guest.RemoveAll(e => e.Kind == "wst" && e.F[0] == Skill);
                foreach (var screen in new[] { host, guest })
                {
                    screen.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + At + 100);
                    if (signature) screen.Add(New(5, "wst", "1", "SummonTumbleFist", "SummonTumbleFist"));
                }
                if (signature) host.Add(New(520, "wst", "1", "Idle", "-"));
                guest.Add(New(525, "wst", "1", skill, skill));
                guest.Add(New(680, "wst", "1", "Idle", "-"));
                foreach (var e in guest.Where(e => e.Kind == "wiz" && e.Key == "1" && e.T >= Session.T0 + At + fromMs && e.T < Session.T0 + At + homeMs)) e.F[0] = "5.30";
            }, "moments-3", blow: false);
            None("home soon", Dash(850));
            Says("it stayed there", Dash(1500), "guest shows it at (5.30");
            // moments-versus 2026-12-29_12-29-44, 174.6 s
            None("home soon after a leap", Dash(850, skill: "UseEarthJump"));
            Says("it stayed there after a leap", Dash(1500, skill: "UseEarthJump"), "guest shows it at (5.30");
            Says("the leap had not moved it", Dash(850, skill: "UseEarthJump", fromMs: 740), "guest shows it at (5.30");
        }

        // moments-versus 2027-01-01_05-29-38, 185.4 s: the slide that ends the refused dash raises dust on the way home, until 0.2 s after the word.
        [Test]
        private static void TheSlideHomeAfterARefusedDashRaisesDust()
        {
            Comparer Slide(double dustMs = 770, string dustX = "1.40", string after = "PlayerSlide", double slides = 680, double until = 930, string effect = "DustEmitter") => Run((host, guest) =>
            {
                host.Add(New(-3000, "apart", "moment", "0", "1", "steps-signature.press.blow.then-refused.guest"));
                host.Add(New(-2000, "apart", "press", "1", "1"));
                host.Add(New(-1900, "apart", "press", "1", "0"));
                host.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + At);
                guest.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + At);
                guest.Add(New(530, "wst", "1", "IceDash", "IceDash"));
                guest.Add(New(slides, "wst", "1", after, "-"));
                guest.Add(New(until, "wst", "1", "Idle", "-"));
                guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T >= Session.T0 + At + 530 && e.T < Session.T0 + At + 850);
                foreach (var (ms, x) in new[] { (560, "1.50"), (620, "3.00"), (680, "5.00"), (720, "3.20"), (770, "1.40"), (790, "0.60") }) guest.Add(New(ms, "wiz", "1", x, "38.00", "100", "PlayerSlide", "1"));
                guest.Add(New(dustMs, "cos", "701", effect, dustX, "38.00"));
            }, "moments-versus", blow: false);
            None("in the slide", Slide());
            Says("beside the wizard", Slide(dustX: "4.50"), "DustEmitter");
            Says("after the slide", Slide(dustMs: 960, dustX: "0.00"), "DustEmitter");
            Says("no slide", Slide(after: "Run"), "DustEmitter");
            Says("a slide that began later", Slide(slides: 760), "DustEmitter");
            Says("another effect", Slide(effect: "WaterHitEffect"), "WaterHitEffect");
        }

        // refused-sweep-earth 2026-12-29_12-52-25, 118.7 s: the host stood still in the frame of its blow, the leap had gone 4 units until the guest heard of it, and went home then.
        [Test]
        private static void ALeapThatABlowEndedGoesHomeFromWhereItWas()
        {
            Comparer Leap(params double[] after) => Run((host, guest) =>
            {
                guest.RemoveAll(e => e.Kind == "wst" && (e.F[0] == Skill || e.F[0] == "Hurt"));
                guest.Add(New(Press, "wst", "1", "UseEarthJump", "UseEarthJump"));
                guest.Add(New(Blow + 94, "wst", "1", "Hurt", "-"));
                guest.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + Blow - 150 && e.T < Session.T0 + At + Blow + 94 + 33 * after.Length);
                guest.Add(New(Blow - 80, "wiz", "1", "0.00", "39.74", "100", "UseEarthJump", "1"));
                for (int i = 0; i < after.Length; i++) guest.Add(New(Blow + 94 + 33 * i, "wiz", "1", "0.00", (38 + after[i]).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "100", "Hurt", "1"));
            }, "refused-sweep-earth");
            None("it goes home", Leap(3.96, 3.52, 2.6, 1.8, 0.49));
            Says("it stays there", Leap(3.96, 3.52, 3.52, 3.52, 3.52), "guest shows it at (0.00, 41.52)");
            Says("it goes on", Leap(3.96, 4.4, 4.9, 5.4, 6), "units from where the host had it");
            Says("it takes too long", Leap(3.96, 3.9, 3.8, 3.7, 3.6, 3.5, 3.4, 3.3, 3.2, 3.1), "units from where the host had it");
        }

        // moments-versus 2026-12-28_23-31-32, 182.9 s: the cast before it ended with a slide on both screens while the press was held.
        [Test]
        private static void ASlideIsNotTheRefusedCast()
        {
            Comparer Cell(string before, bool cast = true) => Run((host, guest) =>
            {
                host.Add(New(-3000, "apart", "moment", "0", "1", "steps-signature.press.blow.then-refused.guest"));
                host.Add(New(-2000, "apart", "press", "1", "1"));
                host.Add(New(-1900, "apart", "press", "1", "0"));
                host.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + At);
                foreach (var screen in new[] { host, guest }) screen.Add(New(Press - 5, "wst", "1", before, before));
                guest.Add(Things[2].Make(Press + 5));
            }, "moments-versus", blow: false, cast: cast);
            None("a slide just before", Cell("PlayerSlide"));
            None("a cast that the host has too", Cell("UseEarthJump")); // see ADashThatWasRefusedDuringASignatureIsLedBackInTime
            Says("a slide alone, and no cast was refused", Cell("PlayerSlide", false), "WaterHitEffect");
            Says("a cast that both have alone", Cell("UseEarthJump", false), "WaterHitEffect");
        }

        // moments-3 2026-12-28_13-36-38, 141.4 s: the refused press came in the middle of a cast. The guest's wizard is free only once, after both.
        [Test]
        private static void TheEndOfTheCastBeforeIsNotLeftOutWithTheRefusedOne()
        {
            Comparer Both(double guestFree) => Run((host, guest) =>
            {
                host.Add(New(-3000, "apart", "moment", "0", "1", "steps-signature.press.blow.then-refused.guest"));
                host.Add(New(-2000, "apart", "press", "1", "1"));
                host.Add(New(-1900, "apart", "press", "1", "0"));
                foreach (var screen in new[] { host, guest })
                {
                    screen.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.T > Session.T0 + At + 100);
                    screen.Add(New(-800, "wst", "1", "SummonTornado", "SummonTornado"));
                }
                host.Add(New(30, "wst", "1", "Idle", "-"));
                guest.Add(New(guestFree, "wst", "1", "Idle", "-"));
            }, "moments-versus", blow: false);
            None("one end for both", Both(90));
            Says("free much later than on the host", Both(1500), "Idle");
        }

        [Test]
        private static void TheRockOfTheLeapBurstsLater()
        {
            Comparer Burst(double at, string skill) => Run((host, guest) =>
            {
                guest.RemoveAll(e => e.Kind == "wst" && e.F[0] == Skill);
                guest.Add(New(Press, "wst", "1", skill, skill));
                guest.Add(New(at, "cos", "701", "RockMedDebrisEmitter", "0.00", "38.70"));
            });
            None("0.76 s after the press", Burst(Press + 762, "UseEarthJump"));
            Says("later", Burst(Press + 900, "UseEarthJump"), "RockMedDebrisEmitter");
            Says("of another arcana", Burst(Press + 762, "UseEarthDrill"), "RockMedDebrisEmitter");
        }

        [Test]
        private static void WhatTheRefusedCastMadeUntilTheWordIsLeftOut()
        {
            None("nothing made", Run((h, g) => { }));
            foreach (var (what, make) in Things)
            {
                Comparer With(double t, string scenario = "refused-sweep-water", bool blow = true, bool cast = true) =>
                    Run((h, g) => { h.Add(Heard(-3000)); g.Add(Heard(-3000)); g.Add(make(t)); }, scenario, blow, cast);
                None(what, With(Press + 5));
                None(what + ", in the last moment", With(Word));
                T.Check(With(Press + 5).Refused.LeftOut.Values.Sum() >= 1, what + ": counted");
                Says(what + ", before the press", With(Press - 60), what);
                Says(what + ", after the word", With(Blow + 200), what);
                Says(what + ", another test", With(Press + 5, "stun-edge"), what);
                Says(what + ", no blow came", With(Press + 5, blow: false), what);
                Says(what + ", the guest had not cast", With(Press + 5, cast: false), what);
            }
        }

        // cast-back-flak 2026-12-29_01-15-31, 12.4 s: the host's wizard casts too, slower, and is hit before it throws.
        [Test]
        private static void WhatAGuestShowsWhileTheTestSlowsTheHostsCastIsLeftOut()
        {
            Comparer With(Action<List<Ev>, List<Ev>> add, string scenario = "cast-back-flak", bool blow = true) => Run((h, g) =>
            {
                h.RemoveAll(e => e.Kind == "apart");
                h.Add(New(Press + 38, "wst", "1", Skill, Skill));
                h.Add(New(Press + 39, "apart", "cast", "1", "1"));
                h.Add(New(Blow + 15, "apart", "cast", "1", "0"));
                g.Add(New(Blow - 200, "wst", "1", "Idle", "-")); // its cast went on at full speed
                h.Add(Heard(-3000));
                g.Add(Heard(-3000));
                add(h, g);
            }, scenario, blow);
            None("nothing made", With((h, g) => { }));
            foreach (var (what, make) in Things)
            {
                None(what, With((h, g) => g.Add(make(Press + 90))));
                Says(what + ", before the cast", With((h, g) => g.Add(make(Press - 60))), what);
                Says(what + ", after the word", With((h, g) => g.Add(make(Blow + 250))), what);
                foreach (string ahead in new[] { "hammer", "hammer-versus", "swords", "nova", "combo-versus" }) None(what + ", " + ahead, With((h, g) => g.Add(make(Press + 90)), "cast-back-" + ahead));
                foreach (string other in new[] { "sword", "water", "spinner", "flak-early" }) Says(what + ", another test", With((h, g) => g.Add(make(Press + 90)), "cast-back-" + other), what);
                Says(what + ", no blow came", With((h, g) => g.Add(make(Press + 90)), blow: false), what);
            }
            Says("the wizard elsewhere", With((h, g) => { foreach (var at in g.FindAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + Press)) at.F[1] = "41.00"; }), "slot 1");

            // cast-back-storm 2026-12-30_11-14-12, 12.4 s: a row of swords every 33 ms, seven until the word. Without the repair it rains on for a second.
            foreach (string scenario in new[] { "cast-back-storm", "cast-back-storm-versus" })
                foreach (var (what, until, opens) in new[] { ("until the word", Blow, true), ("one row more", Blow + 250, false) })
                {
                    var c = With((h, g) =>
                    {
                        for (int at = Press + 20; at <= Blow; at += 33) Row(g, at);
                        if (until > Blow) Row(g, until);
                    }, scenario);
                    if (opens) None(scenario + ", swords " + what, c); else Says(scenario + ", swords " + what, c, "ChaosSwordLeft");
                }
            void Row(List<Ev> screen, int at)
            {
                screen.Add(New(at, "cos", (700 + at).ToString(), "ChaosSwordLeft", "0.00", "39.00", "2.00", "90", "4-4-4-4", "OverlayDoodad"));
                screen.Add(New(at, "snd", (2700 + at).ToString(), "ChaosPop", "0.00", "39.00", "1", "0", "0", "-1.00", "1.00"));
            }
        }

        // cast-back-nova 2026-12-30_12-32-44, 12.7 s: the host's cast was cut 25 ms after it began. cast-back-combo 12-34-48, 12.6 s: each fist took the guest's wizard along.
        [Test]
        private static void AShortCastIsFoundAndAFistCarriesItsWizard()
        {
            Comparer With(Action<List<Ev>, List<Ev>> add, string skill, int began = Press + 38, double carried = 0, double hosts = 0) => Run((h, g) =>
            {
                h.RemoveAll(e => e.Kind == "apart");
                foreach (var cast in g.FindAll(e => e.Kind == "wst" && e.F[0] == Skill)) (cast.T, cast.F[0], cast.F[1]) = (Session.T0 + At + Math.Max(Press, began - 50), skill, skill);
                h.Add(New(began, "wst", "1", skill, skill));
                h.Add(New(began + 1, "apart", "cast", "1", "1"));
                h.Add(New(Blow + 15, "apart", "cast", "1", "0"));
                h.Add(Heard(-3000));
                g.Add(Heard(-3000));
                foreach (var (screen, off) in new[] { (g, carried), (h, hosts) })
                    foreach (var at in screen.FindAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + Press + 50 && e.T <= Session.T0 + At + Blow)) at.F[1] = Session.N(38 + off);
                add(h, g);
            }, skill == "UseBlazingCombo" ? "cast-back-combo" : "cast-back-nova");
            var line = New(Blow - 20, "cos", "811", "LightningLine", "0.00", "39.00", "1.00", "90", "4-4-4-4", "Effect");
            None("lines of a nova that the host's never set off", With((h, g) => g.Add(line), "UseShockNova", Blow - 12));
            None("a fist took it three units along", With((h, g) => { }, "UseBlazingCombo", carried: -3.4));
            Says("a nova does not", With((h, g) => { }, "UseShockNova", carried: -3.4), "slot 1");
            Says("the host's went another way", With((h, g) => { }, "UseBlazingCombo", carried: -3.4, hosts: 3.4), "slot 1");
        }

        // last-cast 2026-12-30_06-49-01, 28.7 and 30.6 s: the test keeps the host's wizard in its cast until the guest's copy is past it.
        [Test]
        private static void WhoIsPastACastThatTheTestKeepsGoingMaySlide()
        {
            Comparer With(string next, string scenario, Action<List<Ev>, List<Ev>>? add = null, int at = Blow - 200) => Run((h, g) =>
            {
                h.RemoveAll(e => e.Kind == "apart");
                h.Add(New(Press + 38, "wst", "1", Skill, Skill));
                h.Add(New(Press + 39, "apart", "cast", "1", "1"));
                h.Add(New(Blow + 15, "apart", "cast", "1", "0"));
                g.Add(New(at, "wst", "1", next, "-"));
                h.Add(Heard(-3000));
                g.Add(Heard(-3000));
                add?.Invoke(h, g);
            }, scenario);
            foreach (string scenario in new[] { "last-cast", "last-cast-versus" })
            {
                None(scenario + ", slides", With("PlayerSlide", scenario));
                Says(scenario + ", does something else", With("Frozen", scenario), "Frozen");
                // 2026-12-30_07-47-55, 60.4 s: no blow, it dies in it.
                None(scenario + ", dies", With("PlayerSlide", scenario, (h, g) => { foreach (var hurt in h.Concat(g).Where(e => e.Kind == "wst" && e.Key == "1" && e.F[0] == "Hurt")) hurt.F[0] = "Dead"; }));
                // Arrows that both had and a stun broke: "gone" takes none away here. A volley that a guest never had is told all the same.
                void Volley(List<Ev> to) { for (int i = 0; i < 7; i++) to.Add(New(Press + 60, "prj", (900 + i).ToString(), "w1", "MultiShotArrow", "40.00", "0.00")); }
                None(scenario + ", both had the arrows", With("PlayerSlide", scenario, (h, g) =>
                {
                    Volley(h);
                    Volley(g);
                    for (int i = 0; i < 7; i++) g.Add(New(Blow + 20, "gone", "w1", "MultiShotArrow", "", ((Blow - 40 - Press) / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "1"));
                }));
                Says(scenario + ", only the host had them", With("PlayerSlide", scenario, (h, g) => Volley(h)), "MultiShotArrow");
            }
            Says("another test", With("PlayerSlide", "cast-back-sword"), "PlayerSlide");
        }

        // moments-3 2026-12-29_01-30-36, 83.1 s: the host's wizard was in its cast for one frame.
        [Test]
        private static void ACastThatABlowEndsInItsFirstFrameIsLikeARefusedOne()
        {
            Comparer With(Action<List<Ev>, List<Ev>> add, int castFor = 17) => Run((h, g) =>
            {
                h.RemoveAll(e => e.Kind == "wst" && e.Key == "1" && e.F[0] == "Hurt" && Math.Abs(e.T - Session.T0 - At - Blow) < 50);
                h.Add(New(Blow + 14, "wst", "1", Skill, Skill));
                h.Add(New(Blow + 14 + castFor, "wst", "1", "Hurt", "-"));
                h.Add(Heard(-3000));
                g.Add(Heard(-3000));
                add(h, g);
            }, "moments-3");
            foreach (var (what, make) in Things)
            {
                None(what, With((h, g) => g.Add(make(Press + 20))));
                Says(what + ", the host's cast went on for a while", With((h, g) => g.Add(make(Press + 20)), castFor: 60), what);
                Says(what + ", after the word", With((h, g) => g.Add(make(Blow + 300))), what);
            }
            void Leaps(List<Ev> g, int until)
            {
                foreach (var at in g.FindAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + Press && e.T < Session.T0 + At + until)) at.F[1] = "42.00";
            }
            None("the wizard leapt", With((h, g) => Leaps(g, Blow + 50)));
            Says("and stayed there", With((h, g) => Leaps(g, Blow + 900)), "slot 1");
        }

        // In a sweep the blow can be written down 22 to 24 ms before the hold is (the first cast of one).
        [Test]
        private static void ABlowWrittenShortlyBeforeTheHoldEndsRefusesTheCastToo()
        {
            var c = Run((h, g) =>
            {
                h.RemoveAll(e => e.Kind == "apart" && e.F[1] == "0");
                h.Add(New(Blow + 24, "apart", "press", "1", "0"));
                h.Add(Heard(-3000));
                g.Add(Heard(-3000));
                g.Add(Things[0].Make(Press + 5));
            });
            None("what the cast made", c);
            T.Check(c.Refused.Casts == 1, $"casts {c.Refused.Casts}");
        }

        // A blow after the host had cast refuses nothing: what differs is told.
        [Test]
        private static void ACastThatTheHostMadeWasNotRefused()
        {
            foreach (bool cast in new[] { true, false })
            {
                var c = Run((h, g) =>
                {
                    if (cast) h.Add(New(Press + 30, "wst", "1", Skill, Skill));
                    h.Add(Heard(-3000));
                    g.Add(Heard(-3000));
                    g.Add(Things[0].Make(Press + 5));
                });
                T.Check(c.Refused.Casts == (cast ? 0 : 1) && Told(c).Count > 0 == cast, $"the host cast: {cast}: {string.Join(" | ", Told(c))}");
            }
        }

        [Test]
        private static void TheBurstOfABallThatARefusedAquaBlitzNeverThrewIsTold()
        {
            // The mod lets such a ball go quietly (UnthrownBalls), so a burst in the corner of the room is a fault, whenever it comes.
            foreach (var (skill, x, y, t) in new[]
                     {
                         ("UseAquaBlitz", "0.00", "0.00", Press + 34), ("UseAquaBlitz", "0.00", "9.00", Press + 34),
                         (Skill, "0.00", "0.00", Press + 34), ("UseAquaBlitz", "0.00", "0.00", 1500), ("UseAquaBlitz", "0.00", "0.00", 4500),
                     })
            {
                var c = Run((h, g) =>
                {
                    g.Single(e => e.Kind == "wst" && e.Key == "1" && e.F[0] == Skill).F[0] = skill;
                    h.Add(Heard(-3000));
                    g.Add(Heard(-3000));
                    g.Add(New(t, "snd", "700", "WaterExplode", x, y, "1", "0", "0"));
                });
                T.Check(Told(c).Exists(m => m.Contains("WaterExplode")), $"{skill} at ({x}, {y}) after {t} ms: {string.Join(" | ", Told(c))}");
            }
        }

        [Test]
        private static void WhatIsNotOfThatWizardIsTold()
        {
            Says("another wizard's attack", Run((h, g) => g.Add(New(100, "atk", "700", "w0", Skill, "0.00", "40.00"))), "attack");
            Says("an enemy's shot", Run((h, g) => g.Add(New(100, "prj", "700", "e3", "Arrow", "0.00", "40.00"))), "projectile");
            Says("another's helper", Run((h, g) => g.Add(New(100, "min", "700", "WaterMinionPlayer2", "0.00", "40.00"))), "minion");
            Says("an effect far away", Run((h, g) => g.Add(New(100, "cos", "700", "WaterHitEffect", "0.00", "70.00"))), "effect");
        }

        // What both screens show stays in both, and what only the host shows is told.
        [Test]
        private static void WhatTheHostShowsTooIsCompared()
        {
            foreach (var (what, make) in Things)
            {
                var both = Run((h, g) => { h.Add(Heard(-3000)); g.Add(Heard(-3000)); h.Add(make(300)); g.Add(make(310)); });
                None(what + " on both", both);
                Says(what + " on the host only", Run((h, g) => { h.Add(Heard(-3000)); g.Add(Heard(-3000)); h.Add(make(300)); }), what);
            }
            // The blow, at a wizard that the refused dash had carried away.
            None("a flash elsewhere", Run((h, g) =>
            {
                h.Add(New(Blow, "cos", "1", "Flash.w1", "0.00", "38.00"));
                g.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + 100 && e.T < Session.T0 + At + Blow);
                for (int ms = 110; ms < Blow; ms += 100) g.Add(New(ms, "wiz", "1", "0.00", "44.00", "100", "Idle", "1"));
                g.Add(New(Blow + 5, "cos", "1", "Flash.w1", "0.00", "44.00"));
            }));
        }

        [Test]
        private static void ThePlaceCountsAgainFromTheWordOn()
        {
            Comparer Away(int from, int to) => Run((h, g) =>
            {
                g.RemoveAll(e => e.Kind == "wiz" && e.Key == "1" && e.T >= Session.T0 + At + from && e.T < Session.T0 + At + to);
                for (int ms = from; ms < to; ms += 100) g.Add(New(ms, "wiz", "1", "0.00", "44.00", "100", "Idle", "1"));
            });
            None("until the word", Away(100, Blow));
            Says("after it (Frost Surf, refused-sweep-water 2026-12-28_06-45-29, 169.5 s)", Away(Blow + 300, Blow + 700), "guest shows it at (0.00, 44.00)");
        }

        [Test]
        private static void ANumberMustBeBackAfterTheWord()
        {
            Comparer Level(string kind, string name, double back) => Run((h, g) =>
            {
                foreach (var screen in new[] { h, g }) screen.Add(New(-3000, kind, kind == "chg" ? "1" : "w1", name, "1.00"));
                g.Add(New(200, kind, kind == "chg" ? "1" : "w1", name, "2.00"));
                if (back > 0) g.Add(New(back, kind, kind == "chg" ? "1" : "w1", name, "1.00"));
            });
            foreach (var (kind, name) in new[] { ("num", "s.UseWaterBall.level"), ("sign", "Charged"), ("chg", Skill) })
            {
                None(kind + " back at the word", Level(kind, name, Word));
                None(kind + " back at the next look", Level(kind, name, Word + 250));
                Says(kind + " never back", Level(kind, name, 0), "host never had 2");
            }
        }

        [Test]
        private static void SlowMotionMustEndWithTheWord()
        {
            Comparer Slow(double until, double from = Press + 5) => Run((h, g) => { g.Add(New(from, "slow", "-", "1")); g.Add(New(until, "slow", "-", "0")); });
            None("over by then", Slow(Word));
            Says("goes on", Slow(Word + 860), "slowed down");
            Says("began two pictures before the press", Slow(Word, Press - 30), "slowed down");
        }

        // A storm of swords: each strike goes out in the frame in which it comes.
        [Test]
        private static void AStrikeThatIsTakenBackAtOnceIsLeftOut()
        {
            Comparer Strikes(int gone, double goneAt = 1500.5, string there = "1") => Run((h, g) =>
            {
                for (int i = 0; i < 3; i++) g.Add(New(1500, "atk", (700 + i).ToString(), "w1", Skill, "0.00", "40.00"));
                for (int i = 0; i < gone; i++) g.Add(New(goneAt, "gone", "w1", "AttackGeneric", Skill, "1.28", there));
            });
            None("each of three", Strikes(3));
            T.Check(Told(Strikes(2)).Count == 1, "one of three stayed: " + string.Join(" | ", Told(Strikes(2))));
            T.Check(Told(Strikes(3, 1600)).Count == 3, "taken back later");
            T.Check(Told(Strikes(3, there: "0")).Count == 3, "had ended by themselves");
        }

        // What goes out plays its end: a burst and a sound, in the moment in which it is gone and where it was.
        [Test]
        private static void TheEndOfWhatWasTakenBackIsLeftOut()
        {
            Comparer End(double t, int thing, double wentAt, string y = "39.50", double backAt = Word) => Run((h, g) =>
            {
                h.Add(Heard(-3000));
                g.Add(Heard(-3000));
                g.Add(Things[1].Make(Press + 5));
                if (backAt > 0) g.Add(New(backAt, "back", "w1", "WaterBall", "0.60", "there"));
                if (wentAt > 0) g.Add(New(wentAt, "went", "p700", "0.00", y));
                g.Add(Things[thing].Make(t));
            });
            foreach (int thing in new[] { 2, 3 })
            {
                None("its end", End(Word + 400, thing, Word + 400));
                T.Check(End(Word + 400, thing, Word + 400).Refused.LeftOutAfter.Values.Sum() == 1, "counted apart");
                None("the game ended it, and the mod had nothing to take back", End(Word + 400, thing, Word + 400, backAt: 0));
                None("taken back, in an older recording", End(Word + 60, thing, 0));
                Says("nothing ended then", End(Word + 400, thing, Word + 100), Things[thing].What);
                Says("it ended somewhere else", End(Word + 400, thing, Word + 400, "60.00"), Things[thing].What);
                Says("too late for an end", End(Word + 1700, thing, Word + 1700), Things[thing].What);
            }
            Says("a blow is no end", End(Word + 400, 0, Word + 400), "attack");
        }

        // Its record says that it began. Whether it went away again only "went" says.
        [Test]
        private static void WhatTheGuestDoesNotTakeBackIsTold()
        {
            foreach (int thing in new[] { 0, 1, 4 })
            {
                string key = thing == 0 ? "a700" : thing == 1 ? "p700" : "mWaterMinionPlayer1.16400";
                Comparer Went(double at, string of) => Run((h, g) =>
                {
                    g.Add(Things[thing].Make(Press + 5));
                    if (at > 0) g.Add(New(at, "went", of, "0.00", "40.00"));
                });
                None(Things[thing].What + " gone at the word", Went(Word + 20, key));
                None(Things[thing].What + " gone before it", Went(Press + 200, key));
                Says(Things[thing].What + " there for a second", Went(Word + 1000, key), Things[thing].What.Split(' ')[0], "was not taken back, it was there until");
                Says(Things[thing].What + " there to the end", Went(Word, "p1"), "was not taken back");
                var older = Went(0, key);
                None(Things[thing].What + ", an older recording", older);
                T.Check(older.Warnings.Exists(w => w.Contains("has no \"went\"")), "and that is a warning");
                // The one line for a frame of a second or more does not stand for what stays.
                var besideAFrame = Run((h, g) =>
                {
                    g.Add(Things[thing].Make(Press + 5));
                    g.Add(New(4000, "went", key, "0.00", "40.00"));
                    g.Add(New(1100, "feel", "-", "hitchMs", "1400.00"));
                });
                T.Check(besideAFrame.Mismatches.Exists(m => m.Text.Contains("was not taken back")), Things[thing].What + " beside a long frame");
            }
        }

        // The test lets the host's meter run out; a shield of the refused cast took the blow; the recorder writes an effect once in 0.1 s.
        [Test]
        private static void WhatOnlyTheHostShowsAtTheBlowNeedsItsCause()
        {
            Ev Sound(double t, string name) => New(t, "snd", "700", name, "0.00", "38.85", "1", "0", "0");
            Comparer AtBlow(Action<List<Ev>, List<Ev>> add) => Run((h, g) => { h.Add(Heard(-3000)); g.Add(Heard(-3000)); add(h, g); });
            None("the meter", AtBlow((h, g) => h.Add(Sound(Blow, "PlayerOverdriveExpire"))));
            Says("the meter at another time", AtBlow((h, g) => h.Add(Sound(Blow - 200, "PlayerOverdriveExpire"))), "PlayerOverdriveExpire");
            void Struck(List<Ev> h)
            {
                h.Add(Sound(Blow, "ImpactPhysicalLight"));
                h.Add(New(Blow, "cos", "700", "Flash.w1", "0.00", "38.00"));
            }
            // Excused until the word of a blow said whether a shield took it (HitFlags.Shielded).
            Says("on a shield", AtBlow((h, g) => { Struck(h); g.Add(Sound(Blow + 5, "ImpactShield")); }), "ImpactPhysicalLight", "Flash.w1");
            Says("no shield", AtBlow((h, g) => Struck(h)), "ImpactPhysicalLight", "Flash.w1");
            None("an effect not written down", AtBlow((h, g) =>
            {
                g.Add(New(Blow - 50, "cos", "700", "HitSparkEmitter", "0.00", "48.00"));
                h.Add(New(Blow, "cos", "700", "HitSparkEmitter", "0.00", "38.00"));
            }));
            Says("written long before", AtBlow((h, g) =>
            {
                g.Add(New(Blow - 300, "cos", "700", "HitSparkEmitter", "0.00", "48.00"));
                h.Add(New(Blow, "cos", "700", "HitSparkEmitter", "0.00", "38.00"));
            }), "HitSparkEmitter");
        }

        // refused-sweep-chaos 2026-12-28_22-31-04, 30.9 and 31.5 s: a refused dash had carried the guest's wizard off, and the blow found it there.
        [Test]
        private static void ABlowOnAWizardThatARefusedDashCarriedOffIsComparedBesideTheWizard()
        {
            Comparer Dash(double? flashAt) => Run((h, g) =>
            {
                foreach (var e in g.FindAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + Press && e.T < Session.T0 + At + Blow + 5))
                    e.F[1] = "44.58";
                h.Add(New(Blow, "cos", "700", "Flash.w1", "0.00", "38.00"));
                if (flashAt is { } y) g.Add(New(Blow + 4, "cos", "700", "Flash.w1", "0.00", y.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
            });
            None("the flash is on the wizard", Dash(44.58));
            Says("none", Dash(null), "Flash.w1");
        }

        // moments-versus 2026-12-29_13-51-36, 168.2 s: a refused leap had carried the wizard 2.2 units off as its Chaos Cluster burst. The orbs lay in the same places on both screens, and one
        // was held against an earlier orb, which it was next to by its side of the wizard.
        [Test]
        private static void WhatLiesInTheSamePlaceIsNotComparedBesideTheWizard()
        {
            Comparer Leap(string burstsAt) => Run((h, g) =>
            {
                foreach (var e in g.FindAll(e => e.Kind == "wiz" && e.Key == "1" && e.T > Session.T0 + At + Press && e.T < Session.T0 + At + Blow + 5))
                    e.F[1] = "40.20";
                h.Add(New(Press + 40, "atk", "700", "w1", "ChaosCluster", "0.00", "40.00"));
                g.Add(New(Press - 40, "atk", "700", "w1", "ChaosCluster", "0.00", "40.00"));
                h.Add(New(Press + 300, "atk", "701", "w1", "ChaosCluster", "0.00", "42.70"));
                g.Add(New(Press + 215, "atk", "701", "w1", "ChaosCluster", "0.00", burstsAt));
            });
            None("both in one place", Leap("42.70"));
            None("at one side of the wizard", Leap("44.90"));
        }

        // moments-random-refused+fps120 2026-12-31_21-44-39: the host refuses every cast of a friend's wizard, so its copy of that wizard never did what both guests saw begin. The friend is slot 1, its
        // player's screen the third recording, the screen that is judged that of slot 2. One second of motion each from 43 to 53.
        [Test]
        private static void HowEvenlyAFriendGoesInARefusedCastIsHeldAgainstItsPlayersScreen()
        {
            const string Rests = "beside the host's copies): moved", Own = "on their players' own screens (at most", Unknown = "nothing can be said of how evenly";
            foreach (var (what, scenario, casts, hostToo, whose, beside, shown, own, later, told) in new[]
            {
                ("all in refused casts, as its player saw it", "moments-random-refused", 10, false, "1", true, 60, 64, 60, ""),
                ("less even than its player saw it", "moments-random-refused", 10, false, "1", true, 90, 64, 90, Own),
                ("its player's recording is missing", "moments-random-refused", 10, false, "1", false, 60, 64, 60, Unknown),
                ("the seconds without a cast are as even as the host's", "moments-random-refused", 5, false, "1", true, 60, 64, 45, ""),
                ("the seconds without a cast are not", "moments-random-refused", 5, false, "1", true, 60, 64, 70, Rests),
                ("too short to be judged in any run (refused-sweep-chaos 2026-12-29_00-58-30)", "moments-random-refused", 5, false, "1", false, 60, 64, 60, ""),
                ("the host had those casts too", "moments-random-refused", 10, true, "1", true, 70, 64, 70, Rests),
                ("casts of another wizard were refused", "moments-random-refused", 10, false, "3", true, 70, 64, 70, Rests),
                ("no cast was refused", "moments-random-refused", 0, false, "1", true, 70, 64, 70, Rests),
                ("a test that refuses none", "moments-random", 10, false, "1", true, 70, 64, 70, Rests),
            })
            {
                var c = Friends(scenario, casts, hostToo, whose, beside, shown, own, later, what.StartsWith("too short") ? 4 : 10);
                var moves = c.Mismatches.Where(m => m.Kind == "move").Select(m => m.Text).ToList();
                T.Check(told == "" ? moves.Count == 0 : moves.Count == 1 && moves[0].Contains(told), $"{what}: {string.Join(" | ", moves)} ({c.InRefusedCasts})");
                T.Check(c.Motions.Single().Copy.Backs == 3 && c.Motions.Single().Copy.Seconds == 10, $"{what}: its steps back count in all seconds: {c.Motions.Single().Copy}");
                T.Check(c.InRefusedCasts != null == (casts > 0 && !hostToo && whose == "1" && scenario.EndsWith("refused")), $"{what}: the report says so: {c.InRefusedCasts}");
            }
        }

        // refused-sweep-chaos+fps120 2027-01-02_07-23-57: 19 s beside the host's copies and 2 in refused casts, neither part long enough, 20 are needed. The host says 40 % and the
        // player's screen 64. One sum over the 21 s: 65 beside 60 is 64 against 42, where a mean of the two percentages would be 62 against 52 and clean.
        [Test]
        private static void TwoPartsThatAreEachTooShortAreJudgedTogether()
        {
            const string Together = "judged together in and out of casts", Rests = "beside the host's copies): moved", Unknown = "nothing can be said of how evenly";
            foreach (var (what, rows, casts, beside, shown, later, told, together) in new[]
            {
                ("19 and 2 s, even", 21, 2, true, 60, 45, "", true),
                ("19 and 2 s, less even in the sum", 21, 2, true, 60, 65, Together, true),
                ("19 and 2 s, no recording of the player", 21, 2, false, 60, 45, Unknown, false),
                ("20 s alone are judged as in every run", 21, 1, true, 60, 65, Rests, false),
                ("19 s in all are too short to be judged", 19, 2, true, 200, 200, "", false),
            })
            {
                var c = Friends("moments-random-refused", casts, false, "1", beside, shown, 64, later, rows, rows, 20, 75);
                var moves = c.Mismatches.Where(m => m.Kind == "move").Select(m => m.Text).ToList();
                T.Check(told == "" ? moves.Count == 0 : moves.Count == 1 && moves[0].Contains(told), $"{what}: {string.Join(" | ", moves)} ({c.InRefusedCasts})");
                T.Check(c.Motions.Single().Copy.Seconds == rows && c.Motions.Single().Copy.SaidSeconds == rows - casts, $"{what}: the seconds: {c.Motions.Single().Copy}");
                T.Check(c.InRefusedCasts!.Contains("they were judged together") == together, $"{what}: the line to read: {c.InRefusedCasts}");
            }
        }

        private static Comparer Friends(string scenario, int casts, bool hostToo, string whose, bool beside, int shown, int own, int later, int hostSays, int rows = 10, int least = 5, int first = 43)
        {
            // The session goes into another room at 55 s, and a row at that moment is not judged: the long tables begin after the second floor.
            Ev At(double sec, string kind, string key, params string[] f) => new() { T = Session.T0 + (long)(sec * 1000), Kind = kind, Key = key, F = f };
            var s = new Session(0, 1, 2);
            var player = new Session(0);
            foreach (var screen in new[] { s.Host, s.Guest, player.Guest })
            {
                bool onHost = screen == s.Host;
                screen.RemoveAll(e => e.Kind == "move" || e.Kind is "wst" && e.Key is "1" or "3");
                for (int i = 0; i < rows; i++)
                {
                    // A row tells of the second before it: that of the cast from first + i - 0.7 on.
                    string uneven = (onHost ? i < hostSays ? 40 : -1 : screen == player.Guest ? own : i < casts ? shown : later).ToString();
                    screen.Add(At(first + i, "move", "w1", "8.00", onHost || i >= 3 ? "0" : "1", onHost || i >= 3 ? "0.00" : "0.10", "0.00", uneven, "0", "0", "0"));
                    if (i >= casts) continue;
                    double press = first + i - 0.7;
                    if (!onHost || hostToo) screen.Add(At(press + 0.02, "wst", whose, Skill, Skill));
                    if (onHost) screen.Add(At(press, "apart", "press", whose, "1"));
                    if (onHost) screen.Add(At(press + 0.2, "apart", "press", whose, "0"));
                    screen.Add(At(press + 0.2, "wst", whose, "Hurt", "-"));
                    screen.Add(At(press + 0.4, "wst", whose, "Idle", "-"));
                    if (whose == "3") screen.Add(At(press, "wiz", "3", "0.00", "38.00", "100", "Idle", "1"));
                }
                screen.ByTime();
            }
            Recording Read(string text, string name) => Recording.Parse(string.Join("\n", text.Split('\n').Select(l =>
            {
                var p = l.Split('\t');
                if (p.Length > 7 && p[1] == "hdr") p[7] = scenario;
                return string.Join("\t", p);
            })), name);
            var rules = Rules.Load();
            rules["move"].LeastSeconds = least;
            var others = new List<Recording> { Read(s.GuestText(), "guest") };
            if (beside) others.Add(Read(player.GuestText(), "player"));
            return new Comparer(Read(s.HostText(), "host"), others[0], rules, null, "", new Lazy<List<Recording>>(() => others));
        }
    }
}
