#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // Stands in for Steam in tests: each instance is one "account", and they reach each other over TCP
    // on this machine, within one process (unit tests) or between copies of the game (scenarios). It
    // never touches Steam. It keeps to the rules the mod relies on: answers come later, only the owner
    // writes lobby data, packets from someone not accepted are lost, and packets have a size limit.
    // An account's id is its TCP port; a lobby's id starts with its owner's.
    // No Unity types in this file: the unit tests link it.
    internal sealed class LoopbackSteam : ISteamApi, IDisposable
    {
        private enum Op : byte { Online = 1, Invite, JoinRequest, JoinAnswer, LobbyState, LeaveRequest, Packet }

        private sealed class Lobby
        {
            public List<ulong> Members = new List<ulong>();
            public Dictionary<string, string> Data = new Dictionary<string, string>();
            public int Max;
        }

        private struct Message { public Op Op; public ulong From; public byte[] Body; }

        private const int IdsPerOwner = 100;
        private readonly TcpListener _listener;
        private readonly Queue<Message> _arrived = new Queue<Message>();        // locked
        private readonly List<Message> _inbox = new List<Message>();
        private readonly Queue<Action> _later = new Queue<Action>();
        private readonly Dictionary<ulong, Line> _lines = new Dictionary<ulong, Line>();
        private readonly Dictionary<ulong, Lobby> _lobbies = new Dictionary<ulong, Lobby>();
        private readonly Dictionary<ulong, ulong[]> _membersTold = new Dictionary<ulong, ulong[]>(); // by lobby
        private readonly HashSet<ulong> _accepted = new HashSet<ulong>();
        private readonly List<ulong> _friends = new List<ulong>();
        private Action<string?>? _joinDone;
        private int _created;
        private volatile bool _disposed;

        // What tests look at and set.
        internal readonly List<ulong> ClosedSessions = new List<ulong>();
        internal Action<ulong>? Invited;      // a friend's invite window named us; arg: lobby
        internal int WindowsOpened;
        internal bool RefuseSends = false;            // Steam's queue is full
        internal bool LoseUnreliable = false;         // packets that may get lost do
        internal bool HoldMemberNews = false;         // who came and went is not told until this is off again
        internal bool LineLost = false;               // nothing we send gets through, and Steam knows it
        private bool _offline;
        internal bool NoMembers = false;              // the lobby is there, and its list of members is empty
        internal bool NoOverlay = false;              // as in a game that Steam did not start
        internal bool RefuseInvites = false;
        internal string? RefuseBack = null;            // why our own lobby does not take us in again
        internal Action? Creating = null;                // once, as the next lobby is asked for
        internal readonly List<SteamFriend> MadeUp = new List<SteamFriend>(); // friends without a game behind them
        internal readonly List<ulong> InvitesSent = new List<ulong>();        // to whom, without the overlay
        internal int FriendsSeen => _friends.Count;   // of other games
        internal int FriendLooks;                     // how often the list was asked for

        internal LoopbackSteam(int port = 0)
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Self = (ulong)((IPEndPoint)_listener.LocalEndpoint).Port;
            Run("accept", () =>
            {
                while (!_disposed)
                {
                    var client = _listener.AcceptTcpClient();
                    Run("read", () => ReadLine(client));
                }
            });
        }

        public void Dispose()
        {
            _disposed = true;
            _listener.Stop();
            foreach (var line in _lines.Values) line.Close();
        }

        private static void Run(string name, Action work) =>
            new Thread(() =>
            {
                try { work(); }
                catch (IOException) { }          // the other side has gone
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "LoopbackSteam-" + name }.Start();

        // ── Lines between accounts ───────────────────────────────────────────

        // Sends in order on its own thread, so an account that is not there never blocks the game.
        private sealed class Line
        {
            private readonly Queue<byte[]> _frames = new Queue<byte[]>();
            private TcpClient? _client;
            private bool _closed;

            internal Line(int port) => Run("send", () =>
            {
                try
                {
                    Connect(port);
                    var stream = _client!.GetStream();
                    while (true)
                    {
                        byte[] frame;
                        lock (_frames)
                        {
                            while (_frames.Count == 0 && !_closed) Monitor.Wait(_frames);
                            if (_frames.Count == 0) return;
                            frame = _frames.Dequeue();
                        }
                        stream.Write(frame, 0, frame.Length);
                    }
                }
                finally { _client?.Close(); }
            });

            private void Connect(int port)
            {
                for (int attempt = 0; ; attempt++)
                {
                    _client = new TcpClient { NoDelay = true };
                    try { _client.Connect(IPAddress.Loopback, port); return; }
                    catch (SocketException)
                    {
                        _client.Close();
                        if (_closed || attempt == 60) throw;
                        Thread.Sleep(500);
                    }
                }
            }

            internal void Add(byte[] frame) { lock (_frames) { _frames.Enqueue(frame); Monitor.Pulse(_frames); } }
            internal void Close() { lock (_frames) { _closed = true; Monitor.Pulse(_frames); } }
        }

        private void ReadLine(TcpClient client)
        {
            using (var r = new BinaryReader(client.GetStream()))
                while (!_disposed)
                {
                    int length = r.ReadInt32();
                    var m = new Message { Op = (Op)r.ReadByte(), From = r.ReadUInt64() };
                    m.Body = r.ReadBytes(length);
                    lock (_arrived) _arrived.Enqueue(m);
                }
        }

        private void Post(ulong to, Op op, byte[] body)
        {
            if (!_lines.TryGetValue(to, out var line)) _lines[to] = line = new Line((int)to);
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(body.Length);
                w.Write((byte)op);
                w.Write(Self);
                w.Write(body);
                w.Flush();
                line.Add(ms.ToArray());
            }
        }

        // ── What Steam does by itself ────────────────────────────────────────

        // Every frame, like SteamAPI.RunCallbacks.
        internal void RunCallbacks()
        {
            for (int n = _later.Count; n > 0; n--) _later.Dequeue()();
            while (true)
            {
                Message m;
                lock (_arrived)
                {
                    if (_arrived.Count == 0) return;
                    m = _arrived.Dequeue();
                }
                Handle(m);
            }
        }

        private void Handle(Message m)
        {
            switch (m.Op)
            {
                case Op.Online:
                    if (!_friends.Contains(m.From)) _friends.Add(m.From);
                    break;
                case Op.Invite:
                    Invited?.Invoke(BitConverter.ToUInt64(m.Body, 0));
                    InviteReceived?.Invoke(m.From, BitConverter.ToUInt64(m.Body, 0));
                    break;
                case Op.JoinRequest:
                    AnswerJoin(m.From, BitConverter.ToUInt64(m.Body, 0));
                    break;
                case Op.JoinAnswer:
                    var done = _joinDone;
                    _joinDone = null;
                    if (m.Body.Length > 0) ReadState(m.Body);
                    done?.Invoke(m.Body.Length > 0 ? null : "DoesntExist");
                    break;
                case Op.LobbyState: // news on its way as we were taken out does not put us back in
                    if (_lobbies.TryGetValue(BitConverter.ToUInt64(m.Body, 0), out var mine) && mine.Members.Contains(Self)) ReadState(m.Body);
                    break;
                case Op.LeaveRequest:
                    ulong lobby = BitConverter.ToUInt64(m.Body, 0);
                    if (_lobbies.TryGetValue(lobby, out var left) && left.Members.Remove(m.From) && !EndIfEmpty(lobby)) ShareState(lobby, 0);
                    break;
                case Op.Packet:
                    if (!_accepted.Contains(m.From)) SessionRequested?.Invoke(m.From);
                    if (_accepted.Contains(m.From)) _inbox.Add(m);
                    break;
            }
        }

        private void AnswerJoin(ulong from, ulong lobby)
        {
            if (!_lobbies.TryGetValue(lobby, out var l) || l.Members.Count >= l.Max)
            {
                Post(from, Op.JoinAnswer, new byte[0]);
                return;
            }
            if (!l.Members.Contains(from)) l.Members.Add(from);
            Post(from, Op.JoinAnswer, StateOf(lobby));
            ShareState(lobby, from);
        }

        private void ShareState(ulong lobby, ulong except)
        {
            foreach (ulong member in _lobbies[lobby].Members)
                if (member != Self && member != except) Post(member, Op.LobbyState, StateOf(lobby));
        }

        private byte[] StateOf(ulong lobby)
        {
            var l = _lobbies[lobby];
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(lobby);
                w.Write(l.Members.Count);
                foreach (ulong member in l.Members) w.Write(member);
                w.Write(l.Data.Count);
                foreach (var pair in l.Data) { w.Write(pair.Key); w.Write(pair.Value); }
                w.Flush();
                return ms.ToArray();
            }
        }

        private void ReadState(byte[] state)
        {
            using (var r = new BinaryReader(new MemoryStream(state)))
            {
                ulong id = r.ReadUInt64();
                var l = new Lobby();
                for (int n = r.ReadInt32(); n > 0; n--) l.Members.Add(r.ReadUInt64());
                for (int n = r.ReadInt32(); n > 0; n--) { string key = r.ReadString(); l.Data[key] = r.ReadString(); }
                _lobbies[id] = l;
            }
        }

        // ── For tests ────────────────────────────────────────────────────────

        // Steam's servers are out of reach; P2P goes on. They take us out of every lobby, and one without members is gone.
        internal bool Offline
        {
            get => _offline;
            set
            {
                if (value && !_offline)
                    foreach (ulong lobby in new List<ulong>(_lobbies.Keys))
                    {
                        _lobbies[lobby].Members.Remove(Self);
                        if (lobby / IdsPerOwner != Self) Post(lobby / IdsPerOwner, Op.LeaveRequest, BitConverter.GetBytes(lobby));
                        else if (!EndIfEmpty(lobby)) ShareState(lobby, 0);
                    }
                _offline = value;
            }
        }

        private bool EndIfEmpty(ulong lobby) => _lobbies[lobby].Members.Count == 0 && _lobbies.Remove(lobby);

        // Lobbies of ours that there still are.
        internal int OwnLobbies { get { int own = 0; foreach (ulong id in _lobbies.Keys) if (id / IdsPerOwner == Self) own++; return own; } }

        // As far as the news of it has come here.
        internal bool Knows(ulong lobby, ulong member) => _lobbies.TryGetValue(lobby, out var l) && l.Members.Contains(member);

        // Shows up in that account's invite window.
        internal void GoOnline(ulong friend) => Post(friend, Op.Online, new byte[0]);
        internal bool SeesOnline(ulong friend) => _friends.Contains(friend);
        // The player clicks on the invite.
        internal void AcceptInvite(ulong lobby) => JoinRequested?.Invoke(lobby);
        // One of MadeUp invites us.
        internal void BeInvited(ulong friend, ulong lobby) => InviteReceived?.Invoke(friend, lobby);

        // ── ISteamApi ────────────────────────────────────────────────────────

        public ulong Self { get; }
        public bool OverlayEnabled => !NoOverlay;
        public bool Connected => !Offline;
        public Action<ulong>? JoinRequested { get; set; }
        public Action<ulong, ulong>? InviteReceived { get; set; }
        public string NameOf(ulong user) => _friends.Contains(user) ? "Test Friend" : MadeUp.Find(one => one.Id == user).Name ?? "";
        public Action<ulong>? SessionRequested { get; set; }
        public Action<ulong>? SessionFailed { get; set; }

        public void CreateLobby(int maxMembers, Action<ulong, string> done) => _later.Enqueue(() =>
        {
            var creating = Creating;
            Creating = null;
            creating?.Invoke();
            if (Offline) { done(0, "NoConnection"); return; }
            ulong id = Self * IdsPerOwner + (ulong)++_created;
            _lobbies[id] = new Lobby { Max = maxMembers, Members = { Self } };
            done(id, "OK");
        });

        public void JoinLobby(ulong lobby, Action<string?> done)
        {
            ulong owner = lobby / IdsPerOwner;
            if (Offline || owner == 0 || owner > ushort.MaxValue) { _later.Enqueue(() => done("Error")); return; }
            if (owner == Self)
            {
                _later.Enqueue(() =>
                {
                    if (!_lobbies.TryGetValue(lobby, out var own)) { done("DoesntExist"); return; }
                    if (RefuseBack != null && !own.Members.Contains(Self)) { done(RefuseBack); return; }
                    if (!own.Members.Contains(Self)) { own.Members.Add(Self); ShareState(lobby, 0); }
                    done(null);
                });
                return;
            }
            _joinDone = done;
            Post(owner, Op.JoinRequest, BitConverter.GetBytes(lobby));
        }

        public void LeaveLobby(ulong lobby)
        {
            if (!_lobbies.TryGetValue(lobby, out var l)) return;
            l.Members.Remove(Self);
            if (lobby / IdsPerOwner == Self) ShareState(lobby, 0);
            else Post(lobby / IdsPerOwner, Op.LeaveRequest, BitConverter.GetBytes(lobby));
            _lobbies.Remove(lobby);
        }

        public void GetMembers(ulong lobby, ICollection<ulong> into)
        {
            if (Offline || NoMembers || !_lobbies.TryGetValue(lobby, out var l)) return;
            if (!HoldMemberNews || !_membersTold.TryGetValue(lobby, out var told)) _membersTold[lobby] = told = l.Members.ToArray();
            foreach (ulong member in told) into.Add(member);
        }

        public bool SetLobbyData(ulong lobby, string key, string value)
        {
            if (lobby / IdsPerOwner != Self || !_lobbies.TryGetValue(lobby, out var l)) return false;
            l.Data[key] = value;
            ShareState(lobby, 0);
            return true;
        }

        public string GetLobbyData(ulong lobby, string key) =>
            _lobbies.TryGetValue(lobby, out var l) && l.Data.TryGetValue(key, out var value) ? value : "";

        public void OpenInviteWindow(ulong lobby)
        {
            WindowsOpened++;
            foreach (ulong friend in _friends) Post(friend, Op.Invite, BitConverter.GetBytes(lobby));
        }

        public void GetFriends(ICollection<SteamFriend> into)
        {
            FriendLooks++;
            foreach (ulong friend in _friends) into.Add(new SteamFriend { Id = friend, Name = "Test Friend", InGame = true });
            foreach (var friend in MadeUp) into.Add(friend);
        }

        public bool InviteUser(ulong lobby, ulong user)
        {
            if (Offline || RefuseInvites || !_lobbies.TryGetValue(lobby, out var l) || !l.Members.Contains(Self)) return false;
            InvitesSent.Add(user);
            if (_friends.Contains(user)) Post(user, Op.Invite, BitConverter.GetBytes(lobby));
            return true;
        }

        public bool Send(ulong user, byte[] data, bool reliable)
        {
            if (RefuseSends || data.Length > (reliable ? SteamLimits.Reliable : SteamLimits.Unreliable)) return false;
            _accepted.Add(user);
            if (LineLost) { _later.Enqueue(() => SessionFailed?.Invoke(user)); return true; }
            if (!reliable && LoseUnreliable) return true; // Steam does not say so
            Post(user, Op.Packet, data);
            return true;
        }

        public bool Read(int maxBytes, out ulong from, out byte[] data, out int size)
        {
            from = 0;
            data = new byte[0];
            size = 0;
            if (_inbox.Count == 0) return false;
            var m = _inbox[0];
            _inbox.RemoveAt(0);
            from = m.From;
            size = m.Body.Length;
            data = new byte[Math.Min(size, maxBytes)];
            Buffer.BlockCopy(m.Body, 0, data, 0, data.Length);
            return true;
        }

        public void AcceptSession(ulong user) => _accepted.Add(user);

        public void CloseSession(ulong user)
        {
            _accepted.Remove(user);
            ClosedSessions.Add(user);
        }

        public bool IsOpen(ulong user) => _accepted.Contains(user);

        public bool GetSession(ulong user, out int queuedPackets, out bool relayed)
        {
            queuedPackets = 0;
            relayed = false;
            return _accepted.Contains(user);
        }
    }
}
#endif
