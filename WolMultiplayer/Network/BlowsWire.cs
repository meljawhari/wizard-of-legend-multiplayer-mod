using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // The blows at a thing that has health and no id (a ward, a likeness of ice), see ThingHits.cs. They go out in the message that says what they did.
    internal struct Blows
    {
        public bool HasNumber;      // the blows of one frame, added up as the game does
        public HitNumber Number;    // that one, without a target
        public List<ushort>? Looks; // of each blow that shows (HitLook.Bits). Null: none
        public float HeardAt;       // guest: when it came. Not sent
    }

    // At the end of WardHealth and DecoyFell:
    //   [u8 look of the number: bits 0-2 color, 3 shield, 4 critical, 5 from the left, 6-7 icon; 255 = none, and then neither of the next two]
    //   [u8 size][i32 damage]
    //   [u8 n] n x [u16 look of a blow (HitLook.Bits)]
    // Uses no Unity type.
    internal static class BlowsWire
    {
        private const int MostIcon = 2, ShieldBit = 8, CriticalBit = 16, LeftBit = 32, IconShift = 6;
        private const byte NoNumber = 255;
        internal const int MostLooks = 16; // more in one frame would only be more of the same spark

        internal static void Write(BinaryWriter w, Blows blows)
        {
            var number = blows.Number;
            w.Write(!blows.HasNumber ? NoNumber : (byte)((int)number.Color | (number.Shielded ? ShieldBit : 0) | (number.Critical ? CriticalBit : 0)
                                                         | (number.FromLeft ? LeftBit : 0) | number.Icon << IconShift));
            if (blows.HasNumber)
            {
                w.Write(number.Size);
                w.Write(number.Damage);
            }
            int looks = blows.Looks == null ? 0 : Math.Min(MostLooks, blows.Looks.Count);
            w.Write((byte)looks);
            for (int i = 0; i < looks; i++) w.Write(blows.Looks![i]);
        }

        internal static Blows Read(BinaryReader r)
        {
            var blows = new Blows();
            byte what = r.ReadByte();
            if (what != NoNumber)
            {
                blows.HasNumber = true;
                blows.Number = new HitNumber
                {
                    Color = (NumberColor)(what & 7), Shielded = (what & ShieldBit) != 0, Critical = (what & CriticalBit) != 0, FromLeft = (what & LeftBit) != 0,
                    Icon = (byte)(what >> IconShift), Size = r.ReadByte(), Damage = r.ReadInt32()
                };
                if (blows.Number.IsHeal || blows.Number.Icon > MostIcon || blows.Number.Damage < 0)
                    throw new InvalidDataException($"number over a thing: look {what}, {blows.Number.Damage}");
            }
            int looks = r.ReadByte();
            if (looks > MostLooks) throw new InvalidDataException($"{looks} blows at a thing");
            if (looks > 0) blows.Looks = new List<ushort>(looks);
            for (int i = 0; i < looks; i++)
            {
                ushort look = r.ReadUInt16();
                HitLook.Of(look); // throws at one that does not exist
                blows.Looks!.Add(look);
            }
            return blows;
        }
    }
}
