using System.IO;

namespace WolMultiplayer.Network
{
    internal sealed class EvadePush
    {
        internal const byte Enemy = 0xFE;

        public bool Push;          // else: it evaded an attack
        public bool Left;          // or this: what a gravity field has left it with (PullEnds)
        public byte Target;        // a player's slot, or Enemy; only wizards are pushed
        public ushort EnemyId;     // with Enemy
        public bool ByWizard;      // evade: who attacked, which decides the colour
        public bool ShieldStands;  // evade: the air shield of this wind knight goes on (WindShield)
        public float X, Y;         // push, left: the speed it is given; evade: where the blow was, for its sound
    }

    // EvadePush 0x37, host to guests. Uses no Unity type.
    //   evade: [u8 0][u8 target][u16 enemyId][u8 notes: 1 by a wizard, 2 its shield still stands][f32 x][f32 y]
    //   push:  [u8 1][u8 slot][f32 x][f32 y]
    //   left:  [u8 2][u8 slot][f32 x][f32 y]
    internal static class EvadePushWire
    {
        private const int MaxSlot = 3;
        private const byte ByWizard = 1, ShieldStands = 2;

        internal static byte[] Write(EvadePush news)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)(news.Left ? 2 : news.Push ? 1 : 0));
                w.Write(news.Target);
                if (!news.Push && !news.Left)
                {
                    w.Write(news.EnemyId);
                    w.Write((byte)((news.ByWizard ? ByWizard : 0) | (news.ShieldStands ? ShieldStands : 0)));
                }
                w.Write(news.X);
                w.Write(news.Y);
                return ms.ToArray();
            }
        }

        internal static EvadePush Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte kind = r.ReadByte();
                var news = new EvadePush { Push = kind == 1, Left = kind == 2, Target = r.ReadByte() };
                if (kind > 2 || (news.Target > MaxSlot && (kind != 0 || news.Target != EvadePush.Enemy)))
                    throw new InvalidDataException($"evade or push {kind} of {news.Target}");
                if (kind == 0)
                {
                    news.EnemyId = r.ReadUInt16();
                    byte notes = r.ReadByte();
                    news.ByWizard = (notes & ByWizard) != 0;
                    news.ShieldStands = (notes & ShieldStands) != 0;
                    if ((notes & ~(ByWizard | ShieldStands)) != 0 || news.ShieldStands && news.Target != EvadePush.Enemy)
                        throw new InvalidDataException($"evade of {news.Target} with notes {notes}");
                }
                news.X = WireRead.Finite(r);
                news.Y = WireRead.Finite(r);
                if (ms.Position != ms.Length) throw new InvalidDataException("evade or push: bytes left over");
                return news;
            }
        }
    }
}
