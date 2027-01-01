using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace WolMultiplayer.Network
{
    // The transport owns ONLY connection lifecycle + raw typed message send/receive,
    // multiplexed across up to MaxPlayers-1 remote peers on the host (4-player support).
    //
    // connId is a TRANSPORT-level connection handle, stable per connection, assigned by
    // the transport itself (incrementing int). The host maps connId -> player slot in
    // NetManager during the join handshake; clients have exactly one implicit connection.
    //
    // Callbacks are wired by NetManager before Start*, and are invoked on the transport's own
    // net thread(s). For one connection: OnPeerConnected returns before its first OnMessage, and
    // OnPeerDisconnected comes at most once.
    internal interface ITransport
    {
        Action<int>? OnPeerConnected { get; set; }            // arg: connId
        Action<int, bool>? OnPeerDisconnected { get; set; }   // args: connId, wasUnexpected
        Action<string>? OnConnectFailed { get; set; }         // dial or bind failed; arg: text for the player
        Action<int, MsgType, byte[]>? OnMessage { get; set; } // args: connId, type, payload

        // Host, set before StartHost: does this connId have a player slot? Called without locks held.
        Func<int, bool>? IsJoined { get; set; }

        void StartHost(int port, int maxRemotePeers);
        void StartClient(JoinTarget target); // unsupported JoinKind -> OnConnectFailed
        void Send(int connId, MsgType type, byte[] data, DeliveryMode delivery);
        void Broadcast(MsgType type, byte[] data, DeliveryMode delivery); // host: every peer; client: == Send
        void Disconnect(int connId); // host drops one peer (rejected, silent, flooding)
        // Known without a word from the other side that the line to it is fine: silence then comes from its game.
        // For transports without a thread of their own. connId is ignored on a guest. Main thread.
        bool LineIsUp(int connId);
        // Reliable packets still waiting to enter the send window (worst peer). 0 if unknown.
        int ReliableQueueDepth { get; }
        // The longest message that every connection still takes as one unreliable packet. A longer one goes the reliable way.
        int UnreliableRoom { get; }
        void Stop();
    }

    // The last word of whoever leaves on purpose. If it gets lost, the others wait for somebody who does not come back: the
    // place is kept, the wizard stands there, and somebody else who joins gets another place (run-restore 2026-12-28_02-23-56).
    // So a transport that has sent one does not close before the other side has it.
    internal static class Goodbye
    {
        internal const int WaitMs = 700; // at most, for one that nobody confirms. LiteNetLib repeats it after 300 and 600 ms

        internal static bool Is(MsgType type) => type == MsgType.Leave || type == MsgType.HostLeft;
    }

    // What the player reads when joining or hosting did not work.
    internal static class ConnectText
    {
        internal const string NoAnswer = "No answer. Is the host's lobby open, the address right, and port 7890 let through their firewall?";
        internal const string FriendNoAnswer = "Your friend's game did not answer. Accept the invite again.";
        internal const string NotSupported = "This kind of game can't be joined this way.";
        internal const string CannotHost = "Could not host. Another copy of the game or another program uses port 7890. Close it first.";
    }

    // Log lines a remote machine can trigger go through here: at most `burst` per category every
    // 2 s, so nobody can fill the log or stall a net thread on disk writes. Any thread.
    internal static class ThrottledLog
    {
        private const int IntervalMs = 2000;
        private sealed class Window { public long StartMs = -IntervalMs; public int Shown; public int Suppressed; }
        private static readonly Dictionary<string, Window> _windows = new Dictionary<string, Window>();
        private static readonly Stopwatch _clock = Stopwatch.StartNew();

        internal static void Info(string category, string text, int burst = 1) => Write(category, text, burst, Plugin.Log.LogInfo);
        internal static void Warn(string category, string text, int burst = 1) => Write(category, text, burst, Plugin.Log.LogWarning);
        internal static void Error(string category, string text) => Write(category, text, 1, Plugin.Log.LogError);

        private static void Write(string category, string text, int burst, Action<object> log)
        {
            int suppressed;
            lock (_windows)
            {
                if (!_windows.TryGetValue(category, out var w)) _windows[category] = w = new Window();
                long now = _clock.ElapsedMilliseconds;
                if (now - w.StartMs >= IntervalMs) { w.StartMs = now; w.Shown = 0; }
                if (w.Shown >= burst) { w.Suppressed++; return; }
                w.Shown++;
                suppressed = w.Suppressed;
                w.Suppressed = 0;
            }
            log(suppressed > 0 ? $"{text} ({suppressed} similar not shown)" : text);
        }

        // Text from another machine, made safe for one log line.
        internal static string Printable(string s, int max = 32)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (sb.Length == max) { sb.Append("..."); break; }
                sb.Append(c >= ' ' && c <= '~' ? c : '?');
            }
            return sb.ToString();
        }
    }
}
