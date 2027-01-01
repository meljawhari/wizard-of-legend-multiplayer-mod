using System.Linq;

namespace SyncCompare.Tests
{
    // The ball of a Water Dash that comes to the wall with its last strike (LastBeats.cs), as recorded in moments-2 2026-12-30_13-18-06 at 36.2 s.
    internal static class LastBeatsTests
    {
        private static Ev New(double ms, string kind, string key, params string[] f) => new() { T = Session.T0 + 50000 + (long)ms, Kind = kind, Key = key, F = f };

        private static Ev[] Ball(string key, double from, string owner, string endX, double lives, string? splashX = null, double splashBefore = 21, double anotherBefore = 0)
        {
            var one = new System.Collections.Generic.List<Ev>
            {
                New(from, "prj", key, owner, "WaterBall", "0.00", "38.90", "4-4-4-3", "Effect"), New(from + lives, "went", "p" + key, endX, "38.90")
            };
            if (splashX != null)
            {
                Ev Splash(double at, string nr) => New(at, "snd", nr, "ImpactWater", splashX, "38.90", "1", "0", "0", "-1.00", "1.01");
                one.Add(Splash(from + lives - splashBefore, "9001"));
                if (anotherBefore > 0) one.Add(Splash(from + lives - splashBefore - anotherBefore, "9002"));
            }
            return one.ToArray();
        }

        private static readonly Ev[] Without = Ball("903", 39, "w1", "11.71", 450), With = Ball("903", 0, "w1", "11.90", 451, "11.90");

        private static void Check(string what, bool clean, Ev[] host, Ev[] guest)
        {
            var s = new Session(0);
            s.Host.AddRange(host);
            s.Guest.AddRange(guest);
            foreach (var screen in new[] { s.Host, s.Guest })
            {
                var sorted = screen.OrderBy(e => e.T).ToList();
                screen.Clear();
                screen.AddRange(sorted);
            }
            var c = new Comparer(Recording.Parse(s.HostText(), "host"), Recording.Parse(s.GuestText(), "guest"), Rules.Load());
            T.Check(c.Mismatches.Any(m => m.Text.Contains("ImpactWater")) != clean, $"{what}: clean should be {clean}");
            T.Check(c.Excused.Any(e => e.Rule == "SplashOfTheLastBeat") == clean, what + ": counted");
        }

        [Test]
        private static void OneSplashAtTheWallAsTheBallGoesOut()
        {
            Check("the guest's came to the wall first", true, Without, With);
            Check("the host's did", true, With, Without);
        }

        private static readonly Ev[] Far = Ball("903", 39, "w1", "11.90", 450);

        // The spark of the last strike at the wall, which the game makes with the splash.
        private static Ev[] Sparks(Ev[] ball, double from)
        {
            var end = ball.Last(e => e.Kind == "went");
            return ball.Append(new Ev { T = end.T - 1, Kind = "cos", Key = "9100", F = new[] { "HitSparkEmitter", end.F[0], end.F[1], "4.00", "90", "4-4-4-4", "Effect" } }).ToArray();
        }

        // moments-2 2027-01-01_02-37-51, 59.1 s: both balls ended at 11.94, and only the host's had come to the wall before its last strike.
        [Test]
        private static void OneSplashAtTheWallThatBothBallsReached()
        {
            Check("the host's struck the wall", true, Sparks(With, 0), Far);
            Check("the guest's did", true, Far, Sparks(With, 0));
        }

        // The dash of slot 1 that threw the ball, and the stun that ended it.
        private static Ev[] Dash(Ev[] ball, double from, double lasts) =>
            new[] { New(from, "wst", "1", "WaterDash", "WaterDash"), New(from + lasts, "wst", "1", "Frozen", "-"), New(from + lasts + 120, "wst", "1", "Idle", "-") }.Concat(ball).ToArray();

        // cut-place-versus+fps120 2027-01-01_09-11-17, 58.4 s: a stun 8 ms after the dash had begun, and one step of the dash more on the guest.
        [Test]
        private static void OneSplashOfABallWhoseDashWasCutAtOnce()
        {
            Ev[] Nearer(string endX, double lasts = 8) => Dash(Ball("903", 39, "w1", endX, 447), 39, lasts);
            Ev[] splashed = Dash(Sparks(With, 0), 0, 8);
            Check("the guest's came to the wall", true, Nearer("11.36"), splashed);
            Check("the host's did", true, splashed, Nearer("11.36"));
            // At 120 pictures a second the ball is gone in the picture after the one of its splash and spark.
            Ev[] before = Dash(With.Append(new Ev { T = With.Last(e => e.Kind == "went").T - 10, Kind = "cos", Key = "9100", F = new[] { "HitSparkEmitter", "11.90", "38.90", "4.00", "90", "4-4-4-4", "Effect" } }).ToArray(), 0, 8);
            Check("the spark a picture before the end", true, Nearer("11.36"), before);
            Check("further than a step of each", false, Nearer("11.20"), splashed);
            Check("the dashes ran their whole way", false, Nearer("11.36", 140), Dash(Sparks(With, 0), 0, 140));
            Check("only one of them was cut at once", false, Nearer("11.36", 140), splashed);
            Check("no spark tells that it struck the wall", false, Nearer("11.36"), Dash(With, 0, 8));
            Check("the other one sparked: its splash was lost", false, Dash(Sparks(Ball("903", 39, "w1", "11.36", 447), 39), 39, 8), splashed);
        }

        [Test]
        private static void AnyOtherSplashOfABallIsTold()
        {
            Check("two strikes at the wall", false, Without, Ball("903", 0, "w1", "11.90", 451, "11.90", anotherBefore: 62));
            Check("the host's ended far before the wall", false, Ball("903", 39, "w1", "9.40", 450), With);
            Check("the host's went out much sooner", false, Ball("903", 39, "w1", "11.71", 300), With);
            Check("the host's came as far, and no spark tells that this one struck the wall", false, Far, With);
            Check("the host's came as far and sparked: its splash was lost", false, Sparks(Far, 39), Sparks(With, 0));
            Check("the host's came further", false, Ball("903", 39, "w1", "12.20", 450), Sparks(With, 0));
            Check("another wizard's ball", false, Ball("903", 39, "w0", "11.71", 450), With);
            Check("the host had no ball", false, new Ev[0], With);
            Check("long before the ball ends", false, Without, Ball("903", 0, "w1", "11.90", 451, "11.90", splashBefore: 90));
            Check("not at the ball", false, Without, Ball("903", 0, "w1", "11.90", 451, "9.00"));
        }
    }
}
