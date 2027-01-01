using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using LiteNetLib;
using LiteNetLib.Utils;
using LNetManager = LiteNetLib.NetManager; // avoid clash with our NetManager

namespace WolMultiplayer.Network
{
    // Reliable-UDP transport on LiteNetLib (0.9.5.2, net35 build). The HOST accepts
    // up to maxRemotePeers key-checked clients (LiteNetLib is natively multi-peer);
    // a client has exactly one implicit connection. Wire = [1-byte MsgType][payload].
    //
    // Delivery: ReliableOrdered -> DeliveryMethod.ReliableOrdered; Unreliable ->
    // DeliveryMethod.Unreliable (oversized unreliable goes ReliableOrdered rather than
    // throwing TooBigPacketException). ReliableOrdered is the only reliable channel in use,
    // so SendKeepAlives has just that one to look after.
    internal sealed class UdpTransport : ITransport
    {
        private const int UnreliableSafeLimit = 1200;
        private const int MaxProofs = 3; // one is enough unless it ran out on the way

        private LNetManager? _net;
        private EventBasedNetListener? _listener;
        private readonly Dictionary<NetPeer, int> _peerIds = new Dictionary<NetPeer, int>();
        private readonly Dictionary<int, NetPeer> _peersById = new Dictionary<int, NetPeer>();
        private int _nextConnId;
        private Thread? _pollThread;
        private volatile bool _running;
        private bool _isHost;
        private int _remoteCapacity = 1;

        // Set by NetManager before Start*. Host: what guests must know. Guest: what to present.
        public string Password { get; set; } = "";
        private readonly PasswordGuard<IPAddress> _passwordGuard = new PasswordGuard<IPAddress>(); // poll thread only
        private readonly AddressProof _proof = new AddressProof(); // poll thread only
        private int _proofs; // guest: how often the host asked for one
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        public Action<int>? OnPeerConnected { get; set; }
        public Action<int, bool>? OnPeerDisconnected { get; set; }
        public Action<string>? OnConnectFailed { get; set; }
        public Action<int, MsgType, byte[]>? OnMessage { get; set; }
        // Teardown grace: wired by NetManager. True when this
        // connId announced a deliberate Leave — its disconnect is logged as an
        // orderly INFO goodbye instead of an anomaly-class warning.
        public Func<int, bool>? IsOrderlyLeave { get; set; }
        public Func<int, bool>? IsJoined { get; set; }

        public void StartHost(int port, int maxRemotePeers)
        {
            _isHost = true;
            _remoteCapacity = maxRemotePeers;
            SetupNet();
            if (!_net!.Start(port))
            {
                Plugin.Log.LogError($"[Net/UDP] Failed to bind port {port}");
                OnConnectFailed?.Invoke(ConnectText.CannotHost);
                return;
            }
            Plugin.Log.LogInfo($"[Net/UDP] Hosting on port {port}, capacity {maxRemotePeers} peers...");
            StartPolling();
        }

        public void StartClient(JoinTarget target)
        {
            _isHost = false;
            if (target.Kind == JoinKind.SteamHost)
            {
                Plugin.Log.LogError($"[Net/UDP] Cannot dial {target.Describe()} over UDP");
                OnConnectFailed?.Invoke(ConnectText.NotSupported);
                return;
            }
            SetupNet();
            if (!_net!.Start()) // ephemeral local port
            {
                Plugin.Log.LogError("[Net/UDP] Failed to start client socket");
                OnConnectFailed?.Invoke(ConnectText.NoAnswer);
                return;
            }
            Plugin.Log.LogInfo($"[Net/UDP] Connecting to {target.Describe()}...");
            _net.Connect(target.Address, target.Port, Handshake.ConnectKey(Password));
            StartPolling();
        }

