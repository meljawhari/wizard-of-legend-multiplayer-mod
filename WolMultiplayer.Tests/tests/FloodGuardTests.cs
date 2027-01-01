using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    // ISSUES 168, 171. The same on a real connection: WholeSessionTests.
    internal static class FloodGuardTests
    {
        private static int Count(FloodGuard guard, MsgType type, int bytes, int messages, long atMs, FloodVerdict wanted)
        {
            int n = 0;
            for (int i = 0; i < messages; i++) if (guard.Look(type, bytes, atMs) == wanted) n++;
            return n;
        }

        // Every press unconfirmed, input in every frame at 240 frames a second, grass cut in each of them.
        [Test]
        private static void TheBusiestHonestGuestIsNeverHit()
        {
            var guard = new FloodGuard(0);
            for (int frame = 0; frame < 240 * 600; frame++)
            {
                long now = frame * 1000L / 240;
                T.Check(guard.Look(MsgType.InputState, 100, now) == FloodVerdict.Pass, "input at " + now);
                T.Check(guard.Look(MsgType.GrassCut, 100, now) == FloodVerdict.Pass, "grass at " + now);
            }
        }

        [Test]
        private static void AStallAtAnyMomentIsForgiven()
        {
            var guard = new FloodGuard(0);
            for (int stall = 1; stall <= 20; stall++) // 10 s of nothing, then all of it, every 20 s
            {
                T.Equal(0, Count(guard, MsgType.InputState, 883, 10 * 120, stall * 20000, FloodVerdict.Drop), "dropped in stall " + stall);
                T.Equal(0, Count(guard, MsgType.PropBroken, 200, 10 * 60, stall * 20000, FloodVerdict.End), "ended in stall " + stall);
            }
        }

        [Test]
        private static void InputBeyondTheLimitIsDroppedUntilTimeHasPassed()
        {
            var guard = new FloodGuard(0);
            T.Equal(FloodGuard.InputsAtOnce, Count(guard, MsgType.InputState, 40, FloodGuard.InputsAtOnce + 500, 0, FloodVerdict.Pass), "at once");
            T.Equal(FloodVerdict.Pass, guard.Look(MsgType.PlayerConfig, 200, 0), "other messages go on");
            T.Equal(FloodGuard.InputsPerSec, Count(guard, MsgType.InputState, 40, 1000, 1000, FloodVerdict.Pass), "a second later");
        }

        [Test]
        private static void LargeInputCountsByItsSize()
        {
            var guard = new FloodGuard(0);
            int fit = FloodGuard.InputBytesAtOnce / 1024;
            T.Equal(fit, Count(guard, MsgType.InputState, 1024, FloodGuard.InputsAtOnce, 0, FloodVerdict.Pass), "by size");
        }

        [Test]
        private static void FarTooMuchEndsTheConnection()
        {
            var many = new FloodGuard(0);
            T.Equal(0, Count(many, MsgType.LootEvent, 10, FloodGuard.MessagesAtOnce, 0, FloodVerdict.End), "within");
            T.Equal(FloodVerdict.End, many.Look(MsgType.LootEvent, 10, 0), "one more");
            var large = new FloodGuard(0);
            T.Equal(0, Count(large, MsgType.LootEvent, 65536, FloodGuard.BytesAtOnce / 65536, 0, FloodVerdict.End), "within, by size");
            T.Equal(FloodVerdict.End, large.Look(MsgType.LootEvent, 65536, 0), "one more, by size");
        }

        [Test]
        private static void AskingForRecordingsIsLimited()
        {
            var guard = new FloodGuard(0);
            T.Equal(FloodGuard.RecordingsAtOnce, Count(guard, MsgType.DumpRequest, 4, 100, 0, FloodVerdict.Pass), "at once");
            T.Equal(1, Count(guard, MsgType.DumpRequest, 4, 100, 600001, FloodVerdict.Pass), "ten minutes later");
        }
    }
}
