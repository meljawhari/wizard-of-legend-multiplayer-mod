using System.IO;
using System.Text;

namespace WolMultiplayer.Network
{
    internal enum ChestKind : byte { Plain, Party, Elemental, Mimic }

    // What became of one treasure chest on the host.
    internal sealed class ChestInfo
    {
        public ChestKind Kind;
        // An enemy dropped it: the guest has no chest there and creates it, with LootTable.
        public bool Dropped;
        // Mimic only: the guest creates it too and the host announces an id for that copy.
        // Otherwise the mimic arrives as an EnemySpawn.
        public bool OwnMimic;
        public float X, Y;
        public string LootTable = "";
        // Elemental only: ElementType values in the order they have to be hit.
        public byte[] Elements = new byte[0];
    }

    // Wire format of ChestKind. Uses no Unity type.
    //   [u8 kind][u8 flags][f32 x][f32 y][str lootTable][u8 n]{[u8 element]}*n
    // or the single byte NewFloor: forget every earlier chest.
    internal static class ChestWire
    {
        internal const byte NewFloor = 0xFF;
        internal const int MaxLootTable = 64; // bytes
        internal const int MaxElements = 5;
        private const int MaxMessage = 256;
        private const byte ElementCount = 5; // fire, water, air, lightning, earth
        private const byte FlagDropped = 1, FlagOwnMimic = 2;

        internal static byte[] NewFloorMessage() => new[] { NewFloor };

        internal static byte[] Write(ChestInfo chest)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)chest.Kind);
                w.Write((byte)((chest.Dropped ? FlagDropped : 0) | (chest.OwnMimic ? FlagOwnMimic : 0)));
                w.Write(chest.X);
                w.Write(chest.Y);
                w.Write(chest.LootTable);
                w.Write((byte)chest.Elements.Length);
                w.Write(chest.Elements);
                return ms.ToArray();
            }
        }

        // Null for NewFloor. Throws on a message that is not valid as a whole.
        internal static ChestInfo? Read(byte[] data)
        {
            if (data.Length == 1 && data[0] == NewFloor) return null;
            if (data.Length > MaxMessage) throw new InvalidDataException("chest message too long");
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte kind = r.ReadByte();
                byte flags = r.ReadByte();
                if (kind > (byte)ChestKind.Mimic || flags > (FlagDropped | FlagOwnMimic))
                    throw new InvalidDataException($"chest kind {kind}, flags {flags}");
                var chest = new ChestInfo
                {
                    Kind = (ChestKind)kind,
                    Dropped = (flags & FlagDropped) != 0,
                    OwnMimic = (flags & FlagOwnMimic) != 0,
                    X = r.ReadSingle(),
                    Y = r.ReadSingle()
                };
                int length = r.ReadByte(); // the string's own prefix: one byte up to 127
                if (length > MaxLootTable) throw new InvalidDataException("chest loot table");
                chest.LootTable = Encoding.UTF8.GetString(r.ReadBytes(length));
                if (!Finite(chest.X) || !Finite(chest.Y)) throw new InvalidDataException("chest position");
                if (chest.OwnMimic && chest.Kind != ChestKind.Mimic) throw new InvalidDataException("chest flags");

                int count = r.ReadByte();
                bool elemental = chest.Kind == ChestKind.Elemental;
                if (count > MaxElements || elemental != count > 0 || ms.Length - ms.Position != count)
                    throw new InvalidDataException($"chest with {count} elements");
                chest.Elements = r.ReadBytes(count);
                foreach (byte element in chest.Elements)
                    if (element >= ElementCount) throw new InvalidDataException($"chest element {element}");
                return chest;
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
