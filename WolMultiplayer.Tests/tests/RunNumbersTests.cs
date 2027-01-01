// Network/RunNumbersWire.cs.
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunNumbersTests
    {
        private static RunNumbers OnFloor(int pieces)
        {
            var numbers = new RunNumbers
            {
                OnFloor = true, LevelTime = 61.5f, RunTime = 700.25f, PotionsBought = 2, Deeds = 257, Perfect = new byte[] { 0, 1, 7, 255 }, Defeated = 7, Enemies = 40, Found = 0x4009, FoundByMap = 8,
                WayBack = true, WayBackX = 286.5f, WayBackY = -298.25f,
                Open = Enumerable.Range(0, pieces).Select(i => i % 3 != 0).ToArray(), Walked = Enumerable.Range(0, pieces).Select(i => i % 5 == 1).ToArray()
            };
            numbers.FloorTimes.Add(new RunNumbers.FloorTime { Scene = "Ice", Time = "3:21.07" });
            return numbers;
        }

        [Test]
        private static void ComesBackAsWritten()
        {
            foreach (int pieces in new[] { 0, 1, 8, 9, 163, RunNumbersWire.MaxPieces })
            {
                var sent = OnFloor(pieces);
                var got = RunNumbersWire.Read(RunNumbersWire.Write(sent));
                T.Check(got.Open.SequenceEqual(sent.Open) && got.Walked.SequenceEqual(sent.Walked), pieces + " pieces");
                T.Check(got.OnFloor && !got.ClockStopped && !got.CurseSold && got.LevelTime == 61.5f && got.RunTime == 700.25f, "clocks");
                T.Check(got.PotionsBought == 2 && got.Perfect.SequenceEqual(sent.Perfect) && got.Deeds == 257 && got.Defeated == 7 && got.Enemies == 40 && got.Found == 0x4009 && got.FoundByMap == 8, "counters");
                T.Check(got.WayBack && got.WayBackX == 286.5f && got.WayBackY == -298.25f, "where the portal at the start leads");
                T.Check(got.FloorTimes.Count == 1 && got.FloorTimes[0].Scene == "Ice" && got.FloorTimes[0].Time == "3:21.07", "floor times");
            }
            var hub = RunNumbersWire.Read(RunNumbersWire.Write(new RunNumbers { ClockStopped = true, CurseSold = true }));
            T.Check(!hub.InHub && !hub.Crates, "the own room says nothing about the crates");
            foreach (bool crates in new[] { false, true })
            {
                var there = RunNumbersWire.Read(RunNumbersWire.Write(new RunNumbers { InHub = true, Crates = crates }));
                T.Check(there.InHub && there.Crates == crates, $"in the hub, crates {crates}");
            }
            T.Check(!hub.Cleared && RunNumbersWire.Read(RunNumbersWire.Write(new RunNumbers { InHub = true, Cleared = true })).Cleared, "the host has beaten the last boss");
            var closed = OnFloor(9);
            closed.WayBack = false;
            var shut = RunNumbersWire.Read(RunNumbersWire.Write(closed));
            T.Check(!shut.WayBack && shut.Open.SequenceEqual(closed.Open), "without a portal at the start");
            T.Check(hub.ClockStopped && hub.CurseSold && !hub.OnFloor && hub.Open.Length == 0, "without a floor");
        }

        [Test]
        private static void RefusesWhatIsNotValid()
        {
            byte[] good = RunNumbersWire.Write(OnFloor(20));
            void Refused(byte[] data, string what)
            {
                try { RunNumbersWire.Read(data); }
                catch (InvalidDataException) { return; }
                catch (EndOfStreamException) { return; }
                T.Check(false, what + " was taken");
            }
            for (int length = 0; length < good.Length; length++) Refused(good.Take(length).ToArray(), "cut to " + length);
            Refused(good.Concat(new byte[1]).ToArray(), "a byte more");
            Refused(new byte[] { 16 }.Concat(good.Skip(1)).ToArray(), "unknown flag");
            Refused(new byte[] { 8 }.Concat(RunNumbersWire.Write(new RunNumbers()).Skip(1)).ToArray(), "a portal without a floor");
            var nowhere = OnFloor(1);
            nowhere.WayBackX = float.NaN;
            Refused(RunNumbersWire.Write(nowhere), "a portal to nowhere");
            Refused(RunNumbersWire.Write(new RunNumbers { Crates = true }), "crates without a hub");
            Refused(RunNumbersWire.Write(new RunNumbers { InHub = true, OnFloor = true }), "in the hub and on a floor");
            Refused(new byte[] { 128 }.Concat(RunNumbersWire.Write(new RunNumbers()).Skip(1)).ToArray(), "an unknown flag");
            Refused(RunNumbersWire.Write(new RunNumbers { Deeds = RunDeeds.All + 1 }), "unknown deed");
            Refused(RunNumbersWire.Write(new RunNumbers { LevelTime = -1f }), "time below zero");
            Refused(RunNumbersWire.Write(new RunNumbers { RunTime = float.NaN }), "not a time");
            Refused(RunNumbersWire.Write(OnFloor(RunNumbersWire.MaxPieces + 1)), "too many pieces");
        }
    }
}
