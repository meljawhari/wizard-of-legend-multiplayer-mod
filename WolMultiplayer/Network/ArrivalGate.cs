using System.IO;

namespace WolMultiplayer.Network
{
    // ArriveTogether 0x33: [u8 step][i32 number of the load][f32 s that the host's clocks missed in it, with Go]. Announce and Go come from the host,
    // Ready from a guest. A guest that joins in the middle of a run is Ready for load 0.
    // No Unity, BepInEx or Harmony types: the unit tests link this file.
    internal enum ArrivalStep : byte { Announce, Ready, Go }

    internal struct ArrivalWire
    {
        public ArrivalStep Step;
        public int Load;
        public float Lost; // LoadClocks

        internal byte[] Serialize()
        {
            var data = new byte[9];
            data[0] = (byte)Step;
            for (int i = 0; i < 4; i++) data[1 + i] = (byte)(Load >> 8 * i);
            System.Buffer.BlockCopy(new[] { Lost }, 0, data, 5, 4);
            return data;
        }

        internal static ArrivalWire Deserialize(byte[] data)
        {
            if (data.Length != 9 || data[0] > (byte)ArrivalStep.Go) throw new InvalidDataException("bad ArriveTogether");
            float lost = System.BitConverter.ToSingle(data, 5);
            if (!(lost >= 0f && lost <= LostTime.MostSec)) throw new InvalidDataException($"{lost} s lost in a load");
            return new ArrivalWire
            {
                Step = (ArrivalStep)data[0],
                Load = data[1] | data[2] << 8 | data[3] << 16 | data[4] << 24,
                Lost = lost,
            };
        }
    }

    // Host: for whom the end of the loading screen waits. Slots are bits of a mask.
    internal sealed class ArrivalGate
    {
        internal const float LimitSec = 5f; // after the host itself is ready
        private const int MaxMissed = 2;    // levels in a row without an answer; then nobody waits for that guest

        private int _awaited;
        private int _joining; // came in the middle of the run and are not in a level yet
        private readonly int[] _missed = new int[32]; // by slot

        internal int Load { get; private set; }
        internal int Awaited => _awaited;

        internal void Begin(int connected)
        {
            Load++;
            _awaited = connected & ~_joining;
            for (int slot = 0; slot < _missed.Length; slot++)
                if (_missed[slot] >= MaxMissed) _awaited &= ~(1 << slot);
        }

        // The host goes in. Whoever is still awaited has not answered for this level.
        internal void Arrive()
        {
            for (int slot = 0; slot < _missed.Length; slot++)
                if ((_awaited & 1 << slot) != 0) _missed[slot]++;
        }

        internal void Joined(int slot, bool midRun)
        {
            if (!midRun) return;
            _joining |= 1 << slot;
            _awaited &= ~(1 << slot);
        }

        internal void Left(int slot)
        {
            _missed[slot] = 0;
            _joining &= ~(1 << slot);
            _awaited &= ~(1 << slot);
        }

        // An answer that comes too late still shows that the guest answers.
        internal void Ready(int slot, int load)
        {
            _missed[slot] = 0;
            _joining &= ~(1 << slot);
            if (load == Load) _awaited &= ~(1 << slot);
        }

        internal bool MayArrive(float waitedSec) => _awaited == 0 || waitedSec >= LimitSec;
    }
}
