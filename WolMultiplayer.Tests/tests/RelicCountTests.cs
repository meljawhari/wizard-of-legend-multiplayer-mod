// Network/RelicCount.cs
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RelicCountTests
    {
        private const string Key = "1/HalfGlass";

        private static void Look(ToldAgain screen, string value, float now, bool loading = false)
        {
            screen.BeginRound();
            screen.See(Key, value, loading, now);
            screen.EndRound();
        }

        // A guest that counted one enemy more or less kept that for the rest of the run.
        [Test]
        private static void AGuestThatCountedOtherwiseIsPutRight()
        {
            var host = new ToldAgain();
            var guest = new ToldAgain();
            string onGuest = "3";
            float rightAt = 0f;
            for (float now = 100f; now < 130f && rightAt == 0f; now += 0.25f)
            {
                if (now == 105f) onGuest = "4";
                Look(host, "3", now);
                Look(guest, onGuest, now);
                if (host.Tells(Key, now) && !RelicCount.Same(onGuest, "3") && guest.Takes(Key, onGuest, now)) rightAt = now;
            }
            T.Check(rightAt > 105f && rightAt <= 111f, $"right again at {rightAt}");
        }

        [Test]
        private static void OneThatIsCountingKeepsItsOwn()
        {
            var guest = new ToldAgain();
            Look(guest, "3", 100f);
            Look(guest, "3", 104f);
            T.Check(guest.Takes(Key, "3", 104f), "left alone");
            T.Check(!guest.Takes(Key, "4", 104f), "it has changed since the last look");
            Look(guest, "4", 104.25f);
            T.Check(!guest.Takes(Key, "4", 106f), "the host may not have heard of it");
            T.Check(guest.Takes(Key, "4", 108f), "by then it has");
            Look(guest, "4", 109f, loading: true);
            T.Check(!guest.Takes(Key, "4", 110f), "a floor was being loaded");
            T.Check(!guest.Takes("1/other", "4", 110f), "a relic that is not there");
        }

        [Test]
        private static void ARelicThatIsGoneIsForgotten()
        {
            var host = new ToldAgain();
            Look(host, "3", 100f);
            T.Equal(1, host.Count, "worn");
            host.BeginRound();
            host.EndRound();
            T.Equal(0, host.Count, "taken off");
        }

        [Test]
        private static void OnlyWhatDiffersCounts()
        {
            T.Check(RelicCount.Same("", "0") && RelicCount.Same("0", ""), "nothing yet");
            T.Check(RelicCount.Same("", "True") && !RelicCount.Same("", "False"), "the crown is ready until it has been used");
            T.Check(RelicCount.Same("0.03", "0.0300001"), "added in another order");
            T.Check(!RelicCount.Same("0.0025", "0.005"), "the smallest step of a relic");
            T.Check(!RelicCount.Same("17", "18") && !RelicCount.Same("", "10") && !RelicCount.Same("True", "False"), "another count");
            T.Check(RelicCount.Same("0.4/0.2", "0.4/0.2000001") && !RelicCount.Same("0.4/0.2", "0.4/0.3"), "two numbers");
        }

        [Test]
        private static void BadMessagesAreRefused()
        {
            byte[] good = new RelicCount { Slot = 3, Relic = "PaperDefense", Memory = "200" }.Write();
            T.Equal(1 + 1 + 12 + 1 + 3, good.Length, "bytes");
            T.Equal("200", RelicCount.Read(good).Memory, "as written");
            T.Throws<InvalidDataException>(() => RelicCount.Read(new RelicCount { Slot = 4, Relic = "A" }.Write()), "slot 4");
            T.Throws<InvalidDataException>(() => RelicCount.Read(new RelicCount { Relic = new string('a', 65) }.Write()), "a name too long");
            T.Throws<InvalidDataException>(() => RelicCount.Read(new RelicCount { Relic = "A", Memory = new string('1', 33) }.Write()), "a memory too long");
            T.Throws<EndOfStreamException>(() => RelicCount.Read(new byte[] { 1, 5, 65 }), "cut off");
            var longer = new byte[good.Length + 1];
            good.CopyTo(longer, 0);
            T.Throws<InvalidDataException>(() => RelicCount.Read(longer), "too long");
        }
    }
}
