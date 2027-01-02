#if DEBUG
using System;
using System.Text;
using HarmonyLib;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // A connection of the test's own, beside the one NetManager runs: a stranger, or one more player
    // than the lane has game instances. It only ever dials this machine.
    internal sealed class RawPeer
    {
        internal const string Loopback = "127.0.0.1";

        // The port NetManager.StartClient would dial in this lane.
        internal static int DialPort =>
            Plugin.AutoTestConnectPort.Value > 0 ? Plugin.AutoTestConnectPort.Value : NetManager.Port;

        private readonly ITransport _transport;
        private readonly string? _password; // null: never asks to join
        private readonly ulong _token;
        private static long _nextToken = 1L << 40;
        private volatile int _conn = -1;

        // Written on the transport's thread.
        internal volatile bool Connected, Closed;
        internal volatile int Slot = -1;
        internal volatile int RejectReason = -1;
        internal volatile int Received;
        internal volatile string? Failure;

        private RawPeer(bool udp, string? joinPassword, ulong token)
        {
            _password = joinPassword;
            _token = token != 0 ? token : (ulong)System.Threading.Interlocked.Increment(ref _nextToken); // a player of its own
            var u = udp ? new UdpTransport { Password = joinPassword ?? "" } : null;
            _transport = u != null ? u : (ITransport)new TcpTransport();
            _transport.OnPeerConnected = OnConnected;
            _transport.OnPeerDisconnected = (conn, unexpected) => Closed = true;
            _transport.OnConnectFailed = why => Failure = why;
            _transport.OnMessage = OnMessage;
        }

        internal static RawPeer Dial(bool udp, string? joinPassword, ulong token = 0)
        {
            var peer = new RawPeer(udp, joinPassword, token);
            peer._transport.StartClient(JoinTarget.Direct(Loopback, DialPort));
            return peer;
        }

        private void OnConnected(int conn)
        {
            _conn = conn;
            Connected = true;
            if (_password == null) return;
            Send(MsgType.Hello, new HelloMsg
            {
                ModVersion = PluginInfo.Version,
                Password = _password,
                TargetKind = JoinKind.Direct,
                SessionToken = _token,
            }.Serialize(NetManager.ProtocolVersion));
        }

        private void OnMessage(int conn, MsgType type, byte[] data)
        {
            Received++;
            if (type == MsgType.Welcome && data.Length >= 2) Slot = BitConverter.ToUInt16(data, 0);
            else if (type == MsgType.Reject && data.Length >= 1) RejectReason = data[0];
        }

        internal void Send(MsgType type, byte[] data)
        {
            if (Connected && !Closed) _transport.Send(_conn, type, data, MsgDelivery.DeliveryFor(type));
        }

        // A joined peer has to keep talking, or the host takes it for dead.
        internal void KeepAlive() => Send(MsgType.Ping, new byte[8]);

        internal void Stop() => _transport.Stop();
    }

    // The last notice the player was shown.
    internal static class NoticeTap
    {
        internal static string? Last;

        internal static void Apply() =>
            F4Patches.Harmony.Patch(AccessTools.Method(typeof(GameUI), nameof(GameUI.BroadcastNoticeMessage)),
                postfix: new HarmonyMethod(typeof(NoticeTap), nameof(Postfix)));

        // The parameter name must be the game's.
        private static void Postfix(string givenMsg)
        {
            Last = givenMsg;
            Plugin.Log.LogInfo($"[AUTOTEST] notice: \"{givenMsg}\"");
        }
    }

    // lobby-edge: everything that keeps a player out, on the title screen, first over UDP and then
    // over TCP. The guest instance plays the friend who is turned away (and reads the notice a player
    // would read), the host instance hosts. Raw connections from the guest instance fill the other
    // three places, so that the guest's own wizard is the fifth player.
    //   wrong password, no password, the other transport, full lobby (a raw 5th and the real one),
    //   then a place is free again and the guest gets in.
    // The guest then reports with its pause flag and leaves; the host opens the next round.
    [Scenario("lobby-edge")]
    internal sealed class LobbyEdgeProof : IAutoTestScenario
    {
        private enum Phase
        {
            Boot, HostWait, HostClosing,
            WrongPassword, NoPassword, OtherTransport, Fill, RawFifth, RealFifth, Release, Join, Leaving, NextRound,
            Done
        }

        private const string Password = "pw-lobby-1";
        private const byte PasswordSetting = 2;
        private const byte UdpSetting = 3;
        private const int Fillers = 3;          // MaxPlayers 4: host + 3
        private const float TitleTimeoutSec = 120f;
        private const float DialTimeoutSec = 20f;
        private const float HostUpTimeoutSec = 90f;
        private const float RoundTimeoutSec = 200f;
        private const float ReleaseSec = 7f;    // past the host's 5 s liveness check
        private const float RestartSec = 6f;    // the host restarts in the other transport

        private readonly IScenarioHost _host;
        private Phase _phase = Phase.Boot;
        private float _start;
        private int _round;                     // 0 UDP, 1 TCP
        private readonly RawPeer?[] _fillers = new RawPeer?[Fillers];
        private RawPeer? _fifth;
        private bool _dialed;
        private float _nextPing;
        private int _maxPeers;
        // "<round> <most guests at once>" as the host's game loop saw it. A guest is let in on the
        // network thread, so during one long host frame three could come and go unseen.
        private readonly StageFile _hostSaw = new StageFile("lobby-edge-host-saw");
        private int _faultsBefore, _readBefore;

        public string[] RequiredTags => new string[0];
        public string[] ResidueTags => new string[0];

        public LobbyEdgeProof(IScenarioHost host)
        {
            _host = host;
            if (host.IsHostRole) _hostSaw.Clear();
        }

        private bool Udp => _round == 0;
        private string Name(string check) => check + (Udp ? "-udp" : "-tcp");

        public void Tick(float now)
        {
            if (now >= _nextPing)
            {
                _nextPing = now + 1f;
                foreach (var peer in _fillers) peer?.KeepAlive();
            }
            switch (_phase)
            {
                case Phase.Boot: TickBoot(now); break;
                case Phase.HostWait: TickHostWait(now); break;
                case Phase.HostClosing: if (now - _start > 4f) Finish(); break;
                case Phase.WrongPassword:
                    // The host may not be listening yet: no answer is tried again.
                    TickRefused(now, "wrong-password", Udp, Password + "x",
                        Handshake.RejectText(Handshake.RejectPassword, true), Phase.NoPassword, retryNoAnswer: true);
                    break;
                case Phase.NoPassword:
                    TickRefused(now, "no-password", Udp, "",
                        Handshake.RejectText(Handshake.RejectPassword, false), Phase.OtherTransport);
                    break;
                case Phase.OtherTransport:
                    TickRefused(now, "other-transport", !Udp, Password, ConnectText.NoAnswer, Phase.Fill);
                    break;
                case Phase.Fill: TickFill(now); break;
                case Phase.RawFifth: TickRawFifth(now); break;
                case Phase.RealFifth:
                    TickRefused(now, "fifth-player-told-full", Udp, Password,
                        Handshake.RejectText(Handshake.RejectFull, true), Phase.Release);
                    break;
                case Phase.Release: TickRelease(now); break;
                case Phase.Join: TickRealJoin(now); break;
                case Phase.Leaving: TickLeaving(now); break;
                case Phase.NextRound:
                    if (now - _start >= RestartSec) { _round = 1; Enter(Phase.WrongPassword, now); }
                    break;
            }
        }

        private void Enter(Phase phase, float now)
        {
            _phase = phase;
            _start = now;
            _dialed = false;
            DebugMarkers.StatusText = "phase=" + phase;
        }

        private void Check(string name, bool ok, string detail)
        {
            if (ok) _host.Pass(name, detail);
            else _host.Fail(name, detail);
        }

        private void Abort(string name, string detail)
        {
            _host.Fail(name, detail);
            Finish();
        }

        private void Finish()
        {
            _phase = Phase.Done;
            StopRaw();
            F4Patches.UnpatchAll();
            _host.Finish();
        }

        private void StopRaw()
        {
            for (int i = 0; i < _fillers.Length; i++) { _fillers[i]?.Stop(); _fillers[i] = null; }
            _fifth?.Stop();
            _fifth = null;
        }

        private void TickBoot(float now)
        {
            if (_start == 0f) _start = now;
            if (GameController.gameUI == null || SceneThings.One<TitleScreen>() == null)
            {
                if (now - _start > TitleTimeoutSec) Abort("title-screen", "not reached");
                return;
            }
            if (_host.IsHostRole) OpenLobby(now);
            else
            {
                NoticeTap.Apply();
                Enter(Phase.WrongPassword, now);
            }
        }

        // Password and transport are read when a session starts; both are put back in the same frame.
        private static void WithConnectionSettings(bool udp, string password, Action start)
        {
            string oldPassword = Settings.GetString(PasswordSetting);
            bool oldUdp = Settings.GetBool(UdpSetting);
            try
            {
                Settings.Set(PasswordSetting, password);
                Settings.Set(UdpSetting, udp);
                start();
            }
            finally
            {
                Settings.Set(PasswordSetting, oldPassword);
                Settings.Set(UdpSetting, oldUdp);
            }
        }

        private void OpenLobby(float now)
        {
            WithConnectionSettings(Udp, Password, NetManager.StartHost);
            _faultsBefore = NetManager.HandlerFaults;
            _readBefore = NetManager.MessagesRead;
            _maxPeers = 0;
            Check(Name("hosting"), NetManager.State == ConnectionState.Hosting && NetManager.UsingUdp == Udp,
                $"state={NetManager.State} udp={NetManager.UsingUdp}");
            Enter(Phase.HostWait, now);
        }

        private void TickHostWait(float now)
        {
            _maxPeers = Math.Max(_maxPeers, NetManager.PeerSlotCount);
            _hostSaw.Write(_round + " " + _maxPeers);
            if (!PauseSync.IsMenuOpen(1))
            {
                if (now - _start > RoundTimeoutSec) Abort(Name("guest-done"), $"peers={NetManager.PeerSlotCount}");
                return;
            }
            Check(Name("never-more-than-four"), _maxPeers == Fillers, $"most guests at once: {_maxPeers}");
            Check(Name("places-freed"), NetManager.PeerSlotCount == 1, $"guests now: {NetManager.PeerSlotCount}");
            _host.None(Name("host-no-fault"), NetManager.HandlerFaults - _faultsBefore, NetManager.MessagesRead - _readBefore, "messages ended in a fault");
            if (Udp)
            {
                NetManager.Disconnect();
                _round = 1;
                OpenLobby(now);
            }
            else Enter(Phase.HostClosing, now);
        }

        // A join that must not work: the player reads why and is free to try again.
        private void TickRefused(float now, string check, bool udp, string password, string expected, Phase next,
            bool retryNoAnswer = false)
        {
            if (!_dialed)
            {
                if (NetManager.State != ConnectionState.Idle) return;
                NoticeTap.Last = null;
                WithConnectionSettings(udp, password, () => NetManager.StartClient(RawPeer.Loopback));
                _dialed = true;
                return;
            }
            if (NetManager.IsConnected) { Abort(Name(check), $"got in as slot {NetManager.OwnSlot}"); return; }
            string? notice = NoticeTap.Last;
            if (notice == null || NetManager.State != ConnectionState.Idle)
            {
                if (now - _start > (retryNoAnswer ? HostUpTimeoutSec : DialTimeoutSec))
                    Abort(Name(check), $"state={NetManager.State} notice={notice ?? "none"}");
                return;
            }
            if (retryNoAnswer && notice == ConnectText.NoAnswer && now - _start < HostUpTimeoutSec)
            {
                _dialed = false;
                return;
            }
            Check(Name(check), notice == expected, $"\"{notice}\"");
            Enter(next, now);
        }

        private void TickFill(float now)
        {
            if (!_dialed)
            {
                _dialed = true;
                for (int i = 0; i < Fillers; i++) _fillers[i] = RawPeer.Dial(Udp, Password, (ulong)(i + 1));
                return;
            }
            var slots = new StringBuilder();
            bool all = true;
            foreach (var peer in _fillers)
            {
                slots.Append(peer!.Slot).Append(' ');
                all &= peer.Slot > 0;
            }
            if (all)
            {
                _host.Pass(Name("lobby-filled"), "slots " + slots);
                Enter(Phase.RawFifth, now);
            }
            else if (now - _start > DialTimeoutSec) Abort(Name("lobby-filled"), "slots " + slots);
        }

        private void TickRawFifth(float now)
        {
            if (!_dialed)
            {
                _dialed = true;
                _fifth = RawPeer.Dial(Udp, Password, 99);
                return;
            }
            // UDP refuses the connection itself, TCP answers the join request.
            string full = Handshake.RejectText(Handshake.RejectFull, true);
            bool refused = Udp ? _fifth!.Failure != null : _fifth!.RejectReason >= 0;
            if (!refused && _fifth.Slot < 0 && now - _start <= DialTimeoutSec) return;
            bool ok = _fifth.Slot < 0 && (Udp ? _fifth.Failure == full : _fifth.RejectReason == Handshake.RejectFull);
            Check(Name("fifth-connection-refused-full"), ok,
                $"slot={_fifth.Slot} reason={_fifth.RejectReason} failure={_fifth.Failure ?? "none"}");
            _fifth.Stop();
            _fifth = null;
            Enter(Phase.RealFifth, now);
        }

        private void TickRelease(float now)
        {
            if (!_dialed)
            {
                string[] saw = _hostSaw.Read().Split(' ');
                if (saw.Length != 2 || saw[0] != _round.ToString() || int.Parse(saw[1]) < Fillers)
                {
                    if (now - _start > DialTimeoutSec) Abort(Name("host-saw-full-lobby"), $"host saw \"{string.Join(" ", saw)}\"");
                    return;
                }
                _dialed = true;
                _start = now;
                StopRaw();
                return;
            }
            if (now - _start >= ReleaseSec) Enter(Phase.Join, now);
        }

        private void TickRealJoin(float now)
        {
            if (!_dialed)
            {
                if (NetManager.State != ConnectionState.Idle) return;
                _dialed = true;
                NoticeTap.Last = null;
                WithConnectionSettings(Udp, Password, () => NetManager.StartClient(RawPeer.Loopback));
                return;
            }
            if (NetManager.IsConnected)
            {
                Check(Name("joins-once-free"), NetManager.OwnSlot == 1, $"slot {NetManager.OwnSlot}");
                NetManager.SendMsg(MsgType.PauseState, new byte[] { 0, 1 }); // the host reads this as "done"
                Enter(Phase.Leaving, now);
            }
            else if (now - _start > DialTimeoutSec)
                Abort(Name("joins-once-free"), $"state={NetManager.State} notice={NoticeTap.Last ?? "none"}");
        }

        private void TickLeaving(float now)
        {
            if (now - _start < 1f) return;
            NetManager.Disconnect();
            if (Udp) Enter(Phase.NextRound, now);
            else Finish();
        }
    }
}
#endif