        private void SetupNet()
        {
            _listener = new EventBasedNetListener();

            _listener.ConnectionRequestEvent += AnswerRequest;

            _listener.PeerConnectedEvent += peer =>
            {
                int connId = Register(peer);
                ThrottledLog.Info("udp-peer", $"[Net/UDP] Peer connId={connId} connected" +
                                              (_isHost ? $" from {peer.EndPoint}." : "."), burst: 5);
                OnPeerConnected?.Invoke(connId);
            };

            _listener.PeerDisconnectedEvent += (peer, info) =>
            {
                int? connId;
                lock (_peerIds)
                {
                    // peer is null when the address could not be resolved.
                    if (peer != null && _peerIds.TryGetValue(peer, out var id))
                    {
                        connId = id;
                        _peerIds.Remove(peer);
                        _peersById.Remove(id);
                    }
                    else connId = null;
                }

                if (connId.HasValue)
                {
                    // Whoever leaves on purpose says so in the closing packet too, see SayGoodbye.
                    byte[] last = LastWord(info);
                    if (last.Length == 1 && Goodbye.Is((MsgType)last[0])) OnMessage?.Invoke(connId.Value, (MsgType)last[0], new byte[0]);
                    // An ANNOUNCED deliberate exit (MsgType.Leave arrived first)
                    // is an orderly goodbye, not an anomaly: INFO without the
                    // reason enum, and wasUnexpected=false downstream. Genuine
                    // drops keep the full warning + reason string.
                    bool orderly = IsOrderlyLeave != null && IsOrderlyLeave(connId.Value);
                    if (orderly)
                        ThrottledLog.Info("udp-left", $"[Net/UDP] Peer connId={connId} departed (orderly goodbye).", burst: 5);
                    else
                        ThrottledLog.Warn("udp-drop", $"[Net/UDP] Peer connId={connId} disconnected: {info.Reason}", burst: 5);
                    OnPeerDisconnected?.Invoke(connId.Value, !orderly);
                }
                else if (!_isHost)
                {
                    byte[] refusal = Refusal(info);
                    if (refusal.Length == 1 + AddressProof.Bytes && refusal[0] == Handshake.RejectProve && _proofs < MaxProofs)
                    {
                        _proofs++;
                        var again = NetDataWriter.FromString(Handshake.ConnectKey(Password));
                        again.Put(refusal, 1, AddressProof.Bytes);
                        _net!.Connect(peer!.EndPoint, again);
                        return;
                    }
                    // Never became a registered peer -> failed client connect.
                    Plugin.Log.LogWarning($"[Net/UDP] Connect failed: {info.Reason}");
                    OnConnectFailed?.Invoke(FailureText(info, refusal));
                }
            };

            _listener.NetworkReceiveEvent += (peer, reader, method) =>
            {
                byte[] raw = reader.GetRemainingBytes(); // returns a COPY (verified) — safe before Recycle
                reader.Recycle();
                if (raw.Length < 1) return;
                int? connId;
                lock (_peerIds) { connId = _peerIds.TryGetValue(peer, out var id) ? id : (int?)null; }
                if (!connId.HasValue) return;
                var type = (MsgType)raw[0];
                byte[] data = new byte[raw.Length - 1];
                if (data.Length > 0) Array.Copy(raw, 1, data, 0, data.Length);
                OnMessage?.Invoke(connId.Value, type, data);
            };

            _net = new LNetManager(_listener, _isHost ? new FragmentGuard() : null)
            {
                DisconnectTimeout = 8000,
                // The library counts a lost ping as a round trip as long as this, and repeats a lost message only after
                // twice its average. At one a second, one lost ping made that more than a second.
                PingInterval = 250,
            };
            _latest = this;
        }

        // LiteNetLib sends on a thread of its own, every 15 ms, so everything waited there for up to 15 ms on either side. News of a blow still waited when a
        // garbage collection stopped all threads for 62 ms, and a friend's dash went on by 2.3 units (relics-duel-4 2026-12-28_02-06-47, 48.0 s).
        private static volatile UdpTransport? _latest; // of this game; tests have several and wake theirs

        /// <summary>What was given to it goes out now. For what cannot wait for the end of the frame, like a blow.</summary>
        internal static void SendNow() => _latest?.Wake();

        /// <summary>The same at the end of a frame. Not in each of a thousand frames a second: the library counts every time it wakes as a millisecond or more,
        /// and would think a quiet line dead too soon.</summary>
        internal static void SendFrame()
        {
            var net = _latest;
            if (net == null) return;
            long now = net._clock.ElapsedMilliseconds;
            if (now - net._sentFrameMs < BetweenFramesMs) return;
            net._sentFrameMs = now;
            net.Wake();
        }

