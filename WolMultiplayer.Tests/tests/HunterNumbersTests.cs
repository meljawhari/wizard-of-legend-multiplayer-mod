using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HunterNumbersTests
    {
        [Test]
        private static void ADragonIsKnownByItsCastAndItsPlaceInIt()
        {
            var host = new HunterNumbers();
            var guest = new HunterNumbers();
            ushort first = HunterNumbers.Cast(500, 1), second = HunterNumbers.Cast(620, 1);
            T.Check(host.Next(first) == 0 && host.Next(first) == 1, "two of one cast");
            T.Check(host.Next(second) == 0, "a new cast begins anew");
            T.Check(guest.Next(second) == 0, "a guest that did not have the first cast gives the second one's the same number");
            T.Check(first != second && HunterNumbers.Cast(500, 2) != first, "another press, or the same one held");
            T.Check(HunterNumbers.Cast(500 + 256, 1) != first, "one 4.3 s later: a dragon of the first can still fly");
            T.Equal((ushort)0, HunterNumbers.Cast(65535, 1), "it goes round after 18 minutes");
        }

        [Test]
        private static void AFriendsBombBurstsAtTheHostsWord()
        {
            T.Check(HunterNumbers.Bursts(true, false, 0f), "the own one at once");
            T.Check(!HunterNumbers.Bursts(false, false, 0.35f), "a friend's waits: the longest that was seen");
            T.Check(HunterNumbers.Bursts(false, true, 0f), "the word is here");
            T.Check(HunterNumbers.Bursts(false, false, 0.5f), "no word ever came");
        }

        [Test]
        private static void ANewSessionBeginsAnewEvenWithTheSameCast()
        {
            var host = new HunterNumbers();
            host.Next(7);
            host.Forget();
            T.Equal((byte)0, host.Next(7), "a guest that has just joined begins there too");
        }
    }
}
