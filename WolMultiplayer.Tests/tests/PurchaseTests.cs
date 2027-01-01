// Network/SaleTurn.cs and UnseenGoods.cs: two wizards buy at once, on lines of different length.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class PurchaseTests
    {
        [Test]
        private static void AYesHoldsUntilItIsAnsweredHoweverLate()
        {
            var turn = new SaleTurn(4);
            T.Check(turn.Ask(1, 15), "the first");
            T.Check(!turn.Ask(2, 15) && !turn.Free, "nobody else, not the host either, while slot 1 may be buying");
            T.Equal(15, turn.Bought(1), "its news, whenever it comes");
            T.Equal(0, turn.Bought(1), "once for each yes");
            T.Equal(0, turn.Bought(2), "slot 2 had no yes");
            T.Check(!turn.Ask(2, 15), "until the shelves are closed");
        }

        [Test]
        private static void ATurnEndsWithTheAnswerTheGuestOrTheScene()
        {
            var turn = new SaleTurn(4);
            turn.Ask(1, 15);
            turn.Ends(2); // another one leaves
            T.Check(!turn.Free, "it is still the turn of slot 1");
            turn.Ends(1);
            T.Check(turn.Free && turn.Bought(1) == 0, "it said no, or is gone");
            turn.Ask(2, 15);
            turn.Over();
            T.Check(turn.Free, "another scene");
            T.Equal(15, turn.Bought(2), "what was bought just before that counts");
        }

        private static StoreGoods Goods(string id, int price, bool sold = false) => new StoreGoods { Id = id, Price = price, Sold = sold };

        [Test]
        private static void OtherGoodsAndAHigherPriceAreNew()
        {
            T.Check(UnseenGoods.AreNew(Goods("A", 100), Goods("B", 100)), "another relic");
            T.Check(UnseenGoods.AreNew(Goods("", 0, sold: true), Goods("", 50)), "a potion where one was sold");
            T.Check(UnseenGoods.AreNew(Goods("A", 100), Goods("A", 125)), "dearer");
            T.Check(!UnseenGoods.AreNew(Goods("A", 100), Goods("A", 75)), "cheaper is no reason to refuse");
            T.Check(!UnseenGoods.AreNew(Goods("A", 100), Goods("", 0, sold: true)), "sold: there is nothing to buy");
        }

        [Test]
        private static void APressCountsOnceItsPlayerCanHaveSeenTheGoods()
        {
            T.Check(UnseenGoods.PressedForOthers(0.05f, 0), "nobody is that fast");
            T.Check(!UnseenGoods.PressedForOthers(0.12f, 0), "the host's own player, who saw them at once");
            T.Check(UnseenGoods.PressedForOthers(0.25f, 200), "with 200 ms the guest pressed before it saw them");
            T.Check(!UnseenGoods.PressedForOthers(0.35f, 200), "after it");
            T.Check(!UnseenGoods.PressedForOthers(0.12f, -1), "a round trip that is not known yet");
        }
    }
}
