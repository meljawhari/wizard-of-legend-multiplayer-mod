// Network/KeptWays.cs, and what the repair of soak-versus-4p 2026-12-29_22-02-09 stands on
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WeaponsGoTests
    {
        private static Rebound Goes(int flight, byte way) => new Rebound { Flight = flight, Nth = 1, Target = Rebound.Nobody, X = 21.6f, Y = -16.5f, Way = way };

        [Test]
        private static void AWordWaitsForItsOwnWeapon()
        {
            var kept = new KeptWays();
            kept.Keep(Goes(7, 1), 10f);
            kept.Keep(Goes(8, 2), 10f);
            T.Check(!kept.Take(9, 10.1f, out _) && !kept.Take(0, 10.1f, out _), "another weapon, or one without a number, has no word");
            T.Check(kept.Take(8, 10.1f, out var word) && word.Way == 2, "each takes its own");
            T.Check(!kept.Take(8, 10.1f, out _), "once");
            kept.Keep(Goes(7, 5), 10.2f);
            T.Check(kept.Count == 1 && kept.Take(7, 10.3f, out word) && word.Way == 5, "the newer word counts");
        }

        [Test]
        private static void AWordThatNobodyTakesIsLetGo()
        {
            var kept = new KeptWays();
            kept.Keep(Goes(7, 1), 10f);
            T.Check(!kept.Take(7, 10f + KeptWays.KeptSec, out _), "too old");
            kept.Keep(Goes(8, 1), 10f + KeptWays.KeptSec);
            T.Equal(1, kept.Count, "the old one is gone");
            kept.Clear();
            T.Equal(0, kept.Count, "a new level");
        }

        [Test]
        private static void ItTurnsOnceAroundOnToItsWay()
        {
            T.Equal(450f, KeptWays.TurnsTo(0f, 90f), "forward");
            T.Equal(-270f, KeptWays.TurnsTo(180f, 90f), "back");
            T.Equal(-360f, KeptWays.TurnsTo(0f, 0f), "as the game does it if it looks there already");
        }

        // playthrough-earth 2026-12-30_17-08-13, 729.4 s: the three screens sent one weapon 1.4 to 4.1 degrees upwards. At the end of its flight, 14 units on, two hundredths of a unit are left.
        [Test]
        private static void TheWayIsToldFinely()
        {
            for (int degrees = 0; degrees < 3600; degrees++)
            {
                double angle = degrees / 10.0 * System.Math.PI / 180;
                float x = (float)System.Math.Cos(angle), y = (float)System.Math.Sin(angle);
                var word = ReboundWire.Read(ReboundWire.Write(KeptWays.Goes(7, 260f, -242.5f, x, y)));
                KeptWays.ReadWay(word, out float wayX, out float wayY);
                double off = System.Math.Sqrt((x - wayX) * (x - wayX) + (y - wayY) * (y - wayY)) * 14;
                T.Check(word.IsBounce && word.X == 260f && word.Y == -242.5f && off < 0.02, $"{degrees / 10.0} degrees: {off:0.000} units aside");
            }
        }

        // The body slid to the left more and more slowly. The game takes the way of any speed, however small, so for one screen it still went left as it stood for the other.
        [Test]
        private static void TheWayGoesOverTheWire()
        {
            T.Check(Heading.Of(-0.0001f, 0f) != 0 && Heading.Of(-0.000001f, 0f) == 0, "one ten-thousandth of a unit is a way, a hundredth of that is none");
            var back = ReboundWire.Read(ReboundWire.Write(Goes(7, Heading.Of(0.6f, -0.8f))));
            Heading.Read(back.Way, out float x, out float y);
            T.Check(back.IsBounce && back.X == 21.6f && System.Math.Abs(x - 0.6f) < 0.02f && System.Math.Abs(y + 0.8f) < 0.02f, "place and way");
        }
    }
}
