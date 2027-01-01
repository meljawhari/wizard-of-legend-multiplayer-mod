// Network/RecentWords.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RecentWordsTests
    {
        internal const float FastestRoundSec = 14.8f; // of 900 recordings, a knight that three wizards struck all the time

        /// <summary>The number of what an air boss throws after that many states.</summary>
        internal static int NumberAfter(int states) => AttackRolls.OfThing(AttackRolls.OfEnemy(16400, unchecked((byte)(7 + states)), "AirBossWindArrowState").SeedFor("WindArrowBall"), 1).Seed;

        // ArrowBalls: a ball burst on the host. 256 states later one with the same number ended quietly there.
        [Test]
        private static void After256StatesTheWordOfTheOldOneIsNoneOfTheNew()
        {
            var words = new RecentWords<bool>();
            float now = 100f;
            int first = NumberAfter(0);
            words.Say(first, true, now);
            for (int states = 1; states < 256; states++)
            {
                now += FastestRoundSec / 256f;
                T.Check(!words.Has(NumberAfter(states), now), "another state, another number");
            }
            now += FastestRoundSec / 256f;
            T.Equal(first, NumberAfter(256), "one byte counts the states");
            T.Check(!words.Has(NumberAfter(256), now), "the word was for the ball of 256 states before");
            words.Say(NumberAfter(256), true, now);
            T.Check(words.Has(first, now), "the host's word about the new one");
        }

        [Test]
        private static void ItIsKeptForAsLongAsTheThingCanFly()
        {
            var words = new RecentWords<bool>();
            words.Say(5, true, 10f);
            T.Check(words.Has(5, 10f) && words.Has(5, 15.1f), "5.1 s, the longest that a test holds one");
            T.Check(!words.Has(5, 10f + RecentWords<bool>.KeepSec), "over");
            T.Check(!words.Has(6, 10f), "nothing was said of that one");
            words.Forget(5);
            T.Check(!words.Has(5, 10f), "taken back");
            // A pause: the game's time stands still, and so does the ball.
            words.Say(7, true, 20f);
            T.Check(words.Has(7, 20f), "no time has gone by");
        }

        [Test]
        private static void WhatIsOldIsNotKeptInMemory()
        {
            var words = new RecentWords<int>();
            for (int i = 0; i < 1000; i++) words.Say(i, i, i * 0.1f);
            T.Check(words.Count <= 61, $"{words.Count} words, ten in a second for six seconds");
            T.Check(words.TryGet(999, 99.9f, out int what) && what == 999, "the newest");
            words.Clear();
            T.Check(words.Count == 0 && !words.Has(999, 99.9f), "a new floor");
        }
    }
}
