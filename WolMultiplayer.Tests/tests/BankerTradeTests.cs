// A trade with the banker (LootEvent kind 6), and strings whose length is no number.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class BankerTradeTests
    {
        [Test]
        private static void GoldThatCameInDuringTheTradeStays()
        {
            T.Equal(1000, BankerTrade.Taken(1000, 0, 1007), "7 were picked up while the news was on its way");
            T.Equal(1000, BankerTrade.Taken(1000, 0, 1000), "nothing else happened");
            T.Equal(900, BankerTrade.Taken(1000, 0, 900), "a purchase came first: never below nothing");
            T.Equal(1090, BankerTrade.Taken(1000, 90, 1097), "a relic turned the platinum into gold, which the banker took too");
            T.Equal(500, BankerTrade.Taken(int.MaxValue, 90, 500), "a made-up amount");
            T.Equal(0, BankerTrade.Taken(-5, 0, 500), "less than nothing");
        }

        private static string Settled(int paid, int given, int purse, int most = 9999) =>
            BankerTrade.Settle(ref paid, ref given, purse, most) ? $"{given} for {paid}" : "no trade";

        [Test]
        private static void TheHostKnowsWhatABankerPays()
        {
            T.Equal("1000 for 90", Settled(90, 1000, 1000), "9%");
            T.Equal("1000 for 125", Settled(125, 1000, 1000), "with the token");
            T.Equal("no trade", Settled(126, 1000, 1000), "more than with the token");
            T.Equal("1 for 1", Settled(1, 1, 1000), "rounded up");
            T.Equal("no trade", Settled(125, 10, 1000), "too much for the gold it says it gave");
            T.Equal("no trade", Settled(0, 1000, 1000) , "nothing");
            T.Equal("no trade", Settled(-1, 1000, 1000), "less than nothing");
            T.Equal("no trade", Settled(1, -1, 1000), "for less than nothing");
            T.Equal("no trade", Settled(1, 0, 1000), "for nothing");
            T.Equal("no trade", Settled(100, 1000, 1000, 99), "more than a purse holds");
        }

        [Test]
        private static void ATradeCountsForTheGoldThatIsLeft()
        {
            T.Equal("300 for 27", Settled(27, 300, 307), "7 were picked up meanwhile");
            T.Equal("100 for 9", Settled(27, 300, 100), "200 were spent meanwhile");
            T.Equal("100 for 13", Settled(38, 300, 100), "with the token");
            T.Equal("no trade", Settled(27, 300, 0), "all was spent");
            // What the game paid in recorded runs, and by its own code: 0.09 is a little more than that as a float.
            foreach (var (gold, pays) in new[] { (100, 9), (200, 18), (300, 28), (1000, 90) })
                T.Equal($"{gold} for {pays}", Settled(900, 10000, gold), "rounded as the game does");
        }

        [Test]
        private static void TheTraderGivesBackWhatWasTooMuch()
        {
            // Its last trade is answered.
            string Back(OwnTrade trade, int number, int counts)
            {
                trade.Answer(number, counts);
                return $"{trade.TooMuch(out _, out int inWallet)}, {inWallet} in the wallet";
            }
            const string Nothing = "0, 0 in the wallet";
            var own = new OwnTrade();
            T.Equal(Nothing, Back(own, 0, 0), "an answer without a trade");
            T.Equal(Nothing, Back(own, own.Made(27, 27), 27), "all is well");
            T.Equal(Nothing, Back(own, 1, 0), "only one answer counts");
            T.Equal("18, 18 in the wallet", Back(own, own.Made(27, 27), 9), "some gold was gone");
            T.Equal(Nothing, Back(own, 2, 9), "said again to one who has heard it");
            T.Equal("18, 0 in the wallet", Back(own, own.Made(27, 0), 9), "a relic had taken the platinum, so none leaves the save");
            T.Equal("27, 5 in the wallet", Back(own, own.Made(27, 5), -3), "the wallet was nearly full");
        }

        [Test]
        private static void ATradeIsSettledOnceAfterAReturn()
        {
            int Back(OwnTrade trade) => trade.TooMuch(out _, out _);
            var own = new OwnTrade();
            int first = own.Made(27, 27);
            T.Equal(0, Back(own), "no answer yet: nothing moves");
            own.Answer(first, 9);
            T.Equal(18, Back(own), "the answer that was lost is said again");
            own.Answer(first, 9);
            T.Equal(0, Back(own), "and once more");

            int second = own.Made(50, 50);
            T.Equal(first + 1, second, "every trade has its own number");
            own.Answer(first, 9);
            T.Equal(50, Back(own), "the last that the host knows is the one before: it never heard of this one");
            own.Answer(second, 50);
            T.Equal(0, Back(own), "settled is settled");

            own.Made(30, 30);
            own.Answer(BankerTrade.NoneYet, 0);
            T.Equal(30, Back(own), "the host knows of no trade at all");
            own.Made(30, 30);
            own.Answer(BankerTrade.Stranger, 0);
            T.Equal(0, Back(own), "another host: it cannot tell");
            own.Answer(BankerTrade.NoneYet, 0);
            T.Equal(0, Back(own), "nor when the connection to that one is lost and comes back");
            int last = own.Made(30, 30);
            own.Answer(last + 1, 0);
            T.Equal(0, Back(own), "a number that was never given");
            own.Answer(last, 30);
            T.Equal(0, Back(own), "and then the true one");
        }

        [Test]
        private static void ABrokenStringIsBadDataLikeAnyOther()
        {
            BinaryReader Over(params byte[] data) => new BinaryReader(new MemoryStream(data));
            T.Throws<InvalidDataException>(() => WireRead.Text(Over(Enumerable.Repeat((byte)0xFF, 64).ToArray())), "a length that is no number");
            T.Throws<InvalidDataException>(() => WireRead.Text(Over(0xFF, 0xFF, 0xFF, 0xFF, 0x0F)), "a length below zero");
            T.Throws<EndOfStreamException>(() => WireRead.Text(Over()), "nothing");
            T.Throws<EndOfStreamException>(() => WireRead.Text(Over(5, 65)), "cut");
            T.Equal("Ice", WireRead.Text(Over(3, 73, 99, 101)), "a whole one");
            // How far a run is (RunProgress.cs): a number that no run can have is refused
            T.Equal(WireRead.MostStages, WireRead.Count(Over((byte)WireRead.MostStages, 0, 0, 0), WireRead.MostStages), "the last stage that is believed");
            T.Throws<InvalidDataException>(() => WireRead.Count(Over((byte)(WireRead.MostStages + 1), 0, 0, 0), WireRead.MostStages), "one stage more");
            T.Throws<InvalidDataException>(() => WireRead.Count(Over(0xFF, 0xFF, 0xFF, 0xFF), WireRead.MostStages), "below zero");
            T.Throws<EndOfStreamException>(() => WireRead.Count(Over(5, 0), WireRead.MostStages), "a cut number");
        }

        [Test]
        private static void NobodyReadsAStringWithoutThatCare()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            string mod = Path.Combine(root, "WolMultiplayer");
            var skip = new[] { "AutoTest", "bin", "obj", "lib" }.Select(d => Path.Combine(mod, d) + Path.DirectorySeparatorChar).ToArray();
            var bare = Directory.GetFiles(mod, "*.cs", SearchOption.AllDirectories)
                .Where(f => !skip.Any(d => f.StartsWith(d, StringComparison.OrdinalIgnoreCase)) && File.ReadAllText(f).Contains(".ReadString()"))
                .Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal);
            T.Equal("WireRead.cs", string.Join(", ", bare), "files that call BinaryReader.ReadString");
        }
    }
}
