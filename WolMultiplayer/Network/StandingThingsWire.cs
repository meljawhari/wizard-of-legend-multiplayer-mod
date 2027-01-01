using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // StandingThings 0x61, host to the guest that has just taken over the run: what stands on the floor or around somebody and stays for a while yet, and
    // which relics of a wizard work for a moment, see StandingThings.cs. Uses no Unity type.
    // [u8 n]{thing}*n [u8 n]{[u8 wizard][str relic][f32 s][f32 s of its second clock]}*n
    // thing: [str kind][str prefab][u16 whose][str arcana][str held in][f32 x][f32 y][f32 angle][f32 scale][bool among its wizard's summons]
    //        [u8 n]{f32}*n numbers, NaN = leave it   [u8 n]{str}*n texts   [u8 n]{[f32 s left][u8 more rounds][f32 s a round][f32 s in all]}*n clocks
    //        [u8 n]{[u16 who][u8 part]}*n   [u8 n]{[str category][str attack][u8 level][bool signature]}*n
    // "Whose" and "who" are 0xFF00 + slot for a wizard, else the number of an enemy.
    internal sealed class StandingThingsMessage
    {
        internal const int Most = 32, MostOfName = 80, MostRelics = 64;
        internal const ushort Wizards = 0xFF00;

        internal struct Clock
        {
            internal float Left; // s; 0 = it does not run
            internal byte Rounds;
            internal float Round, Whole;
        }

        internal struct Part
        {
            internal ushort Who;
            internal byte What; // 0 = nobody's
        }

        internal struct Strike
        {
            internal string Category, Id;
            internal byte Level;
            internal bool Signature;
        }

        internal sealed class Thing
        {
            internal string Kind = "", Prefab = "", Arcana = "", Held = "";
            internal ushort Whose;
            internal float X, Y, Angle, Scale;
            internal bool Summon;
            internal readonly List<float> Numbers = new List<float>();
            internal readonly List<string> Texts = new List<string>();
            internal readonly List<Clock> Clocks = new List<Clock>();
            internal readonly List<Part> Parts = new List<Part>();
            internal readonly List<Strike> Strikes = new List<Strike>();
        }

        internal struct Relic
        {
            internal byte Wizard;
            internal string Id;
            internal float Left, Second; // s; 0 = this clock does not run
        }

        internal readonly List<Thing> Things = new List<Thing>();
        internal readonly List<Relic> Relics = new List<Relic>();

        internal byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)Things.Count);
                foreach (var one in Things) Write(w, one);
                w.Write((byte)Relics.Count);
                foreach (var one in Relics)
                {
                    w.Write(one.Wizard);
                    w.Write(one.Id);
                    w.Write(one.Left);
                    w.Write(one.Second);
                }
                return ms.ToArray();
            }
        }

        private static void Write(BinaryWriter w, Thing one)
        {
            w.Write(one.Kind);
            w.Write(one.Prefab);
            w.Write(one.Whose);
            w.Write(one.Arcana);
            w.Write(one.Held);
            w.Write(one.X);
            w.Write(one.Y);
            w.Write(one.Angle);
            w.Write(one.Scale);
            w.Write(one.Summon);
            w.Write((byte)one.Numbers.Count);
            foreach (float number in one.Numbers) w.Write(number);
            w.Write((byte)one.Texts.Count);
            foreach (string text in one.Texts) w.Write(text);
            w.Write((byte)one.Clocks.Count);
            foreach (var clock in one.Clocks)
            {
                w.Write(clock.Left);
                w.Write(clock.Rounds);
                w.Write(clock.Round);
                w.Write(clock.Whole);
            }
            w.Write((byte)one.Parts.Count);
            foreach (var part in one.Parts)
            {
                w.Write(part.Who);
                w.Write(part.What);
            }
            w.Write((byte)one.Strikes.Count);
            foreach (var strike in one.Strikes)
            {
                w.Write(strike.Category);
                w.Write(strike.Id);
                w.Write(strike.Level);
                w.Write(strike.Signature);
            }
        }

        private static Thing Read(BinaryReader r)
        {
            var one = new Thing
            {
                Kind = WireRead.Name(r, MostOfName), Prefab = WireRead.Name(r, MostOfName), Whose = r.ReadUInt16(), Arcana = WireRead.Name(r, MostOfName),
                Held = WireRead.Name(r, MostOfName), X = WireRead.Finite(r), Y = WireRead.Finite(r), Angle = WireRead.Finite(r), Scale = WireRead.Finite(r), Summon = r.ReadByte() != 0
            };
            for (int n = r.ReadByte(); n > 0; n--)
            {
                float number = r.ReadSingle();
                one.Numbers.Add(float.IsInfinity(number) ? float.NaN : number);
            }
            for (int n = r.ReadByte(); n > 0; n--) one.Texts.Add(WireRead.Name(r, MostOfName));
            for (int n = r.ReadByte(); n > 0; n--)
                one.Clocks.Add(new Clock { Left = WireRead.Finite(r), Rounds = r.ReadByte(), Round = WireRead.Finite(r), Whole = WireRead.Finite(r) });
            for (int n = r.ReadByte(); n > 0; n--) one.Parts.Add(new Part { Who = r.ReadUInt16(), What = r.ReadByte() });
            for (int n = r.ReadByte(); n > 0; n--)
                one.Strikes.Add(new Strike { Category = WireRead.Name(r, MostOfName), Id = WireRead.Name(r, MostOfName), Level = r.ReadByte(), Signature = r.ReadByte() != 0 });
            return one;
        }

        internal static StandingThingsMessage Deserialize(byte[] data, int slots)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var message = new StandingThingsMessage();
                int count = r.ReadByte();
                if (count > Most) throw new InvalidDataException($"{count} standing things");
                for (int i = 0; i < count; i++) message.Things.Add(Read(r));
                count = r.ReadByte();
                if (count > MostRelics) throw new InvalidDataException($"{count} relics at work");
                for (int i = 0; i < count; i++)
                {
                    var relic = new Relic { Wizard = r.ReadByte(), Id = WireRead.Name(r, MostOfName), Left = WireRead.Finite(r), Second = WireRead.Finite(r) };
                    if (relic.Wizard >= slots) throw new InvalidDataException($"a relic of wizard {relic.Wizard}");
                    message.Relics.Add(relic);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("standing things: bytes left over");
                return message;
            }
        }

        /// <summary>How many of the host's things of one kind and owner are missing on a screen that has some already. The oldest are missing: it saw the newest being made.</summary>
        internal static int Missing(int host, int here) => here >= host ? 0 : host - here;

        /// <summary>How long a clock runs yet (s), with the rounds that follow this one.</summary>
        internal static float Lasts(Clock clock) => clock.Left <= 0f ? 0f : clock.Left + clock.Rounds * clock.Round;

        /// <summary>The clock some time (s) later: rounds that are over are gone.</summary>
        internal static Clock After(Clock clock, float sec)
        {
            if (clock.Left <= 0f) return clock;
            clock.Left -= sec;
            while (clock.Left <= 0f && clock.Rounds > 0 && clock.Round > 0f)
            {
                clock.Left += clock.Round;
                clock.Rounds--;
            }
            if (clock.Left <= 0f)
            {
                clock.Left = 0f;
                clock.Rounds = 0;
            }
            return clock;
        }
    }
}
