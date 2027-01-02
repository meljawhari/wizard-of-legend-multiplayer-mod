// The ball of the own Water Dash that the host's word cut short.
using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BallAheadTests
    {
        private const float BallSpeed = 25f, DashSpeed = 40f, LifeSec = 0.45f, DashSec = 0.13f;

        private static BallAhead Cut(float hostsAge, float reach) => new BallAhead { Cast = new CastId { Skill = 1, Press = 9, Number = 1 }, HostsAge = hostsAge, Reach = reach };

        // moments-1 2027-01-01_23-47-40, 65.3 s: the host's was cut at once, the own dash ran for 0.11 s more, and the ball burst 2.4 units short.
        [Test]
        private static void ItBurstsWhereTheHostsDoes()
        {
            foreach (float hostsAge in new[] { 0f, 0.05f, 0.1f })
                foreach (float age in new[] { 0.11f, 0.13f, 0.2f, 0.3f }) // the last two: the dash was over
                {
                    float dash = Math.Min(age, DashSec), place = DashSpeed * dash + BallSpeed * (age - dash), from = DashSpeed * hostsAge;
                    float ahead = Cut(hostsAge, place - from).Ahead(age, BallSpeed);
                    T.Check(Math.Abs(from + ahead + BallSpeed * (LifeSec - age) - (from + BallSpeed * (LifeSec - hostsAge))) < 0.001f, $"cut at {hostsAge}, heard at {age}: {ahead}");
                    T.Check(ahead <= place - from, "never where it has not been");
                }
        }

        [Test]
        private static void AWallThatStoppedTheDashStopsItToo()
        {
            T.Check(Cut(0f, 1.5f).Ahead(0.12f, BallSpeed) == 1.5f, "no further than it had come");
            T.Check(Cut(0f, -0.3f).Ahead(0.12f, BallSpeed) == 0f, "nor back behind the host's place");
            T.Check(Cut(0.1f, 2f).Ahead(0.05f, BallSpeed) == 0f, "a guest that is behind");
        }
    }
}
