using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // CastRest 0x6D, host to guests, with each cast that the relic OutOfCombatCrit of a wizard hears of: [u8 slot][u8 skill][u16 press][u8 number][u8 1 = it went off with it, 0 = it rested].
    // Uses no Unity type.
    internal struct CastRest
    {
        private const int MaxSlot = 3;
        public byte Slot;
        public CastId Cast;
        public bool WentOff;

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Slot);
                w.Write((byte)Cast.Skill);
                w.Write(Cast.Press);
                w.Write(Cast.Number);
                w.Write((byte)(WentOff ? 1 : 0));
                return ms.ToArray();
            }
        }

        internal static CastRest Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                var news = new CastRest { Slot = r.ReadByte(), Cast = new CastId { Skill = r.ReadByte(), Press = r.ReadUInt16(), Number = r.ReadByte() } };
                byte went = r.ReadByte();
                if (news.Slot > MaxSlot || news.Cast.Skill >= InputState.Skills || !news.Cast.IsKnown || went > 1) throw new InvalidDataException("not a cast that a relic hears of");
                news.WentOff = went == 1;
                return EventWire.Whole(r, news);
            }
        }
    }

    // Guest: with which of a wizard's last casts its relic went off here, and what the host says of each. The word names the cast, so it does not matter which of the two comes first,
    // nor whether that cast ever comes here. Uses no Unity type.
    internal sealed class RestBook
    {
        private const int Most = 8; // casts within a round trip

        internal enum Put { Nothing, On, Off, Missed } // the relic's bonus on that arcana; Missed: the cast has not begun here, and the relic rests from now on

        private struct Cast
        {
            internal CastId Id;
            internal bool Went;
        }

        private readonly List<Cast> _here = new List<Cast>(), _told = new List<Cast>();

        private static int Of(List<Cast> casts, CastId cast) => casts.FindLastIndex(one => one.Id.Equals(cast));

        private static void Keep(List<Cast> casts, CastId cast, bool went)
        {
            if (casts.Count == Most) casts.RemoveAt(0);
            casts.Add(new Cast { Id = cast, Went = went });
        }

        /// <summary>A cast begins here. ready: the relic is. True: it goes off with it, as on the host if that has said so already. wasTold: the host's word came first, and the relic went by it.</summary>
        internal bool Begins(CastId cast, bool ready, out bool wasTold)
        {
            int at = Of(_told, cast);
            wasTold = at >= 0;
            bool goes = wasTold ? _told[at].Went : ready;
            if (wasTold) _told.RemoveAt(at);
            Keep(_here, cast, goes);
            return goes;
        }

        internal Put Hear(CastId cast, bool went)
        {
            int at = Of(_here, cast);
            if (at < 0)
            {
                Keep(_told, cast, went);
                return Put.Missed;
            }
            bool here = _here[at].Went;
            _here[at] = new Cast { Id = cast, Went = went };
            return here == went ? Put.Nothing : went ? Put.On : Put.Off;
        }

        /// <summary>The host's wizard never began this cast. True: the relic had gone off with it here.</summary>
        internal bool NeverWas(System.Predicate<CastId> which)
        {
            bool went = _here.Exists(one => one.Went && which(one.Id));
            _here.RemoveAll(one => which(one.Id));
            return went;
        }

        internal void Clear()
        {
            _here.Clear();
            _told.Clear();
        }
    }
}
