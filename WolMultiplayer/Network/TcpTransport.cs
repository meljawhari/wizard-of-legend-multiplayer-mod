using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace WolMultiplayer.Network
{
    // Multi-peer TCP transport: framed [1-byte MsgType][4-byte len][payload], one
    // accept loop + one read thread and send lock PER CLIENT. DeliveryMode ignored
    // (a TCP stream is always reliable+ordered). connIds are incrementing ints.
    internal sealed class TcpTransport : ITransport
    {
        private sealed class TcpPeer
        {
            public readonly int ConnId;
            public readonly TcpClient Client;
            public readonly IPEndPoint Remote; // still known after the socket is closed
            public readonly object SendLock = new object();
            public volatile bool Leaving; // has said goodbye and only waits for the other side to close
            private int _closed;

            public TcpPeer(int connId, TcpClient client)
            { ConnId = connId; Client = client; Remote = (IPEndPoint)client.Client.RemoteEndPoint; }

            public bool Connected => Thread.VolatileRead(ref _closed) == 0;

            // True for exactly one caller: that one reports the disconnect.
            public bool Close()
            {
                if (Interlocked.Exchange(ref _closed, 1) != 0) return false;
                try { Client.Client.Shutdown(SocketShutdown.Both); } catch { }
                try { Client.Close(); } catch { }
                return true;
            }
        }

        // World data from the host can be large; a guest never sends more than MsgPolicy.HostInboundMax.
        private const int MaxFrameFromHost = 16 * 1024 * 1024;
        private const int MaxFrameFromGuest = 4096;
        // Room for what a peer has not taken yet, minutes of an ordinary session. A peer that lets it fill up does not
        // read, and is dropped at once: waiting for it would hold the caller (the game's main thread).
        private const int SendBufferBytes = 4 * 1024 * 1024;
        // For a frame that the system does not take whole. One that stops in the middle of a frame must not hold a thread.
        private const int SendTimeoutMs = 2000;
        private const int ConnectTimeoutMs = 5000; // the system's own is over 20 s
        private const int FrameTimeoutMs = 10000;

        private TcpListener? _listener;
        private TcpPeer? _clientPeer;              // client-side single connection
        private readonly List<TcpPeer> _peers = new List<TcpPeer>(); // host-side; also guards _running changes
        private int _nextConnId;
        // Host. The password itself is checked by NetManager; its refusals pass through Send.
        private readonly PasswordGuard<IPAddress> _passwordGuard = new PasswordGuard<IPAddress>(); // its own lock
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private int _maxInboundFrame = MaxFrameFromHost;
        private volatile bool _running;

        // Only the unit tests ask.
        public bool IsConnected
        {
            get
            {
                lock (_peers) { if (_peers.Count > 0) return true; }
                return _clientPeer != null && _clientPeer.Connected;
            }
        }

        public Action<int>? OnPeerConnected { get; set; }
        public Action<int, bool>? OnPeerDisconnected { get; set; }
        public Action<string>? OnConnectFailed { get; set; }
        public Action<int, MsgType, byte[]>? OnMessage { get; set; }
        public Func<int, bool>? IsJoined { get; set; }

        public void StartHost(int port, int maxRemotePeers)
        {
            // Whether the game is full is decided by NetManager when the Hello arrives, so that the
            // guest is told so. Here only those who have not joined are limited, see Admit.
            _maxInboundFrame = MaxFrameFromGuest;
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();
            _running = true;
            Plugin.Log.LogInfo($"[Net/TCP] Hosting on port {port}, capacity {maxRemotePeers} peers...");
            var listener = _listener;
            NetThread.Start("WolNet-TCP-Accept", () => AcceptLoop(listener));
        }

        public void StartClient(JoinTarget target)
        {
            if (target.Kind == JoinKind.SteamHost)
            {
                Plugin.Log.LogError($"[Net/TCP] Cannot dial {target.Describe()} over TCP");
                OnConnectFailed?.Invoke(ConnectText.NotSupported);
                return;
            }
            _running = true;
            NetThread.Start("WolNet-Client", () => ClientLoop(target));
        }

        // ------- Host: accept thread -------
        private void AcceptLoop(TcpListener listener)
        {
            while (_running)
            {
                TcpClient? client = null;
                try
                {
                    client = listener.AcceptTcpClient();
                    Admit(client);
                }
                catch (Exception e)
                {
                    // Also reached when a dialer is gone again before it was accepted: keep listening.
                    try { client?.Close(); } catch { }
                    if (!_running) break;
                    ThrottledLog.Warn("tcp-accept", $"[Net/TCP] Accept failed: {e.Message}");
                    Thread.Sleep(10);
                }
            }
            Plugin.Log.LogInfo("[Net/TCP] Accept loop exited.");
        }

        private void Admit(TcpClient client)
        {
            Prepare(client);
            var peer = new TcpPeer(_nextConnId, client);
            _nextConnId = (_nextConnId + 1) % SteamTransport.FirstConnId; // the numbers from there on are Steam's
            TcpPeer[] others;
            lock (_peers) others = _peers.ToArray();
            var waiting = new List<TcpPeer>(); // oldest first, like _peers
            foreach (var p in others)
                if (IsJoined == null || !IsJoined(p.ConnId)) waiting.Add(p);
            if (!PendingLimit.Allows(waiting.ConvertAll(p => p.Remote.Address), peer.Remote.Address, out int giveUp))
            {
                peer.Close();
                ThrottledLog.Warn("tcp-pending", $"[Net/TCP] Closed {peer.Remote}: too many connections that have not joined.");
                return;
            }
            if (giveUp >= 0) RemovePeer(waiting[giveUp], unexpected: true);
            bool stopped;
            lock (_peers)
            {
                stopped = !_running;
                if (!stopped) _peers.Add(peer); // only this thread adds
            }
            if (stopped) { peer.Close(); return; }
            ThrottledLog.Info("tcp-peer", $"[Net/TCP] Peer connId={peer.ConnId} connected from {peer.Remote}.", burst: 5);
            // Reported before the first read, so no message can overtake it.
            OnPeerConnected?.Invoke(peer.ConnId);
            NetThread.Start("WolNet-TCP-Read" + peer.ConnId, () => ReadLoop(peer));
        }

        private static void Prepare(TcpClient client)
        {
            client.NoDelay = true;
            client.SendTimeout = SendTimeoutMs;
            client.SendBufferSize = SendBufferBytes;
        }

        // ------- Client thread -------
        private void ClientLoop(JoinTarget target)
        {
            Plugin.Log.LogInfo($"[Net/TCP] Connecting to {target.Describe()}...");
            var client = new TcpClient();
            try
            {
                Dial(client, target);
                Prepare(client);
            }
            catch (Exception e)
            {
                try { client.Close(); } catch { }
                if (!_running) return;
                Plugin.Log.LogError($"[Net/TCP] Could not connect: {e.Message}");
                OnConnectFailed?.Invoke(ConnectText.NoAnswer);
                return;
            }

            var peer = new TcpPeer(0, client);
            bool stopped;
            lock (_peers)
            {
                stopped = !_running; // cancelled while dialing
                if (!stopped) _clientPeer = peer;
            }
            if (stopped) { peer.Close(); return; }
            Plugin.Log.LogInfo("[Net/TCP] Connected to host.");
            OnPeerConnected?.Invoke(0);
            ReadLoop(peer);
        }

        // On a thread of its own. BeginConnect takes one of the pool, which the whole game shares: while that was held up, a host that was there had "no answer".
        private static void Dial(TcpClient client, JoinTarget target)
        {
            Exception? failed = null;
            var ended = new ManualResetEvent(false); // not disposed: a dial that comes to its end after the limit still sets it
            NetThread.Start("WolNet-Dial", () =>
            {
                try { client.Connect(target.Address, target.Port); }
                catch (Exception e) { failed = e; } // also: closed after the limit
                finally { ended.Set(); }
            });
            if (!ended.WaitOne(ConnectTimeoutMs, false)) throw new TimeoutException($"no answer within {ConnectTimeoutMs / 1000}s");
            if (failed != null) throw failed;
        }

        // ------- Read loop (one per connection) -------
        private void ReadLoop(TcpPeer peer)
        {
            byte[] typeBuf = new byte[1];
            byte[] lenBuf = new byte[4];
            try
            {
                Socket sock = peer.Client.Client;
                while (peer.Connected)
                {
                    sock.ReceiveTimeout = 0; // silence between messages is NetManager's business
                    ReceiveExact(sock, typeBuf, 1);
                    sock.ReceiveTimeout = FrameTimeoutMs;
                    ReceiveExact(sock, lenBuf, 4);
                    int length = BitConverter.ToInt32(lenBuf, 0);
                    if (length < 0 || length > _maxInboundFrame)
                        throw new InvalidDataException($"frame length {length} for msg 0x{typeBuf[0]:X2}");
                    byte[] data = new byte[length];
                    ReceiveExact(sock, data, length);

                    if (peer.Leaving) continue;
                    if (typeBuf[0] == (byte)MsgType.Hello && ToldToWait(peer)) continue;
                    OnMessage?.Invoke(peer.ConnId, (MsgType)typeBuf[0], data);
                }
            }
            catch (Exception e) { Drop(peer, "Read error", e); }
        }

        // Host: this address has guessed too often. Its request to join is not looked at.
        private bool ToldToWait(TcpPeer peer)
        {
            byte[] refusal;
            lock (_passwordGuard)
            {
                long now = _clock.ElapsedMilliseconds;
                if (!_passwordGuard.IsBlocked(peer.Remote.Address, now)) return false;
                refusal = _passwordGuard.Refusal(peer.Remote.Address, now);
            }
            Send(peer.ConnId, MsgType.Reject, refusal, DeliveryMode.ReliableOrdered);
            return true;
        }

        private void Drop(TcpPeer peer, string what, Exception e)
        {
            if (peer.Leaving) { peer.Close(); return; } // the other side has read everything
            if (!peer.Connected) return; // closed on purpose
            ThrottledLog.Warn("tcp-drop", $"[Net/TCP] {what} (connId={peer.ConnId}): {e.Message}", burst: 5);
            RemovePeer(peer, unexpected: true);
        }

        private void RemovePeer(TcpPeer peer, bool unexpected)
        {
            if (!peer.Close()) return;
            lock (_peers) { _peers.Remove(peer); }
            OnPeerDisconnected?.Invoke(peer.ConnId, unexpected);
        }

        public bool LineIsUp(int connId) => false; // the other side's thread answers, see Standstill

        public void Send(int connId, MsgType type, byte[] data, DeliveryMode delivery)
        {
            TcpPeer? peer = FindPeer(connId);
            if (peer == null || !peer.Connected) return;
            if (Goodbye.Is(type)) _goodbye = true; // here: the host says it to each guest by itself
            if (type == MsgType.Reject && data.Length > 0 && data[0] == Handshake.RejectPassword)
            {
                lock (_passwordGuard)
                {
                    long now = _clock.ElapsedMilliseconds;
                    if (!_passwordGuard.CountWrong(peer.Remote.Address, now)) data = _passwordGuard.Refusal(peer.Remote.Address, now);
                }
            }

            var frame = new byte[5 + data.Length];
            frame[0] = (byte)type;
            BitConverter.GetBytes(data.Length).CopyTo(frame, 1);
            data.CopyTo(frame, 5);

            Exception? error = null;
            lock (peer.SendLock)
            {
                try
                {
                    var sock = peer.Client.Client;
                    if (!sock.Poll(0, SelectMode.SelectWrite)) throw new IOException("the other side does not read");
                    for (int sent = 0; sent < frame.Length;)
                        sent += sock.Send(frame, sent, frame.Length - sent, SocketFlags.None);
                }
                // The stream may now end in half a frame, so the connection is unusable.
                catch (Exception e) { error = e; }
            }
            if (error != null) Drop(peer, "Send error", error);
        }

        private volatile bool _goodbye; // was sent

        public void Broadcast(MsgType type, byte[] data, DeliveryMode delivery)
        {
            // _peers is the host's list; a client only has _clientPeer.
            TcpPeer? cli = _clientPeer;
            if (cli != null) { Send(cli.ConnId, type, data, delivery); return; }

            TcpPeer[] snapshot;
            lock (_peers) { snapshot = _peers.ToArray(); }
            foreach (var p in snapshot) Send(p.ConnId, type, data, delivery);
        }

        public void Disconnect(int connId)
        {
            TcpPeer? peer = FindPeer(connId);
            if (peer != null) RemovePeer(peer, unexpected: false);
        }

        private TcpPeer? FindPeer(int connId)
        {
            TcpPeer? cli = _clientPeer;
            if (cli != null) return cli.ConnId == connId ? cli : null;
            lock (_peers)
            {
                foreach (var p in _peers) if (p.ConnId == connId) return p;
            }
            return null;
        }

        public int ReliableQueueDepth => 0; // the OS socket buffer hides its backlog
        public int UnreliableRoom => int.MaxValue; // everything goes one way

        public void Stop()
        {
            var all = new List<TcpPeer>();
            lock (_peers)
            {
                _running = false;
                all.AddRange(_peers);
                _peers.Clear();
                if (_clientPeer != null) all.Add(_clientPeer);
                _clientPeer = null;
            }
            try { _listener?.Stop(); } catch { }
            _listener = null;
            if (_goodbye) LetThemRead(all);
            foreach (var p in all) p.Close();
        }

        // Closing while the other side still sends resets the connection, and what it has not read yet is gone, the goodbye with it.
        private void LetThemRead(List<TcpPeer> all)
        {
            foreach (var p in all)
            {
                p.Leaving = true;
                try { p.Client.Client.Shutdown(SocketShutdown.Send); } catch { p.Close(); }
            }
            long until = _clock.ElapsedMilliseconds + Goodbye.WaitMs;
            while (all.Exists(p => p.Connected) && _clock.ElapsedMilliseconds < until) Thread.Sleep(5);
        }

        private static void ReceiveExact(Socket sock, byte[] buf, int count)
        {
            int received = 0;
            while (received < count)
            {
                int n = sock.Receive(buf, received, count - received, SocketFlags.None);
                if (n == 0) throw new IOException("Connection closed by remote.");
                received += n;
            }
        }
    }
}
