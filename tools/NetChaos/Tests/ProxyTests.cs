using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using LiteNetLib;

namespace NetChaos.Tests
{
    // The real proxy with real UDP on 127.0.0.1. Uses the hundred ports that TestPorts found free.
    internal static class ProxyTests
    {
        private static readonly int HostPort = TestPorts.First, ListenPort = HostPort + 1, ControlPort = HostPort + 2, GuestPort = HostPort + 10, UpstreamPort = HostPort + 50;

        private static readonly IPEndPoint Proxy = new IPEndPoint(IPAddress.Loopback, ListenPort);

        private static ChaosProxy Start(string profile, StringWriter? log = null, HeldClock? clock = null) =>
            new ChaosProxy(ListenPort, HostPort, ControlPort, Profile.Parse(profile), log ?? new StringWriter(), UpstreamPort,
                clock == null ? null : clock.Now);

        private static Socket Open(int port)
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 10000 };
            s.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return s;
        }

        // What the proxy writes while a test reads it.
        private sealed class Log : StringWriter
        {
            private int _seen;
            public override void Write(char c) { lock (this) base.Write(c); }
            public override void Write(char[] text, int index, int count) { lock (this) base.Write(text, index, count); }
            public override void Write(string? text) { lock (this) base.Write(text); }
            public override void WriteLine(string? text) { lock (this) base.WriteLine(text); }
            public override string ToString() { lock (this) return base.ToString(); }

            /// <summary>Waits until this has been written since the last call. meanwhile: what has to go on until then.</summary>
            internal void Expect(string what, Action? meanwhile = null)
            {
                int at = -1;
                T.Check(T.WaitFor(() => { meanwhile?.Invoke(); return (at = ToString().IndexOf(what, _seen, StringComparison.Ordinal)) >= 0; }, 10000), $"the proxy says: {what}\n{this}");
                if (at >= 0) _seen = at + what.Length;
            }
        }

        // For the proxy no time goes by but what a test says.
        private sealed class HeldClock
        {
            private double _ms;
            internal double Now() => Volatile.Read(ref _ms);
            internal void GoOn(double ms) => Volatile.Write(ref _ms, _ms + ms);
        }

        // Waits as T.WaitFor does: time in which this process did not get its turn does not count.
        private static string? Receive(Socket socket, out EndPoint from, int withinMs = 10000)
        {
            from = new IPEndPoint(IPAddress.Any, 0);
            return T.WaitFor(() => socket.Available > 0, withinMs) ? ReceiveAtOnce(socket, out from) : null;
        }

        // Awake as soon as it is there, for the test that measures the time.
        private static string? ReceiveAtOnce(Socket socket, out EndPoint from)
        {
            var buffer = new byte[65536];
            from = new IPEndPoint(IPAddress.Any, 0);
            try { return Encoding.UTF8.GetString(buffer, 0, socket.ReceiveFrom(buffer, ref from)); }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.TimedOut) { return null; }
        }

        private static void Send(Socket from, string text, EndPoint to) => from.SendTo(Encoding.UTF8.GetBytes(text), to);

        private static void Control(string text)
        {
            using var s = Open(GuestPort + 9);
            Send(s, text, new IPEndPoint(IPAddress.Loopback, ControlPort));
        }

        [Test]
        private static void TwoGuests_AreKeptApart()
        {
            using var host = Open(HostPort);
            using var a = Open(GuestPort);
            using var b = Open(GuestPort + 1);
            using var proxy = Start("{}");
            Send(a, "from a", Proxy);
            T.Equal("from a", Receive(host, out var asA), "guest a reaches the host");
            Send(b, "from b", Proxy);
            T.Equal("from b", Receive(host, out var asB), "guest b reaches the host");
            T.Check(!asA.Equals(asB), "the host sees two different guests");
            Send(host, "to a", asA);
            Send(host, "to b", asB);
            T.Equal("to a", Receive(a, out var from), "answer to a");
            T.Equal((EndPoint)Proxy, from, "the answer comes from the proxy");
            T.Equal("to b", Receive(b, out _), "answer to b");

            string big = new string('x', 60000);
            Send(a, big, Proxy);
            T.Equal(big, Receive(host, out _), "a big packet arrives whole");
        }

        [Test]
        private static void OnlyLoopbackPortsAreOpen()
        {
            using var host = Open(HostPort);
            using var a = Open(GuestPort);
            using var proxy = Start("{}");
            Send(a, "hello", Proxy);
            Receive(host, out _);
            var open = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners()
                .Where(e => e.Port == ListenPort || e.Port == ControlPort || e.Port == UpstreamPort).ToArray();
            T.Equal(3, open.Length, "listen, control and one port towards the host");
            foreach (var e in open) T.Equal(IPAddress.Loopback, e.Address, $"address of port {e.Port}");
        }

        [Test]
        private static void APacketWaitsForItsTimeExactly()
        {
            using var host = Open(HostPort);
            using var guest = Open(GuestPort);
            var clock = new HeldClock();
            var log = new Log();
            using var proxy = Start("{\"base\":{\"delayMs\":50}}", log, clock);
            Send(guest, "a", Proxy);
            log.Expect("opened by");
            Send(guest, "b", Proxy);
            const int LooksMs = 500; // the proxy looks at its clock five times a second
            T.Equal<string?>(null, Receive(host, out _, LooksMs), "at once");
            clock.GoOn(49.9);
            T.Equal<string?>(null, Receive(host, out _, LooksMs), "after 49.9 ms");
            clock.GoOn(0.1);
            T.Equal("a", Receive(host, out _), "after 50 ms");
            T.Equal("b", Receive(host, out _), "and the next");
        }

        // How well the proxy keeps to the time in reality. Before every other program: this measures the proxy, not what else is going on.
        [Test]
        private static void Delay_IsAccurate()
        {
            using var process = Process.GetCurrentProcess();
            var ordinary = process.PriorityClass;
            process.PriorityClass = ProcessPriorityClass.High;
            try { MeasureDelay(); }
            finally { process.PriorityClass = ordinary; }
        }

        private static void MeasureDelay()
        {
            using var host = Open(HostPort);
            using var guest = Open(GuestPort);
            using var proxy = Start("{\"base\":{\"delayMs\":50}}");
            var echo = new Thread(() =>
            {
                for (int i = 0; i < 41; i++) if (ReceiveAtOnce(host, out var from) is string text) Send(host, text, from);
            });
            echo.Start();
            var trips = new List<double>();
            for (int i = 0; i < 41; i++)
            {
                var clock = Stopwatch.StartNew();
                Send(guest, "ping " + i, Proxy);
                T.Equal("ping " + i, ReceiveAtOnce(guest, out _), "echo");
                if (i > 0) trips.Add(clock.Elapsed.TotalMilliseconds); // the first one includes warm-up
            }
            echo.Join();
            trips.Sort();
            Console.WriteLine($"     round trip at 2 x 50 ms: median {trips[20]:0.0}, best {trips[0]:0.0}, worst {trips[39]:0.0}");
            T.Check(trips[0] >= 100, $"never faster than 100 ms, got {trips[0]}");
            T.Between(100, 106, trips[20], "median round trip");
        }

        [Test]
        private static void Order_IsKept()
        {
            using var host = Open(HostPort);
            using var guest = Open(GuestPort);
            using var proxy = Start("{\"base\":{\"delayMs\":20,\"jitterMs\":15}}");
            for (int i = 0; i < 300; i++) { Send(guest, i.ToString(), Proxy); if (i % 10 == 0) Thread.Sleep(1); }
            for (int i = 0; i < 300; i++) T.Equal(i.ToString(), Receive(host, out _), "packet");
        }

        [Test]
        private static void HostThatIsNotThereYet_DoesNotBreakTheProxy()
        {
            using var guest = Open(GuestPort);
            using var proxy = Start("{}");
            for (int i = 0; i < 5; i++) { Send(guest, "too early", Proxy); Thread.Sleep(20); }
            // On a busy computer the last of them was still in the proxy as the host came, and reached it.
            T.Check(T.WaitFor(() => proxy.Sent == 5, 10000), "all five have left for a host that is not there");
            using var host = Open(HostPort);
            Send(guest, "now", Proxy);
            T.Equal("now", Receive(host, out var from), "works once the host is there");
            Send(host, "welcome", from);
            T.Equal("welcome", Receive(guest, out _), "and back");
        }

        [Test]
        private static void Control_MomentAndSet()
        {
            using var host = Open(HostPort);
            using var guest = Open(GuestPort);
            var log = new Log();
            var clock = new HeldClock();
            using (var proxy = Start("{\"rules\":[{\"on\":\"death\",\"action\":{\"dropoutMs\":500}}]}", log, clock))
            {
                Send(guest, "1", Proxy);
                T.Equal("1", Receive(host, out _), "before the fault");
                Control("moment death");
                log.Expect("rule 1, dropout");
                clock.GoOn(499);
                Send(guest, "2", Proxy);
                log.Expect("drop dropout");
                clock.GoOn(1);
                Send(guest, "3", Proxy);
                T.Equal("3", Receive(host, out _), "after the dropout");

                Control("set {\"base\":{\"lossPct\":100}}");
                log.Expect("profile ");
                Send(guest, "4", Proxy);
                log.Expect("drop loss");

                foreach (string bad in new[] { "set {\"base\":{\"loss\":1}}", "set", "", "moment", "hello world" }) Control(bad);
                Control("moment never-heard-of");
                log.Expect("moment never-heard-of");
                Control("set {}");
                log.Expect("profile ");
                Send(guest, "5", Proxy);
                T.Equal("5", Receive(host, out _), "still alive after nonsense");
            }
            string text = log.ToString();
            T.Check(text.Contains("set refused: Bad profile") && text.Contains("control message not understood")
                && text.Contains("moment never-heard-of: no rule waiting for it") && text.Contains("#1 1b drop dropout"), "the log tells it all:\n" + text);
        }

        [Test]
        private static void PortInUse_IsReported()
        {
            using (var other = Open(ControlPort))
                T.Throws<SocketException>(() => Start("{}").Dispose(), "control port taken");
            Start("{}").Dispose(); // the failed start left nothing open
        }

        // The mod's real protocol library on both ends of the proxy, with the mod's own timeout. It has no thread and no clock of its own here: time goes by for it only as Step says. With its own
        // clock 8 s without a packet ended the connection, and a wait of a second for the last confirmation could be too short: on a full computer that stopped three finished packages (2026-12-31).
        private sealed class Session : IDisposable
        {
            internal readonly List<int> AtHost = new List<int>();
            internal int Disconnects;
            internal readonly NetPeer ToHost;
            internal NetPeer? ToGuest;
            private readonly NetManager _host, _guest;
            private int _markAtHost, _markAtGuest, _mark;

            /// <param name="goOn">moves the clock of a line that is slow, while the two connect</param>
            internal Session(Action? goOn = null)
            {
                var hostEvents = new EventBasedNetListener();
                var guestEvents = new EventBasedNetListener();
                hostEvents.ConnectionRequestEvent += r => r.AcceptIfKey("test");
                hostEvents.PeerConnectedEvent += peer => ToGuest = peer;
                hostEvents.NetworkReceiveEvent += (peer, reader, method) =>
                {
                    int number = reader.GetInt();
                    if (method == DeliveryMethod.Unreliable) _markAtHost = number; else AtHost.Add(number);
                    reader.Recycle();
                };
                guestEvents.NetworkReceiveEvent += (peer, reader, method) =>
                {
                    if (method == DeliveryMethod.Unreliable) _markAtGuest = reader.GetInt();
                    reader.Recycle();
                };
                hostEvents.PeerDisconnectedEvent += (peer, info) => Disconnects++;
                guestEvents.PeerDisconnectedEvent += (peer, info) => Disconnects++;
                _host = new NetManager(hostEvents) { DisconnectTimeout = 8000 };
                _guest = new NetManager(guestEvents) { DisconnectTimeout = 8000 };
                T.Check(_host.StartInManualMode(IPAddress.Loopback, IPAddress.IPv6Loopback, HostPort), "host starts");
                T.Check(_guest.StartInManualMode(IPAddress.Loopback, IPAddress.IPv6Loopback, GuestPort), "guest starts");
                ToHost = _guest.Connect("127.0.0.1", ListenPort, "test");
                T.Check(T.WaitFor(() =>
                {
                    goOn?.Invoke();
                    Step(1); // asks again after half a second of this time, if the line lost it
                    return ToGuest != null && ToHost.ConnectionState == ConnectionState.Connected;
                }, 10000), "connects");
            }

            /// <summary>Both ends take what has come and send what they have to, and for both so much time goes by. After it neither owes the other a confirmation.</summary>
            internal void Step(int ms)
            {
                foreach (var end in new[] { _host, _guest })
                {
                    end.ManualReceive();
                    end.PollEvents();
                    end.ManualUpdate(ms);
                }
            }

            /// <summary>No time goes by for the two ends while this waits.</summary>
            internal bool WaitFor(Func<bool> done, int timeoutMs) => T.WaitFor(() => { Step(0); return done(); }, timeoutMs);

            internal static void Send(NetPeer to, int number) => to.Send(BitConverter.GetBytes(number), DeliveryMethod.ReliableOrdered);

            /// <summary>A packet that nobody confirms, of a size that no other has.</summary>
            internal static void SendMark(NetPeer to, int number)
            {
                var data = new byte[MarkBytes];
                BitConverter.GetBytes(number).CopyTo(data, 0);
                to.Send(data, DeliveryMethod.Unreliable);
            }

            internal const int MarkBytes = 333;

            /// <summary>There and back: what either end had sent before has arrived.</summary>
            internal void RoundTrip()
            {
                _mark++;
                SendMark(ToHost, _mark);
                T.Check(WaitFor(() => _markAtHost == _mark, 20000), "a mark reaches the host");
                SendMark(ToGuest!, _mark);
                T.Check(WaitFor(() => _markAtGuest == _mark, 20000), "a mark reaches the guest");
            }

            public void Dispose() { _guest.Stop(); _host.Stop(); }
        }

        [Test]
        private static void LiteNetLib_SurvivesFaults()
        {
            const int count = 400, StepMs = 5;
            var log = new Log();
            var clock = new HeldClock();
            using (var proxy = Start("{\"seed\":9,\"base\":{\"delayMs\":40,\"jitterMs\":10,\"lossPct\":10,\"dupPct\":10,\"reorderPct\":10}," +
                "\"rules\":[{\"on\":\"mid-load\",\"action\":{\"dropoutMs\":2000}}]}", log, clock))
            using (var session = new Session(() => clock.GoOn(StepMs)))
            {
                int answered = 0;
                // The line and both ends have the same time, and all of them stand still while this process does not get its turn.
                void GoOn()
                {
                    clock.GoOn(StepMs);
                    // The host talks too, as in the game; see the next test for what happens otherwise.
                    if ((answered += StepMs) >= 500)
                    {
                        answered = 0;
                        Session.Send(session.ToGuest!, 0);
                    }
                    session.Step(StepMs);
                }
                for (int i = 0; i < count; i++)
                {
                    if (i == count / 2)
                    {
                        Control("moment mid-load");
                        log.Expect("rule 1, dropout"); // or all could be over before it began
                    }
                    Session.Send(session.ToHost, i);
                    GoOn();
                    Thread.Sleep(StepMs);
                }
                T.Check(T.WaitFor(() => { GoOn(); return session.AtHost.Count >= count; }, 30000), $"everything arrives, got {session.AtHost.Count}");
                T.Check(session.AtHost.SequenceEqual(Enumerable.Range(0, count)), "once each and in order");
                T.Equal(0, session.Disconnects, "disconnects");
            }
            string text = log.ToString();
            foreach (string what in new[] { "drop loss", "drop dropout", "duplicate", "reordered" })
                T.Check(text.Contains(what), "the line really was bad: " + what);
        }

        // Pins a bug of LiteNetLib 0.9.5.2 that this tool found. A receiver does not confirm a repeated
        // packet again unless it has something reliable to send itself. If the confirmations for 64
        // packets (the send window) are lost, the sender is stuck for good on a perfect line, without a
        // disconnect. Anything reliable from the receiver frees it. Fails if a new library fixes this:
        // then the mod's workaround, if any, can go.
        // Nothing here waits for a time: each step waits for what it needs to have happened.
        [Test]
        private static void LiteNetLib_LostConfirmations_BlockTheSender()
        {
            var log = new Log();
            var clock = new HeldClock(); // the line stays bad until the last confirmation is lost, however long that takes
            using var proxy = Start("{\"rules\":[{\"on\":\"purchase\",\"action\":{\"set\":{\"toGuest\":{\"lossPct\":100}},\"forMs\":1000}}]}", log, clock);
            using var session = new Session();
            Control("moment purchase");
            log.Expect("rule 1, changed settings");
            for (int i = 0; i < 100; i++) Session.Send(session.ToHost, i);
            T.Check(session.WaitFor(() => session.AtHost.Count == 64, 20000), "a full window arrives");
            // The step in which the last one arrived sent its confirmation. A mark behind it takes the same way, so once that is lost the confirmation is too.
            Session.SendMark(session.ToGuest!, 0);
            log.Expect($"{Session.MarkBytes + 1}b drop loss", () => session.Step(0));
            clock.GoOn(1000);
            // The sender repeats all 64 again and again, and the marks say that they have arrived and what the host answered too.
            const int Repeats = 10;
            for (int i = 0; i < Repeats && session.AtHost.Count == 64; i++)
            {
                int left = proxy.Sent;
                T.Check(session.WaitFor(() => proxy.Sent > left + 1, 20000), "the sender repeats what nobody confirmed");
                session.Step(1000); // more than the limit of 8 s in all
                session.RoundTrip();
            }
            session.RoundTrip(); // what an answer had set free would be there now
            T.Equal(64, session.AtHost.Count, "arrived long after the line became perfect again");
            T.Equal(0, session.Disconnects, "disconnects");
            Session.Send(session.ToGuest!, 0);
            T.Check(session.WaitFor(() => session.AtHost.Count == 100, 20000), "one reliable packet from the receiver frees it");
        }
    }
}
