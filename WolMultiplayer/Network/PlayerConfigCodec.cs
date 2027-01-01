using System.IO;
using System.Text;

namespace WolMultiplayer.Network
{
    internal struct RunArcana
    {
        public string Id; // "" = none
        public bool Signature;
        public bool Upgraded;

        // [str id][u8 bit0 signature, bit1 upgraded]
        internal void Write(BinaryWriter w)
        {
            w.Write(Id);
            w.Write((byte)((Signature ? 1 : 0) | (Upgraded ? 2 : 0)));
        }

        internal static RunArcana Read(BinaryReader r, int maxChars)
        {
            string id = PlayerConfig.ReadCapped(r, maxChars);
            byte flags = r.ReadByte();
            return new RunArcana { Id = id, Signature = (flags & 1) != 0, Upgraded = (flags & 2) != 0 };
        }

        public override string ToString() => Id + (Signature ? "!" : "") + (Upgraded ? "+" : "");
    }

    // Host to one guest (0x53): this work on the outfit of its own wizard is not believed. [str outfit][u8 as in PlayerConfig]
    // Only what was refused, not what the wizard should have: the guest may have done, and paid for, other work since then.
    internal struct OutfitRefused
    {
        public string Outfit;
        public bool Upgrade, Alteration;

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Outfit);
                w.Write(PlayerConfig.WriteWork(Upgrade, Alteration));
                w.Flush();
                return ms.ToArray();
            }
        }

        internal static OutfitRefused Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var refused = new OutfitRefused { Outfit = PlayerConfig.ReadCapped(r, PlayerConfig.MaxIdChars) };
                PlayerConfig.ReadWork(r, out refused.Upgrade, out refused.Alteration);
                if (!refused.Upgrade && !refused.Alteration) throw new InvalidDataException("OutfitRefused refuses nothing");
                if (ms.Position != ms.Length) throw new InvalidDataException("OutfitRefused has trailing bytes");
                return refused;
            }
        }

        /// <summary>Takes the refused work off what the wizard has by now. False: there is nothing to undo.</summary>
        internal bool TakeOff(string outfit, ref bool upgraded, ref bool altered)
        {
            if (outfit != Outfit || !(Upgrade && upgraded || Alteration && altered)) return false;
            upgraded &= !Upgrade;
            altered &= !Alteration;
            return true;
        }
    }

    // One wizard's loadout as it travels in PlayerConfig (0x0D):
    //   [u8 slot][str outfit][u8 bit0 upgraded by the tailor, bit1 altered by the outfit merchant][u8 n] n x [arcana] [arcana spare][str relicId][str displayName][u8 number]
    //   [str whose powers the outfit has, "" = those of its name (OutfitPowers)][u8 the dragons that Dragon Grade has taken in (DragonGrades)]
    // Strings are BinaryWriter strings. Everything the game stores fits the caps below; a payload
    // that does not is rejected as a whole. No game types here: the unit tests link this file.
    internal sealed class PlayerConfig
    {
        internal const int SkillSlots = 6;          // Player.assignedSkills
        private const int MaxSkills = 8;
        internal const int MaxIdChars = 64;
        private const int MaxNameChars = 32;

        public byte Slot;
        public string Outfit = "";
        public bool OutfitUpgraded;                 // by the tailor
        public bool OutfitAltered;                  // by the merchant in the hub
        public string Powers = "";                  // OutfitPowers
        public byte Dragons;                        // DragonGrades
        public readonly RunArcana[] Arcana = new RunArcana[SkillSlots];
        public RunArcana Stock;                     // the spare one beside the assigned ones
        public string Relic = "";                   // empty = the sender does not know it
        public string DisplayName = "";
        /// <summary>Which one of its player this is: counts up with each that is sent, 0 = not said. A press names it (InputState.Loadout).</summary>
        public byte Number;
        /// <summary>The last input that its player had sent before it, 0 = not said: the presses up to there were made without it (LoadoutTurn).</summary>
        public ushort After;

        /// <summary>
        /// Own wizard: the others have to be told this one. last: the one told before, null = none. again: whoever got that one may have put it aside. The host keeps the loadout
        /// of a player who returns back until that player has taken over the run, and then forgets it. If the wizard wore the same after that, nobody was told of it any more, the
        /// presses named a loadout that had never arrived, and the first cast came 0.3 s late on every other screen (fault-dropout-8s-on-death-rejoin 2026-12-29_16-41-25, 34.5 s).
        /// </summary>
        internal static bool IsNews(PlayerConfig? last, PlayerConfig now, bool again) =>
            again || last == null || now.ToString() != last.ToString() || now.DisplayName != last.DisplayName; // ToString leaves the name out, so that it never reaches a log

        public PlayerConfig()
        {
            for (int i = 0; i < SkillSlots; i++) Arcana[i].Id = "";
            Stock.Id = "";
        }

        public byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Slot);
                w.Write(Outfit);
                w.Write(WriteWork(OutfitUpgraded, OutfitAltered));
                w.Write((byte)SkillSlots);
                foreach (var arcana in Arcana) arcana.Write(w);
                Stock.Write(w);
                w.Write(Relic);
                w.Write(DisplayName);
                w.Write(Number);
                w.Write(After);
                w.Write(Powers);
                w.Write(Dragons);
                w.Flush();
                return ms.ToArray();
            }
        }

        // Throws on anything that is not exactly one well-formed config.
        public static PlayerConfig Parse(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var c = new PlayerConfig { Slot = r.ReadByte(), Outfit = ReadCapped(r, MaxIdChars) };
                ReadWork(r, out c.OutfitUpgraded, out c.OutfitAltered);
                int count = r.ReadByte();
                if (count > MaxSkills) throw new InvalidDataException($"PlayerConfig skill count out of range: {count}");
                for (int i = 0; i < count; i++)
                {
                    var arcana = RunArcana.Read(r, MaxIdChars);
                    if (i < SkillSlots) c.Arcana[i] = arcana;
                }
                c.Stock = RunArcana.Read(r, MaxIdChars);
                c.Relic = ReadCapped(r, MaxIdChars);
                c.DisplayName = ReadCapped(r, MaxNameChars);
                c.Number = r.ReadByte();
                c.After = r.ReadUInt16();
                c.Powers = ReadCapped(r, MaxIdChars);
                c.Dragons = r.ReadByte();
                if (c.Dragons > DragonNames.All) throw new InvalidDataException($"dragons {c.Dragons}");
                if (ms.Position != ms.Length) throw new InvalidDataException("PlayerConfig has trailing bytes");
                return c;
            }
        }

        internal static byte WriteWork(bool upgraded, bool altered) => (byte)((upgraded ? 1 : 0) | (altered ? 2 : 0));

        internal static void ReadWork(BinaryReader r, out bool upgraded, out bool altered)
        {
            byte work = r.ReadByte();
            if (work > 3) throw new InvalidDataException($"outfit work {work}");
            upgraded = (work & 1) != 0;
            altered = (work & 2) != 0;
        }

        // Not BinaryReader.ReadString: that one trusts the length prefix when it allocates.
        internal static string ReadCapped(BinaryReader r, int maxChars)
        {
            int length = r.ReadByte();
            if (length >= 0x80) length = (length & 0x7F) | (r.ReadByte() << 7);
            if (length > maxChars * 4) throw new InvalidDataException($"string too long: {length} bytes");
            byte[] bytes = r.ReadBytes(length);
            if (bytes.Length < length) throw new EndOfStreamException();
            string text = Encoding.UTF8.GetString(bytes);
            if (text.Length > maxChars) throw new InvalidDataException($"string too long: {text.Length}");
            return text;
        }

        // For the log and for "did it change".
        public override string ToString()
        {
            var sb = new StringBuilder(Outfit).Append(Powers.Length > 0 ? "=" + Powers : "").Append(OutfitAltered ? "*" : "").Append(OutfitUpgraded ? "+" : "");
            foreach (var arcana in Arcana) sb.Append('|').Append(arcana);
            sb.Append('|').Append(Stock).Append('|').Append(Relic);
            return (Dragons != 0 ? sb.Append("|dragons ").Append(Dragons) : sb).ToString();
        }
    }
}