        private const int BetweenFramesMs = 4;
        private long _sentFrameMs; // main thread only

        internal void Wake() => _net?.TriggerUpdate();

        // The host registers a peer when it accepts it, so that a burst of requests can't slip past
        // the limits before the first connect event. Idempotent.
        private int Register(NetPeer peer)
        {
            lock (_peerIds)
            {
                if (_peerIds.TryGetValue(peer, out int connId)) return connId;
                connId = _nextConnId;
                _nextConnId = (_nextConnId + 1) % SteamTransport.FirstConnId; // the numbers from there on are Steam's
                _peerIds[peer] = connId;
                _peersById[connId] = peer;
                return connId;
            }
        }

        // Host: who gets a connection at all. Strangers are refused here, before LiteNetLib gives
        // them a peer, because any peer can make it reserve large amounts of memory
        // (it trusts the fragment count of a packet). That is why this uses RejectForce: plain
        // Reject and AcceptIfKey create a peer even for the refusal. Every path must answer or
        // RejectForce, or the library keeps the request and ignores that address from then on.
        private void AnswerRequest(ConnectionRequest request)
        {
            var from = request.RemoteEndPoint.Address;
            long now = _clock.ElapsedMilliseconds;
            if (!_isHost)
            {
                request.RejectForce(); // sends nothing
                return;
            }

            string key = "";
            byte[] proof = new byte[0];
            try
            {
                key = request.Data.GetString(128);
                proof = request.Data.GetRemainingBytes();
            }
            catch (Exception) { } // malformed
            if (!_proof.IsRight(proof, from, now))
            {
                var ask = new byte[1 + AddressProof.Bytes];
                ask[0] = Handshake.RejectProve;
                _proof.For(from, now).CopyTo(ask, 1);
                request.RejectForce(ask);
                return;
            }
            bool wrong = !Handshake.KeyAccepted(Password, key);
            string attempt = request.RemoteEndPoint.Port + " " + key;
            if (wrong && _passwordGuard.IsRepeat(from, attempt))
            {
                request.RejectForce(new[] { Handshake.RejectPassword }); // the first answer may be lost
                return;
            }
            if (_passwordGuard.IsBlocked(from, now))
            {
                request.RejectForce(_passwordGuard.Refusal(from, now));
                return;
            }
            if (wrong)
            {
                bool answer = _passwordGuard.CountWrong(from, now, attempt);
                ThrottledLog.Warn("udp-password", $"[Net/UDP] Refused {request.RemoteEndPoint}: wrong password.");
                request.RejectForce(answer ? new[] { Handshake.RejectPassword } : _passwordGuard.Refusal(from, now));
                return;
            }

            List<KeyValuePair<int, NetPeer>> peers;
            lock (_peerIds) { peers = new List<KeyValuePair<int, NetPeer>>(_peersById); }
            peers.Sort((a, b) => a.Key.CompareTo(b.Key)); // oldest first
            var waiting = peers.FindAll(kv => IsJoined == null || !IsJoined(kv.Key));
            var pending = waiting.ConvertAll(kv => kv.Value.EndPoint.Address);
            if (peers.Count - pending.Count >= _remoteCapacity)
            {
                ThrottledLog.Warn("udp-full", $"[Net/UDP] Refused {request.RemoteEndPoint}: the game is full.");
                request.RejectForce(new[] { Handshake.RejectFull });
            }
            else if (!PendingLimit.Allows(pending, from, out int giveUp))
            {
                // Not answered: a friend's game asks again by itself for 5 s, and those who don't
                // join are dropped after 3.
                ThrottledLog.Warn("udp-pending", $"[Net/UDP] Ignored {request.RemoteEndPoint}: too many connections that have not joined.");
                request.RejectForce();
            }
            else
            {
                if (giveUp >= 0) GiveUp(waiting[giveUp]);
                var peer = request.Accept();
                if (peer != null) Register(peer);
            }
        }

        // At once: the library's own news of it comes later, and until then it would still count.
        private void GiveUp(KeyValuePair<int, NetPeer> waiting)
        {
            lock (_peerIds)
            {
                _peerIds.Remove(waiting.Value);
                _peersById.Remove(waiting.Key);
            }
            _net!.DisconnectPeerForce(waiting.Value);
            OnPeerDisconnected?.Invoke(waiting.Key, true);
        }

