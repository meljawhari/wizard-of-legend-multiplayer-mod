using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // Numbers of the run that the game counts on every screen for itself.
    internal sealed class RunNumbers
    {
        internal struct FloorTime
        {
            public string Scene, Time; // the text as the results show it
        }

        public bool ClockStopped, CurseSold;
        public bool Cleared;           // this save has seen the last boss beaten: who stands in the hub, and who offers another round
        public bool InHub, Crates;     // the crates that stand in the hub until three bosses are beaten; only with InHub
        public float LevelTime, RunTime;
        public byte PotionsBought;     // each one makes the next heal less
        public ushort Deeds;           // see RunDeeds
        public byte[] Perfect = new byte[NetManager.MaxSlots]; // of each wizard: what the relic that grows with each boss beaten unhurt is worth, in tenths
        public readonly List<FloorTime> FloorTimes = new List<FloorTime>();

        public bool OnFloor;           // the rest says something
        public ushort Defeated, Enemies;
        public ushort Found, FoundByMap; // a bit for each Compass.CompassIndicatorType; ByMap: only the Stage Map shows it
        public bool WayBack;             // a portal at the start leads back to one of them, the one found or used last
        public float WayBackX, WayBackY;
        public bool[] Open = new bool[0], Walked = new bool[0]; // the pieces of the map, in the order they are built
    }

    // RunNumbers 0x41, host to guests, when they change and every second:
    //   [u8 flags][f32 level time][f32 run time][u8 potions bought][u16 deeds][u8 perfect fights]*4[u8 n]{[str scene][str time]}*n
    //   and on a floor: [u16 defeated][u16 enemies][u16 found][u16 found by map]
    //   [f32 x, y: where the portal at the start leads, with flag 8][u16 m][open: m bits][walked: m bits]
    // Flags: 1 the clock stands, 2 on a floor, 4 the cursed relic of the hub is sold, 8 there is a portal at the start,
    // 16 in the hub, 32 and the crates stand where the boss rush would be, 64 the host's save has beaten the last boss.
    // Uses no Unity type.
    internal static class RunNumbersWire
    {
        internal const int MaxFloorTimes = 64, MaxPieces = 4096, MaxText = 64;
        private const byte Stopped = 1, OnFloor = 2, CurseSold = 4, WayBack = 8, InHub = 16, Crates = 32, Cleared = 64;

        internal static byte[] Write(RunNumbers numbers)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)((numbers.ClockStopped ? Stopped : 0) | (numbers.OnFloor ? OnFloor : 0) | (numbers.CurseSold ? CurseSold : 0)
                    | (numbers.WayBack ? WayBack : 0) | (numbers.InHub ? InHub : 0) | (numbers.Crates ? Crates : 0) | (numbers.Cleared ? Cleared : 0)));
                w.Write(numbers.LevelTime);
                w.Write(numbers.RunTime);
                w.Write(numbers.PotionsBought);
                w.Write(numbers.Deeds);
                w.Write(numbers.Perfect);
                w.Write((byte)numbers.FloorTimes.Count);
                foreach (var one in numbers.FloorTimes)
                {
                    w.Write(one.Scene);
                    w.Write(one.Time);
                }
                if (numbers.OnFloor)
                {
                    w.Write(numbers.Defeated);
                    w.Write(numbers.Enemies);
                    w.Write(numbers.Found);
                    w.Write(numbers.FoundByMap);
                    if (numbers.WayBack)
                    {
                        w.Write(numbers.WayBackX);
                        w.Write(numbers.WayBackY);
                    }
                    w.Write((ushort)numbers.Open.Length);
                    WriteBits(w, numbers.Open);
                    WriteBits(w, numbers.Walked);
                }
                return ms.ToArray();
            }
        }

        internal static RunNumbers Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte flags = r.ReadByte();
                if (flags > (Stopped | OnFloor | CurseSold | WayBack | InHub | Crates | Cleared) || (flags & (OnFloor | WayBack)) == WayBack
                    || (flags & (InHub | Crates)) == Crates || (flags & (InHub | OnFloor)) == (InHub | OnFloor))
                     throw new InvalidDataException($"run numbers flags {flags}");
                var numbers = new RunNumbers
                {
                    ClockStopped = (flags & Stopped) != 0, OnFloor = (flags & OnFloor) != 0, CurseSold = (flags & CurseSold) != 0,
                    Cleared = (flags & Cleared) != 0, InHub = (flags & InHub) != 0, Crates = (flags & Crates) != 0,
                    LevelTime = Seconds(r), RunTime = Seconds(r), PotionsBought = r.ReadByte(), Deeds = r.ReadUInt16()
                };
                if (numbers.Deeds > RunDeeds.All) throw new InvalidDataException($"deeds {numbers.Deeds}");
                numbers.Perfect = r.ReadBytes(NetManager.MaxSlots);
                if (numbers.Perfect.Length != NetManager.MaxSlots) throw new EndOfStreamException();
                int times = r.ReadByte();
                if (times > MaxFloorTimes) throw new InvalidDataException($"{times} floor times");
                for (int i = 0; i < times; i++)
                    numbers.FloorTimes.Add(new RunNumbers.FloorTime { Scene = WireRead.Name(r, MaxText), Time = WireRead.Name(r, MaxText) });
                if (numbers.OnFloor)
                {
                    numbers.Defeated = r.ReadUInt16();
                    numbers.Enemies = r.ReadUInt16();
                    numbers.Found = r.ReadUInt16();
                    numbers.FoundByMap = r.ReadUInt16();
                    numbers.WayBack = (flags & WayBack) != 0;
                    if (numbers.WayBack)
                    {
                        numbers.WayBackX = WireRead.Finite(r);
                        numbers.WayBackY = WireRead.Finite(r);
                    }
                    int pieces = r.ReadUInt16();
                    if (pieces > MaxPieces) throw new InvalidDataException($"map of {pieces} pieces");
                    numbers.Open = ReadBits(r, pieces);
                    numbers.Walked = ReadBits(r, pieces);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("run numbers: bytes left over");
                return numbers;
            }
        }

        private static float Seconds(BinaryReader r)
        {
            float value = WireRead.Finite(r);
            if (value < 0f) throw new InvalidDataException("run numbers: time below zero");
            return value;
        }

        private static void WriteBits(BinaryWriter w, bool[] bits)
        {
            var bytes = new byte[(bits.Length + 7) / 8];
            for (int i = 0; i < bits.Length; i++)
                if (bits[i]) bytes[i / 8] |= (byte)(1 << (i % 8));
            w.Write(bytes);
        }

        private static bool[] ReadBits(BinaryReader r, int count)
        {
            var bytes = r.ReadBytes((count + 7) / 8);
            if (bytes.Length != (count + 7) / 8) throw new EndOfStreamException();
            var bits = new bool[count];
            for (int i = 0; i < count; i++) bits[i] = (bytes[i / 8] & (1 << (i % 8))) != 0;
            return bits;
        }
    }
}
