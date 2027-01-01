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
    }
}
