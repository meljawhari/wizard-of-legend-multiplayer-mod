using System.IO;

namespace WolMultiplayer.Network
{
    // The payload of MsgType.TrapClock, see TrapClockSync. Uses no Unity type.
    internal static class TrapClock
    {
        internal const int Phases = 5;
        internal const int JoinerSize = 4 * Phases + 1;
        private const byte LastState = 2; // deactivated, winding up, activated

        internal static void Check(byte[] data)
        {
            if (data.Length == JoinerSize)
            {
                if (data[JoinerSize - 1] >> Phases != 0) throw new InvalidDataException($"trap clocks {data[JoinerSize - 1]:X}");
                return;
            }
            if (data.Length != Phases) throw new InvalidDataException($"trap clock of {data.Length} bytes");
            foreach (byte state in data)
                if (state > LastState) throw new InvalidDataException($"trap state {state}");
        }

        /// <summary>
        /// [i32 when its phase began, on the clock of the host's world]*5 [u8 a bit for each clock that the host's traps go by already].
        /// </summary>
        internal static byte[] ForJoiner(int[] beganMs, byte running)
        {
            using (var ms = new MemoryStream(JoinerSize))
            using (var w = new BinaryWriter(ms))
            {
                foreach (int at in beganMs) w.Write(at);
                w.Write(running);
                return ms.ToArray();
            }
        }

        internal static int[] ReadForJoiner(byte[] data, out byte running)
        {
            var began = new int[Phases];
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                for (int i = 0; i < Phases; i++) began[i] = r.ReadInt32();
                running = r.ReadByte();
            }
            return began;
        }

        /// <summary>A storm strikes at even distances: how many blows of it are to come. At least one, while it lasts.</summary>
        internal static int HitsLeft(int all, float wholeSec, float leftSec)
        {
            int left = (int)(all * leftSec / wholeSec + 0.5f);
            return left < 1 ? 1 : left > all ? all : left;
        }
    }
}
