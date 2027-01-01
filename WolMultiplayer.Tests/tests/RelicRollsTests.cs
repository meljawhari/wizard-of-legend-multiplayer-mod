using System;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RelicRollsTests
    {
        [Test]
        private static void TheOwnersClockCounts()
        {
            foreach (bool here in new[] { true, false })
            {
                T.Check(RelicRolls.StillRuns(RelicRolls.OfTime(true), here), $"it still ran at the owner's, here {here}");
                T.Check(!RelicRolls.StillRuns(RelicRolls.OfTime(false), here), $"it was over at the owner's, here {here}");
                T.Equal(here, RelicRolls.StillRuns(null, here), "nobody said anything");
            }
        }

        private static readonly Action Nothing = () => { };

        [Test]
        private static void EitherCanBeFirst()
        {
            var rolls = new RelicRolls();
            T.Check(rolls.Arrive("a", 0f, 0.25f) == null, "the roll waits");
            T.Check(!rolls.Use("b", 0f, Nothing, out _), "another arcana does not get it");
            T.Check(rolls.Use("a", 0.1f, Nothing, out float roll) && roll == 0.25f, "the moment finds the roll");
            T.Check(!rolls.Use("a", 0.2f, Nothing, out _), "only once");
            T.Check(rolls.Arrive("a", 0.3f, 0.5f) == Nothing, "the roll finds the moment");
            T.Check(rolls.Arrive("a", 0.4f, 0.5f) == null, "only once");
        }

        [Test]
        private static void InOrder()
        {
            var rolls = new RelicRolls();
            rolls.Arrive("a", 0f, 0.1f);
            rolls.Arrive("a", 0f, 0.2f);
            rolls.Use("a", 0f, Nothing, out float first);
            rolls.Use("a", 0f, Nothing, out float second);
            T.Equal("0.1 0.2", FormattableString.Invariant($"{first} {second}"), "rolls");
        }

        [Test]
        private static void NobodyWaitsForLong()
        {
            var rolls = new RelicRolls();
            rolls.Use("a", 0f, Nothing, out _);
            T.Check(rolls.Arrive("a", RelicRolls.KeepSec + 0.1f, 0.1f) == null, "the moment has passed");
            T.Check(!rolls.Use("a", 3f * RelicRolls.KeepSec, Nothing, out _), "the roll is too old");

            rolls.Clear();
            rolls.Arrive("first", 0f, 0.1f);
            for (int i = 0; i < RelicRolls.MaxWaiting; i++) rolls.Arrive("x" + i, 0f, 0.1f);
            T.Check(!rolls.Use("first", 0f, Nothing, out _), "a flood pushes out the oldest");
        }
    }
}
