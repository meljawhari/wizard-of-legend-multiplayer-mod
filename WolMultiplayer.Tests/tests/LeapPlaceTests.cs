// Network/LeapPlace.cs
using UnityEngine;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LeapPlaceTests
    {
        // Ten units to the right in half a second: 20 units a second, one in each 0.05 s.
        private const float Flight = 0.5f, Step = 0.02f;
        private static readonly Vector2 Start = new Vector2(3f, 7f), Goal = new Vector2(13f, 7f);

        private static void Is(float x, float y, Vector2 at, string what) =>
            T.Check(System.Math.Abs(at.x - x) < 0.001f && System.Math.Abs(at.y - y) < 0.001f, $"{what}: {at.x} {at.y} instead of {x} {y}");

        private static Vector2 At(float share, Vector2? told, float late = 0f) => LeapPlace.At(Start, Goal, share, late, Flight, told);

        [Test]
        private static void AnOldPlaceDoesNotCount()
        {
            Is(8f, 7f, At(0.5f, new Vector2(8f, 7f)), "told just now");
            Is(8f, 7f, At(0.5f, new Vector2(7f, 7f)), "one message old");
            Is(8f, 7f, At(0.5f, new Vector2(4f, 7f)), "four messages old");
            Is(8f, 7f, At(0.5f, new Vector2(10f, 7f)), "the copy is late");
            Is(8f, 7f, At(0.5f, Goal), "the host's has landed");
            Is(8f, 7f, At(0.5f, null), "nothing told");
            Is(13f, 7f, At(1f, new Vector2(12f, 7f)), "the landing");
        }

        [Test]
        private static void TheBodyFollowsTheClock()
        {
            Is(7.6f, 7f, At(0.5f, null, Step), "one step");
            Is(3f, 7f, At(0.01f, null, Step), "not behind the start");
        }

        [Test]
        private static void ALeapInAnyDirection() =>
            Is(1f, -2f, LeapPlace.At(new Vector2(4f, 2f), new Vector2(-2f, -6f), 0.5f, 0f, Flight, new Vector2(1.6f, -1.2f)), "down to the left");

        // Held up by a wall, or thrown elsewhere: the host's place counts.
        [Test]
        private static void WhereTheHostsLeapWentOtherwiseItsPlaceCounts()
        {
            Is(8f, 8.5f, At(0.5f, new Vector2(8f, 8.5f)), "beside the line");
            Is(6f, 7f, At(1f, new Vector2(6f, 7f)), "it came no further");
            Is(15f, 7f, At(1f, new Vector2(15f, 7f)), "beyond the goal");
        }

        // playthrough-earth 2026-12-28_17-42-27, 673.2 s: the wind lancer's second leap, which the host's had not begun.
        [Test]
        private static void ALeapThatTheHostsHadNotBegunEndsAtItsStart()
        {
            var start = new Vector2(335.31f, -207.43f);
            var goal = new Vector2(338.65f, -211.35f);
            Is(start.x, start.y, LeapPlace.At(start, goal, 0.9f, Step, 0.1f, new Vector2(335.32f, -207.43f), cut: true), "the host's still hung there");
            var worked = LeapPlace.At(start, goal, 0.9f, Step, 0.1f, null, cut: true);
            Is(worked.x, worked.y, LeapPlace.At(start, goal, 0.9f, Step, 0.1f, new Vector2(335.9f, -208.1f), cut: true), "it had set off");
            Is(worked.x, worked.y, LeapPlace.At(start, goal, 0.9f, Step, 0.1f, start), "nothing ended it: the told place is an old one");
        }

        [Test]
        private static void ALeapOnItsOwnPlace()
        {
            Is(3f, 7f, LeapPlace.At(Start, Start, 1f, 0f, Flight, new Vector2(3.2f, 7f)), "straight up");
            Is(3f, 7f, LeapPlace.At(Start, Goal, 0f, Step, 0f, null), "no time to fly");
        }

        [Test]
        private static void ALeapThatIsCutShortEndsWhereTheHostsDid()
        {
            T.Check(System.Math.Abs(LeapPlace.ShareAtEnd(0.5f, 0.1f, Flight) - 0.7f) < 0.0001f, "the host's went on for 0.1 s more");
            T.Check(System.Math.Abs(LeapPlace.ShareAtEnd(0.5f, -0.1f, Flight) - 0.3f) < 0.0001f, "the copy was ahead");
            T.Equal(0.5f, LeapPlace.ShareAtEnd(0.5f, null, Flight), "not known");
            T.Equal(1f, LeapPlace.ShareAtEnd(0.9f, 0.2f, Flight), "the host's had landed");
            T.Equal(0f, LeapPlace.ShareAtEnd(0.1f, -0.2f, Flight), "the host's had just taken off");
        }
    }
}