        private static byte[] Refusal(DisconnectInfo info) =>
            info.Reason == DisconnectReason.ConnectionRejected ? LastWord(info) : new byte[0];

        private static byte[] LastWord(DisconnectInfo info)
        {
            var data = info.AdditionalData;
            return data != null && !data.IsNull ? data.GetRemainingBytes() : new byte[0];
        }

        private string FailureText(DisconnectInfo info, byte[] refusal)
        {
            if (info.Reason == DisconnectReason.InvalidProtocol)
                return Handshake.RejectText(Handshake.RejectVersion, false);
            if (info.Reason != DisconnectReason.ConnectionRejected) return ConnectText.NoAnswer;
            return Handshake.RefusalText(refusal, Password.Length > 0, NetManager.ModVersion);
        }

        /// <summary>How long this thread did not come round (Diagnostics/LineHops.cs). Of the game's one transport.</summary>
        // Of this transport: the time between two sessions is no silence of the line.
        private readonly GapMeter _pollGaps = new GapMeter();

        /// <summary>The longest time that our thread did not come round since this was last asked, 0 without a transport.</summary>
        internal static int TakePollGap() => _latest?._pollGaps.Take() ?? 0;

        private void StartPolling()
        {
            _running = true;
            _pollThread = NetThread.Start("WolNet-UDP", PollLoop);
        }

        private void PollLoop()
        {
            _pollThread = Thread.CurrentThread; // Stop called from here must know it at once
            while (_running)
            {
                _pollGaps.Seen(_clock.ElapsedMilliseconds);
                try { _net?.PollEvents(); }
                catch (Exception e) { ThrottledLog.Warn("udp-poll", $"[Net/UDP] Poll error: {e.Message}"); }
                SendKeepAlives();
                Thread.Sleep(1);
            }
            StopInternal(); // loop exited (Stop requested) -> tear down here, off any callback stack
        }

        // LiteNetLib confirms a reliable packet it already has only together with its next own send
        // on that channel. If the confirmations for a full window (64 packets) are lost and the
        // receiver has nothing reliable to say, the sender waits forever on a working line, without
        // a disconnect. So both ends always have something to say. On this thread because the
        // main thread stands still during level loads, exactly when a guest is quiet.
        private const int KeepAliveMs = 1000;
        private long _lastKeepAliveMs; // poll thread only

        private void SendKeepAlives()
        {
            long now = _clock.ElapsedMilliseconds;
            if (now - _lastKeepAliveMs < KeepAliveMs) return;
            _lastKeepAliveMs = now;
            // A guest's own host is always worth it; a host tells nothing to someone who has not joined.
            var peers = new List<KeyValuePair<int, NetPeer>>();
            lock (_peerIds) { peers.AddRange(_peersById); }
            foreach (var kv in peers)
                if (!_isHost || (IsJoined != null && IsJoined(kv.Key)))
                    SendToPeer(kv.Value, MsgType.KeepAlive, new byte[0], DeliveryMode.ReliableOrdered);
        }

        public bool LineIsUp(int connId) => false; // the other side's thread answers, see Standstill

        public void Send(int connId, MsgType type, byte[] data, DeliveryMode delivery)
        {
            NetPeer? peer;
            lock (_peerIds) { _peersById.TryGetValue(connId, out peer); }
            SendToPeer(peer, type, data, delivery);
        }

        public void Broadcast(MsgType type, byte[] data, DeliveryMode delivery)
        {
            NetPeer[] snapshot;
            lock (_peerIds)
            {
                snapshot = new NetPeer[_peersById.Count];
                _peersById.Values.CopyTo(snapshot, 0);
            }
            foreach (var p in snapshot) SendToPeer(p, type, data, delivery);
        }

