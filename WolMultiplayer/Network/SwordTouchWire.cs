using System.IO;

namespace WolMultiplayer.Network
{
    internal struct SwordTouch
    {
        internal const byte Enemy = 0xFF, Wall = 0xFE, Nothing = 0xFD;

        public byte Caster;    // the wizard whose sword it is
        public byte Index;     // which one of the cast
        public ushort Cast;      // see HunterNumbers.Cast
        public byte Target;    // the wizard it touched, or one of the above
        public ushort EnemyId; // 0 unless it is an enemy
        public float X, Y;     // where the sword was

        /// <summary>Is it about this one? A signature needs no cooldown, so the swords of two casts can fly at once, numbered alike.</summary>
        internal bool IsAbout(byte caster, ushort cast, byte index) => Caster == caster && Cast == cast && Index == index;
    }

    // SwordTouch 0x43, host to guests: what a flying sword of UseChaosSwordSummon stuck to, see SwordTouchSync.
    //   [u8 caster][u8 index][u8 cast][u8 wizard, 0xFF enemy, 0xFE wall or 0xFD nothing][u16 enemy id][f32 x][f32 y]
    // Uses no Unity type.
    internal static class SwordTouchWire
    {
        internal const int MostSwords = 7;
        private const int MaxSlot = 3;

        internal static byte[] Write(SwordTouch touch)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(touch.Caster);
                w.Write(touch.Index);
                w.Write(touch.Cast);
                w.Write(touch.Target);
                w.Write(touch.EnemyId);
                w.Write(touch.X);
                w.Write(touch.Y);
                return ms.ToArray();
            }
        }

        internal static SwordTouch Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var touch = new SwordTouch
                {
                    Caster = r.ReadByte(), Index = r.ReadByte(), Cast = r.ReadUInt16(), Target = r.ReadByte(), EnemyId = r.ReadUInt16(),
                    X = WireRead.Finite(r), Y = WireRead.Finite(r)
                };
                if (touch.Caster > MaxSlot || touch.Index >= MostSwords) throw new InvalidDataException($"sword {touch.Index} of slot {touch.Caster}");
                if (touch.Target > MaxSlot && touch.Target < SwordTouch.Nothing) throw new InvalidDataException($"sword stuck to slot {touch.Target}");
                if (ms.Position != ms.Length) throw new InvalidDataException("sword: bytes left over");
                return touch;
            }
        }
    }
}
