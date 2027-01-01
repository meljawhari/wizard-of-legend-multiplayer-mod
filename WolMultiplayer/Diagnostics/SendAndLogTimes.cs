#if DEBUG
using System;
using System.Diagnostics;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    // Test builds: how long the game's thread was in the transport's Send or Broadcast, and how long it wrote lines of the log. Both can wait: for a lock that the library's
    // thread holds while the socket takes a packet, and for the disk. A stage that only sends and writes a line now and then stood for 264 ms without running (run-restore
    // 2026-12-29_16-15-05, "enemy stream"), and nothing said in which of the two. FrameCauses writes them beside a long frame (hitchSendMs, hitchLogMs).
    [ModFeature]
    internal static class SendAndLogTimes
    {
        private static readonly CallMeter _send = new CallMeter(), _log = new CallMeter();
        private static readonly int _gameThread = Thread.CurrentThread.ManagedThreadId; // PatchAll and the features begin on it

        private static void Patch(Harmony h)
        {
            HarmonyMethod Own(string name) => new HarmonyMethod(typeof(SendAndLogTimes), name);
            foreach (Type transport in new[] { typeof(UdpTransport), typeof(TcpTransport), typeof(SteamTransport) })
                foreach (string name in new[] { "Send", "Broadcast" })
                    h.Patch(AccessTools.Method(transport, name, new[] { typeof(int), typeof(MsgType), typeof(byte[]), typeof(DeliveryMode) })
                            ?? AccessTools.Method(transport, name, new[] { typeof(MsgType), typeof(byte[]), typeof(DeliveryMode) }), prefix: Own(nameof(Sends)), finalizer: Own(nameof(Sent)));
            h.Patch(AccessTools.Method(typeof(ManualLogSource), "Log", new[] { typeof(LogLevel), typeof(object) }), prefix: Own(nameof(Writes)), finalizer: Own(nameof(Wrote)));
        }

        internal static CallTimes TakeSend() => _send.Take();
        internal static CallTimes TakeLog() => _log.Take();

        private static bool Ours => Thread.CurrentThread.ManagedThreadId == _gameThread;

        // No Unity calls: the library's threads and ours come here too.
        private static void Sends() { if (Ours) _send.Begin(Stopwatch.GetTimestamp()); }
        private static void Sent() { if (Ours) _send.End(Stopwatch.GetTimestamp(), Pump.Current); }
        private static void Writes() { if (Ours) _log.Begin(Stopwatch.GetTimestamp()); }
        private static void Wrote() { if (Ours) _log.End(Stopwatch.GetTimestamp(), Pump.Current); }
    }
}
#endif
