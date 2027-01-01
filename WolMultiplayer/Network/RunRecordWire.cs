using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    // What the epilogue shows of a run: with what each wizard began it and what it had in the end.
    internal sealed class RunRecord
    {
        internal sealed class Wizard
        {
            public byte Slot;
            public bool OutfitUpgraded;
            public string Outfit = "", Relic = "", Basic = "", Dash = "", Standard = "", Signature = ""; // at the start
            public string Spare = "";
            public List<string> Arcana = new List<string>(), Relics = new List<string>(); // come by during the run
        }

        public float Seconds;
        /// <summary>In the host's order: the museum has one place besides the winner's, for the first of the others.</summary>
        public readonly List<Wizard> Wizards = new List<Wizard>();
    }

    // RunRecord 0x5D, host to guests, reliable, before the scene of the ending or the epilogue:
    //   [f32 seconds][u8 n, at most 4]{[u8 slot][u8 outfit upgraded][str outfit][str relic][str basic][str dash][str standard][str signature]
    //   [str spare arcana][u8 k, at most 32][str arcana]*k[u8 m, at most 32][str relic]*m}*n. Uses no Unity type.
    internal static class RunRecordWire
    {
        internal const int MaxIds = 32; // the museum has places for fewer
        private const int MaxText = 64, Slots = 4;

        internal static byte[] Write(RunRecord record)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(record.Seconds);
                w.Write((byte)record.Wizards.Count);
                foreach (var wizard in record.Wizards)
                {
                    w.Write(wizard.Slot);
                    w.Write((byte)(wizard.OutfitUpgraded ? 1 : 0));
                    foreach (string id in new[] { wizard.Outfit, wizard.Relic, wizard.Basic, wizard.Dash, wizard.Standard, wizard.Signature, wizard.Spare }) w.Write(id);
                    WriteIds(w, wizard.Arcana);
                    WriteIds(w, wizard.Relics);
                }
                return ms.ToArray();
            }
        }

        internal static RunRecord Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var record = new RunRecord { Seconds = WireRead.Finite(r) };
                if (record.Seconds < 0f) throw new InvalidDataException("run record: time below zero");
                int count = r.ReadByte();
                if (count > Slots) throw new InvalidDataException($"run record of {count} wizards");
                for (int i = 0; i < count; i++)
                {
                    byte slot = r.ReadByte(), upgraded = r.ReadByte();
                    if (slot >= Slots || record.Wizards.Exists(other => other.Slot == slot)) throw new InvalidDataException($"run record: slot {slot}");
                    if (upgraded > 1) throw new InvalidDataException($"run record: outfit upgraded {upgraded}");
                    record.Wizards.Add(new RunRecord.Wizard
                    {
                        Slot = slot, OutfitUpgraded = upgraded == 1,
                        Outfit = Id(r), Relic = Id(r), Basic = Id(r), Dash = Id(r), Standard = Id(r), Signature = Id(r), Spare = Id(r),
                        Arcana = ReadIds(r), Relics = ReadIds(r)
                    });
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("run record: bytes left over");
                return record;
            }
        }

        private static string Id(BinaryReader r) => WireRead.Name(r, MaxText);

        private static void WriteIds(BinaryWriter w, List<string> ids)
        {
            int count = System.Math.Min(ids.Count, MaxIds);
            w.Write((byte)count);
            for (int i = 0; i < count; i++) w.Write(ids[i]);
        }

        private static List<string> ReadIds(BinaryReader r)
        {
            int count = r.ReadByte();
            if (count > MaxIds) throw new InvalidDataException($"run record: {count} ids");
            var ids = new List<string>();
            for (int i = 0; i < count; i++) ids.Add(Id(r));
            return ids;
        }
    }
}
