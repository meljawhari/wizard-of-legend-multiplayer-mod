// Network/GrassCutWire.cs.
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class GrassCutWireTests
    {
        private static byte[] Bytes(int spots, bool newFloor = false, bool earlier = false)
        {
            var message = new GrassCutMessage { NewFloor = newFloor, Earlier = earlier };
            for (int i = 0; i < spots; i++) message.Spots.Add(new GrassSpot { X = i + 0.5f, Y = -i });
            return GrassCutWire.Write(message);
        }

        [Test]
        private static void ComesBackAsWritten()
        {
            var read = GrassCutWire.Read(Bytes(3, earlier: true));
            T.Check(read.Earlier && !read.NewFloor, "flags");
            T.Equal(3, read.Spots.Count, "count");
            T.Check(read.Spots[2].X == 2.5f && read.Spots[2].Y == -2f, "place");
            T.Check(GrassCutWire.Read(Bytes(0, newFloor: true)).NewFloor, "new floor");
        }

        [Test]
        private static void AFullOneFitsIntoAGuestsMessage()
        {
            T.Check(Bytes(GrassCutWire.MaxSpots).Length <= MsgPolicy.HostInboundMax, "size");
            T.Throws<InvalidDataException>(() => GrassCutWire.Read(Bytes(GrassCutWire.MaxSpots + 1)), "one more");
        }

        [Test]
        private static void RefusesWhatIsNotValid()
        {
            var good = Bytes(2);
            T.Throws<InvalidDataException>(() => GrassCutWire.Read(good.Concat(new byte[1]).ToArray()), "extra byte");
            T.Throws<InvalidDataException>(() => GrassCutWire.Read(good.Take(good.Length - 1).ToArray()), "cut");
            T.Throws<InvalidDataException>(() => GrassCutWire.Read(new byte[] { 4, 0 }), "flags");
            var nan = new GrassCutMessage();
            nan.Spots.Add(new GrassSpot { X = float.NaN });
            T.Throws<InvalidDataException>(() => GrassCutWire.Read(GrassCutWire.Write(nan)), "NaN");
        }
    }
}
