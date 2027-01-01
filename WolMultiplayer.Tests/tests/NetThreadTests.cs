// NetThread: which of the transports' threads are still there.
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class NetThreadTests
    {
        private const string Name = "NetThreadTests";

        [Test]
        private static void AThreadIsNamedWhileItRuns()
        {
            using var stop = new ManualResetEvent(false);
            var thread = NetThread.Start(Name, () => stop.WaitOne());
            T.Check(thread.IsBackground, "background");
            T.Check(NetThread.Alive.Contains(Name), "named while it runs");
            stop.Set();
            T.Check(Wait.End(thread, 5000), "ended");
            T.Check(!NetThread.Alive.Contains(Name), "gone afterwards");
        }
    }
}
