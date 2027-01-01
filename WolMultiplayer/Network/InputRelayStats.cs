using System.Threading;
using UnityEngine;

namespace WolMultiplayer.Network
{
    // Throttled diagnostics for the input relay: how often InputState goes out, how much
    // reliable traffic is waiting behind LiteNetLib's 64-packet send window, and whether
    // button edges survive the trip. A growing queue means events arrive late; input does not wait there.
    internal static class InputRelayStats
    {
        private const float ReportIntervalSec = 5f;
        // One full LiteNetLib window of backlog is already a visible delay.
        private const int QueueWarnDepth = 64;
        private const float QueueWarnIntervalSec = 10f;

        // Incremented on the net thread / under inputLock; read and reset on the main thread.
        private static int _received;
        private static int _edgeFramesMerged;

        private static int _sent;
        private static int _sentWithEdges;
        private static int _frames;
        private static int _maxQueue;
        private static float _windowStart;
        private static float _lastQueueWarn = -100f;

        internal static int LastQueueDepth { get; private set; }
        internal static float LastSendRate { get; private set; }

        internal static void OnSent(bool hasEdges)
        {
            _sent++;
            if (hasEdges) _sentWithEdges++;
        }

        internal static void OnReceived() => Interlocked.Increment(ref _received);
        internal static void OnEdgeFrameMerged() => Interlocked.Increment(ref _edgeFramesMerged);

        // Pump stage, once per frame.
        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (!NetManager.IsConnected)
            {
                Restart(now);
                return;
            }

            _frames++;
            int depth = NetManager.ReliableQueueDepth;
            LastQueueDepth = depth;
            if (depth > _maxQueue) _maxQueue = depth;

            if (depth > QueueWarnDepth && now - _lastQueueWarn >= QueueWarnIntervalSec)
            {
                _lastQueueWarn = now;
                Plugin.Log.LogWarning($"[InputRelay] Reliable send queue backed up: {depth} packets " +
                    $"(rtt={NetManager.LastRttMs}ms) - events will arrive late.");
            }

            float span = now - _windowStart;
            if (span < ReportIntervalSec) return;

            LastSendRate = _sent / span;
            int received = Interlocked.Exchange(ref _received, 0);
            int merged = Interlocked.Exchange(ref _edgeFramesMerged, 0);
            NetManager.TakeInputLosses(out int lost, out int recovered, out int dropped);
            if (lost > 0 || dropped > 0)
                Plugin.Log.LogInfo($"[InputRelay] {lost} input messages lost; {recovered} presses or releases came with a later one, "
                    + $"{dropped} given up without an answer.");
            if (merged > 0)
                Plugin.Log.LogWarning($"[InputRelay] {merged} button edge frame(s) merged: inbound edge queue was full.");
#if DEBUG
            Plugin.Log.LogInfo($"[InputRelay] fps={_frames / span:F0} sent={LastSendRate:F0}/s " +
                $"(with edges {_sentWithEdges / span:F1}/s) received={received / span:F0}/s " +
                $"queue={depth} maxQueue={_maxQueue} rtt={NetManager.LastRttMs}ms");
#endif
            Restart(now);
        }

        private static void Restart(float now)
        {
            _windowStart = now;
            _frames = 0;
            _sent = 0;
            _sentWithEdges = 0;
            _maxQueue = 0;
        }
    }
}
