// UdpTransport over loopback: who gets a connection, and what the refused player is told.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class UdpTransportTests
    {
        private sealed class End : IDisposable
        {
            public readonly UdpTransport Net = new UdpTransport();
            public readonly BlockingCollection<int> Connected = new BlockingCollection<int>();
            public readonly ConcurrentDictionary<int, bool> Joined = new ConcurrentDictionary<int, bool>();
            public readonly BlockingCollection<string> Failed = new BlockingCollection<string>();
            public readonly BlockingCollection<(MsgType Type, byte[] Data)> Messages = new BlockingCollection<(MsgType, byte[])>();

            public End(string password)
            {
                Net.Password = password;
                Net.OnPeerConnected = c => Connected.Add(c);
                Net.OnConnectFailed = why => Failed.Add(why);
                Net.IsJoined = c => Joined.ContainsKey(c);
                Net.OnMessage = (c, t, d) => { if (t != MsgType.KeepAlive) Messages.Add((t, d)); };
            }

            public End Dial(int port) { Net.StartClient(JoinTarget.Direct("127.0.0.1", port)); return this; }

            /// <summary>A guest: whether it is let in. Refused, or without an answer, it never will be: one that had failed after 6 s was waited for in silence until the runner nearly called
            /// it hanging (61 s, 2026-12-30 22:00).</summary>
            public bool GetsIn(out int host, int ms)
            {
                Wait.Until(() => Connected.Count > 0 || Failed.Count > 0, ms);
                return Connected.TryTake(out host);
            }

            // Its threads may take seconds to end on a full computer, and some tests have a dozen of these: each is a sign of life.
            public void Dispose() { Net.Stop(); T.GoesOn(); }
        }

        // Stands between guest and host on 127.0.0.1 and can lose everything in one direction. Towards the host each guest has a port of its own, as each dial has in the game. With one for all
        // the library took the next guest's first request for a repeat of the one before that was still open, kept the old password and gave the answer to the new guest: "Wrong password" for the
        // right one (WhoMistypesOnASlowLineMayTryAgain, one of 408 runs).
        private sealed class LossyLine : IDisposable
        {
            private readonly UdpClient _guestSide = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            private readonly Dictionary<IPEndPoint, UdpClient> _hostSides = new Dictionary<IPEndPoint, UdpClient>(); // by guest; also the lock
            private volatile UdpClient? _hostSide; // of the guest that spoke last
            private volatile byte[] _asked = new byte[0];
            private readonly BlockingCollection<(long Due, byte[] Data, IPEndPoint? Guest)> _late = new BlockingCollection<(long, byte[], IPEndPoint?)>();
            private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
            public volatile bool LoseToGuest, LoseToHost;
            public volatile bool OnlyClosings; // once it has lost a closing packet, it lets the next ones through, and still nothing else
            public volatile int ClosingLost;
            public volatile Action<byte[]>? ToHost; // sees what leaves the guest
            public volatile int LateToGuestMs;
            private int _answers;
            public int Answers => Volatile.Read(ref _answers); // how many packets the host has sent
            private bool _over;
            private readonly IPEndPoint _host;
            public int Port => ((IPEndPoint)_guestSide.Client.LocalEndPoint!).Port;

            public LossyLine(int hostPort)
            {
                _host = new IPEndPoint(IPAddress.Loopback, hostPort);
                Run(_guestSide, (data, from) =>
                {
                    var side = _hostSide = SideOf(from);
                    if (IsRequest(data)) _asked = data;
                    ToHost?.Invoke(data);
                    if (!LoseToHost || Passes(data)) side.Send(data, data.Length, _host);
                    else Lost(data);
                });
                // A thread of its own: the pool's timers are late by seconds while all the tests that wait begin at once.
                new Thread(() =>
                {
                    foreach (var (due, data, guest) in _late.GetConsumingEnumerable())
                    {
                        if (guest == null) return; // the end
                        Thread.Sleep((int)Math.Max(0, due - _clock.ElapsedMilliseconds));
                        try { _guestSide.Send(data, data.Length, guest); }
                        catch (ObjectDisposedException) { return; }
                        catch (SocketException) { } // that guest is gone
                    }
                }) { IsBackground = true }.Start();
            }

            private UdpClient SideOf(IPEndPoint guest)
            {
                lock (_hostSides)
                {
                    if (_hostSides.TryGetValue(guest, out var known)) return known;
                    var side = _hostSides[guest] = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                    if (_over) side.Dispose();
                    else Run(side, (data, from) => FromHost(data, guest));
                    return side;
                }
            }

            private void FromHost(byte[] data, IPEndPoint guest)
            {
                Interlocked.Increment(ref _answers);
                if (LoseToGuest && !Passes(data)) { Lost(data); return; }
                if (LateToGuestMs == 0) _guestSide.Send(data, data.Length, guest);
                else _late.Add((_clock.ElapsedMilliseconds + LateToGuestMs, data, guest));
            }

            // By the line's own thread, in the moment it loses the packet: the test's thread can be late by longer than the one who leaves waits.
            private void Lost(byte[] data)
            {
                if (OnlyClosings && IsClosing(data)) ClosingLost++;
            }

            // Not whole again: on a full computer the library's thread was held in the middle of repeating the goodbye's own message, sent it after the first
            // closing packet, and the goodbye came twice (package GOODBYE).
            private bool Passes(byte[] data) => ClosingLost > 0 && IsClosing(data);

            private static bool IsClosing(byte[] data) => data.Length > 0 && (data[0] & 0x1F) == Disconnect;

            private const int Disconnect = 7; // LiteNetLib 0.9.5.2, PacketProperty, in the low five bits of the first byte

            private static bool IsRequest(byte[] data) => System.Text.Encoding.ASCII.GetString(data).Contains(Handshake.ConnectKey(""));

            /// <summary>The guest's last request reaches the host once more, as when the library repeats a request whose answer is on its way.</summary>
            public void AskAgain()
            {
                int before = Answers;
                // The library sends the answer first and forgets the request then: one that comes in between has no answer, so ask again, as it does.
                for (int i = 0; i < 40 && Answers == before; i++)
                {
                    _hostSide!.Send(_asked, _asked.Length, _host);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    while (Answers == before && clock.ElapsedMilliseconds < 500) Thread.Sleep(5);
                }
                T.Check(Answers > before, "the answer to a repeated request");
            }

            private static void Run(UdpClient socket, Action<byte[], IPEndPoint> onData) =>
                new Thread(() =>
                {
                    while (true)
                    {
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        try { onData(socket.Receive(ref from), from); }
                        catch (ObjectDisposedException) { return; }
                        catch (SocketException e) { if (e.SocketErrorCode != SocketError.ConnectionReset) return; }
                    }
                }) { IsBackground = true }.Start();

            public void Dispose()
            {
                _late.Add((0, new byte[0], null));
                _guestSide.Dispose();
                lock (_hostSides)
                {
                    _over = true;
                    foreach (var side in _hostSides.Values) side.Dispose();
                }
            }
        }

        private static End Host(string password, int capacity, out int port)
        {
            var host = new End(password);
            port = Listen(host.Net, capacity);
            return host;
        }

        // Hosts on a port that Windows chooses as it is taken. One that was looked for first and given back was now and then somebody else's in between ("address already in use").
        internal static int Listen(UdpTransport net, int capacity)
        {
            net.StartHost(0, capacity);
            return PortOf(net);
        }

        internal static int PortOf(UdpTransport net)
        {
            var library = (LiteNetLib.NetManager?)typeof(UdpTransport).GetField("_net", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(net);
            int port = library?.LocalPort ?? 0;
            T.Check(port > 0, "it hosts");
            return port;
        }

        private static void Joins(End host, int port, string password, string what)
        {
            using var guest = new End(password).Dial(port);
            T.Check(guest.GetsIn(out _, BusyMs), what + ": connects");
            T.Check(Wait.Take(host.Connected, out int conn, BusyMs), what + ": host sees it");
            host.Joined[conn] = true;
            guest.Net.Send(0, MsgType.Hello, new byte[] { 1, 2 }, DeliveryMode.ReliableOrdered);
            T.Check(Wait.Take(host.Messages, out var m, BusyMs) && m.Type == MsgType.Hello && m.Data.Length == 2, what + ": message arrives");
        }

        // ISSUES 147: LiteNetLib reports a connection that we never had, or no connection at all.
        [Test(Waits = true)]
        private static void AStrayDisconnectIsNoConcernOfTheHost()
        {
            using var host = Host("", 3, out int port);
            var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var library = (LiteNetLib.INetEventListener)typeof(UdpTransport).GetField("_listener", hidden)!.GetValue(host.Net)!;
            library.OnPeerDisconnected(null, default);
            T.Check(host.Failed.Count == 0, "the host has not failed to connect");
            Joins(host, port, "", "a guest afterwards");
        }

        // run-restore 2026-12-28_02-23-56: the host never heard the goodbye and kept the place for somebody who had left on purpose.
        [Test(Waits = true)]
        private static void AGuestsGoodbyeArrivesOnABadLine() => SaysGoodbyeOnABadLine(MsgType.Leave);

        [Test(Waits = true)]
        private static void AHostsGoodbyeArrivesOnABadLine() => SaysGoodbyeOnABadLine(MsgType.HostLeft);

        private static void SaysGoodbyeOnABadLine(MsgType word)
        {
            bool byGuest = word == MsgType.Leave;
            using var host = Host("", 1, out int port);
            using var line = new LossyLine(port);
            using var guest = new End("").Dial(line.Port);
            T.Check(Wait.Take(host.Connected, out int toGuest, BusyMs) && guest.GetsIn(out _, BusyMs), "connected");
            End leaves = byGuest ? guest : host, stays = byGuest ? host : guest;
            // The one who leaves waits 0.7 s for an answer. On a full computer the library's thread, which repeats, may not run for as long, while the one that waits does:
            // Patience does not see that. So that time does not go by here at all, and the library ends it by itself after 8 s without an answer.
            leaves.Net.GoodbyeClock = () => 0;
            var gone = new BlockingCollection<int>();
            stays.Net.OnPeerDisconnected = (c, unexpected) => gone.Add(stays.Messages.Count(m => m.Type == word));
            // The message, however often it is repeated, and the first closing packet are lost.
            line.OnlyClosings = true;
            if (byGuest) line.LoseToHost = true; else line.LoseToGuest = true;
            var stop = new Thread(() => { leaves.Net.Broadcast(word, new byte[0], DeliveryMode.ReliableOrdered); leaves.Net.Stop(); });
            stop.Start();
            T.Check(Wait.Take(gone, out int heard, BusyMs), "the other side sees the end");
            T.Check(line.ClosingLost == 1, $"after the first closing packet was lost: {line.ClosingLost}");
            T.Check(heard == 1, $"and has heard why before: {heard} times");
            T.Check(Wait.End(stop, BusyMs), "the one who leaves is not held up");
        }

        // The confirmation comes late or never: whoever leaves goes on once its patience is over (Goodbye.WaitMs).
        [Test(Waits = true)]
        private static void AGoodbyeThatNobodyConfirmsHoldsNobodyUp()
        {
            using var host = Host("", 1, out int port);
            using var line = new LossyLine(port);
            using var guest = new End("").Dial(line.Port);
            T.Check(Wait.Take(host.Connected, out _, BusyMs) && guest.GetsIn(out _, BusyMs), "connected");
            var patience = new Patience();
            guest.Net.GoodbyeClock = () => patience.Ms;
            line.LoseToHost = true;
            line.LoseToGuest = true;
            var stop = new Thread(() => { guest.Net.Broadcast(MsgType.Leave, new byte[0], DeliveryMode.ReliableOrdered); guest.Net.Stop(); });
            stop.Start();
            T.Check(Wait.End(stop, BusyMs), "the one who leaves is not held up");
        }

        [Test(Waits = true)]
        private static void WhoOnlyStopsSaysNoGoodbye()
        {
            using var host = Host("", 1, out int port);
            using var guest = new End("").Dial(port);
            T.Check(guest.GetsIn(out _, BusyMs), "connected");
            var gone = new BlockingCollection<bool>();
            host.Net.OnPeerDisconnected = (c, unexpected) => gone.Add(unexpected);
            guest.Net.Stop();
            T.Check(Wait.Take(gone, out bool lost, BusyMs) && lost, "a line that was lost");
            T.Check(!host.Messages.Any(m => Goodbye.Is(m.Type)), "no goodbye");
        }

        // Nobody dialed takes 5 s to notice, on a computer with nothing else to do.
        private const int BusyMs = 30000;

        private static string Refused(int port, string password, string what)
        {
            using var guest = new End(password).Dial(port);
            T.Check(Wait.Take(guest.Failed, out var why, BusyMs), what + ": fails");
            T.Check(guest.Connected.Count == 0, what + ": never connected");
            return why ?? "";
        }

        // The receiver never sends anything itself, and its confirmations for more than a full
        // window of 64 packets are lost. Everything must still arrive once the line is good again.
        private static void SurvivesLostConfirmations(bool toHost, DeliveryMode delivery, int size)
        {
            string what = $"{(toHost ? "guest->host" : "host->guest")}, {delivery}, {size} bytes";
            using var host = Host("", 3, out int port);
            using var line = new LossyLine(port);
            using var guest = new End("").Dial(line.Port);
            T.Check(guest.GetsIn(out _, BusyMs), what + ": connects");
            T.Check(Wait.Take(host.Connected, out int conn, BusyMs), what + ": host sees it");
            host.Joined[conn] = true;
            var (from, to) = toHost ? (guest, host) : (host, guest);

            if (toHost) line.LoseToGuest = true; else line.LoseToHost = true;
            for (int i = 0; i < 150; i++)
            {
                var data = new byte[size];
                data[0] = (byte)i;
                from.Net.Send(toHost ? 0 : conn, MsgType.LayoutData, data, delivery);
            }
            Thread.Sleep(1500);
            T.Check(to.Messages.Count < 150, what + ": the loss blocked nothing, the test proves nothing");
            line.LoseToGuest = line.LoseToHost = false;

            for (int i = 0; i < 150; i++)
            {
                bool got = Wait.Take(to.Messages, out var m, BusyMs);
                T.Check(got && m.Data[0] == (byte)i, $"{what}: message {i} " + (got ? "out of order" : "never arrived"));
                if (!got) return;
            }
            // The last confirmations may still be on their way.
            T.Check(Wait.Until(() => host.Net.ReliableQueueDepth + guest.Net.ReliableQueueDepth < 10, 5000), what + ": queues drain");
        }

        [Test(Waits = true)]
        private static void LostConfirmationsDoNotBlockGuestToHost() =>
            SurvivesLostConfirmations(true, DeliveryMode.ReliableOrdered, 25);

        [Test(Waits = true)]
        private static void LostConfirmationsDoNotBlockHostToGuest() =>
            SurvivesLostConfirmations(false, DeliveryMode.ReliableOrdered, 25);

        [Test(Waits = true)]
        private static void LostConfirmationsDoNotBlockOversizedState() =>
            SurvivesLostConfirmations(false, DeliveryMode.Unreliable, 1300);

        // A new connection does not take a packet of more than about 500 bytes yet: LiteNetLib threw, and the message was gone.
        [Test]
        private static void ALargeMessageRightAfterJoiningArrives()
        {
            using var host = Host("", 3, out int port);
            using var guest = new End("").Dial(port);
            T.Check(Wait.Take(host.Connected, out int conn, BusyMs) && guest.GetsIn(out _, BusyMs), "connected");
            Plugin.Log.Drain();
            foreach (int size in new[] { 500, 507, 508, 840, 1199, 1200 })
            {
                host.Net.Send(conn, MsgType.HitNumbers, new byte[size], DeliveryMode.Unreliable);
                T.Check(Wait.Take(guest.Messages, out var m, BusyMs) && m.Type == MsgType.HitNumbers && m.Data.Length == size, size + " bytes");
            }
            foreach (var line in Plugin.Log.Drain()) T.Check(!line.Contains("Send error"), line);
        }

        // The enemies' positions keep to what the line takes, so that none of them waits behind a lost event.
        [Test]
        private static void EnemyMessagesFitOnePacketOfANewLine()
        {
            using var host = Host("", 3, out int port);
            T.Equal(1199, host.Net.UnreliableRoom, "with nobody there");
            using var guest = new End("").Dial(port);
            T.Check(Wait.Take(host.Connected, out int conn, BusyMs) && guest.GetsIn(out _, BusyMs), "connected");
            int room = host.Net.UnreliableRoom; // grows while LiteNetLib tries larger packets
            T.Check(room >= EnemyWire.LeastMessage && room <= 1199, "room " + room);
            var enemies = Enumerable.Range(0, 120).Select(i => new EnemyStateEntry { Id = (ushort)i, X = i, State = "Attack", AgeMs = 5 }).ToList();
            foreach (byte[] message in EnemyWire.WriteState(1, enemies, room))
            {
                T.Check(message.Length <= room, $"{message.Length} bytes of {room}");
                host.Net.Send(conn, MsgType.EnemyState, message, DeliveryMode.Unreliable);
                T.Equal(0, host.Net.ReliableQueueDepth, "none goes the reliable way");
                T.Check(Wait.Take(guest.Messages, out var m, BusyMs) && m.Data.SequenceEqual(message), "it arrives");
            }
        }

        // Left alone, the library's thread sends every 15 ms. Timed where the packet leaves: the other end looks for messages once in a tick of its clock.
        [Test]
        private static void WhatIsWokenGoesOutAtOnce()
        {
            using (var host = Host("", 1, out int port))
            using (var line = new LossyLine(port))
            using (var guest = new End("").Dial(line.Port))
            {
                T.Check(guest.GetsIn(out int toHost, BusyMs), "connected");
                byte[] mark = System.Text.Encoding.ASCII.GetBytes("a mark that nothing else has");
                var left = new BlockingCollection<long>();
                line.ToHost = data =>
                {
                    if (System.Text.Encoding.ASCII.GetString(data).Contains("a mark that")) left.Add(System.Diagnostics.Stopwatch.GetTimestamp());
                };
                double Middle(bool wakes)
                {
                    var took = new System.Collections.Generic.List<double>();
                    for (int i = 0; i < 40; i++)
                    {
                        // Not a sleep of that length: it ends with a tick of the clock, as the library's own does, and then nothing waits.
                        Thread.Sleep(1);
                        long begun = System.Diagnostics.Stopwatch.GetTimestamp(), from;
                        do from = System.Diagnostics.Stopwatch.GetTimestamp();
                        while ((from - begun) * 1000.0 / System.Diagnostics.Stopwatch.Frequency < i * 7 % 15);
                        guest.Net.Send(toHost, MsgType.Ping, mark, DeliveryMode.Unreliable);
                        if (wakes) guest.Net.Wake();
                        if (!Wait.Take(left, out long at, BusyMs)) { T.Check(false, "leaves"); return 0; }
                        took.Add((at - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                    }
                    took.Sort();
                    return took[took.Count / 2];
                }
                // Before every other program, and up to three times: without the waking it is no sooner in any of them.
                double alone = 0, woken = 0;
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                var ordinary = process.PriorityClass;
                process.PriorityClass = System.Diagnostics.ProcessPriorityClass.High;
                try
                {
                    for (int i = 0; i < 3 && woken >= alone / 2; i++) { alone = Middle(false); woken = Middle(true); }
                }
                finally { process.PriorityClass = ordinary; }
                T.Check(woken < alone / 2, $"no sooner: {woken:F1} ms, left alone {alone:F1} ms");
            }
        }

        [Test]
        private static void PasswordDecides()
        {
            using var host = Host("secret", 3, out int port);
            Joins(host, port, "secret", "right password");
            T.Equal(Handshake.RejectText(Handshake.RejectPassword, true), Refused(port, "wrong", "wrong password"), "text");
            T.Equal(Handshake.RejectText(Handshake.RejectPassword, false), Refused(port, "", "no password"), "text");
            T.Check(host.Connected.Count == 0, "host never saw the refused ones");
            foreach (var line in Plugin.Log.Drain()) T.Check(!line.Contains("secret") && !line.Contains("wol-mp"), "password in the log: " + line);
        }

        // A host with 1.1.0: it takes only its own key and says nothing to any other.
        [Test]
        private static void AHostWithTheFirstVersionAndAPasswordOfOurs()
        {
            var news = new LiteNetLib.EventBasedNetListener();
            news.ConnectionRequestEvent += request => request.AcceptIfKey("wol-mp");
            var old = new LiteNetLib.NetManager(news) { UnsyncedEvents = true };
            T.Check(old.Start(IPAddress.Loopback, IPAddress.IPv6Loopback, 0), "hosts");
            try
            {
                string why = Refused(old.LocalPort, "secret", "a password that it does not have");
                T.Equal(Handshake.RefusalText(new byte[0], true, "1.9.0"), why, "text");
                T.Check(why.Contains("same version of the mod"), why);
            }
            finally { old.Stop(); }
        }

        [Test]
        private static void OpenGameTakesEveryone()
        {
            using var host = Host("", 3, out int port);
            Joins(host, port, "", "no password");
            Joins(host, port, "left over", "guest still has one entered");
        }

        [Test]
        private static void FullGameSaysSo()
        {
            using var host = Host("", 1, out int port);
            using var first = new End("").Dial(port);
            T.Check(Wait.Take(host.Connected, out int conn, BusyMs), "first connects");
            host.Joined[conn] = true;
            T.Equal(Handshake.RejectText(Handshake.RejectFull, false), Refused(port, "", "second"), "text");
        }

        [Test]
        private static void ThoseWhoHaveNotJoinedDoNotFillTheGame()
        {
            using var host = Host("", 1, out int port);
            using var stranger = new End("").Dial(port);
            T.Check(Wait.Take(host.Connected, out _, BusyMs), "stranger connects and stays silent");
            Joins(host, port, "", "friend");
        }

        [Test(Waits = true)]
        private static void UnjoinedConnectionsAreLimitedAndAWaitingFriendGetsIn()
        {
            using var host = Host("", 3, out int port);
            var strangers = new System.Collections.Generic.List<End>();
            try
            {
                for (int i = 0; i < 12; i++) strangers.Add(new End("").Dial(port)); // all at once
                // As long as a busy computer needs; then a moment more, in which too many would show.
                Wait.Until(() => host.Connected.Count >= PendingLimit.PerAddress
                    && strangers.FindAll(s => s.Connected.Count > 0).Count >= PendingLimit.PerAddress, 20000);
                Thread.Sleep(1500);
                T.Equal(PendingLimit.PerAddress, host.Connected.Count, "connections from one address");

                using var friend = new End("");
                foreach (var s in strangers) if (s.Connected.Count == 0) s.Dispose();
                friend.Dial(port);
                Thread.Sleep(700);
                T.Equal(0, friend.Connected.Count, "friend has to wait");
                while (host.Connected.TryTake(out int conn)) host.Net.Disconnect(conn); // what NetManager does after 3 s
                T.Check(friend.GetsIn(out _, 20000), "friend gets in without dialing again");
            }
            finally { foreach (var s in strangers) s.Dispose(); }
        }

        [Test(Waits = true)]
        private static void WhoGuessesThePasswordHasToWait()
        {
            using var host = Host("secret", 3, out int port);
            TcpTransportTests.HoldClock(host.Net);
            for (int i = 0; i < 5; i++) T.Check(Refused(port, "guess" + i, "guess").StartsWith("Wrong password"), "guess " + i + " answered");
            foreach (string password in new[] { "secret", "guess" }) // the same answer, right or wrong
                T.Check(Refused(port, password, "6th try").StartsWith("Too many wrong passwords. Wait "), "told to wait: " + password);
            T.Equal(0, host.Connected.Count, "connections");
        }

        // The library repeats a request every 0.5 s until the answer is there. The host has answered the first one by then and forgotten it, and
        // took each repeat for one more wrong password: this test's own fifth was once refused on a busy computer (2026-12-28).
        [Test(Waits = true)]
        private static void ARepeatedRequestIsOneGuess()
        {
            using var host = Host("secret", 3, out int port);
            TcpTransportTests.HoldClock(host.Net);
            using var line = new LossyLine(port);
            for (int i = 0; i < 5; i++)
            {
                T.Check(Refused(line.Port, "guess" + i, "guess").StartsWith("Wrong password"), "guess " + i + " answered");
                for (int again = 0; again < 3; again++) line.AskAgain();
            }
            T.Check(Refused(line.Port, "secret", "6th try").StartsWith("Too many wrong passwords. Wait "), "five guesses are five");
        }

        [Test]
        private static void EachGuestReachesTheHostFromAPortOfItsOwn()
        {
            using var host = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var line = new LossyLine(((IPEndPoint)host.Client.LocalEndPoint!).Port);
            var ports = new List<int>();
            using var one = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            using var other = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            foreach (var guest in new[] { one, other, one })
            {
                guest.Send(new byte[] { 1 }, 1, new IPEndPoint(IPAddress.Loopback, line.Port));
                T.Check(Wait.Until(() => host.Available > 0, BusyMs), "it arrives");
                var from = new IPEndPoint(IPAddress.Any, 0);
                host.Receive(ref from);
                ports.Add(from.Port);
            }
            T.Check(ports[0] != ports[1] && ports[0] == ports[2], "ports: " + string.Join(" ", ports));
        }

        [Test(Waits = true)]
        private static void WhoMistypesOnASlowLineMayTryAgain()
        {
            using var host = Host("secret", 3, out int port);
            TcpTransportTests.HoldClock(host.Net);
            using var line = new LossyLine(port) { LateToGuestMs = 700 };
            for (int i = 0; i < 3; i++) T.Check(Refused(line.Port, "typo" + i, "typo").StartsWith("Wrong password"), "typo " + i + " answered");
            T.Check(line.Answers > 6, "the library did repeat its requests: " + line.Answers); // two of each without that
            using var guest = new End("secret").Dial(line.Port);
            T.Check(guest.GetsIn(out _, BusyMs), "the right password then: " + string.Join(" ", guest.Failed));
        }

        // One socket, so the same address and port: only the same password again is a repeat.
        [Test(Waits = true)]
        private static void AnotherPasswordFromTheSamePortIsAnotherGuess()
        {
            using var host = Host("secret", 3, out int port);
            TcpTransportTests.HoldClock(host.Net);
            using var guesser = new Stranger("127.0.0.1", port, "guess0", proves: true);
            for (int i = 0; i < 7; i++)
            {
                if (i > 0) guesser.Ask(port, i == 5 ? "secret" : "guess" + i);
                Until(() => guesser.Answer != null, "answer " + i);
                T.Equal(i < 5 ? Handshake.RejectPassword : Handshake.RejectWait, guesser.Answer![0], "answer " + i);
            }
            T.Equal(0, host.Connected.Count, "connections");
        }

        // The library alone, as somebody would use it who has not got the mod. Its address can be any of 127.x.x.x.
        private sealed class Stranger : IDisposable
        {
            private readonly LiteNetLib.NetManager _net;
            private readonly LiteNetLib.EventBasedNetListener _news = new LiteNetLib.EventBasedNetListener();
            public volatile LiteNetLib.NetPeer? Peer;
            public volatile byte[]? Answer;

            private string _password;

            public void Ask(int port, string password)
            {
                Answer = null;
                _password = password;
                _net.Connect("127.0.0.1", port, Handshake.ConnectKey(password));
            }

            public Stranger(string address, int port, string password, bool proves)
            {
                _password = password;
                _news.PeerConnectedEvent += p => Peer = p;
                _news.PeerDisconnectedEvent += (p, info) =>
                {
                    Peer = null;
                    byte[] answer = info.AdditionalData != null && !info.AdditionalData.IsNull ? info.AdditionalData.GetRemainingBytes() : new byte[0];
                    if (proves && answer.Length > 1 && answer[0] == Handshake.RejectProve)
                    {
                        var again = LiteNetLib.Utils.NetDataWriter.FromString(Handshake.ConnectKey(_password));
                        again.Put(answer, 1, answer.Length - 1);
                        _net!.Connect(p.EndPoint, again);
                    }
                    else Answer = answer;
                };
                _net = new LiteNetLib.NetManager(_news) { UnsyncedEvents = true };
                _net.Start(IPAddress.Parse(address), IPAddress.IPv6Loopback, 0);
                _net.Connect("127.0.0.1", port, Handshake.ConnectKey(password));
            }

            public void Dispose() => _net.Stop();
        }

        private static void Until(Func<bool> done, string what)
        {
            T.Check(Wait.Until(done, 20000), what);
        }

        // ISSUES 163, 170: who writes a false address on a packet never reads the answer.
        [Test(Waits = true)]
        private static void WithoutProofOfItsAddressARequestCountsForNothing()
        {
            using var host = Host("secret", 3, out int port);
            for (int i = 0; i < 8; i++)
            {
                using var forged = new Stranger("127.0.0.1", port, i == 7 ? "secret" : "guess", proves: false);
                Until(() => forged.Answer != null, "answer " + i);
                T.Check(forged.Answer!.Length == 9 && forged.Answer[0] == Handshake.RejectProve, "asked for proof " + i);
            }
            T.Equal(0, host.Connected.Count, "connections");
            Joins(host, port, "secret", "the owner of the address is not blocked");
        }

        // ISSUES 163
        [Test(Waits = true)]
        private static void StrangersFromSeveralAddressesDoNotKeepAFriendOut()
        {
            using var host = Host("", 3, out int port);
            var gone = new BlockingCollection<int>();
            host.Net.OnPeerDisconnected = (c, _) => gone.Add(c);
            var strangers = new System.Collections.Generic.List<Stranger>();
            try
            {
                for (int i = 0; i < PendingLimit.Total; i++)
                {
                    strangers.Add(new Stranger("127.0.0." + (2 + i / PendingLimit.PerAddress), port, "", proves: true));
                    T.Check(Wait.Take(host.Connected, out _, 20000), "stranger " + i);
                }
                using var friend = new End("").Dial(port);
                T.Check(friend.GetsIn(out _, 20000), "the friend connects");
                T.Check(Wait.Take(gone, out int conn, 20000) && conn == 0, "the oldest stranger had to go");
                T.Equal(0, gone.Count, "others that had to go");
            }
            finally { foreach (var s in strangers) s.Dispose(); }
        }

        // ISSUES 163: a message in more parts than any guest's has. Nothing of it arrives, and what follows does.
        [Test(Waits = true)]
        private static void AMessageInTooManyPartsIsNotPutTogether()
        {
            using var host = Host("", 3, out int port);
            using var stranger = new Stranger("127.0.0.1", port, "", proves: true);
            Until(() => stranger.Peer != null, "connected");
            var largest = new byte[1 + MsgPolicy.HostInboundMax];
            for (int i = 0; i < largest.Length; i++) largest[i] = (byte)i;
            largest[0] = (byte)MsgType.PlayerConfig;
            for (int i = 0; i < 40; i++) stranger.Peer!.Send(largest, LiteNetLib.DeliveryMethod.ReliableOrdered); // more than 16 in a row
            var huge = new byte[200000];
            for (int i = 0; i < huge.Length; i++) huge[i] = (byte)MsgType.LootEvent;
            stranger.Peer!.Send(huge, LiteNetLib.DeliveryMethod.ReliableOrdered);
            stranger.Peer!.Send(new[] { (byte)MsgType.Leave }, LiteNetLib.DeliveryMethod.ReliableOrdered);

            for (int i = 0; i < 40; i++)
            {
                T.Check(Wait.Take(host.Messages, out var m, 20000) && m.Type == MsgType.PlayerConfig && m.Data.Length == MsgPolicy.HostInboundMax, "message " + i);
                for (int k = 0; k < m.Data.Length; k++) if (m.Data[k] != (byte)(k + 1)) { T.Check(false, $"byte {k} of message {i}"); break; }
            }
            int parts = 0;
            while (Wait.Take(host.Messages, out var m, 20000) && m.Type != MsgType.Leave)
            {
                parts++;
                T.Check((byte)m.Type == 0xFF && m.Data.Length < 1500, $"part {parts}: {m.Type}, {m.Data.Length} bytes");
            }
            T.Check(parts > MsgPolicy.HostInboundMax / 1024 && host.Messages.Count == 0, $"{parts} parts, then the next message");
        }

        [Test(Waits = true)]
        private static void NobodyThere()
        {
            // Kept, so that no other test's host gets this port meanwhile.
            using var silent = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            T.Equal(ConnectText.NoAnswer, Refused(((IPEndPoint)silent.Client.LocalEndPoint!).Port, "", "no host"), "text");
        }

        [Test]
        private static void PortInUseIsReported()
        {
            using var host = Host("", 1, out int port);
            using var second = new End("");
            second.Net.StartHost(port, 1);
            T.Check(Wait.Take(second.Failed, out var why, BusyMs) && why == ConnectText.CannotHost, "second host is told");
        }
    }
}
