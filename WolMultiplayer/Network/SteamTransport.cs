using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace WolMultiplayer.Network
{
    // The game over Steam's peer-to-peer packets, for friends in the same lobby. Steam only moves
    // packets between two accounts, so this adds what a connection needs: a request, an answer, an end.
    // Being in the lobby is what lets somebody in, and only Steam says who is. They need no password (see NetManager's Hello).
    //
    // Packet = [u8 kind][u32 connection][...]. The guest picks the connection number, new for every
    // attempt, so nothing left over from an earlier one is taken for the current one.
    //
    // Poll does all the work, on the main thread, where Steam's callbacks run too. Send may be called
    // from any thread (the UDP thread forwards one guest's input to the others).
    internal sealed class SteamTransport : ITransport
    {
        // Above every id a direct transport hands out: a host runs both, see HostTransports.
        internal const int FirstConnId = 1 << 24;

        private enum Kind : byte
        {
            Connect = 1, // guest: [connect key without a password, UTF-8]
            Accept = 2,  // host
            Refuse = 3,  // host: [reason, see Handshake]
            Data = 4,    // both: [MsgType][payload]
            Close = 5,   // both
        }

        private const int HeaderBytes = 5;
        private const int MaxFromGuest = HeaderBytes + 1 + MsgPolicy.HostInboundMax;
        private const int MaxPacketsPerPoll = 2000; // the rest waits for the next frame
        private const int MaxWaiting = 2000;        // half a minute of play; the peer is given up
        private const int DialIntervalMs = 500;
        private const int DialTimeoutMs = 15000;    // finding a way between two homes can take Steam a while

        private sealed class Outgoing
        {
            public readonly byte[] Frame;
            public readonly bool Reliable;
            public Outgoing(byte[] frame, bool reliable) { Frame = frame; Reliable = reliable; }
        }

        private sealed class Peer
        {
            public ulong User;
            public int ConnId;
            public uint Connection;
            public bool Drop; // the next Poll ends it
            public bool Failed; // Steam said that packets do not get through, and none has come since
            // Sent from another thread, or refused by Steam because too much was waiting already.
            public readonly Queue<Outgoing> Waiting = new Queue<Outgoing>();
        }

        private struct Refusal { public uint Connection; public byte Reason; }

        private readonly ISteamApi _api;
        private readonly SteamLobby _lobby;
        private readonly object _gate = new object();
        private readonly Dictionary<int, Peer> _peers = new Dictionary<int, Peer>(); // under _gate
        private Thread? _mainThread;
        private int _nextConnId = FirstConnId;
        private bool _running, _isHost;

        // Host
        private int _remoteCapacity;
        private readonly Dictionary<ulong, Refusal> _refused = new Dictionary<ulong, Refusal>();

        // Guest
        private ulong _hostUser;
        private uint _connection;
        private bool _dialing;
        private long _dialSince, _nextDial;

        public Action<int>? OnPeerConnected { get; set; }
        public Action<int, bool>? OnPeerDisconnected { get; set; }
        public Action<string>? OnConnectFailed { get; set; }
        public Action<int, MsgType, byte[]>? OnMessage { get; set; }
        public Func<int, bool>? IsJoined { get; set; }

        internal SteamTransport(ISteamApi api, SteamLobby lobby)
        {
            _api = api;
            _lobby = lobby;
        }

        // ── Start and stop ───────────────────────────────────────────────────

        // The port is for direct connections only.
        public void StartHost(int port, int maxRemotePeers)
        {
            _isHost = true;
            _remoteCapacity = maxRemotePeers;
            _api.SessionRequested = AnswerSession;
            _lobby.IsPlaying = user => PeerOf(user) != null;
            Begin();
        }

        public void StartClient(JoinTarget target)
        {
            _isHost = false;
            if (target.Kind != JoinKind.SteamHost)
            {
                Plugin.Log.LogError($"[Net/Steam] Cannot dial {target.Describe()} over Steam");
                OnConnectFailed?.Invoke(ConnectText.NotSupported);
                return;
            }
            _hostUser = target.SteamId;
            _connection = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
            _dialing = true;
            _dialSince = _nextDial = _lobby.Now;
            Begin();
            Plugin.Log.LogInfo("[Net/Steam] Connecting to the host...");
        }

        private void Begin()
        {
            _mainThread = Thread.CurrentThread;
            _running = true;
            _api.SessionFailed = user =>
            {
                var peer = PeerOf(user);
                if (peer != null) peer.Failed = true;
            };
        }

        // Nothing of ours runs beside the game's main thread here: Valve does not say that its calls may come from another
        // one. So a game that stands still is silent, and only Steam, a program of its own, can tell it from a lost line.
        public bool LineIsUp(int connId)
        {
            Peer? peer = null;
            lock (_gate)
            {
                if (_isHost) _peers.TryGetValue(connId, out peer);
                else foreach (var one in _peers.Values) peer = one;
            }
            return peer != null && !peer.Drop && !peer.Failed && _lobby.IsMember(peer.User) && _api.IsOpen(peer.User);
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _dialing = false;
            if (_isHost)
            {
                _api.SessionRequested = null;
                _lobby.IsPlaying = null;
            }
            _api.SessionFailed = null;
            Peer[] peers;
            lock (_gate)
            {
                peers = Snapshot();
                foreach (var peer in peers)
                {
                    Flush(peer);
                    SendFrame(peer.User, Kind.Close, peer.Connection);
                }
                _peers.Clear();
            }
            // The game may be quitting: give Steam's own thread a moment to send the goodbye.
            if (peers.Length > 0) Thread.Sleep(30);
        }

        // ── Every frame ──────────────────────────────────────────────────────

        // Before SteamLobby.Tick, so that what a member sent before leaving still counts.
        internal void Poll()
        {
            if (!_running) return;
            Peer[] peers;
            lock (_gate)
            {
                peers = Snapshot();
                foreach (var peer in peers) Flush(peer);
            }
            foreach (var peer in peers)
            {
                bool left = !_lobby.IsMember(peer.User);
                if (!peer.Drop && !(left && _isHost)) continue;
                if (left) ThrottledLog.Warn("steam-left", $"[Net/Steam] connId={peer.ConnId} is no longer in the lobby.");
                SendFrame(peer.User, Kind.Close, peer.Connection);
                Remove(peer);
            }
            Dial();
            int most = _isHost ? MaxFromGuest : SteamLimits.Reliable;
            for (int i = 0; i < MaxPacketsPerPoll && _running; i++)
            {
                if (!_api.Read(most, out ulong from, out byte[] data, out int size)) break;
                Receive(from, data, size);
            }
        }

        private void Dial()
        {
            if (!_dialing) return;
            long now = _lobby.Now;
            if (now - _dialSince > DialTimeoutMs)
            {
                Plugin.Log.LogWarning("[Net/Steam] The host did not answer.");
                FailDial(ConnectText.FriendNoAnswer);
                return;
            }
            if (now < _nextDial) return;
            // Again and again: the host ignores us until its Steam has told it that we are in the lobby.
            _nextDial = now + DialIntervalMs;
            _lobby.Track(_hostUser);
            SendFrame(_hostUser, Kind.Connect, _connection, Encoding.UTF8.GetBytes(Handshake.ConnectKey("")));
        }

        private void FailDial(string why)
        {
            _dialing = false;
            OnConnectFailed?.Invoke(why);
        }

        private void AnswerSession(ulong user)
        {
            _lobby.Refresh(); // may have entered a moment ago
            if (!_lobby.IsMember(user))
            {
                ThrottledLog.Warn("steam-stranger", "[Net/Steam] Ignored someone who is not in the lobby.");
                return;
            }
            _lobby.Track(user);
            _api.AcceptSession(user);
        }

        private void Receive(ulong from, byte[] data, int size)
        {
            if (data.Length < HeaderBytes) return;
            // An accepted Steam connection stays open for a while after its user left the lobby. Only
            // their goodbye still counts: it may come in after the news that they left.
            if (!_lobby.IsMember(from) && data[0] != (byte)Kind.Close) return;
            if (size > data.Length)
            {
                ThrottledLog.Warn("steam-size", $"[Net/Steam] Dropped a packet of {size} bytes.");
                return;
            }
            uint connection = BitConverter.ToUInt32(data, 1);
            var kind = (Kind)data[0];
            if (_isHost && kind == Kind.Connect)
            {
                AnswerConnect(from, connection, data);
                return;
            }
            if (!_isHost && (from != _hostUser || connection != _connection)) return;
            if (_dialing)
            {
                if (kind == Kind.Accept)
                {
                    _dialing = false;
                    Connected(from, connection);
                }
                else if (kind == Kind.Refuse && data.Length > HeaderBytes)
                    FailDial(Handshake.RejectText(data[HeaderBytes], false));
                return;
            }

            var peer = PeerOf(from);
            if (peer == null || peer.Connection != connection || peer.Drop) return;
            peer.Failed = false;
            if (kind == Kind.Close) Remove(peer);
            else if (kind == Kind.Data && data.Length > HeaderBytes)
            {
                var payload = new byte[data.Length - HeaderBytes - 1];
                Buffer.BlockCopy(data, HeaderBytes + 1, payload, 0, payload.Length);
                OnMessage?.Invoke(peer.ConnId, (MsgType)data[HeaderBytes], payload);
            }
        }

        // Host: who gets a connection. A guest repeats its request until it is answered, so the same
        // request can arrive several times and must get the same answer.
        // UDP's limit on connections that never join is not needed: a member has one connection at
        // most, and the lobby has few members.
        private void AnswerConnect(ulong from, uint connection, byte[] data)
        {
            var old = PeerOf(from);
            if (old != null && old.Connection == connection)
            {
                SendFrame(from, Kind.Accept, connection);
                return;
            }
            // While Steam has lost its own connection the list of members is an old one. The guest asks again.
            if (!_lobby.Inside) return;
            if (!_refused.TryGetValue(from, out var refusal) || refusal.Connection != connection)
            {
                refusal = new Refusal { Connection = connection };
                if (!Admit(old, data, ref refusal))
                    _refused[from] = refusal;
                else
                {
                    _refused.Remove(from);
                    if (old != null) Remove(old); // that attempt is over, this one replaces it
                    SendFrame(from, Kind.Accept, connection);
                    Connected(from, connection);
                    return;
                }
            }
            SendFrame(from, Kind.Refuse, connection, new[] { refusal.Reason });
        }

        private bool Admit(Peer? old, byte[] data, ref Refusal refusal)
        {
            string key = Encoding.UTF8.GetString(data, HeaderBytes, data.Length - HeaderBytes);
            if (!Handshake.KeyAccepted("", key))
            {
                refusal.Reason = Handshake.RejectVersion;
                return false;
            }
            int joined = 0;
            Peer[] peers;
            lock (_gate) peers = Snapshot();
            foreach (var peer in peers)
                if (peer != old && IsJoined != null && IsJoined(peer.ConnId)) joined++;
            if (joined < _remoteCapacity) return true;
            ThrottledLog.Warn("steam-full", "[Net/Steam] Refused a lobby member: the game is full.");
            refusal.Reason = Handshake.RejectFull;
            return false;
        }

        // ── Peers ────────────────────────────────────────────────────────────

        private void Connected(ulong user, uint connection)
        {
            var peer = new Peer { User = user, Connection = connection, ConnId = _nextConnId++ };
            lock (_gate) _peers[peer.ConnId] = peer;
            _lobby.Track(user);
            ThrottledLog.Info("steam-peer", $"[Net/Steam] Peer connId={peer.ConnId} connected.", burst: 5);
            OnPeerConnected?.Invoke(peer.ConnId);
        }

        private void Remove(Peer peer)
        {
            lock (_gate) if (!_peers.Remove(peer.ConnId)) return;
            ThrottledLog.Info("steam-gone", $"[Net/Steam] Peer connId={peer.ConnId} disconnected.", burst: 5);
            OnPeerDisconnected?.Invoke(peer.ConnId, true);
        }

        private Peer? PeerOf(ulong user)
        {
            lock (_gate)
                foreach (var peer in _peers.Values)
                    if (peer.User == user) return peer;
            return null;
        }

        // Caller holds _gate.
        private Peer[] Snapshot()
        {
            var peers = new Peer[_peers.Count];
            _peers.Values.CopyTo(peers, 0);
            return peers;
        }

        public void Disconnect(int connId)
        {
            lock (_gate) if (_peers.TryGetValue(connId, out var peer)) peer.Drop = true;
        }

        // ── Sending ──────────────────────────────────────────────────────────

        public void Send(int connId, MsgType type, byte[] data, DeliveryMode delivery)
        {
            lock (_gate) if (_peers.TryGetValue(connId, out var peer)) SendData(peer, type, data, delivery);
        }

        public void Broadcast(MsgType type, byte[] data, DeliveryMode delivery)
        {
            lock (_gate) foreach (var peer in _peers.Values) SendData(peer, type, data, delivery);
        }

        // Caller holds _gate.
        private void SendData(Peer peer, MsgType type, byte[] data, DeliveryMode delivery)
        {
            var frame = Frame(Kind.Data, peer.Connection, data, 1);
            frame[HeaderBytes] = (byte)type;
            if (frame.Length > SteamLimits.Reliable) // 40 times the largest message seen so far
            {
                ThrottledLog.Error("steam-large", $"[Net/Steam] {type} is too large to send: {data.Length} bytes.");
                return;
            }
            bool reliable = delivery == DeliveryMode.ReliableOrdered || frame.Length > SteamLimits.Unreliable;
            if (Thread.CurrentThread == _mainThread)
            {
                if (Flush(peer) && TrySend(peer.User, frame, reliable)) return;
                if (!reliable) return; // out of date by the time there is room
            }
            // The liveness check only sees that nothing comes in, not that nothing gets out.
            if (peer.Waiting.Count >= MaxWaiting) peer.Drop = true;
            else peer.Waiting.Enqueue(new Outgoing(frame, reliable));
        }

        // Main thread, caller holds _gate. True if nothing is left waiting.
        private bool Flush(Peer peer)
        {
            while (peer.Waiting.Count > 0)
            {
                var next = peer.Waiting.Peek();
                if (!TrySend(peer.User, next.Frame, next.Reliable) && next.Reliable) return false;
                peer.Waiting.Dequeue();
            }
            return true;
        }

        private void SendFrame(ulong user, Kind kind, uint connection, byte[]? body = null) =>
            TrySend(user, Frame(kind, connection, body ?? new byte[0], 0), true);

        // Throws when Steam is gone, which must not break the caller's frame.
        private bool TrySend(ulong user, byte[] frame, bool reliable)
        {
            try { return _api.Send(user, frame, reliable); }
            catch (Exception e)
            {
                ThrottledLog.Warn("steam-send", $"[Net/Steam] Send failed: {e.Message}");
                return false;
            }
        }

        // room: bytes left free between the header and the body.
        private static byte[] Frame(Kind kind, uint connection, byte[] body, int room)
        {
            var frame = new byte[HeaderBytes + room + body.Length];
            frame[0] = (byte)kind;
            BitConverter.GetBytes(connection).CopyTo(frame, 1);
            Buffer.BlockCopy(body, 0, frame, HeaderBytes + room, body.Length);
            return frame;
        }

        public int UnreliableRoom => SteamLimits.Unreliable - HeaderBytes - 1; // the type

        public int ReliableQueueDepth
        {
            get
            {
                int worst = 0;
                lock (_gate)
                    foreach (var peer in _peers.Values)
                    {
                        _api.GetSession(peer.User, out int queued, out _);
                        worst = Math.Max(worst, peer.Waiting.Count + queued);
                    }
                return worst;
            }
        }

        // For the log: how the packets travel. Null without a connection.
        internal string? Route
        {
            get
            {
                lock (_gate)
                    foreach (var peer in _peers.Values)
                        if (_api.GetSession(peer.User, out _, out bool relayed)) return relayed ? "Steam relay" : "direct";
                return null;
            }
        }
    }
}
