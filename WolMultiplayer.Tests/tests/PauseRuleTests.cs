// Network/PauseRule.cs: when the world stands for all.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PauseRuleTests
    {
        [Test]
        private static void TheHostsPauseOutlastsTheLastFriend()
        {
            foreach (bool versus in new[] { false, true })
            {
                var rule = new PauseRule();
                T.Equal(!versus, rule.Stands(true, 1, true, versus), "both in the menu, versus " + versus);
                rule.Left(!versus);
                T.Check(rule.Stands(true, 0, true, versus), "the friend is gone and the host in its menu");
                rule.Joined(true);
                T.Check(rule.Stands(true, 1, false, versus) && rule.HostsOwn, "it is back: the world still stands");
                rule.MenuChanged();
                T.Check(!rule.Stands(false, 1, false, versus) && !rule.HostsOwn, "the host closes its menu: it runs at once");
                T.Check(!rule.Stands(true, 1, false, versus), "and with a friend there one menu does not stop it");
            }
        }

        [Test]
        private static void AFriendsMenuDoesNotStopTheHostWhoStays()
        {
            var rule = new PauseRule();
            T.Check(!rule.Stands(false, 1, false, false), "the friend alone is in its menu");
            rule.Left(false);
            T.Check(!rule.Stands(false, 0, false, false), "it is gone");
            rule.Joined(false);
            T.Check(!rule.Stands(false, 1, false, false), "and back");
        }

        [Test]
        private static void WithOthersThereAPauseThatSomebodyLeftIsOver()
        {
            var rule = new PauseRule();
            T.Check(rule.Stands(true, 2, true, false), "all three");
            rule.Left(true);
            T.Check(!rule.Stands(true, 1, true, false), "one has left, the other one is still in its menu");
            rule.MenuChanged();
            T.Check(rule.Stands(true, 1, true, false), "a menu was opened anew");
            rule.Left(true);
            T.Check(rule.Stands(true, 0, true, false), "nobody is left");
        }

        // Its menu opened between the last look and the friend's arrival.
        [Test]
        private static void AMenuOpenedAsTheFriendArrivesCounts()
        {
            var rule = new PauseRule();
            rule.Stands(false, 0, false, false);
            rule.Joined(true);
            T.Check(rule.Stands(true, 1, false, false), "the game itself has stopped the world, and it stays so");
        }
    }
}
