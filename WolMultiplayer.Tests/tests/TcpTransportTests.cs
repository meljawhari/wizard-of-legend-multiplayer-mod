// TcpTransport over loopback. Frame: [1 type][4 length, little endian][payload].
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class TcpTransportTests
    {
        // The other side stands still for a moment and sends on: closing at once would reset the connection and throw the goodbye away.
        [Test(Waits = true)]
        private static void AGoodbyeIsReadByWhoIsBusy()
        {
            using var host = new End();
            int port = Listen(host.Net);
            using var guest = new End();
            Dial(guest.Net, port);
            int conn = Next(host.Connected, "the guest");
            Next(guest.Connected, "the guest's side"); // until then it sends nothing
            HoldClock(guest.Net); // on a full computer the moment below was longer than whoever leaves waits (Goodbye.WaitMs)
            var busy = new ManualResetEvent(false);
            var heard = new BlockingCollection<MsgType>();
            host.Net.OnMessage = (c, type, d) => { heard.Add(type); if (type == MsgType.Ping) busy.WaitOne(); };
            guest.Net.Send(0, MsgType.Ping, new byte[0], DeliveryMode.ReliableOrdered);
            T.Check(Next(heard, "the ping") == MsgType.Ping, "ping");
            var stop = new Thread(() => { guest.Net.Broadcast(MsgType.Leave, new byte[0], DeliveryMode.ReliableOrdered); guest.Net.Stop(); });
            stop.Start();
            for (int i = 0; i < 20; i++)
            {
                host.Net.Send(conn, MsgType.Pong, new byte[100], DeliveryMode.ReliableOrdered);
                Thread.Sleep(10);
            }
            busy.Set();
            T.Check(Wait.Take(heard, out var word, WaitMs) && word == MsgType.Leave, "the goodbye");
            T.Check(Wait.End(stop, WaitMs), "the one who leaves is not held up");
        }

        // The host says it to each guest by itself (NetManager.SendMsg). Only a word to all counted as a goodbye, so the line was closed at once, and a guest that was behind took it
        // for lost and dialled for the whole Rejoin Time.
        [Test(Waits = true)]
        private static void TheHostsGoodbyeIsReadByAGuestWhoIsBusy()
        {
            using var host = new End();
            int port = Listen(host.Net);
            using var guest = new End();
            Dial(guest.Net, port);
            int conn = Next(host.Connected, "the guest");
            Next(guest.Connected, "the guest's side");
            HoldClock(host.Net);
            var busy = new ManualResetEvent(false);
            var heard = new BlockingCollection<MsgType>();
            guest.Net.OnMessage = (c, type, d) => { heard.Add(type); if (type == MsgType.Ping) busy.WaitOne(); };
            host.Net.Send(conn, MsgType.Ping, new byte[0], DeliveryMode.ReliableOrdered);
            T.Check(Next(heard, "the ping") == MsgType.Ping, "ping");
            var stop = new Thread(() => { host.Net.Send(conn, MsgType.HostLeft, new byte[0], DeliveryMode.ReliableOrdered); host.Net.Stop(); });
            stop.Start();
            for (int i = 0; i < 20; i++)
            {
                guest.Net.Send(0, MsgType.Pong, new byte[100], DeliveryMode.ReliableOrdered);
                Thread.Sleep(10);
            }
            busy.Set();
            T.Check(Wait.Take(heard, out var word, WaitMs) && word == MsgType.HostLeft, "the goodbye");
            T.Check(Wait.End(stop, WaitMs), "the host is not held up");
        }

        private const int Max = 16 * 1024 * 1024;
        private const int WaitMs = 10000;
        private const int QuietMs = 250;
        // True once W1-A's transport hardening is in the tree (see Merged in the csproj).
#if MERGED_W1A
        private const bool Hardened = true;
#else
        private const bool Hardened = false;
#endif


        // One transport plus everything its callbacks reported.
        internal sealed class End : IDisposable
        {
            public readonly TcpTransport Net = new TcpTransport();
            public readonly BlockingCollection<int> Connected = new BlockingCollection<int>();
            public readonly BlockingCollection<(int Conn, bool Unexpected)> Dropped =
                new BlockingCollection<(int, bool)>();
            public readonly BlockingCollection<(int Conn, MsgType Type, byte[] Data)> Messages =
                new BlockingCollection<(int, MsgType, byte[])>();
            public readonly BlockingCollection<bool> Failed = new BlockingCollection<bool>();

            public End()
            {
                Net.OnPeerConnected = c => Connected.Add(c);
                Net.OnPeerDisconnected = (c, u) => Dropped.Add((c, u));
                Net.OnMessage = (c, t, d) => Messages.Add((c, t, d));
#if MERGED_W1A
                Net.OnConnectFailed = why => Failed.Add(true);
#else
                Net.OnConnectFailed = () => Failed.Add(true);
#endif
            }

            public void Dispose() => Net.Stop();
        }

        private static TItem Next<TItem>(BlockingCollection<TItem> queue, string what)
        {
            if (Wait.Take(queue, out var item, WaitMs)) return item;
            throw new Exception("timed out waiting for " + what);
        }

        private static void Quiet<TItem>(BlockingCollection<TItem> queue, string what)
        {
            bool got = queue.TryTake(out var item, QuietMs);
            T.Check(!got, $"unexpected {what}: {item}");
        }

        // Any port that is free now. Another program may take it the next moment: use Listen where it can be used.
        internal static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            WithAnyPort(l.Start);
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        // Hosts on a port that nobody else can take, and says which.
        internal static int Listen(TcpTransport net)
        {
            WithAnyPort(() => net.StartHost(0, 3));
            var listener = (TcpListener)typeof(TcpTransport).GetField("_listener", Hidden)!.GetValue(net)!;
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        // With much going on, Windows now and then has no port to give for a moment.
        private static void WithAnyPort(Action bind)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { bind(); return; }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.NoBufferSpaceAvailable && attempt < 50) { Thread.Sleep(100); }
            }
        }

        // For a transport no time goes by any more, however slow this computer is.
        internal static void HoldClock(object transport) =>
            ((System.Diagnostics.Stopwatch)transport.GetType().GetField("_clock", Hidden)!.GetValue(transport)!).Stop();

        private static End Host(out int port)
        {
            var host = new End();
            port = Listen(host.Net);
            return host;
        }

        private static void Dial(TcpTransport net, int port)
        {
            net.StartClient(JoinTarget.Direct("127.0.0.1", port));
        }

        // Real client + host pair; returns the host's connId for the client.
        private static int Join(End host, End client, int port)
        {
            Dial(client.Net, port);
            T.Equal(0, Next(client.Connected, "client connect"), "client-side connId");
            return Next(host.Connected, "host accept");
        }

        private static byte[] Pattern(int n, int seed = 1) =>
            Enumerable.Range(0, n).Select(i => (byte)(i * 31 + seed)).ToArray();

        private static byte[] Frame(MsgType type, int declaredLength, byte[] payload) =>
            new[] { (byte)type }.Concat(BitConverter.GetBytes(declaredLength)).Concat(payload).ToArray();

        private static void Expect(End end, int conn, MsgType type, byte[] data, string what)
        {
            var m = Next(end.Messages, what);
            T.Equal(conn, m.Conn, what + " connId");
            T.Equal(type, m.Type, what + " type");
            T.Check(m.Data.SequenceEqual(data), $"{what}: payload differs ({m.Data.Length} vs {data.Length} bytes)");
        }

        [Test]
        private static void MessagesBothWaysInOrder()
        {
            using var host = Host(out int port);
            using var client = new End();
            int conn = Join(host, client, port);
            T.Check(host.Net.IsConnected && client.Net.IsConnected, "IsConnected after join");

            for (int i = 0; i < 200; i++) client.Net.Send(0, MsgType.InputState, Pattern(i, i), DeliveryMode.ReliableOrdered);
            for (int i = 0; i < 200; i++) Expect(host, conn, MsgType.InputState, Pattern(i, i), "client->host #" + i);

            host.Net.Send(conn, MsgType.Welcome, new byte[] { 1, 0 }, DeliveryMode.ReliableOrdered);
            Expect(client, 0, MsgType.Welcome, new byte[] { 1, 0 }, "host->client");

            client.Net.Broadcast(MsgType.Hello, new byte[] { 7 }, DeliveryMode.ReliableOrdered);
            Expect(host, conn, MsgType.Hello, new byte[] { 7 }, "client broadcast reaches host");
        }

        // ISSUES 150. 192.0.2.1 is reserved for examples (RFC 5737): nobody has it, so nobody answers.
        [Test(Waits = true)]
        private static void ADeadAddressIsGivenUpSoon()
        {
            using var guest = new End();
            SocketError? system = null; // how the system's own patience ends, after some 20 s
            using var plain = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            var other = new Thread(() =>
            {
                var end = SocketError.Success;
                try { plain.Connect("192.0.2.1", 7890); }
                catch (SocketException e) { end = e.SocketErrorCode; }
                catch (ObjectDisposedException) { return; }
                lock (plain) system = end;
            }) { IsBackground = true };
            SocketError? System() { lock (plain) return system; }
            guest.Net.StartClient(JoinTarget.Direct("192.0.2.1", 7890));
            other.Start();
            T.Check(Wait.Until(() => guest.Failed.Count > 0 || System() != null, 40000), "somebody gives up");
            if (System() is SocketError why && why != SocketError.TimedOut) T.Skip("this computer has no network, so it is refused at once: " + why);
            T.Check(guest.Failed.Count > 0 && System() == null, "the player hears of it long before the system would give up");
        }

        // The dial went through the thread pool of the process. While that was held up the host was there all the same, and the player was told that there is no answer; a test on a full computer waited for nothing.
        [Test]
        private static void ADialDoesNotNeedTheThreadPool()
        {
            Session.Clear();
            ThreadPool.GetMinThreads(out int least, out int leastPorts);
            ThreadPool.GetMaxThreads(out int most, out int mostPorts);
            int few = Environment.ProcessorCount; // fewer are not allowed
            using var free = new ManualResetEvent(false);
            using var ended = new CountdownEvent(few);
            try
            {
                ThreadPool.SetMinThreads(1, 1);
                T.Check(ThreadPool.SetMaxThreads(few, few), "the pool is small");
                for (int i = 0; i < few; i++) ThreadPool.QueueUserWorkItem(_ => { free.WaitOne(); ended.Signal(); });
                using (Peer.Joined()) NetManager.Disconnect();
            }
            finally
            {
                free.Set();
                ThreadPool.SetMaxThreads(most, mostPorts);
                ThreadPool.SetMinThreads(least, leastPorts);
                ended.Wait();
            }
            Session.Clear();
        }

        // A raw socket feeds the transport one byte at a time, then two frames in one write.
        [Test]
        private static void HostReassemblesSplitAndJoinedReads()
        {
            using var host = Host(out int port);
            using var raw = new TcpClient();
            raw.Connect(IPAddress.Loopback, port);
            raw.NoDelay = true;
            int conn = Next(host.Connected, "host accept");

            var payload = Pattern(9);
            foreach (var b in Frame(MsgType.LootEvent, payload.Length, payload))
            {
                raw.GetStream().WriteByte(b);
                Thread.Sleep(5);
            }
            Expect(host, conn, MsgType.LootEvent, payload, "byte-by-byte frame");

            var two = Frame(MsgType.Leave, 0, new byte[0])
                .Concat(Frame(MsgType.Ping, 3, new byte[] { 4, 5, 6 })).ToArray();
            raw.GetStream().Write(two, 0, two.Length);
            Expect(host, conn, MsgType.Leave, new byte[0], "zero-length frame");
            Expect(host, conn, MsgType.Ping, new byte[] { 4, 5, 6 }, "frame after it");
        }

        [Test]
        private static void ClientReassemblesSplitReads()
        {
            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                using var client = new End();
                Dial(client.Net, ((IPEndPoint)server.LocalEndpoint).Port);
                using var raw = server.AcceptTcpClient();
                raw.NoDelay = true;
                Next(client.Connected, "client connect");

                var payload = Pattern(5);
                foreach (var b in Frame(MsgType.PlayerState, payload.Length, payload))
                {
                    raw.GetStream().WriteByte(b);
                    Thread.Sleep(5);
                }
                Expect(client, 0, MsgType.PlayerState, payload, "byte-by-byte frame");
            }
            finally { server.Stop(); }
        }

        [Test]
        private static void EmptyAndLargestPayloads()
        {
            using var host = Host(out int port);
            using var client = new End();
            int conn = Join(host, client, port);

            client.Net.Send(0, MsgType.Leave, new byte[0], DeliveryMode.ReliableOrdered);
            Expect(host, conn, MsgType.Leave, new byte[0], "0 bytes");

            var big = Pattern(Max);
            host.Net.Send(conn, MsgType.LayoutData, big, DeliveryMode.ReliableOrdered);
            Expect(client, 0, MsgType.LayoutData, big, "16 MB to a guest");

            // The most a guest may send (MsgPolicy.HostInboundMax); W1-A caps it lower than 16 MB.
            var toHost = Pattern(Hardened ? 1024 : Max);
            client.Net.Send(0, MsgType.PlayerConfig, toHost, DeliveryMode.ReliableOrdered);
            Expect(host, conn, MsgType.PlayerConfig, toHost, "largest guest frame");
        }

        // Noise and damaged frames from strangers: no crash, and the host still serves a real guest.
        [Test]
        private static void HostSurvivesRandomStreams()
        {
            using var host = Host(out int port);
            var rng = new Random(401);
            for (int i = 0; i < 40; i++)
            {
                // Only so many of one address may be there without having joined: the one before has to be gone here.
                if (i > 0) Next(host.Dropped, "the end of " + (i - 1));
                using var raw = new TcpClient();
                raw.Connect(IPAddress.Loopback, port);
                Next(host.Connected, "accept " + i);
                var noise = new byte[rng.Next(1, 600)];
                rng.NextBytes(noise);
                if (i % 2 == 1) // a valid header first, so the noise is read as further frames
                    noise = Frame(MsgType.Hello, 4, new byte[4]).Concat(noise).ToArray();
                try { raw.GetStream().Write(noise, 0, noise.Length); }
                catch (System.IO.IOException) { } // the host already dropped us
            }
            Next(host.Dropped, "the end of the last");
            using var client = new End();
            Dial(client.Net, port);
            Next(client.Connected, "client connect after the noise");
            var hello = new byte[] { 8, 0, 42 };
            client.Net.Send(0, MsgType.Reject, hello, DeliveryMode.ReliableOrdered);
            bool arrived = false;
            while (!arrived && Wait.Take(host.Messages, out var m, WaitMs)) arrived = m.Type == MsgType.Reject && m.Data.SequenceEqual(hello);
            T.Check(arrived, "real guest not heard after the noise");
        }

