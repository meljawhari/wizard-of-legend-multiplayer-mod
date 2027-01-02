using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WolMultiplayer.Network
{
    // The game's ItemSpawner.PoolType values. Souls (4) are part of FallenState. Mana: no code of the game drops
    // one, but the own room, the hub and the tutorial each have a place that lays one (ItemRespawner).
    internal enum FloorDropKind : byte { Gold = 0, Health = 1, Mana = 2, Skill = 3, Relic = 5, Platinum = 6 }

    internal sealed class FloorDrop
    {
        public ushort Id;
        public FloorDropKind Kind;
        public bool Hops;           // jumps from X, Y to RestX, RestY; otherwise it lies at X, Y
        public bool HasLifeTime;    // vanishes by itself
        public float X, Y, RestX, RestY;
        public byte Coin;           // gold only: 0 bronze, 1 silver, 2 gold
        public string Name = "";    // relic or arcana; arcana with the game's New / Signature / Empowered
    }

    internal struct FloorGone
    {
        public ushort Id;
        public byte Taker;          // slot, or FloorLootWire.Nobody
    }

    internal sealed class FloorLootMessage
    {
        public bool Reset;          // forget every earlier drop
        public bool AlreadyLying;   // for a newcomer: no spawn sound, no hop
        public readonly List<FloorGone> Gone = new List<FloorGone>();
        public readonly List<FloorDrop> Drops = new List<FloorDrop>();
    }

    internal enum FloorRequestKind : byte { DropRelic, Doctor, Banker, Tailor }

    // Something a guest's own menu or dialogue put on the floor; the host checks it and drops it. Tailor: a guest
    // had its outfit upgraded for gold and health; the host checks that and takes them.
    internal sealed class FloorRequest
    {
        public FloorRequestKind Kind;
        public byte Arg;            // Doctor only: 1 = with the token
        public string Relic = "";   // DropRelic only
    }

    // Wire format of FloorLoot. Uses no Unity type.
    //   host to guest: [u8 flags][u8 n]{[u16 id][u8 taker]}*n
    //                  [u8 m]{[u16 id][u8 kind|flags][f32 x][f32 y] hops:[f32 x][f32 y] gold:[u8 coin] skill, relic:[str]}*m
    //   guest to host: [u8 kind][u8 arg][str relic]
    // The readers throw on a message that is not valid as a whole.
    internal static class FloorLootWire
    {
        internal const byte Nobody = 255;
        internal const int MaxGone = 255, MaxDrops = 64;
        internal const int MaxName = 64; // bytes
        private const byte FlagReset = 1, FlagLying = 2;
        private const byte KindMask = 0x0F, FlagHops = 0x10, FlagLifeTime = 0x20;
        private const byte MaxSlot = 3, MaxCoin = 2;

        internal static byte[] Write(FloorLootMessage message)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)((message.Reset ? FlagReset : 0) | (message.AlreadyLying ? FlagLying : 0)));
                w.Write((byte)message.Gone.Count);
                foreach (var gone in message.Gone)
                {
                    w.Write(gone.Id);
                    w.Write(gone.Taker);
                }
                w.Write((byte)message.Drops.Count);
                foreach (var drop in message.Drops)
                {
                    w.Write(drop.Id);
                    w.Write((byte)((byte)drop.Kind | (drop.Hops ? FlagHops : 0) | (drop.HasLifeTime ? FlagLifeTime : 0)));
                    w.Write(drop.X);
                    w.Write(drop.Y);
                    if (drop.Hops)
                    {
                        w.Write(drop.RestX);
                        w.Write(drop.RestY);
                    }
                    if (drop.Kind == FloorDropKind.Gold) w.Write(drop.Coin);
                    if (IsNamed(drop.Kind)) w.Write(drop.Name);
                }
                return ms.ToArray();
            }
        }

        internal static FloorLootMessage Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte flags = r.ReadByte();
                if (flags > (FlagReset | FlagLying)) throw new InvalidDataException($"floor loot flags {flags}");
                var message = new FloorLootMessage { Reset = (flags & FlagReset) != 0, AlreadyLying = (flags & FlagLying) != 0 };

                int gone = r.ReadByte();
                for (int i = 0; i < gone; i++)
                {
                    var one = new FloorGone { Id = r.ReadUInt16(), Taker = r.ReadByte() };
                    if (one.Taker > MaxSlot && one.Taker != Nobody) throw new InvalidDataException($"floor loot taker {one.Taker}");
                    message.Gone.Add(one);
                }

                int drops = r.ReadByte();
                if (drops > MaxDrops) throw new InvalidDataException($"{drops} drops in one message");
                for (int i = 0; i < drops; i++) message.Drops.Add(ReadDrop(r));
                if (ms.Position != ms.Length) throw new InvalidDataException("floor loot: bytes left over");
                return message;
            }
        }

        private static FloorDrop ReadDrop(BinaryReader r)
        {
            var drop = new FloorDrop { Id = r.ReadUInt16() };
            byte kind = r.ReadByte();
            drop.Kind = (FloorDropKind)(kind & KindMask);
            drop.Hops = (kind & FlagHops) != 0;
            drop.HasLifeTime = (kind & FlagLifeTime) != 0;
            if ((kind & ~(KindMask | FlagHops | FlagLifeTime)) != 0 || !IsKnown(drop.Kind))
                throw new InvalidDataException($"floor loot kind {kind}");
            drop.X = ReadFinite(r);
            drop.Y = ReadFinite(r);
            drop.RestX = drop.Hops ? ReadFinite(r) : drop.X;
            drop.RestY = drop.Hops ? ReadFinite(r) : drop.Y;
            if (drop.Kind == FloorDropKind.Gold)
            {
                drop.Coin = r.ReadByte();
                if (drop.Coin > MaxCoin) throw new InvalidDataException($"coin {drop.Coin}");
            }
            if (IsNamed(drop.Kind))
            {
                drop.Name = ReadName(r);
                if (drop.Name.Length == 0) throw new InvalidDataException("floor loot without a name");
            }
            return drop;
        }

        internal static byte[] WriteRequest(FloorRequest request)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)request.Kind);
                w.Write(request.Arg);
                w.Write(request.Relic);
                return ms.ToArray();
            }
        }

        internal static FloorRequest ReadRequest(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var request = new FloorRequest { Kind = (FloorRequestKind)r.ReadByte(), Arg = r.ReadByte(), Relic = ReadName(r) };
                int maxArg = request.Kind == FloorRequestKind.Doctor ? 1 : 0;
                bool named = request.Relic.Length > 0;
                if (request.Kind > FloorRequestKind.Tailor || request.Arg > maxArg ||
                    named != (request.Kind == FloorRequestKind.DropRelic) || ms.Position != ms.Length)
                    throw new InvalidDataException($"floor loot request {request.Kind}, {request.Arg}");
                return request;
            }
        }

        internal static bool IsNamed(FloorDropKind kind) => kind == FloorDropKind.Skill || kind == FloorDropKind.Relic;

        private static bool IsKnown(FloorDropKind kind) =>
            kind == FloorDropKind.Gold || kind == FloorDropKind.Health || kind == FloorDropKind.Mana || kind == FloorDropKind.Platinum || IsNamed(kind);

        private static string ReadName(BinaryReader r)
        {
            int length = r.ReadByte(); // the string's own prefix: one byte up to 127
            if (length > MaxName) throw new InvalidDataException("floor loot name");
            byte[] bytes = r.ReadBytes(length);
            if (bytes.Length != length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }

        private static float ReadFinite(BinaryReader r)
        {
            float value = r.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("floor loot position");
            return value;
        }
    }
}