        private void SendToPeer(NetPeer? peer, MsgType type, byte[] data, DeliveryMode delivery)
        {
            if (peer == null || !_running) return;
            if (Goodbye.Is(type)) _goodbye = (byte)type;

            byte[] payload = new byte[data.Length + 1];
            payload[0] = (byte)type;
            if (data.Length > 0) Array.Copy(data, 0, payload, 1, data.Length);

            DeliveryMethod method = delivery == DeliveryMode.ReliableOrdered
                ? DeliveryMethod.ReliableOrdered
                : DeliveryMethod.Unreliable;
            // A new connection takes only some 500 bytes in one packet, until LiteNetLib has tried larger ones. Some lines never take 1200.
            if (method == DeliveryMethod.Unreliable
                && payload.Length > PacketLimit(peer))
                method = DeliveryMethod.ReliableOrdered;

            try { peer.Send(payload, 0, method); }
            catch (Exception e) { ThrottledLog.Warn("udp-send", $"[Net/UDP] Send error ({type}): {e.Message}"); }
        }

        private static int PacketLimit(NetPeer peer) => Math.Min(UnreliableSafeLimit, peer.GetMaxSinglePacketSize(DeliveryMethod.Unreliable));

        public int UnreliableRoom
        {
            get
            {
                int least = UnreliableSafeLimit;
                lock (_peerIds)
                {
                    foreach (var peer in _peersById.Values) least = Math.Min(least, PacketLimit(peer));
                }
                return least - 1; // the type
            }
        }

        public int ReliableQueueDepth
        {
            get
            {
                int worst = 0;
                lock (_peerIds)
                {
                    foreach (var peer in _peersById.Values)
                        worst = Math.Max(worst, peer.GetPacketsCountInReliableQueue(0, true));
                }
                return worst;
            }
        }

        public void Disconnect(int connId)
        {
            NetPeer? peer;
            lock (_peerIds) { _peersById.TryGetValue(connId, out peer); }
            if (peer != null)
            {
                try { peer.Disconnect(); } catch (Exception e) { Plugin.Log.LogWarning($"[Net/UDP] Disconnect({connId}): {e.Message}"); }
            }
        }

        private volatile bool _stopped;
        private volatile byte _goodbye; // the one that was sent, 0 = none

        // Only the unit tests set it: a clock that stands while a full computer does not let the threads run.
        internal Func<long>? GoodbyeClock = null;

        // The message itself waits for the library's own thread, which can be late on a busy computer, and is not repeated once the socket is closed.
        // The closing packet leaves at once, with the goodbye in it, and is repeated until the other side confirms it.
        private void SayGoodbye(LNetManager net)
        {
            net.DisconnectAll(new[] { _goodbye }, 0, 1);
            Func<long> now = GoodbyeClock ?? (() => _clock.ElapsedMilliseconds);
            long until = now() + Goodbye.WaitMs;
            while (net.GetPeersCount(LiteNetLib.ConnectionState.ShutdownRequested) > 0 && now() < until) Thread.Sleep(5);
        }

        public void Stop()
        {
            // Final reliable-frame drain: a just-enqueued reliable message (the
            // Leave goodbye, a last state frame) needs one poll-thread cycle
            // (~1ms) to reach the wire before _net.Stop() kills the peer.
            // Bounded 30ms, only when peers exist, never on the poll thread.
            bool hasPeers;
            lock (_peerIds) { hasPeers = _peerIds.Count > 0; }
            if (hasPeers && Thread.CurrentThread != _pollThread)
                Thread.Sleep(30);

            _running = false;   // ask the poll loop to exit

            // Disconnect/connect-fail events fire ON the poll thread and route back
            // here via NetManager. Never Join or tear down LiteNetLib from that thread.
            if (Thread.CurrentThread == _pollThread) return;

            if (_pollThread != null && !_pollThread.Join(300 + (_goodbye != 0 ? Goodbye.WaitMs : 0)))
                Plugin.Log.LogWarning("[Net/UDP] The network thread did not end in time.");
            StopInternal();
        }

        private void StopInternal()
        {
            if (_stopped) return;
            _stopped = true;
            if (_latest == this) _latest = null;
            try { if (_net != null && _goodbye != 0) SayGoodbye(_net); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Net/UDP] No goodbye: {e.Message}"); }
            try { _net?.Stop(); } catch { }
            _net = null;
            _listener = null;
            lock (_peerIds) { _peerIds.Clear(); _peersById.Clear(); }
        }
    }
}