#if MERGED_W1A
        [Test]
        private static void HostDropsAnOversizedGuestFrame()
        {
            using var host = Host(out int port);
            using var raw = new TcpClient();
            raw.Connect(IPAddress.Loopback, port);
            int conn = Next(host.Connected, "host accept");
            var header = Frame(MsgType.PlayerConfig, 64 * 1024, new byte[0]); // no body: the length alone is enough
            raw.GetStream().Write(header, 0, header.Length);
            var drop = Next(host.Dropped, "drop for a 64 KB header");
            T.Equal((conn, true), (drop.Conn, drop.Unexpected), "oversized frame");
            Quiet(host.Messages, "message for an oversized frame");
        }

        // Connections that have not joined are limited per address; players do not count.
        [Test]
        private static void AcceptsAreCapped()
        {
            using var host = Host(out int port);
            var joined = new ConcurrentDictionary<int, bool>();
            host.Net.IsJoined = c => joined.ContainsKey(c);
            using var player1 = new TcpClient();
            using var player2 = new TcpClient();
            foreach (var player in new[] { player1, player2 })
            {
                player.Connect(IPAddress.Loopback, port);
                joined[Next(host.Connected, "player")] = true;
            }
            var raws = new System.Collections.Generic.List<TcpClient>();
            try
            {
                for (int i = 0; i < 20; i++)
                {
                    var raw = new TcpClient();
                    raws.Add(raw);
                    try { raw.Connect(IPAddress.Loopback, port); }
                    catch (SocketException) { }
                }
                // The host has looked at all of them once it has closed those that are too many.
                int Refused() => raws.FindAll(raw => !raw.Connected || (raw.Client.Poll(0, SelectMode.SelectRead) && raw.Available == 0)).Count;
                Wait.Until(() => Refused() >= raws.Count - PendingLimit.PerAddress, WaitMs);
                T.Equal(PendingLimit.PerAddress, host.Connected.Count, "accepted of 20 that never join");

                T.Equal(0, host.Dropped.Count, "players or strangers dropped");
                host.Net.Disconnect(Next(host.Connected, "stranger")); // what NetManager does after 3 s
                using var friend = new TcpClient();
                friend.Connect(IPAddress.Loopback, port);
                for (int i = 1; i < PendingLimit.PerAddress; i++) Next(host.Connected, "stranger");
                Next(host.Connected, "friend");
            }
            finally { foreach (var raw in raws) raw.Close(); }
        }

        // ISSUES 169
        [Test(Waits = true)]
        private static void WhoGuessesThePasswordHasToWait()
        {
            using var host = Host(out int port);
            HoldClock(host.Net);
            for (int i = 0; i < 5; i++)
            {
                using var guess = new End();
                int conn = Join(host, guess, port);
                host.Net.Send(conn, MsgType.Reject, new[] { Handshake.RejectPassword }, DeliveryMode.ReliableOrdered); // as NetManager does
                Expect(guess, 0, MsgType.Reject, new[] { Handshake.RejectPassword }, "answer " + i);
                host.Net.Disconnect(conn);
            }
            using var sixth = new End();
            Join(host, sixth, port);
            sixth.Net.Send(0, MsgType.Hello, new byte[] { 1, 2, 3 }, DeliveryMode.ReliableOrdered);
            var told = Next(sixth.Messages, "the answer to the sixth");
            T.Check(told.Type == MsgType.Reject && told.Data[0] == Handshake.RejectWait && told.Data[1] == 10, "told how long to wait");
            Quiet(host.Messages, "request of an address that guesses");
        }

        // ISSUES 163. All of 127.x.x.x is this computer.
        [Test(Waits = true)]
        private static void StrangersFromSeveralAddressesDoNotKeepAFriendOut()
        {
            using var host = Host(out int port);
            var strangers = new System.Collections.Generic.List<TcpClient>();
            try
            {
                for (int i = 0; i < PendingLimit.Total; i++)
                {
                    var stranger = new TcpClient(new IPEndPoint(IPAddress.Parse("127.0.0." + (2 + i / PendingLimit.PerAddress)), 0));
                    strangers.Add(stranger);
                    stranger.Connect(IPAddress.Loopback, port);
                    Next(host.Connected, "stranger " + i);
                }
                using var friend = new End();
                Join(host, friend, port);
                T.Equal(0, Next(host.Dropped, "the oldest stranger").Conn, "who had to go");
                Quiet(host.Dropped, "second one dropped");
            }
            finally { foreach (var s in strangers) s.Dispose(); }
        }

        [Test(Waits = true)]
        private static void OtherRefusalsAreNoGuesses()
        {
            using var host = Host(out int port);
            for (int i = 0; i < 8; i++)
            {
                using var guest = new End();
                int conn = Join(host, guest, port);
                host.Net.Send(conn, MsgType.Reject, new[] { Handshake.RejectFull }, DeliveryMode.ReliableOrdered);
                Expect(guest, 0, MsgType.Reject, new[] { Handshake.RejectFull }, "answer " + i);
                host.Net.Disconnect(conn);
            }
        }

        // A guest that stops reading must not hold the sender, which is the game's main thread (ISSUES 165).
        [Test(Waits = true)]
        private static void GuestThatStopsReadingIsDropped() =>
            Wait.IsQuick(500, "the longest that one send held the caller", LongestSendToOneWhoDoesNotRead);

        private static long LongestSendToOneWhoDoesNotRead()
        {
            using var host = Host(out int port);
            using var raw = new TcpClient();
            raw.ReceiveBufferSize = 4096;
            raw.Connect(IPAddress.Loopback, port);
            int conn = Next(host.Connected, "host accept");
            var chunk = new byte[64 * 1024];
            long longestMs = 0;
            var sender = new Thread(() =>
            {
                for (int i = 0; i < 1024; i++)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    host.Net.Send(conn, MsgType.LayoutData, chunk, DeliveryMode.ReliableOrdered);
                    longestMs = Math.Max(longestMs, clock.ElapsedMilliseconds);
                }
            }) { IsBackground = true };
            sender.Start();
            var drop = Next(host.Dropped, "drop of a guest that does not read");
            T.Equal((conn, true), (drop.Conn, drop.Unexpected), "non-reading guest");
            T.Check(Wait.End(sender, WaitMs), "sender still blocked");
            return longestMs;
        }

        // A guest whose line stands still for as long as the host allows gets everything afterwards, and nobody waits for it.
        [Test(Waits = true)]
        private static void AStallOfFiveSecondsLosesNothing() =>
            Wait.IsQuick(1000, "the sender waited", SendingToOneWhoReadsLater);

        private static long SendingToOneWhoReadsLater()
        {
            using var host = Host(out int port);
            using var raw = new TcpClient();
            raw.ReceiveBufferSize = 4096;
            raw.Connect(IPAddress.Loopback, port);
            int conn = Next(host.Connected, "host accept");
            const int frames = 300, size = 5000; // 5 s at 60 a second and 300 KB a second, far more than a session has
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < frames; i++) host.Net.Send(conn, MsgType.EnemyState, Pattern(size, i), DeliveryMode.ReliableOrdered);
            long took = clock.ElapsedMilliseconds;
            var reader = new System.IO.BinaryReader(raw.GetStream());
            for (int i = 0; i < frames; i++)
            {
                T.Equal((byte)MsgType.EnemyState, reader.ReadByte(), "type of " + i);
                T.Equal(size, reader.ReadInt32(), "length of " + i);
                T.Check(reader.ReadBytes(size).SequenceEqual(Pattern(size, i)), "content of " + i);
            }
            T.Equal(0, host.Dropped.Count, "still connected");
            return took;
        }

        private static bool WaitsForTheRest(TcpTransport host, int conn)
        {
            const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var peers = (System.Collections.IList)typeof(TcpTransport).GetField("_peers", Hidden)!.GetValue(host)!;
            lock (peers)
                foreach (object peer in peers)
                {
                    var type = peer.GetType();
                    if ((int)type.GetField("ConnId")!.GetValue(peer)! == conn)
                        return ((TcpClient)type.GetField("Client")!.GetValue(peer)!).Client.ReceiveTimeout > 0;
                }
            return false;
        }

        // ReceiveTimeout 10 s applies inside a frame only: a quiet guest stays, a half frame does not.
        [Test(Waits = true)]
        private static void HalfSentFrameTimesOutButSilenceDoesNot()
        {
            using var host = Host(out int port);
            using var quiet = new TcpClient();
            quiet.Connect(IPAddress.Loopback, port);
            int quietConn = Next(host.Connected, "accept quiet");
            using var stuck = new TcpClient();
            stuck.Connect(IPAddress.Loopback, port);
            int stuckConn = Next(host.Connected, "accept stuck");
            var half = Frame(MsgType.Hello, 8, new byte[3]);
            stuck.GetStream().Write(half, 0, half.Length);
            // The host's limit begins when its thread has come to the frame, which on a busy computer can be seconds later.
            T.Check(Wait.Until(() => WaitsForTheRest(host.Net, stuckConn), 30000), "the host waits for the rest of the frame");
            // The system's own clock says when 15 s are over: a socket that nobody writes to. A busy computer holds up both.
            var over = new ManualResetEventSlim();
            using var unwritten = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            unwritten.Client.ReceiveTimeout = 15000;
            new Thread(() =>
            {
                var nobody = new IPEndPoint(IPAddress.Any, 0);
                try { unwritten.Receive(ref nobody); }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                over.Set();
            }) { IsBackground = true }.Start();

            Wait.Until(() => host.Dropped.Count > 0 || over.IsSet, 40000);
            T.Check(host.Dropped.TryTake(out var drop) && drop.Conn == stuckConn, "half sent frame not timed out within 15 s");
            Quiet(host.Dropped, "drop of the quiet guest");
            var whole = Frame(MsgType.Leave, 0, new byte[0]);
            quiet.GetStream().Write(whole, 0, whole.Length);
            Expect(host, quietConn, MsgType.Leave, new byte[0], "frame after 15 s of silence");
        }
