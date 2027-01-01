// Network/RailWord.cs: where a Bolt Rail burst on the host, as a kind of Rebound 0x4B.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RailWordTests
    {
        [Test]
        private static void TheWordIsRead()
        {
            for (int slot = 0; slot < 4; slot++)
                foreach (bool enhanced in new[] { false, true })
                {
                    var word = RailWord.Of(-77, slot, enhanced, 12.5f, -3.25f);
                    var read = ReboundWire.Read(ReboundWire.Write(word));
                    T.Equal(word, read, "slot " + slot);
                    T.Check(RailWord.Is(read) && RailWord.SlotOf(read) == slot && RailWord.IsEnhanced(read) == enhanced, "slot " + slot + ", enhanced " + enhanced);
                    T.Check(!(read.IsLeap || read.IsThrow || read.IsLanding || read.IsGone || read.IsSpark || read.IsAtWall || read.IsLastWall || read.IsStop || read.IsNotThrown), "of no other kind");
                }
        }

        [Test]
        private static void ARailWithoutANumberStillHasAWord() => T.Equal(1, RailWord.Of(0, 2, false, 1f, 2f).Flight, "a word about flight 0 is refused");

        [Test]
        private static void ABadWordIsRefused()
        {
            var word = RailWord.Of(5, 1, true, 1f, 2f);
            word.Way = 8;
            Refused(ReboundWire.Write(word), "a wizard that cannot be");
            byte[] good = ReboundWire.Write(RailWord.Of(5, 1, true, 1f, 2f)), longer = new byte[good.Length + 1], shorter = new byte[good.Length - 1];
            good.CopyTo(longer, 0);
            System.Array.Copy(good, shorter, shorter.Length);
            Refused(longer, "a byte too many");
            Refused(shorter, "a byte too few");
            var turn = RailWord.Of(5, 1, false, 1f, 2f);
            turn.Nth = 1;
            T.Check(!RailWord.Is(turn), "a bounce is no burst");
        }

        private static void Refused(byte[] data, string what)
        {
            try { ReboundWire.Read(data); }
            catch (InvalidDataException) { return; }
            catch (EndOfStreamException) { return; }
            T.Check(false, "not refused: " + what);
        }
    }
}
