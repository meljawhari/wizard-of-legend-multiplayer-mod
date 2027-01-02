// Network/BurstBook.cs: which small fires of fire orbs and Fire Arcs have been there.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BurstBookTests
    {
        private const int Shot = -5, Other = 7, Whom = -300;

        // By time it was the same fire: the guest's first arc struck and the host's did not, and the host's second struck and the guest's did not.
        [Test]
        private static void AnArcThatOnlyTheGuestsStruckDoesNotStandForTheNextOne()
        {
            var book = new BurstBook();
            T.Check(book.ShowsOwn(Shot, Whom, 10f), "the own one shows");
            T.Check(!book.WasShown(Other, Whom, 1, 10.1f), "the host's other arc");
            T.Check(!book.WasShown(Shot, Whom + 1, 1, 10.1f), "the same arc at another one");
            T.Check(book.WasShown(Shot, Whom, 1, 10.9f), "the same one, however late its word comes");
            T.Check(book.WasShown(Shot, Whom, 1, 11f), "and its word once more");
        }

        [Test]
        private static void AnOrbStrikesTheSameOneOnItsWayOutAndBack()
        {
            var host = new BurstBook();
            T.Equal(1, host.Strikes(Shot, Whom, 10f), "out");
            T.Equal(1, host.Strikes(Other, Whom, 10f), "another orb");
            T.Equal(2, host.Strikes(Shot, Whom, 10.6f), "back");
            var guest = new BurstBook();
            T.Check(guest.ShowsOwn(Shot, Whom, 10f), "the own one, once");
            T.Check(guest.WasShown(Shot, Whom, 1, 10.7f), "one of the two was there");
            T.Check(!guest.WasShown(Shot, Whom, 2, 10.7f), "the second was not");
        }

        [Test]
        private static void ACopyThatStrikesAfterTheWordShowsNothingMore()
        {
            var book = new BurstBook();
            book.ShownByWord(Shot, Whom, 1, 10f);
            T.Check(book.WasShown(Shot, Whom, 1, 10f), "shown by the word");
            T.Check(!book.ShowsOwn(Shot, Whom, 10.3f), "the late copy");
            T.Check(book.ShowsOwn(Shot, Whom, 10.8f), "its second strike is another one");
        }

        // The blow that kills a seeker: its object is gone as the word comes, and the word knows it by its number only.
        [Test]
        private static void AFireAtOneThatIsGoneNowIsKnownByItsNumber()
        {
            const int Number = int.MaxValue - 7;
            var book = new BurstBook();
            T.Check(book.ShowsOwn(Shot, Whom, 10f, Number), "the own one shows");
            T.Check(book.WasShown(Shot, Number, 1, 10.1f), "its word, when the object is gone");
            T.Check(!book.WasShown(Shot, Number, 2, 10.1f), "a second strike that only the host's made");
            T.Check(!book.WasShown(Other, Number, 1, 10.1f), "another orb");
            book.ShownByWord(Shot, Whom, 2, 10.2f);
            T.Check(!book.ShowsOwn(Shot, Whom, 10.3f, Number), "the late copy makes none");
        }

        [Test]
        private static void ItForgetsByAge()
        {
            var book = new BurstBook();
            for (int i = 1; i <= 50; i++) book.Strikes(i, Whom, i);
            T.Check(book.Count <= (int)RecentWords<int>.KeepSec + 1, book.Count + " kept");
            // The numbers of what enemies make come round: nobody else has struck since, and the new shot is not the old one all the same.
            book.ShownByWord(Shot, Whom, 1, 100f);
            T.Check(!book.WasShown(Shot, Whom, 1, 114f), "an old shot's number again");
            T.Check(book.ShowsOwn(Shot, Whom, 114f), "its own fire shows");
            book.Clear();
            T.Equal(0, book.Count, "cleared");
        }
    }
}
