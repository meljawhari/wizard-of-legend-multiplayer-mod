using WolMultiplayer.AutoTest;

namespace WolMultiplayer.Tests
{
    internal static class EnemyGroupRuleTests
    {
        private static EnemyGroupRule.Group Group(int games, string kinds, EnemyGroupRule.Group? within = null, bool leftOut = false) =>
            new EnemyGroupRule.Group { Games = games, Kinds = kinds.Split(' '), Within = within, LeftOut = leftOut };

        // group-balance 2027-01-02 03-08-35: "6>9 4>4" was red, and the four were the last ones of the nine.
        [Test]
        private static void APartOfAGroupIsNotAskedToGrowAgain()
        {
            var room = Group(6, "Rogue Mage Rogue Mage Rogue Knight Archer Archer Blob");
            T.Check(EnemyGroupRule.IsRight(room, 1.5f), "6 > 9");
            T.Check(EnemyGroupRule.IsRight(Group(4, "Knight Archer Archer Blob", room, true), 1.5f), "the last four of it");
            T.Check(!EnemyGroupRule.IsRight(Group(4, "Knight Archer Archer Blob Blob Blob", room, true), 1.5f), "grown twice");
            T.Check(!EnemyGroupRule.IsRight(Group(4, "Mage Rogue Mage Rogue", room, true), 1.5f), "not the last ones of the group");
        }

        [Test]
        private static void EveryOtherGroupHasToGrow()
        {
            T.Check(!EnemyGroupRule.IsRight(Group(4, "Rogue Mage Knight Archer"), 1.5f), "four that stayed four");
            T.Check(!EnemyGroupRule.IsRight(Group(4, "Rogue Mage Knight Archer"), 1.25f), "the same with a quarter more");
            T.Check(!EnemyGroupRule.IsRight(Group(4, "Rogue Mage Knight Archer", null, true), 1.5f), "the mod took it for a part, and it is none");
            T.Check(!EnemyGroupRule.IsRight(Group(1, "Rogue", Group(3, "Mage Mage Mage Rogue"), false), 1.5f), "a part that the mod took for a group");
            T.Check(EnemyGroupRule.IsRight(Group(1, "Rogue"), 1.5f) && EnemyGroupRule.IsRight(Group(1, "Rogue Rogue"), 1.5f), "one is one or two");
            T.Check(!EnemyGroupRule.IsRight(Group(1, "Rogue Rogue Rogue"), 1.5f), "never three");
        }
    }
}
