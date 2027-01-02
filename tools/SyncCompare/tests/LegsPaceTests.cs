using System.Linq;

namespace SyncCompare.Tests
{
    // A wizard whose slow ends while it runs (LegsPace.cs), as recorded in versus-match-air 2027-01-01_05-02-59 at 83.2 s.
    internal static class LegsPaceTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static Ev[] Legs(double from, double rounds, double lasts, double? over, string slow = "7.88", string who = "w1", string clip = "RunRight")
        {
            var all = new System.Collections.Generic.List<Ev>();
            if (over is double at)
            {
                foreach (var (ms, speed, on) in new[] { (at - 1800, slow, "1.00"), (at, "12.60", "0.00") })
                {
                    all.Add(New(ms, "num", who, "Movement.moveSpeedStat", speed));
                    all.Add(New(ms, "num", who, "sts.SlowDotEffect.SlowStatus", on));
                }
                all.Insert(0, New(at - 2300, "num", who, "Movement.moveSpeedStat", "12.60"));
            }
            string N(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            all.Add(New(from + lasts, "pic", "w1", clip, "0.00", N(rounds), N(lasts), N(lasts + 16), "0.00", "607"));
            return all.ToArray();
        }

        private static void Check(string what, bool clean, Ev[] host, Ev[] guest)
        {
            var s = new Session(0);
            s.Host.AddRange(host);
            s.Guest.AddRange(guest);
            s.Host.ByTime();
            s.Guest.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            T.Check(c.Mismatches.Any(m => m.Text.Contains("times through in a second")) != clean, $"{what}: clean should be {clean}");
            T.Check(c.Excused.Any(e => e.Rule == "LookedAtItsSpeedApart") == clean, what + ": counted");
        }

        private static readonly Ev[] Host = Legs(0, 0.36, 216, 100);

        [Test]
        private static void LegsThatGoByTheLastLookAtTheSpeed()
        {
            Check("as recorded", true, Host, Legs(0, 0.24, 215, -68));
            Check("the other way round", true, Legs(0, 0.24, 215, -68), Host);
            Check("no slow on either", false, Legs(0, 0.36, 216, null), Legs(0, 0.24, 215, null));
            Check("a slow on the host only", false, Host, Legs(0, 0.24, 215, null));
            Check("a slow on the guest only", false, Legs(0, 0.36, 216, null), Legs(0, 0.24, 215, -68));
            Check("another wizard's", false, Host, Legs(0, 0.24, 215, -68, who: "w0"));
            Check("another slow", false, Host, Legs(0, 0.24, 215, -68, slow: "6.30"));
            Check("over long before", false, Host, Legs(0, 0.24, 215, -400));
            Check("slower than the slow made them", false, Host, Legs(0, 0.15, 215, -68));
            Check("for longer than one look", false, Legs(0, 1.00, 600, 100), Legs(0, 0.64, 600, -68));
            Check("another picture", false, Legs(0, 0.36, 216, 100, clip: "HurtRight"), Legs(0, 0.24, 215, -68, clip: "HurtRight"));
        }

        // clear-view-versus-4p 2027-01-02_02-15-08 at 63.6 s: both pictures have a part of each pace, and the recorder's last look at the host's speed before the end of the slow was in a swing.
        private static Ev[] AfterASwing(double rounds, double lasts, double over, string walk, string whole, string dash = "10.50", string then = "9.00", bool dashes = true)
        {
            var all = new System.Collections.Generic.List<Ev>();
            void Say(double ms, string speed, string leap, string on)
            {
                all.Add(New(ms, "num", "w1", "Movement.moveSpeedStat", speed));
                if (dashes) all.Add(New(ms, "num", "w1", "Movement.dashSpeedStat", leap));
                all.Add(New(ms, "num", "w1", "sts.SlowDotEffect.SlowStatus", on));
            }
            Say(over - 4000, "9.00", "42.00", "0.00");
            Say(over - 2650, "2.25", dash, "5.00");
            if (walk != "2.25") all.Add(New(over - 530, "num", "w1", "Movement.moveSpeedStat", walk));
            Say(over, then, "42.00", "0.00");
            string N(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            all.Add(New(lasts, "pic", "w1", "RunDown", "0.00", N(rounds), N(lasts), N(lasts + 16), "0.00", whole));
            return all.ToArray();
        }

        // fault-wan-200 at 120 frames 2027-01-02_08-28-29 at 97.1 s: the slow was over, and at the first look after it the guest's own wizard was in its next swing already.
        private static Ev[] BeforeASwing(double rounds, double lasts, double look, string walk, string whole, string? swings = null, string dash = "26.25")
        {
            var all = new System.Collections.Generic.List<Ev>();
            foreach (var (ms, speed, leap, on) in new[] { (look - 3900, "9.00", "42.00", "0.00"), (look - 3311, "5.63", dash, "1.00"), (look, walk, "42.00", "0.00") })
            {
                all.Add(New(ms, "num", "w1", "Movement.moveSpeedStat", speed));
                all.Add(New(ms, "num", "w1", "Movement.dashSpeedStat", leap));
                all.Add(New(ms, "num", "w1", "sts.SlowDotEffect.SlowStatus", on));
            }
            all.Add(New(-2000, "wst", "1", "Run", "-"));
            if (swings != null) all.Add(New(lasts, "wst", "1", swings, swings));
            string N(double v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            all.Add(New(lasts, "pic", "w1", "RunRight", "0.00", N(rounds), N(lasts), N(lasts + 8), "0.00", whole));
            return all.ToArray();
        }

        [Test]
        private static void LegsAsASlowEndsBeforeASwing()
        {
            const string Swing = "WindSlashBasic";
            var host = BeforeASwing(0.32, 309, 160, "9.00", "850");
            var guest = BeforeASwing(0.23, 313, 379, "4.00", "1360", Swing);
            Check("as recorded before a swing", true, host, guest);
            Check("before a swing, the other way round", true, guest, host);
            Check("before a swing, another slow", false, host, BeforeASwing(0.23, 313, 379, "4.00", "1360", Swing, "10.50"));
            Check("another speed of walking, and no swing", false, host, BeforeASwing(0.23, 313, 379, "4.00", "1360"));
            Check("before a swing, slower than the slow made them", false, host, BeforeASwing(0.14, 313, 379, "4.00", "1360", Swing));
            Check("before a swing, for longer than one look", false, BeforeASwing(0.71, 600, 10, "9.00", "850"), BeforeASwing(0.44, 600, 666, "4.00", "1360", Swing));
        }

        [Test]
        private static void LegsAfterASwingInASlow()
        {
            var host = AfterASwing(0.27, 414, 248, "2.00", "850");
            var guest = AfterASwing(0.13, 446, 345, "2.25", "3400");
            Check("as recorded after a swing", true, host, guest);
            Check("after a swing, the other way round", true, guest, host);
            Check("after a swing, another slow", false, host, AfterASwing(0.13, 446, 345, "2.25", "3400", dash: "21.00"));
            Check("after a swing, another speed then", false, host, AfterASwing(0.13, 446, 345, "2.25", "3400", then: "12.00"));
            Check("after a swing, and only the speed of walking is known", false, AfterASwing(0.27, 414, 248, "2.00", "850", dashes: false), AfterASwing(0.13, 446, 345, "2.25", "3400", dashes: false));
            Check("after a swing, slower than the slow made them", false, host, AfterASwing(0.06, 446, 345, "2.25", "3400"));
            Check("after a swing, for longer than one look", false, AfterASwing(0.42, 414, 100, "2.00", "850"), guest);
        }
    }
}
