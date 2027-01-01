#if DEBUG
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.Diagnostics
{
    /// <summary>
    /// Test builds: where a silence of the line came from. In the recording next to "lineSilentMs", from 100 ms:
    ///   lineSend_PORT  so long this game's library handed the socket nothing for the game at that port (host: one for each guest)
    ///   lineSocketMs   so long the library's receive thread took nothing from the socket
    ///   linePollMs     so long our own network thread did not come round (UdpTransport)
    /// A guest silent for S: the host's lineSend near S, it was not sent; else the guest's lineSocketMs near S, it did not arrive or the
    /// receive thread did not run; else linePollMs near S, our thread did not run; else it was handled late. The library is patched, not rebuilt.
    /// </summary>
    [ModFeature]
    internal static class LineHops
    {
        private const int LeastMs = 100;
        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static readonly GapMeter _socket = new GapMeter();
        private static readonly Dictionary<int, GapMeter> _sent = new Dictionary<int, GapMeter>(); // by the other side's port

        private static void Init(BepInEx.Configuration.ConfigFile cfg) => Pump.Add(607, "line hops", Write);

        private static void Patch(Harmony h)
        {
            var net = typeof(LiteNetLib.NetManager);
            h.Patch(AccessTools.Method(net, "OnMessageReceived"), prefix: new HarmonyMethod(typeof(LineHops), nameof(Arrived)));
            foreach (var send in AccessTools.GetDeclaredMethods(net))
            {
                if (send.Name != "SendRaw") continue;
                var which = send.GetParameters().Length == 2 ? nameof(SentPacket) : nameof(SentBytes);
                h.Patch(send, prefix: new HarmonyMethod(typeof(LineHops), which));
            }
        }

        // The library's threads: no Unity calls here.
        private static void Arrived() => _socket.Seen(_clock.ElapsedMilliseconds);
        private static void SentPacket(IPEndPoint __1) => Sent(__1);
        private static void SentBytes(IPEndPoint __3) => Sent(__3);

        private static void Sent(IPEndPoint to)
        {
            GapMeter? meter;
            lock (_sent)
            {
                if (!_sent.TryGetValue(to.Port, out meter)) _sent[to.Port] = meter = new GapMeter();
            }
            meter.Seen(_clock.ElapsedMilliseconds);
        }

        private static void Write()
        {
            Tell("lineSocketMs", _socket.Take());
            Tell("linePollMs", UdpTransport.TakePollGap());
            lock (_sent)
                foreach (var kv in _sent) Tell("lineSend_" + kv.Key, kv.Value.Take());
        }

        private static void Tell(string what, int ms)
        {
            if (ms >= LeastMs && NetManager.IsConnected) SyncRecorder.Feel(what, ms);
        }
    }
}
#endif
