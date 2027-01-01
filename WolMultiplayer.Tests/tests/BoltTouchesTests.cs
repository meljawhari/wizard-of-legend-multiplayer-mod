// Network/BoltTouches.cs
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BoltTouchesTests
    {
        // playthrough-fire 2026-12-28_18-25-11, 887.9 s: the host's bolt struck one wizard, the guest's copy met two.
        [Test]
        private static void AfterTheHostsWordOnlyThoseWhomItNamesAreStruck()
        {
            var bolts = new BoltTouches();
            bolts.Told(7, 1, 0f);
            T.Check(!bolts.Strikes(7, 0, 0f), "a friend whom the host's did not strike");
            T.Check(bolts.Strikes(7, 1, 0f), "the one whom it struck");
            T.Check(!bolts.Strikes(7, 1, 0f), "once only");
            bolts.Told(7, 0, 0f);
            T.Check(bolts.Strikes(7, 0, 0f), "named later");
            T.Check(bolts.Strikes(8, 0, 0f), "of another bolt nothing is known");
        }

        // attack-meets-1 2026-12-28_22-35-45: the copy touched one and was over, and the words named two.
        [Test]
        private static void WhomTheCopyTouchedAloneIsNotTheOnlyOneToBeStruck()
        {
            var bolts = new BoltTouches();
            T.Check(bolts.Strikes(7, 0, 0f), "its own touch");
            bolts.Told(7, 0, 0f);
            bolts.Told(7, 1, 0f);
            T.Check(!bolts.Strikes(7, 0, 0f), "not twice");
            T.Check(bolts.Strikes(7, 1, 0f), "the other one whom the host names");
        }

        [Test]
        private static void WithoutAWordEveryScreenGoesByItsOwnTouch()
        {
            var bolts = new BoltTouches();
            for (int slot = 0; slot < 4; slot++)
            {
                T.Check(!bolts.HasStruck(7, slot, 0f), "not yet");
                T.Check(bolts.Strikes(7, slot, 0f), "struck");
                T.Check(bolts.HasStruck(7, slot, 0f), "noted");
            }
            bolts.Clear();
            T.Check(!bolts.HasStruck(7, 0, 0f) && bolts.Strikes(7, 0, 0f), "a new floor");
        }

        // The archer has gone through 256 states since, so its next bolt has the number of that one.
        [Test]
        private static void ABoltWithTheNumberOfAnOldOneStrikes()
        {
            int first = RecentWordsTests.NumberAfter(0), again = RecentWordsTests.NumberAfter(256);
            T.Equal(first, again, "one byte counts the states");
            var bolts = new BoltTouches();
            bolts.Told(first, 1, 0f);
            T.Check(bolts.Strikes(first, 1, 0.1f), "the first one");
            T.Check(!bolts.Strikes(first, 1, 1.5f), "once, for as long as a bolt lives");
            T.Check(!bolts.Strikes(first, 0, 1.5f), "nobody whom the host did not name");
            T.Check(!bolts.HasStruck(again, 1, RecentWordsTests.FastestRoundSec), "256 states later nobody was struck");
            T.Check(bolts.Strikes(again, 1, RecentWordsTests.FastestRoundSec), "the same wizard again");
            T.Check(bolts.Strikes(again, 0, RecentWordsTests.FastestRoundSec), "and one whom the host had not named then");
        }
    }
}
