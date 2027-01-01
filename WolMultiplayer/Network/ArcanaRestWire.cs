using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // ArcanaRest 0x5B, host to the guest that has just taken over the run, and to all after a long frame of the host:
    // [u8 wizard][f32 s that the host's game did not count, 0 = it is not that][u8 n]{[str arcana][f32 s][u8 number of its cast]}*n, how long each of
    // these has to rest yet, see ArcanaRest. Also after a long frame of that guest, and as the cooldown of a cast begins that was under way in one. Then [u8 n]{[str arcana][f32 s]}*n, how long each of these makes its wizard stronger yet: only to somebody who
    // has just taken over the run. Then [u16 press], 0 = it is not that: the host's wizard did not cast with it, and the one arcana named rests for so long yet, 0 s = not at all
    // (RefusedPresses). Then [u8], 1 = with that press it did dash, but during its cooldown, a plain dash (ColdDashes). Uses no Unity type.
    internal sealed class ArcanaRestMessage
    {
        internal const int Most = 16, MostOfName = 64;

        internal struct Rest
        {
            public string Arcana;
            public float Sec;
            public ushort Cast; // AttackDice.CastNumber, 0 = not known. Of a plain dash: which one with the press that Refused names, from 1
        }

        internal byte Wizard;
        internal float Lost;
        internal ushort Refused;
        internal bool Plain;
        internal readonly List<Rest> Rests = new List<Rest>();
        internal readonly List<KeyValuePair<string, float>> Buffs = new List<KeyValuePair<string, float>>();

        internal byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Wizard);
                w.Write(Lost);
                w.Write((byte)Rests.Count);
                foreach (var rest in Rests)
                {
                    w.Write(rest.Arcana);
                    w.Write(rest.Sec);
                    w.Write(rest.Cast);
                }
                Write(w, Buffs);
                w.Write(Refused);
                w.Write(Plain);
                return ms.ToArray();
            }
        }

        private static void Write(BinaryWriter w, List<KeyValuePair<string, float>> arcana)
        {
            w.Write((byte)arcana.Count);
            foreach (var one in arcana)
            {
                w.Write(one.Key);
                w.Write(one.Value);
            }
        }

        private static void Read(BinaryReader r, List<KeyValuePair<string, float>> arcana)
        {
            int count = Count(r);
            for (int i = 0; i < count; i++)
                arcana.Add(new KeyValuePair<string, float>(WireRead.Name(r, MostOfName), WireRead.Finite(r)));
        }

        private static int Count(BinaryReader r)
        {
            int count = r.ReadByte();
            return count <= Most ? count : throw new InvalidDataException($"{count} arcana of one wizard");
        }

        internal static ArcanaRestMessage Deserialize(byte[] data, int slots)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var message = new ArcanaRestMessage { Wizard = r.ReadByte(), Lost = WireRead.Finite(r) };
                if (message.Wizard >= slots) throw new InvalidDataException($"arcana of wizard {message.Wizard}");
                if (message.Lost < 0f || message.Lost > LostTime.MostSec) throw new InvalidDataException($"{message.Lost} s lost");
                int count = Count(r);
                for (int i = 0; i < count; i++) message.Rests.Add(new Rest { Arcana = WireRead.Name(r, MostOfName), Sec = WireRead.Finite(r), Cast = r.ReadUInt16() });
                Read(r, message.Buffs);
                message.Refused = r.ReadUInt16();
                message.Plain = r.ReadBoolean();
                if (message.Plain && message.Refused == 0) throw new InvalidDataException("a plain dash of no press");
                if (message.Plain && (message.Rests.Count != 1 || message.Rests[0].Cast == 0)) throw new InvalidDataException("a plain dash without its number");
                if (message.Refused != 0 && message.Rests.Count != 1) throw new InvalidDataException($"a refused press of {message.Rests.Count} arcana");
                if (ms.Position != ms.Length) throw new InvalidDataException("resting arcana: bytes left over");
                return message;
            }
        }
    }
}
