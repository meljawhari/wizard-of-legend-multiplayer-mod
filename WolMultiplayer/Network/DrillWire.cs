using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct DrillNews
    {
        public int Drill; // the seed of its dice, the same on every screen
        public bool Ends; // else it touched somebody or a wall
        public float X, Y;
    }

    // Drill 0x52, host to guests: where drills of earth touched something and where they were over, those of one frame, see DrillSync.
    //   [u8 n] n x [i32 drill][u8 1 = it is over][f32 x][f32 y]
    // Uses no Unity type.
    internal static class DrillWire
    {
        internal const int Most = 64;

        /// <summary>One more of this frame. Several that a drill touches in one frame are one touch.</summary>
        internal static void Add(List<DrillNews> frame, DrillNews news)
        {
            int before = frame.FindLastIndex(n => n.Drill == news.Drill);
            if (before >= 0 && !frame[before].Ends && !news.Ends) frame[before] = news;
            else frame.Add(news);
        }

        internal static byte[] Write(List<DrillNews> frame)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)frame.Count);
                foreach (var news in frame)
                {
                    w.Write(news.Drill);
                    w.Write((byte)(news.Ends ? 1 : 0));
                    w.Write(news.X);
                    w.Write(news.Y);
                }
                return ms.ToArray();
            }
        }

        internal static List<DrillNews> Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                int count = r.ReadByte();
                if (count == 0 || count > Most) throw new InvalidDataException($"{count} drills");
                var frame = new List<DrillNews>(count);
                for (int i = 0; i < count; i++)
                {
                    int drill = r.ReadInt32();
                    byte ends = r.ReadByte();
                    if (drill == 0) throw new InvalidDataException("no drill");
                    if (ends > 1) throw new InvalidDataException($"drill event {ends}");
                    frame.Add(new DrillNews { Drill = drill, Ends = ends == 1, X = WireRead.Finite(r), Y = WireRead.Finite(r) });
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("drill: bytes left over");
                return frame;
            }
        }
    }
}
