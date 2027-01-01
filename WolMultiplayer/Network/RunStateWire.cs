using System;
using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct RunRelic
    {
        public string Id;
        public string Group;  // the group relic it is part of, "" = carried by itself
        public string Memory; // what the relic has collected during the run, see RelicMemory
    }

    // What an arcana remembers from its last cast to the next, see ArcanaMemory.
    internal struct RunMemory
    {
        public byte Slot;
        public byte Which; // place in ArcanaMemory's list, or 255 = the dragons that Dragon Grade has taken in
        public float Value; // of a side: 0 or 1
    }

    internal sealed class RunWizard
    {
        public byte Slot;
        public bool OutfitUpgraded; // by the tailor
        public bool OutfitAltered; // by the merchant in the hub
        public float? OutfitLevel;  // of the outfit that grows with defeated enemies, null = another one
        public ushort MaxHealth; // to check the result with
        public readonly RunArcana[] Arcana = new RunArcana[PlayerConfig.SkillSlots];
        public RunArcana Stock;  // the spare one beside the assigned ones
        public readonly List<RunRelic> Relics = new List<RunRelic>();

        // Who on this floor has dealt with it already. They do so once, and the people on a guest's screen that
        // has just come back do not remember.
        internal const byte ByDoctor = 1, ByBanker = 2;
        public byte Served;

        internal RunWizard()
        {
            Stock.Id = "";
            for (int i = 0; i < Arcana.Length; i++) Arcana[i].Id = "";
        }
    }

    // Host -> a guest that joined in the middle of a run: the run as it is. Travels as LootEvent
    // kind 10, so that it keeps its place among the gold and relics of the others.
    //   [u8 kind][u8 0][u16 floor][str scene][i32 gold, debt, level gold, total gold]
    //   [u8 n] n x [u8 slot][u16 max health][u8 bit0 outfit upgraded, bit1 altered][u8 1 = it grows, then f32 level]
    //              [u8 bit0 served by the doctor, bit1 by the banker]
    //              7 x [str arcana][u8 bit0 signature, bit1 upgraded]
    //              [u8 m] m x [str relic][str group][str memory]
    //   [u8 k] k x [u8 slot][u8 which][f32 what that arcana remembers], also of the wizard of whoever joins
    // The guest answers with RunStateTaken 0x30: [u16 floor].
    // No Unity, BepInEx or Harmony types: the unit tests link this file.
    internal sealed class RunState
    {
        internal const byte LootKind = 10;
        internal const byte RelicsLootKind = 12;
        private const int MaxText = 64;
        private const int MaxRelics = byte.MaxValue; // more are left out

        public ushort Floor; // counts the host's scene loads
        public string Scene = "";
        public int Gold, Debt, LevelGold, TotalGold;
        public readonly List<RunWizard> Wizards = new List<RunWizard>();
        public readonly List<RunMemory> Memories = new List<RunMemory>();

        internal byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(LootKind);
                w.Write((byte)0);
                w.Write(Floor);
                w.Write(Scene);
                w.Write(Gold);
                w.Write(Debt);
                w.Write(LevelGold);
                w.Write(TotalGold);
                w.Write((byte)Wizards.Count);
                foreach (var wizard in Wizards)
                {
                    w.Write(wizard.Slot);
                    w.Write(wizard.MaxHealth);
                    w.Write(PlayerConfig.WriteWork(wizard.OutfitUpgraded, wizard.OutfitAltered));
                    w.Write(wizard.OutfitLevel.HasValue);
                    if (wizard.OutfitLevel.HasValue) w.Write(wizard.OutfitLevel.Value);
                    w.Write(wizard.Served);
                    foreach (var arcana in wizard.Arcana) arcana.Write(w);
                    wizard.Stock.Write(w);
                    WriteRelics(w, wizard.Relics);
                }
                w.Write((byte)Memories.Count);
                foreach (var memory in Memories)
                {
                    w.Write(memory.Slot);
                    w.Write(memory.Which);
                    w.Write(memory.Value);
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        // Throws on anything Serialize would not have written.
        internal static RunState Deserialize(byte[] data, int maxSlots)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                if (r.ReadByte() != LootKind || r.ReadByte() != 0) throw new InvalidDataException("not a RunState");
                var state = new RunState
                {
                    Floor = r.ReadUInt16(), Scene = PlayerConfig.ReadCapped(r, MaxText),
                    Gold = ReadAmount(r), Debt = ReadAmount(r), LevelGold = ReadAmount(r), TotalGold = ReadAmount(r),
                };
                int wizards = r.ReadByte();
                if (wizards > maxSlots) throw new InvalidDataException($"RunState with {wizards} wizards");
                int last = -1;
                for (int i = 0; i < wizards; i++)
                {
                    var wizard = new RunWizard { Slot = r.ReadByte(), MaxHealth = r.ReadUInt16() };
                    PlayerConfig.ReadWork(r, out wizard.OutfitUpgraded, out wizard.OutfitAltered);
                    if (wizard.Slot >= maxSlots || wizard.Slot <= last) throw new InvalidDataException($"RunState wizard {wizard.Slot}");
                    last = wizard.Slot;
                    if (r.ReadBoolean()) wizard.OutfitLevel = WireRead.Finite(r);
                    wizard.Served = r.ReadByte();
                    if (wizard.Served > (RunWizard.ByDoctor | RunWizard.ByBanker)) throw new InvalidDataException($"RunState served by {wizard.Served}");
                    for (int n = 0; n < wizard.Arcana.Length; n++) wizard.Arcana[n] = RunArcana.Read(r, MaxText);
                    wizard.Stock = RunArcana.Read(r, MaxText);
                    ReadRelics(r, wizard.Relics);
                    state.Wizards.Add(wizard);
                }
                int memories = r.ReadByte();
                for (int i = 0; i < memories; i++)
                {
                    var memory = new RunMemory { Slot = r.ReadByte(), Which = r.ReadByte(), Value = WireRead.Finite(r) };
                    if (memory.Slot >= maxSlots || memory.Value < 0f) throw new InvalidDataException($"RunState memory {memory.Value} of {memory.Slot}");
                    state.Memories.Add(memory);
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("RunState is too long");
                return state;
            }
        }

        private static void WriteRelics(BinaryWriter w, List<RunRelic> relics)
        {
            int count = Math.Min(relics.Count, MaxRelics);
            w.Write((byte)count);
            for (int n = 0; n < count; n++)
            {
                w.Write(relics[n].Id);
                w.Write(relics[n].Group);
                w.Write(relics[n].Memory);
            }
        }

        private static void ReadRelics(BinaryReader r, List<RunRelic> relics)
        {
            int count = r.ReadByte();
            for (int n = 0; n < count; n++)
                relics.Add(new RunRelic
                {
                    Id = PlayerConfig.ReadCapped(r, MaxText), Group = PlayerConfig.ReadCapped(r, MaxText),
                    Memory = PlayerConfig.ReadCapped(r, MaxText),
                });
        }

        // LootEvent kind 12, host -> guests, when the relics of a wizard have changed: [u8 kind][u8 slot][relics].
        internal static byte[] SerializeRelics(RunWizard wizard)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(RelicsLootKind);
                w.Write(wizard.Slot);
                WriteRelics(w, wizard.Relics);
                w.Flush();
                return ms.ToArray();
            }
        }

        internal static RunWizard DeserializeRelics(byte[] data, int maxSlots)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                if (r.ReadByte() != RelicsLootKind) throw new InvalidDataException("not a list of relics");
                var wizard = new RunWizard { Slot = r.ReadByte() };
                if (wizard.Slot >= maxSlots) throw new InvalidDataException($"relics of slot {wizard.Slot}");
                ReadRelics(r, wizard.Relics);
                if (ms.Position != ms.Length) throw new InvalidDataException("the list of relics is too long");
                return wizard;
            }
        }

        private static int ReadAmount(BinaryReader r)
        {
            int amount = r.ReadInt32();
            if (amount < 0) throw new InvalidDataException($"RunState amount {amount}");
            return amount;
        }
    }
}
