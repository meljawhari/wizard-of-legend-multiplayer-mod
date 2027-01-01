// PlayerState is sent unreliably. A message that was overtaken must not be shown.
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StreamOrderTests
    {
        private static byte[] Message(int number) => new[] { (byte)number, (byte)(number >> 8), (byte)3 };

        // fault-lossy-5 2026-12-27_11-06-03, 77.2 s: a wizard died, rose for 51 ms and died again.
        [Test]
        private static void AnOvertakenMessageIsLeftOut()
        {
            var order = new StreamOrder();
            T.Check(order.IsNewer(Message(700)), "the first one");
            T.Check(order.IsNewer(Message(702)), "one was lost");
            T.Check(!order.IsNewer(Message(701)), "overtaken");
            T.Check(!order.IsNewer(Message(702)), "twice");
            T.Check(order.IsNewer(Message(703)), "goes on");
        }

        [Test]
        private static void TheNumberStartsAgainAfterTheLast()
        {
            var order = new StreamOrder();
            T.Check(order.IsNewer(Message(65535)), "the last number");
            T.Check(order.IsNewer(Message(0)), "the first again");
            T.Check(!order.IsNewer(Message(65535)), "overtaken across the end");
        }

        [Test]
        private static void AGarbledNumberDoesNotStopTheStream()
        {
            var order = new StreamOrder();
            order.IsNewer(Message(100));
            order.IsNewer(Message(30000));
            T.Check(order.IsNewer(Message(101)), "the stream goes on");
            T.Check(!order.IsNewer(Message(100)), "and keeps its order");
        }

        [Test]
        private static void ANewSessionTakesAnyNumber()
        {
            var order = new StreamOrder();
            order.IsNewer(Message(5000));
            order.Clear();
            T.Check(order.IsNewer(Message(1)), "another host");
        }

        [Test]
        private static void AMessageWithoutANumberChangesNothing()
        {
            var order = new StreamOrder();
            order.IsNewer(Message(10));
            T.Check(order.IsNewer(new byte[] { 1 }), "left to the reader, which refuses it");
            T.Check(!order.IsNewer(Message(9)), "the order is kept");
        }
    }
}
