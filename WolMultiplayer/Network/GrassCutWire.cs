using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct GrassSpot
    {
        public float X, Y;
    }

    internal sealed class GrassCutMessage
    {
        public bool NewFloor; // forget everything before this
        public bool Earlier;  // cut before this guest came: no effect, no sound
        public List<GrassSpot> Spots = new List<GrassSpot>();
    }

    // GrassCut 0x3B. Uses no Unity type.
    //   host to guests: the tall grass that is cut. Guest to host: what its own wizard just cut.
    //   [u8 flags: 1 new floor, 2 earlier][u8 n]{[f32 x,y]}*n
    internal static class GrassCutWire
    {
        internal const int MaxSpots = 100;
        private const int HeadSize = 2, SpotSize = 8;
        private const byte FlagNewFloor = 1, FlagEarlier = 2;

        internal static byte[] Write(GrassCutMessage message)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)((message.NewFloor ? FlagNewFloor : 0) | (message.Earlier ? FlagEarlier : 0)));
                w.Write((byte)message.Spots.Count);
                foreach (var spot in message.Spots)
                {
                    w.Write(spot.X);
                    w.Write(spot.Y);
                }
                return ms.ToArray();
            }
        }

        // Throws on a message that is not valid as a whole.
        internal static GrassCutMessage Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte flags = r.ReadByte();
                int count = r.ReadByte();
                if (flags > (FlagNewFloor | FlagEarlier) || count > MaxSpots || data.Length != HeadSize + count * SpotSize)
                    throw new InvalidDataException($"cut grass: flags {flags}, {count} in {data.Length} bytes");
                var message = new GrassCutMessage { NewFloor = (flags & FlagNewFloor) != 0, Earlier = (flags & FlagEarlier) != 0 };
                for (int i = 0; i < count; i++)
                    message.Spots.Add(new GrassSpot { X = WireRead.Finite(r), Y = WireRead.Finite(r) });
                return message;
            }
        }
    }
}
