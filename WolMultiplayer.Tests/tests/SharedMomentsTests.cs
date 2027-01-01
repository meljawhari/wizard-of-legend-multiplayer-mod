// Network/SharedMoments.cs.
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SharedMomentsTests
    {
        private static SharedMoments Book() => new SharedMoments("SpellBookNpc", 2000, 5000);

        [Test]
        private static void ThePausesAreAsLongAsTheGames()
        {
            var book = Book();
            long shortest = long.MaxValue, longest = 0;
            for (long i = 0; i < 20000; i++) // 19 hours
            {
                long pause = book.MomentOf(i + 1) - book.MomentOf(i);
                if (pause < shortest) shortest = pause;
                if (pause > longest) longest = pause;
            }
            T.Check(shortest >= 2000 && shortest < 2100, "shortest " + shortest);
            T.Check(longest <= 5000 && longest > 4900, "longest " + longest);
        }

        // Two screens with other frames, of which one came later: the same moments with the same dice, each once.
        [Test]
        private static void EveryScreenDoesTheSameAtTheSameTime()
        {
            var first = Book();
            var second = Book();
            var seeds = new System.Collections.Generic.Dictionary<long, int>(); // by moment, of the first screen
            int done = 0, both = 0, before = 0;
            for (long ms = 100000; ms < 400000; ms++)
            {
                if (ms % 16 == 0 && first.IsDue(ms, out int seed))
                {
                    first.Done(ms);
                    done++;
                    T.Check(seed != before, "twice the same dice in a row at " + ms);
                    seeds[ms / 3500] = before = seed;
                }
                if (ms % 33 != 0 || ms < 150000 || !second.IsDue(ms, out int other)) continue;
                second.Done(ms);
                both++;
                // Either may be a frame ahead.
                if (!seeds.TryGetValue(ms / 3500, out int its)) T.Check(first.IsDue(ms + 16, out its), "only on one at " + ms);
                T.Equal(its, other, "at " + ms);
            }
            T.Check(done >= 84 && done <= 87, done + " in 300 s");
            T.Check(both >= 70 && both <= 73, both + " in 250 s");
        }

        // Screens whose books began to breathe at different times: after one that a screen may miss, all strike every pose.
        [Test]
        private static void TheBookIsThroughBeforeTheNextMoment()
        {
            for (int apart = 0; apart < 12000; apart += 250)
            {
                var screens = new[] { SharedMoments.OfTheBook(), SharedMoments.OfTheBook() };
                var free = new[] { 100000L + SharedMoments.BookBreathMs, 100000L + apart + SharedMoments.BookBreathMs };
                var struck = new[] { new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>() };
                for (long ms = 100000; ms < 400000; ms += 16)
                    for (int s = 0; s < 2; s++)
                    {
                        if (ms < free[s] || !screens[s].IsDue(ms, out int seed)) continue;
                        screens[s].Done(ms);
                        free[s] = ms + SharedMoments.BookPoseMs + SharedMoments.BookBreathMs;
                        if (ms > 125000) struck[s].Add(seed);
                    }
                T.Check(struck[0].Count >= 45 && struck[0].SequenceEqual(struck[1]), $"{struck[0].Count} and {struck[1].Count} poses, {apart} ms apart");
            }
        }

        [Test]
        private static void ABusyScreenCatchesUpOnlyForAMoment()
        {
            var book = Book();
            long moment = book.MomentOf(40);
            T.Check(!book.IsDue(moment - 1, out _), "before");
            T.Check(book.IsDue(moment, out int seed) && book.IsDue(moment + 300, out int later) && seed == later, "a little late");
            T.Check(!book.IsDue(moment + SharedMoments.GraceMs, out _), "too late");
            book.Done(moment);
            T.Check(!book.IsDue(moment + 100, out _), "once only");
        }

        [Test]
        private static void WhoComesLaterKnowsWhatWasBefore()
        {
            var book = Book();
            long moment = book.MomentOf(40);
            T.Check(book.IsDue(moment, out int seed), "due");
            var before = book.SeedsOfThePast(moment + SharedMoments.GraceMs - 1, 3).ToList();
            var after = book.SeedsOfThePast(moment + SharedMoments.GraceMs, 3).ToList();
            T.Check(before.Count == 3 && !before.Contains(seed), "one that can still be done is not over");
            T.Check(after[2] == seed && after[0] == before[1] && after[1] == before[2], "the oldest first");
        }

        // menus-drop 2026-12-28_11-14-07: the chest appeared 0.3 s after the moment 16 and was not ready before that one was over.
        [Test]
        private static void WhoMissesOneKnowsIt()
        {
            var chest = new SharedMoments("MimicNpc", 4000, 7000);
            long moment = chest.MomentOf(16), over = moment + SharedMoments.GraceMs;
            T.Check(moment == 88230, "as in the recording: " + moment);
            chest.Settle(moment + 300);
            T.Check(chest.IsDue(moment + 300, out int seed) && !chest.HasMissed(over - 1), "it can still be done");
            T.Check(!chest.IsDue(over, out _) && chest.HasMissed(over), "missed");
            T.Check(chest.SeedsOfThePast(over, 40).Last() == seed, "and now one of those that have been");
            chest.Settle(over);
            T.Check(!chest.HasMissed(over) && !chest.HasMissed(chest.MomentOf(17) + SharedMoments.GraceMs - 1), "settled until the next");
            chest.Done(chest.MomentOf(17) + 10);
            chest.Settle(chest.MomentOf(17) + 11); // somebody speaks to it just then
            T.Check(!chest.HasMissed(chest.MomentOf(17) + 11) && !chest.HasMissed(chest.MomentOf(17) + SharedMoments.GraceMs), "one that was done is not missed");
            T.Check(chest.HasMissed(chest.MomentOf(18) + SharedMoments.GraceMs), "the next is");
        }
    }
}
