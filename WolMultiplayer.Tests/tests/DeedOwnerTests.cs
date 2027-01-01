// Network/DeedOwner.cs: which achievements may go to the own account in a session.
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class DeedOwnerTests
    {
        // The game's own list (its enum Achievement). tools/Catalog finds every place that gives one.
        private static readonly string[] OfTheGame =
        {
            "CompleteTutorial", "DefeatIceBoss", "DefeatEarthBoss", "DefeatFireBoss", "DefeatFinalBoss", "DefeatPinata", "UnlockHalfArcana",
            "UnlockHalfRelics", "UnlockAllArcana", "UnlockAllRelics", "UnlockAllOutfits", "StartCoopRun", "HitSpellCombo", "DestroyPaintings",
            "PerfectBoss", "SpeedRun", "MaxGems", "HoldFourCursed", "UnlockThreeChaos",
        };

        [Test]
        private static void EveryAchievementHasAnOwner() =>
            T.Equal(string.Join(" ", OfTheGame.OrderBy(a => a)), string.Join(" ", DeedOwner.Known.OrderBy(a => a)), "the lists");

        [Test]
        private static void AFriendsDeedGivesNothing()
        {
            foreach (string one in new[] { "PerfectBoss", "HitSpellCombo" })
            {
                T.Check(!DeedOwner.MayUnlock(one, byOwnWizard: false, sawTheRun: true), one + " by the game's own call, which asks for the group");
                T.Check(DeedOwner.MayUnlock(one, byOwnWizard: true, sawTheRun: true), one + " by the own wizard");
            }
            foreach (string all in OfTheGame.Where(a => DeedOwner.OwnerOf(a) != Deed.OneWizard))
                T.Check(DeedOwner.MayUnlock(all, false, true), all + " is the group's or the own save's");
            T.Check(!DeedOwner.MayUnlock("SomethingNew", true, true), "one that nobody has looked at is given to nobody");
        }

        [Test]
        private static void WhoComesIntoTheEndingRanNoQuickRun()
        {
            T.Check(!DeedOwner.MayUnlock("SpeedRun", false, sawTheRun: false), "the own clock stands at nothing");
            T.Check(DeedOwner.MayUnlock("DefeatFinalBoss", false, sawTheRun: false), "nothing else goes by the clock");
        }

        [Test]
        private static void WhoLayOnTheGroundWasNotUnhurt()
        {
            T.Check(DeedOwner.Unhurt(300, 300) && DeedOwner.Unhurt(300, 320), "as the game: no less than before");
            T.Check(!DeedOwner.Unhurt(300, 299), "a scratch");
            T.Check(!DeedOwner.Unhurt(0, 0), "down as the fight began: the game says yes");
            T.Check(!DeedOwner.Unhurt(0, 100), "and brought back in it");
            T.Check(!DeedOwner.Unhurt(int.MaxValue, 300), "who joined in the middle");
        }
    }
}
