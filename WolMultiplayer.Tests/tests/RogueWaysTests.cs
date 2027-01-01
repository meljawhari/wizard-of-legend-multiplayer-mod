// Network/RogueWays.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RogueWaysTests
    {
        private const int Own = 1, Rogue = 77;

        // The guest's own rogue in arcana-meets-versus-1 2026-12-30_13-14-19: it turned at 0 and 0.115 s, and each of the host's words came 0.065 s after its turn, when the slash (0.05 s)
        // was to be seen. Both strikes went 120 degrees another way.
        [Test]
        private static void AWordThatCameAfterTheFirstSlashTurnsTheSecond()
        {
            var ways = new RogueWays();
            T.Check(!ways.TryTake(Own, Rogue, false, 0f, out _, out _), "at the first turn nobody knows the host's way");
            ways.Hear(Own, Rogue, false, -0.5f, 0.9f, 0.065f);
            T.Check(ways.TryTake(Own, Rogue, false, 0.065f, out float x, out _) && x == -0.5f, "the word of the first strike, too late for its slash");
            T.Check(ways.TryTake(Own, Rogue, true, 0.115f, out x, out float y) && x == -0.5f && y == 0.9f, "at the second turn its own word is not here: it goes the way of the first");
            T.Check(!ways.TryTake(Own, Rogue, true, 0.13f, out _, out _), "that once only, or it would turn in every picture");
            ways.Hear(Own, Rogue, true, -0.52f, 0.88f, 0.18f);
            T.Check(ways.TryTake(Own, Rogue, true, 0.18f, out x, out _) && x == -0.52f, "the second's own word still counts: it jumps back from there");
            T.Check(!ways.TryTake(Own, Rogue, true, 0.19f, out _, out _), "once");
        }

        // The own rogue of guest 1 in moments-random-fight 2026-12-31_01-03-25, 37.2 s, in seconds from its first turn. The word turned its second slash by 39 degrees in time, and the recording kept the
        // way of before: it was asked for a record made after the second turn, and none ever is.
        [Test]
        private static void TheRecordOfTheSecondStrikeIsMadeBeforeItTurns()
        {
            const float Made = -0.18f, FirstTurn = 0f, FirstIsOver = 0.1f;
            T.Check(RogueWays.IsItsRecord(FirstIsOver, FirstTurn, again: true), "the second strike's, a frame before the turn at 0.117 s");
            T.Check(!RogueWays.IsItsRecord(Made, FirstTurn, again: true), "not what was written as the rogue came");
            T.Check(!RogueWays.IsItsRecord(Made, FirstTurn, again: false) && !RogueWays.IsItsRecord(FirstIsOver, FirstTurn, again: false), "the first strike has none");
        }

        [Test]
        private static void AWordThatIsThereInTimeGoesBeforeTheFirsts()
        {
            var ways = new RogueWays();
            ways.Hear(0, Rogue, false, 1f, 0f, 0f);
            ways.Hear(0, Rogue, true, 0f, 1f, 0.1f);
            T.Check(ways.TryTake(0, Rogue, true, 0.12f, out float x, out float y) && x == 0f && y == 1f, "the second strike goes its own way");
            T.Check(!ways.TryTake(0, Rogue, true, 0.13f, out _, out _), "and not the first's after it");
            T.Check(ways.TryTake(0, Rogue, false, 0.13f, out x, out _) && x == 1f, "the first's is there for the first");
        }

        [Test]
        private static void NobodyTakesTheWordOfAnother()
        {
            var ways = new RogueWays();
            ways.Hear(0, Rogue, false, 1f, 0f, 0f);
            T.Check(!ways.TryTake(1, Rogue, false, 0f, out _, out _) && !ways.TryTake(0, Rogue + 1, true, 0f, out _, out _), "another wizard's, another rogue");
            T.Check(!ways.TryTake(0, Rogue, true, RogueWays.KeptSec + 0.1f, out _, out _), "an old one");
            ways.Hear(0, Rogue, true, 0f, 0f, 2f);
            T.Check(ways.IsEmpty, "no way at all is none, and old ones are let go");
        }
    }
}
