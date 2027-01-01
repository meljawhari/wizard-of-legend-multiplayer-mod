using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NetChaos
{
    // The sockets around ChaosCore: guests -> listen port -> host port, and back.
    // Everything is 127.0.0.1 by construction: only ports can be chosen, never an address.
    internal sealed class ChaosProxy : IDisposable
    {
        private sealed record Outgoing(Socket From, EndPoint To, byte[] Data);

        private readonly object _lock = new object(); // guards everything below, and the log
        private readonly ChaosCore _core;
        private readonly TextWriter _log;
        private readonly PriorityQueue<Outgoing, (double At, long Order)> _waiting = new PriorityQueue<Outgoing, (double, long)>();
        private readonly List<Socket> _sockets = new List<Socket>();
        private readonly List<Thread> _threads = new List<Thread>();
        private readonly Func<double> _nowMs;
        private readonly IPEndPoint _host;
        private readonly int _upstreamPort;
        private long _order;
        private int _links;
        private bool _stopping;
        private int _sent;

        /// <summary>For the tests: so many packets have left, also those that nobody was there to receive.</summary>
        internal int Sent => Volatile.Read(ref _sent);

        // upstreamPort: the first guest's local port towards the host, the next guest gets the next
        // one. 0 = any free port. Only the tests choose it, and nowMs, a clock that they move themselves.
        internal ChaosProxy(int listenPort, int targetPort, int controlPort, Profile profile, TextWriter log, int upstreamPort = 0,
            Func<double>? nowMs = null)
        {
            var clock = Stopwatch.StartNew();
            _nowMs = nowMs ?? (() => clock.Elapsed.TotalMilliseconds);
            _log = log;
            _host = new IPEndPoint(IPAddress.Loopback, targetPort);
            _upstreamPort = upstreamPort;
            log.WriteLine($"# NetChaos listen={listenPort} target={targetPort} control={controlPort} started={DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ}, times in ms since then");
            _core = new ChaosCore(profile, WriteLog);
            try
            {
                var listen = Open(listenPort);
                var control = Open(controlPort);
                if (OperatingSystem.IsWindows()) timeBeginPeriod(1);
                StartThread(SendLoop);
                StartThread(() => GuestLoop(listen));
                StartThread(() => Receive(control, (data, _) => Control(Encoding.UTF8.GetString(data))));
            }
            catch { Dispose(); throw; }
        }

        private double Now => _nowMs();

        private void WriteLog(double at, string line) => _log.WriteLine(ChaosCore.Ms(at) + " " + line);

        private Socket Open(int port)
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            lock (_lock) _sockets.Add(socket);
            socket.ExclusiveAddressUse = true;
            socket.ReceiveBufferSize = 1 << 20;
            // A closed game must not break the socket (SIO_UDP_CONNRESET off).
            if (OperatingSystem.IsWindows()) socket.IOControl(unchecked((int)0x9800000C), new byte[4], null);
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return socket;
        }

        private void StartThread(Action body)
        {
            var thread = new Thread(() => body()) { IsBackground = true };
            lock (_lock) _threads.Add(thread);
            thread.Start();
        }

        private void GuestLoop(Socket listen)
        {
            // A guest that reconnects comes from a new port and counts as a new link.
            var guests = new Dictionary<EndPoint, (int Link, Socket Upstream)>();
            Receive(listen, (data, guest) =>
            {
                if (!guests.TryGetValue(guest, out var g))
                {
                    int link = ++_links;
                    g = (link, Open(_upstreamPort == 0 ? 0 : _upstreamPort + link - 1));
                    guests[guest] = g;
                    lock (_lock) WriteLog(Now, $"link{link} opened by {guest}");
                    StartThread(() => Receive(g.Upstream, (reply, from) =>
                    {
                        if (from.Equals(_host)) Pass(link, Direction.ToGuest, reply, listen, guest);
                    }));
                }
                Pass(g.Link, Direction.ToHost, data, g.Upstream, _host);
            });
        }

        // Runs until the proxy stops.
        private void Receive(Socket socket, Action<byte[], EndPoint> handle)
        {
            var buffer = new byte[65536];
            while (true)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int size;
                try { size = socket.ReceiveFrom(buffer, ref from); }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException)
                {
                    lock (_lock)
                    {
                        if (_stopping) return;
                        WriteLog(Now, "receive failed: " + e.Message);
                    }
                    Thread.Sleep(10);
                    continue;
                }
                handle(buffer.AsSpan(0, size).ToArray(), from);
            }
        }

        private void Pass(int link, Direction direction, byte[] data, Socket from, EndPoint to)
        {
            lock (_lock)
            {
                var decision = _core.Decide(Now, link, direction, data.Length);
                if (decision.Drop != null) return;
                var packet = new Outgoing(from, to, data);
                _waiting.Enqueue(packet, (decision.DeliverAt, _order++));
                if (decision.DuplicateAt is double copy) _waiting.Enqueue(packet, (copy, _order++));
                Monitor.PulseAll(_lock);
            }
        }

        private void Control(string text)
        {
            string[] parts = text.Trim().Split(' ', 2);
            lock (_lock)
            {
                try
                {
                    if (parts.Length == 2 && parts[0] == "moment") _core.Moment(Now, parts[1]);
                    else if (parts.Length == 2 && parts[0] == "set") _core.Set(Now, Profile.Parse(parts[1]));
                    else WriteLog(Now, "control message not understood");
                }
                catch (InvalidDataException e) { WriteLog(Now, "set refused: " + e.Message); }
            }
        }

        private void SendLoop()
        {
            double nextFlush = 0;
            while (true)
            {
                Outgoing packet;
                lock (_lock)
                {
                    while (true)
                    {
                        if (_stopping) return;
                        double now = Now;
                        // The harness ends the proxy by stopping its process, so the log is never far behind.
                        if (now >= nextFlush) { _log.Flush(); nextFlush = now + 200; }
                        double wait = nextFlush - now;
                        if (_waiting.TryPeek(out _, out var due)) wait = Math.Min(wait, due.At - now);
                        if (wait <= 0) break;
                        Monitor.Wait(_lock, (int)Math.Ceiling(wait));
                    }
                    packet = _waiting.Dequeue();
                }
                try { packet.From.SendTo(packet.Data, packet.To); }
                catch (Exception e) when (e is SocketException || e is ObjectDisposedException)
                {
                    lock (_lock) if (!_stopping) WriteLog(Now, "send failed: " + e.Message);
                }
                Interlocked.Increment(ref _sent);
            }
        }

        public void Dispose()
        {
            Thread[] threads;
            lock (_lock)
            {
                if (_stopping) return;
                _stopping = true;
                Monitor.PulseAll(_lock);
                foreach (var socket in _sockets) socket.Dispose();
                threads = _threads.ToArray();
            }
            foreach (var thread in threads) thread.Join();
            _log.Flush();
        }

        // Without this Windows wakes a waiting thread only every 15 ms.
        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint ms);
    }
}
