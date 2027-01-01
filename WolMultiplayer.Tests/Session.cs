// Drives a whole session of the mod in this process: the real NetManager and its pump, over real
// TCP on this computer, against a second transport that plays the other side.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using BepInEx.Configuration;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class Session
    {
        private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        internal const int WaitMs = 10000;

        internal static float GameSpeed = 1; // slow motion

        internal static Action? Between; // comes in just before the stage that loads the host's scene
        private static List<object>? _stages; // the mod's; PumpTests fills the pump with its own

        internal static void SetState(ConnectionState state) => Set("State", state);

        internal static T Get<T>(string field) => (T)typeof(NetManager).GetField(field, Hidden)!.GetValue(null)!;
        internal static void Set(string member, object? value)
        {
            var property = typeof(NetManager).GetProperty(member, Hidden);
            if (property != null) property.SetValue(null, value);
            else typeof(NetManager).GetField(member, Hidden)!.SetValue(null, value);
        }

        internal static object? Call(string method, params object?[] args)
        {
            try { return typeof(NetManager).GetMethod(method, Hidden)!.Invoke(null, args); }
            catch (TargetInvocationException e) { throw e.InnerException!; }
        }

        private static ConfigEntry<TValue> Entry<TValue>(string key, TValue value) =>
            new ConfigFile().Bind("Test", key, value, "");

        private static Thread? _clearedBy; // every test has a thread of its own

        // Without Clear a test would start in what the test before it left, and not at all by itself.
        internal static void MustBeClear()
        {
            if (_clearedBy != Thread.CurrentThread) throw new Exception("this test has to begin with Session.Clear()");
        }

        // Back to a title screen without a session. Every test starts with it.
        internal static void Clear()
        {
            _clearedBy = Thread.CurrentThread;
            Plugin.MaxPlayers ??= new ConfigFile().Bind("Network", "MaxPlayers", 4, "");
            Plugin.MaxPlayers.Value = 4;
            Plugin.UseUdp = Entry("Udp", false);
            Plugin.AutoTestListenPort = Entry("Listen", 0);
            Plugin.AutoTestConnectPort = Entry("Connect", 0);
            Settings.Set(2, "");

            NetManager.Disconnect();
            HoldClock();
            NetManager.AllowDialing();
            NetManager.ClearDropFlag();
            NetManager.ConsumePendingNotice();
            NetManager.PvpDeciders = 0;
            WorldReplay.JoinHolds.Clear();
            ReconnectFlow.OnSessionStarting();
            GoTo("TitleScreen");
            GameController.queuedLevelName = "";
            GameController.LoadFails = null;
            GameController.Loaded.Clear();
            GameController.activePlayers = new Player[0];
            GameUI.Notices.Clear();
            LobbyScreen.Message = null;
            LoadingScreen.loading = false;
            PvpMatchEnd.Controller = null;
            UnityEngine.Object.InScene.Clear();
            PlayerStateSync.Ignored.Clear();
            Frame();
            Plugin.Log.Drain();
        }

        internal static void GoTo(string scene) => SceneManager.Active = scene;

        // One frame of the game: all stages of the mod.
        internal static void Frame()
        {
            var stages = (IList)typeof(Pump).GetField("_stages", Hidden)!.GetValue(null)!;
            var others = new List<object>();
            foreach (var stage in stages) others.Add(stage);
            stages.Clear();
            if (_stages == null)
            {
                PumpStages.Register(() => { });
                Pump.Add(989, "test", () => Between?.Invoke());
                ModFeatures.DiscoverAndInit(new ConfigFile());
                _stages = new List<object>();
                foreach (var stage in stages) _stages.Add(stage);
            }
            else foreach (var stage in _stages) stages.Add(stage);

            UnityEngine.Time.unscaledTime += 0.02f;
            UnityEngine.Time.deltaTime = 0.02f * GameSpeed;
            try { Pump.Run(); }
            finally
            {
                stages.Clear();
                foreach (var stage in others) stages.Add(stage);
            }
        }

        internal static void Until(Func<bool> done, string what)
        {
            var clock = new Patience();
            while (!done())
            {
                if (clock.Ms > WaitMs) throw new Exception($"timed out waiting for {what} ({NetManager.State}): {string.Join(" | ", Plugin.Log.Drain())}");
                Frame();
                Thread.Sleep(5);
            }
        }

        private static System.Diagnostics.Stopwatch Clock => Get<System.Diagnostics.Stopwatch>("clock");

        // No time goes by for the session, however slow this computer is, but what Pass and GoOn say. Every test begins so (Clear).
        internal static void HoldClock() => Clock.Stop();

        // The held clock itself goes on: for what carries the time of its arrival, which Pass does not make older.
        internal static void GoOn(int ms)
        {
            var elapsed = typeof(System.Diagnostics.Stopwatch).GetField("_elapsed", BindingFlags.Instance | BindingFlags.NonPublic)
                          ?? throw new Exception("Stopwatch has no _elapsed any more");
            elapsed.SetValue(Clock, (long)elapsed.GetValue(Clock)! + ms * System.Diagnostics.Stopwatch.Frequency / 1000);
        }

        internal static int NowMs => (int)Clock.ElapsedMilliseconds;

        // With a held clock: whether something of this player has come since the last Pass.
        internal static bool IsHeardNow(int slot)
        {
            int now = (int)Clock.ElapsedMilliseconds;
            if (!NetManager.IsHost) return Get<int>("_lastReceiveMs") == now;
            int connId = NetManager.ConnIdOfSlot(slot);
            lock (Get<object>("_peerLock"))
                return Get<Dictionary<int, int>>("_lastRecvByConn").TryGetValue(connId, out int heard) && heard == now;
        }

        // As if this much time had gone by in frames of ordinary length without a message.
        // stoodStill: in one single frame.
        internal static void Pass(int ms, bool stoodStill = false)
        {
            Set("_lastReceiveMs", Get<int>("_lastReceiveMs") - ms);
            Set("_connectedAtMs", Get<int>("_connectedAtMs") - ms);
            lock (Get<object>("_peerLock"))
            {
                var heard = Get<Dictionary<int, int>>("_lastRecvByConn");
                foreach (int connId in new List<int>(heard.Keys)) heard[connId] -= ms;
                var refused = Get<Dictionary<int, int>>("_rejected");
                foreach (int connId in new List<int>(refused.Keys)) refused[connId] -= ms;
            }
            foreach (var one in Get<Standstill[]>("_standstills")) one.Age(ms);
            if (stoodStill) Set("_lastCheckMs", Get<int>("_lastCheckMs") - ms);
            else NetManager.CheckLiveness();
        }

        internal static int Host(int players = 4)
        {
            MustBeClear();
            Plugin.MaxPlayers.Value = players;
            for (int attempt = 1; ; attempt++)
            {
                int port = TcpTransportTests.FreePort();
                Plugin.AutoTestListenPort!.Value = port;
                NetManager.StartHost();
                if (Get<string?>("_pendingNotice") == null)
                {
                    Frame();
                    return port;
                }
                if (attempt == 5) throw new Exception("cannot host: " + string.Join(" | ", Plugin.Log.Drain()));
                NetManager.Disconnect(); // another program took the port in between
                NetManager.ConsumePendingNotice();
            }
        }

        internal static byte[] Hello(ulong token) =>
            new HelloMsg { ModVersion = "9.9.9", SessionToken = token }.Serialize(NetManager.ProtocolVersion);
    }

    // The other side of the session under test. What it is sent is kept by type.
    internal sealed class Peer : IDisposable
    {
        private readonly TcpTransport _net = new TcpTransport();
        private readonly List<(MsgType Type, byte[] Data)> _got = new List<(MsgType, byte[])>();
        private volatile bool _up;
        private volatile int _conn;
        internal volatile bool Closed;

        private Peer()
        {
            _net.OnPeerConnected = c => { _conn = c; _up = true; };
            _net.OnPeerDisconnected = (c, u) => { Closed = true; _up = false; };
            _net.OnMessage = (c, t, d) => { lock (_got) _got.Add((t, d)); };
            _net.OnConnectFailed = why => Closed = true;
        }

        // A host for a guest under test. It says nothing by itself.
        internal static Peer Hosting(out int port)
        {
            var peer = new Peer();
            port = TcpTransportTests.Listen(peer._net);
            return peer;
        }

        // A guest for a host under test, connected but not joined.
        internal static Peer Dialing(int port)
        {
            var peer = new Peer();
            peer._net.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Until(() => peer._up, "the connection");
            return peer;
        }

        internal static Peer Joining(int port, ulong token)
        {
            var peer = Dialing(port);
            peer.Send(MsgType.Hello, Session.Hello(token));
            Session.Until(() => peer.Count(MsgType.Welcome) == 1, "the welcome");
            return peer;
        }

        // The session under test becomes a guest of this one.
        internal static Peer Joined(int slot = 1)
        {
            Session.MustBeClear();
            var host = Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join");
            host.Send(MsgType.Welcome, new[] { (byte)slot, (byte)0 });
            Session.Until(() => NetManager.IsConnected, "being admitted");
            return host;
        }

        internal int Slot => this[MsgType.Welcome][0];
        internal bool Up => _up;
        internal void Send(MsgType type, params byte[] data) => _net.Send(_conn, type, data, DeliveryMode.ReliableOrdered);
        internal void SendText(MsgType type, string text) => Send(type, Encoding.UTF8.GetBytes(text));
        internal int Count(MsgType type) { lock (_got) return _got.FindAll(m => m.Type == type).Count; }
        internal byte[] this[MsgType type] { get { lock (_got) return _got.Find(m => m.Type == type).Data; } }
        internal void Drop() => _net.Disconnect(_conn);
        public void Dispose() => _net.Stop();
    }
}
