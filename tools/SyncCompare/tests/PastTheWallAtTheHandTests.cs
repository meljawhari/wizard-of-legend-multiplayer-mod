using System;
using System.Linq;

namespace SyncCompare.Tests
{
    // An icicle that breaks at a wall right at the hand, and flies on where it began past that wall (PastTheWallAtTheHand.cs), by the times of swap-press-versus 2027-01-02_07-31-12, 24.3 s.
    internal static class PastTheWallAtTheHandTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static void Check(string what, bool clean, double startsAt = 39.92, double lives = 300, double endX = 47.45, string colour = "4-4-4-4", double breaksAfter = 18, double wentX = 39.89,
            string its = "FrostFanProjectile", string? met = null)
        {
            foreach (bool onGuest in new[] { true, false })
            {
                var s = new Session(0);
                var (here, there) = onGuest ? (s.Guest, s.Host) : (s.Host, s.Guest);
                string N(double x) => x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                here.Add(New(0, "prj", "916", "w1", "FrostFanProjectile", "39.89", "-20.60", "4-4-4-4", "Effect"));
                here.Add(New(breaksAfter - 2, "cos", "9061", "HitSparkEmitter", "40.15", "-20.45", "4.00", "90", colour, "Effect"));
                here.Add(New(breaksAfter, "went", "p916", N(wentX), "-20.60"));
                if (met == "shot")
                {
                    here.Add(New(-200, "prj", "917", "w0", "Fireball", "44.00", "-20.45", "4-4-4-4", "Effect"));
                    here.Add(New(breaksAfter, "went", "p917", "40.30", "-20.45"));
                }
                if (met == "somebody") here.Add(New(breaksAfter - 2, "hit", "w0", "10", "0", "w1"));
                there.Add(New(34, "prj", "916", "w1", its, N(startsAt), "-20.60", "4-4-4-4", "Effect"));
                there.Add(New(34 + lives, "went", "p916", N(endX), "-16.25"));
                foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
                var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
                string told = string.Join(" | ", c.Mismatches.Where(m => m.Kind == "cos" && m.Text.Contains("HitSparkEmitter")).Select(m => m.Text));
                T.Check(told.Length == 0 == clean, $"{what}, {(onGuest ? "guest" : "host")}: clean should be {clean}: {told}");
                T.Check(c.Excused.Any(e => e.Rule == "AtAWallThatTheOthersBeganPast") == clean, what + ": counted");
            }
        }

        [Test]
        private static void OneThatBeganAHairPastTheWallFliesOn() => Check("as recorded", true);

        [Test]
        private static void AnyOtherSparkAtTheHandIsTold()
        {
            Check("the other began before the wall too", false, startsAt: 39.86);
            Check("they stood further apart", false, startsAt: 40.10);
            Check("another shot", false, its: "Fireball");
            Check("on somebody, by its colour", false, colour: "3-0-0-4");
            Check("somebody was hit", false, met: "somebody");
            Check("it met a shot", false, met: "shot");
            Check("it had flown for a while", false, breaksAfter: 90);
            Check("it had come further", false, wentX: 40.20);
        }

        // Here the other one did end at its start as well, and only its spark is missing.
        [Test]
        private static void ASparkThatIsMissingAtTheSameWallIsTold()
        {
            var s = new Session(0);
            foreach (var (side, x, at) in new[] { (s.Guest, "39.89", 0.0), (s.Host, "39.92", 34.0) })
            {
                side.Add(New(at, "prj", "916", "w1", "FrostFanProjectile", x, "-20.60", "4-4-4-4", "Effect"));
                if (side == s.Guest) side.Add(New(at + 16, "cos", "9061", "HitSparkEmitter", "40.15", "-20.45", "4.00", "90", "4-4-4-4", "Effect"));
                side.Add(New(at + 18, "went", "p916", x, "-20.60"));
            }
            foreach (var side in new[] { s.Host, s.Guest }) side.ByTime();
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            T.Check(c.Mismatches.Any(m => m.Text.Contains("HitSparkEmitter")), "the spark is missed");
        }
    }
}
