// Network/RunRecordWire.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunRecordTests
    {
        private static RunRecord Of(params byte[] slots)
        {
            var record = new RunRecord { Seconds = 1234.5f };
            foreach (byte slot in slots)
                record.Wizards.Add(new RunRecord.Wizard
                {
                    Slot = slot, OutfitUpgraded = slot == 2, Outfit = "outfit" + slot, Relic = "relic" + slot, Basic = "basic", Dash = "dash", Standard = "standard",
                    Signature = "signature", Spare = "spare", Arcana = { "one", "two" }, Relics = { "three" }
                });
            return record;
        }

        [Test]
        private static void TheRunArrivesAsTheHostNotedIt()
        {
            var got = RunRecordWire.Read(RunRecordWire.Write(Of(3, 0, 2)));
            T.Equal(1234.5f, got.Seconds, "the time");
            T.Equal("3 0 2", string.Join(" ", got.Wizards.Select(w => w.Slot.ToString())), "the order says who stands beside the winner");
            var last = got.Wizards[2];
            T.Check(last.OutfitUpgraded && !got.Wizards[0].OutfitUpgraded, "whose outfit was upgraded");
            T.Equal("outfit2 relic2 basic dash standard signature spare one,two three",
                $"{last.Outfit} {last.Relic} {last.Basic} {last.Dash} {last.Standard} {last.Signature} {last.Spare} {string.Join(",", last.Arcana)} {string.Join(",", last.Relics)}", "each in its place");
            T.Equal(0, RunRecordWire.Read(RunRecordWire.Write(Of())).Wizards.Count, "a run that nobody has begun");
        }

        [Test]
        private static void MoreThanTheMuseumHoldsIsLeftOut()
        {
            var record = Of(0);
            record.Wizards[0].Relics = Enumerable.Range(0, RunRecordWire.MaxIds + 5).Select(i => "r" + i).ToList();
            var got = RunRecordWire.Read(RunRecordWire.Write(record)).Wizards[0].Relics;
            T.Equal(RunRecordWire.MaxIds, got.Count, "relics");
            T.Equal("r0", got[0], "the first ones stay");
        }

        [Test]
        private static void ABadRecordIsRefused()
        {
            void Refused(byte[] data, string what) => T.Throws<InvalidDataException>(() => RunRecordWire.Read(data), what);
            byte[] With(int at, byte value)
            {
                byte[] data = RunRecordWire.Write(Of(0));
                data[at] = value;
                return data;
            }
            Refused(RunRecordWire.Write(new RunRecord { Seconds = -1f }), "a time below zero");
            Refused(RunRecordWire.Write(new RunRecord { Seconds = float.NaN }), "not a time");
            Refused(RunRecordWire.Write(Of(0, 1, 2, 3, 0)), "five wizards");
            Refused(RunRecordWire.Write(Of(1, 1)), "one wizard twice");
            Refused(RunRecordWire.Write(Of(4)), "a slot that there is not");
            Refused(With(6, 2), "neither upgraded nor not");
            Refused(With(7, 65), "a name that is too long");
            Refused(RunRecordWire.Write(Of(0)).Concat(new byte[] { 0 }).ToArray(), "bytes left over");
            byte[] good = RunRecordWire.Write(Of(0));
            Refused(good.Take(good.Length - 7).Concat(new byte[] { RunRecordWire.MaxIds + 1 }).ToArray(), "too many relics");
            T.Throws<EndOfStreamException>(() => RunRecordWire.Read(good.Take(good.Length - 1).ToArray()), "cut off");
        }
    }
}