#endif

        [Test]
        private static void BadFrameLengthDropsThePeer()
        {
            using var host = Host(out int port);
            foreach (int length in new[] { Max + 1, int.MaxValue, -1 })
            {
                using var raw = new TcpClient();
                raw.Connect(IPAddress.Loopback, port);
                int conn = Next(host.Connected, "host accept");
                var header = Frame(MsgType.LayoutData, length, new byte[0]);
                raw.GetStream().Write(header, 0, header.Length);
                var drop = Next(host.Dropped, "drop for length " + length);
                T.Equal((conn, true), (drop.Conn, drop.Unexpected), $"drop for length {length}");
                Quiet(host.Messages, "message for length " + length);
            }
            T.Check(!host.Net.IsConnected, "no peer left");
        }

        [Test]
        private static void SeveralPeersAreKeptApart()
        {
            using var host = Host(out int port);
            using var a = new End();
            using var b = new End();
            using var c = new End();
            var clients = new[] { a, b, c };
            var conns = clients.Select(x => Join(host, x, port)).ToArray();
            T.Equal(3, conns.Distinct().Count(), "distinct connIds");

            for (int i = 0; i < 3; i++)
            {
                clients[i].Net.Send(0, MsgType.PvpChoice, new[] { (byte)i }, DeliveryMode.ReliableOrdered);
                Expect(host, conns[i], MsgType.PvpChoice, new[] { (byte)i }, "from client " + i);
            }

            host.Net.Broadcast(MsgType.PvpReset, new byte[] { 9 }, DeliveryMode.ReliableOrdered);
            foreach (var x in clients) Expect(x, 0, MsgType.PvpReset, new byte[] { 9 }, "broadcast");

            host.Net.Send(conns[1], MsgType.Welcome, new byte[] { 2 }, DeliveryMode.ReliableOrdered);
            Expect(b, 0, MsgType.Welcome, new byte[] { 2 }, "targeted send");
            Quiet(a.Messages, "targeted send at another peer");
            Quiet(c.Messages, "targeted send at another peer");

            b.Dispose();
            var drop = Next(host.Dropped, "drop of client 1");
            T.Equal((conns[1], true), (drop.Conn, drop.Unexpected), "only that peer dropped, as unexpected");
            host.Net.Broadcast(MsgType.PvpReset, new byte[] { 8 }, DeliveryMode.ReliableOrdered);
            Expect(a, 0, MsgType.PvpReset, new byte[] { 8 }, "others still served");
            Expect(c, 0, MsgType.PvpReset, new byte[] { 8 }, "others still served");
        }

        [Test]
        private static void HostDisconnectIsReportedOnBothSides()
        {
            using var host = Host(out int port);
            using var client = new End();
            int conn = Join(host, client, port);

            host.Net.Disconnect(conn);
            var h = Next(host.Dropped, "host drop event");
            T.Equal((conn, false), (h.Conn, h.Unexpected), "host: deliberate");
            var c = Next(client.Dropped, "client drop event");
            T.Equal((0, true), (c.Conn, c.Unexpected), "client: unexpected");
            T.Check(!host.Net.IsConnected, "host IsConnected false");
            T.Check(!client.Net.IsConnected, "client IsConnected false");

            host.Net.Disconnect(conn);
            host.Net.Disconnect(999);
            Quiet(host.Dropped, "second drop event");

            client.Net.Disconnect(0);
            T.Pending(client.Dropped.TryTake(out _, QuietMs), Hardened,
                "client TcpTransport.Disconnect on an already dropped link raises OnPeerDisconnected again");
        }

        [Test]
        private static void SendAfterCloseIsSilent()
        {
            using var host = Host(out int port);
            using var client = new End();
            int conn = Join(host, client, port);

            host.Net.Disconnect(conn);
            Next(client.Dropped, "client drop event");
            var data = new byte[] { 1 };
            host.Net.Send(conn, MsgType.Ping, data, DeliveryMode.Unreliable);
            host.Net.Broadcast(MsgType.Ping, data, DeliveryMode.Unreliable);
            client.Net.Send(0, MsgType.Ping, data, DeliveryMode.Unreliable);
            client.Net.Broadcast(MsgType.Ping, data, DeliveryMode.Unreliable);
            Quiet(host.Messages, "message after close");
            Quiet(client.Messages, "message after close");

            host.Net.Stop();
            host.Net.Stop();
            client.Net.Stop();
            host.Net.Send(conn, MsgType.Ping, data, DeliveryMode.Unreliable);
            client.Net.Broadcast(MsgType.Ping, data, DeliveryMode.Unreliable);
        }

        [Test]
        private static void StopIsQuietLocallyAndSeenRemotely()
        {
            using var host = Host(out int port);
            using var client = new End();
            Join(host, client, port);

            host.Net.Stop();
            T.Check(Next(client.Dropped, "client drop event").Unexpected, "client sees an unexpected drop");
            Quiet(host.Dropped, "drop event on the side that called Stop");
        }

        [Test(Waits = true)]
        private static void DialingNobodyReportsFailure()
        {
            using var taken = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); // so nobody else listens there
            WithAnyPort(() => taken.Bind(new IPEndPoint(IPAddress.Loopback, 0)));
            using var client = new End();
            Dial(client.Net, ((IPEndPoint)taken.LocalEndPoint!).Port);
            Next(client.Failed, "OnConnectFailed");
            T.Check(!client.Net.IsConnected, "not connected");
        }

        // NetManager registers a peer in OnPeerConnected; the peer's read thread is already running then.
        [Test]
        private static void ConnectIsReportedBeforeTheFirstMessage()
        {
            using var host = Host(out int port);
            var early = new ManualResetEventSlim();
            var handled = new ManualResetEventSlim();
            bool messageFirst = false;
            host.Net.OnMessage = (c, t, d) => early.Set();
            host.Net.OnPeerConnected = c => { messageFirst = early.Wait(1000); handled.Set(); };

            using var raw = new TcpClient();
            raw.Connect(IPAddress.Loopback, port);
            var frame = Frame(MsgType.Hello, 0, new byte[0]);
            raw.GetStream().Write(frame, 0, frame.Length);

            T.Check(Wait.Until(() => handled.IsSet, WaitMs), "OnPeerConnected never ran");
            T.Pending(messageFirst, Hardened,
                "host TcpTransport can deliver a peer's first message (Hello) before OnPeerConnected has run");
        }
    }
}
