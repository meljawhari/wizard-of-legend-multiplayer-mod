using System;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct StunRecover
    {
        public ushort Enemy;
        public bool Ice;   // its ice breaks. Else its stun is over
        public byte State; // of ice: the number of the host's state that it broke with (EnemyNetId.StateSeq)
        public byte StoodMs; // of ice: how long it stood, 0: it went in the frame in which it came, and nobody saw it
        public float X, Y; // where its stars were, not for ice

        /// <summary>
        /// Ice: the copy is in a later state than the one that this ice broke with, so what it is frozen in is the next one, and stays. A blow broke the ice of a
        /// knight and froze it again in one frame. Its new state overtook the word about the old ice, and it stood frozen for 4.5 s without any
        /// (moments-random 2026-12-29_13-17-58, 339.4 s; 14-07-22, 335 s).
        /// </summary>
        /// <param name="shown">The number of the host's state that the copy is in, negative: none yet.</param>
        internal static bool IsTheIceBefore(byte broke, int shown) => shown >= 0 && unchecked((sbyte)(shown - broke)) > 0;

        /// <summary>
        /// What the copy stands in is the next ice, and stays. Only if it is frozen at all: a guest's game stood still while the host's knight was in ice for 16 ms, and read
        /// of the blow after that before the word about the ice. The state of that blow was taken for the next ice, and only the breaking was shown (moments-4 2027-01-01_00-13-44, 326.5 s).
        /// </summary>
        internal static bool IsInTheNextIce(byte broke, int shown, bool isFrozen) => isFrozen && IsTheIceBefore(broke, shown);

        internal const int LongestStandMs = 100; // 98 freezes of up to 50 ms: guests never heard of 13, the longest of 41 ms, and of each of the 477 longer ones they did

        /// <summary>Host: what is told of how long the ice stood.</summary>
        internal static byte Stood(float sec, bool sameFrame) => sameFrame ? (byte)0 : (byte)Math.Max(1, Math.Min(LongestStandMs, (int)(sec * 1000f + 0.5f)));

        /// <summary>
        /// Guest: how long the copy stands in ice now, before that breaks (seconds). 0: it breaks at once. The next blow can end a freeze before a message tells of it,
        /// and of several blows a guest shows the last: ice broke there around an enemy that had stood in none (moments-random 2026-12-30_08-26-08, 290.9 s: 33 ms, by
        /// the blows of one Ice Dash).
        /// </summary>
        /// <param name="hadIce">The copy was frozen too since the last ice that broke.</param>
        /// <param name="isNext">What the copy is frozen in is the next ice (IsTheIceBefore).</param>
        internal static float StandsFor(byte stoodMs, bool hadIce, bool isNext) => hadIce || isNext ? 0f : Math.Min((int)stoodMs, LongestStandMs) / 1000f;

        [Flags]
        internal enum Step { Nothing = 0, Shows = 1, Tells = 2 }

        /// <summary>The stars over somebody go, or the ice around it. Whether this screen shows by itself that it is over, and tells the others.</summary>
        /// <param name="gameShows">The game would show it: not if a death or a fall ended the stun, or if it is frozen again.</param>
        /// <param name="hostsEnemy">An enemy that the host drives. Wizards, and a dummy that only this screen has, are not: every screen shows theirs itself.</param>
        internal static Step WhenOver(bool gameShows, bool hostsEnemy, bool isHost)
        {
            if (!hostsEnemy) return gameShows ? Step.Shows : Step.Nothing;
            return gameShows && isHost ? Step.Shows | Step.Tells : Step.Nothing;
        }
    }

    // StunRecover 0x54, host to guests: an enemy is over its stun and shows it, or its ice breaks, see EnemyRecovers.cs.
    //   [u16 enemy][u8 0: stun, 1: ice]   stun: [f32 x][f32 y]   ice: [u8 number of the state that the enemy is in now][u8 ms that it stood, 0: not for a whole frame]
    // Uses no Unity type.
    internal static class StunRecoverWire
    {
        internal static byte[] Write(StunRecover news)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(news.Enemy);
                w.Write(news.Ice);
                if (news.Ice)
                {
                    w.Write(news.State);
                    w.Write(news.StoodMs);
                    return ms.ToArray();
                }
                w.Write(news.X);
                w.Write(news.Y);
                return ms.ToArray();
            }
        }

        internal static StunRecover Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new StunRecover { Enemy = r.ReadUInt16() };
                byte what = r.ReadByte();
                if (what > 1) throw new InvalidDataException("neither a stun nor ice is over: " + what);
                news.Ice = what == 1;
                if (news.Ice)
                {
                    news.State = r.ReadByte();
                    news.StoodMs = r.ReadByte();
                    if (news.StoodMs > StunRecover.LongestStandMs) throw new InvalidDataException("ice that stood for " + news.StoodMs + " ms");
                }
                else
                {
                    news.X = WireRead.Finite(r);
                    news.Y = WireRead.Finite(r);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("stun over: bytes left over");
                return news;
            }
        }
    }
}
