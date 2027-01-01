// ArriveTogether 0x33 and whom the end of the loading screen waits for.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class ArrivalTests
    {
        private const int Two = 1 << 1 | 1 << 2;

        [Test]
        private static void WireRoundTrip()
        {
            foreach (var step in new[] { ArrivalStep.Announce, ArrivalStep.Ready, ArrivalStep.Go })
                foreach (int load in new[] { 0, 1, 300, 0x01020304, int.MaxValue })
                {
                    byte[] data = new ArrivalWire { Step = step, Load = load, Lost = 1.25f }.Serialize();
                    var back = ArrivalWire.Deserialize(data);
                    T.Equal(9, data.Length, "length");
                    T.Equal(step, back.Step, "step");
                    T.Equal(load, back.Load, "load");
                    T.Equal(1.25f, back.Lost, "lost");
                }
            T.Throws<InvalidDataException>(() => ArrivalWire.Deserialize(new byte[8]), "short");
            T.Throws<InvalidDataException>(() => ArrivalWire.Deserialize(new byte[10]), "long");
            T.Throws<InvalidDataException>(() => ArrivalWire.Deserialize(new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0 }), "unknown step");
            foreach (float lost in new[] { -1f, 61f, float.NaN, float.PositiveInfinity })
                T.Throws<InvalidDataException>(() => ArrivalWire.Deserialize(new ArrivalWire { Lost = lost }.Serialize()), lost + " s lost");
        }

        [Test]
        private static void WaitsForEveryGuestButNotForLong()
        {
            var gate = new ArrivalGate();
            gate.Begin(Two);
            T.Check(!gate.MayArrive(0f), "nobody is ready");
            gate.Ready(1, gate.Load);
            T.Check(!gate.MayArrive(1f), "one is missing");
            T.Check(gate.MayArrive(ArrivalGate.LimitSec), "the limit");
            gate.Ready(2, gate.Load);
            T.Check(gate.MayArrive(0f), "all ready");
        }

        [Test]
        private static void ReadyForTheLoadBeforeDoesNotCount()
        {
            var gate = new ArrivalGate();
            gate.Begin(Two);
            int before = gate.Load;
            gate.Begin(Two);
            gate.Ready(1, before);
            gate.Ready(2, gate.Load);
            T.Check(!gate.MayArrive(0f), "guest 1 is ready for the level before");
        }

        [Test]
        private static void AGuestWhoLeavesOrComesBackIsNotAwaited()
        {
            var gate = new ArrivalGate();
            gate.Begin(Two);
            gate.Left(1);
            gate.Ready(2, gate.Load);
            T.Check(gate.MayArrive(0f), "guest 1 left");
            gate.Joined(1, true);
            T.Check(gate.MayArrive(0f), "and is on its way back");
        }

        [Test]
        private static void AMidRunJoinerIsAwaitedOnceItIsInALevel()
        {
            var gate = new ArrivalGate();
            gate.Joined(1, true);
            gate.Joined(2, false); // at the title screen, before the run
            gate.Begin(Two);
            gate.Ready(2, gate.Load);
            T.Check(gate.MayArrive(0f), "nobody waits for the joiner");
            gate.Ready(1, 0);
            gate.Begin(Two);
            gate.Ready(2, gate.Load);
            T.Check(!gate.MayArrive(0f), "from the next level on it counts");
        }

        // One load in which guest 2 answers and guest 1 does not. Returns whether guest 1 was awaited.
        private static bool LoadWithoutGuest1(ArrivalGate gate)
        {
            gate.Begin(Two);
            gate.Ready(2, gate.Load);
            bool awaited = !gate.MayArrive(0f);
            gate.Arrive();
            return awaited;
        }

        [Test]
        private static void AGuestThatMissesTwoLoadsInARowIsNoLongerAwaited()
        {
            var gate = new ArrivalGate();
            T.Check(LoadWithoutGuest1(gate), "first load");
            T.Check(LoadWithoutGuest1(gate), "second load");
            T.Check(!LoadWithoutGuest1(gate), "third load");
            T.Check(!LoadWithoutGuest1(gate), "fourth load");
            gate.Begin(Two);
            T.Check(!gate.MayArrive(0f), "guest 2 is still awaited");
        }

        [Test]
        private static void AnAnswerMakesAGuestAwaitedAgain()
        {
            var gate = new ArrivalGate();
            for (int i = 0; i < 3; i++) LoadWithoutGuest1(gate);
            gate.Ready(1, gate.Load); // too late for this level
            T.Check(LoadWithoutGuest1(gate), "awaited again");
            T.Check(LoadWithoutGuest1(gate), "and the count began anew");
            T.Check(!LoadWithoutGuest1(gate), "two in a row again");
            gate.Left(1);
            gate.Joined(1, false);
            T.Check(LoadWithoutGuest1(gate), "a new player in that place");
        }

        [Test]
        private static void OnlyLoadsInARowCount()
        {
            var gate = new ArrivalGate();
            LoadWithoutGuest1(gate);
            gate.Begin(Two);
            gate.Ready(1, gate.Load);
            gate.Ready(2, gate.Load);
            gate.Arrive();
            LoadWithoutGuest1(gate);
            T.Check(LoadWithoutGuest1(gate), "missed one, answered, missed one");
            gate = new ArrivalGate();
            for (int i = 0; i < 3; i++) gate.Begin(Two); // the host moved on before it went in
            T.Check(!gate.MayArrive(0f), "a load that was cut short is no missed one");
        }
    }
}
