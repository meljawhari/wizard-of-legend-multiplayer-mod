using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal enum SprungKind : byte { Trap, Spikes, IceTrap }

    internal struct Sprung
    {
        public SprungKind Kind;
        public float X, Y;
        public int Number; // of an enemy's ice trap: the same on every screen (AttackDice.SeedOf), by which it is told apart; 0: by the place
    }

    internal sealed class SprungMessage
    {
        public bool NewFloor; // forget everything before this
        public bool Earlier;  // it was so before this guest came: no sound, and at its end at once
        public List<Sprung> Traps = new List<Sprung>();
    }

    // TrapSprung 0x5A, host to guests: traps that somebody has set off by stepping on them. Uses no Unity type.
    //   [u8 flags: 1 new floor, 2 earlier][u8 n]{[u8 kind][f32 x,y][i32 number]}*n
    internal static class TrapSprungWire
    {
        internal const int MaxTraps = 100;
        private const int HeadSize = 2, TrapSize = 13;
        private const byte FlagNewFloor = 1, FlagEarlier = 2;

        internal static byte[] Write(SprungMessage message)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)((message.NewFloor ? FlagNewFloor : 0) | (message.Earlier ? FlagEarlier : 0)));
                w.Write((byte)message.Traps.Count);
                foreach (var trap in message.Traps)
                {
                    w.Write((byte)trap.Kind);
                    w.Write(trap.X);
                    w.Write(trap.Y);
                    w.Write(trap.Number);
                }
                return ms.ToArray();
            }
        }

        // Throws on a message that is not valid as a whole.
        internal static SprungMessage Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                byte flags = r.ReadByte();
                int count = r.ReadByte();
                if (flags > (FlagNewFloor | FlagEarlier) || count > MaxTraps || data.Length != HeadSize + count * TrapSize)
                    throw new InvalidDataException($"sprung traps: flags {flags}, {count} in {data.Length} bytes");
                var message = new SprungMessage { NewFloor = (flags & FlagNewFloor) != 0, Earlier = (flags & FlagEarlier) != 0 };
                for (int i = 0; i < count; i++)
                {
                    var trap = new Sprung { Kind = (SprungKind)r.ReadByte(), X = WireRead.Finite(r), Y = WireRead.Finite(r), Number = r.ReadInt32() };
                    if (trap.Kind > SprungKind.IceTrap) throw new InvalidDataException($"sprung trap of kind {trap.Kind}");
                    message.Traps.Add(trap);
                }
                return message;
            }
        }
    }

    /// <summary>Guest: what to do with the news of a trap.</summary>
    internal static class SprungTrap
    {
        internal enum Step { Wait, Show, Forget }

        internal const float BusySec = 0.5f;  // its last turn, begun later here, may last that much longer: then it starts anew all the same
        internal const float LostSec = 1f;    // one that begins later than this would hurt nobody any more
        internal const float SpikesSec = 10f; // spikes stay out: worth waiting for until the floor stands

        internal const int MostKept = 2 * TrapSprungWire.MaxTraps; // a floor has far fewer

        /// <summary>One more to be shown. When there are too many the oldest goes, which is the nearest to being forgotten.</summary>
        internal static void Keep<T>(List<T> waiting, T news)
        {
            if (waiting.Count >= MostKept) waiting.RemoveAt(0);
            waiting.Add(news);
        }

        /// <summary>there: it is on this screen. busy: it still goes on from the time before. age: seconds since the news came.</summary>
        internal static Step Next(SprungKind kind, bool there, bool busy, float age)
        {
            if (!there) return age < (kind == SprungKind.Spikes ? SpikesSec : LostSec) ? Step.Wait : Step.Forget;
            if (kind != SprungKind.Trap) return busy ? Step.Forget : Step.Show; // out or burst already, and that is all they do
            if (age >= LostSec) return Step.Forget;
            return busy && age < BusySec ? Step.Wait : Step.Show;
        }
    }
}
