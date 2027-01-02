using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace WolMultiplayer.Network
{
    public enum ConnectionState { Idle, Hosting, Connecting, Connected }

    public static class NetManager
    {
        public const int Port = 7890;

        // ── Wire-protocol handshake ───────────────────────────────────────────
        // V2: the client dials with Hello [protoVer][modVer]; the host answers
        // Welcome [u16 assignedSlot] or Reject [reason] and closes. Bump
        // ProtocolVersion on ANY wire change; mismatched peers reject cleanly.
        // v3: adds LootEvent 0x18 (pickup/economy result relay).
        // v4: adds DriveGo 0x19 (rendezvous drive-window broadcast).
        // v5: adds Leave 0x1A (deliberate-exit goodbye,
        // teardown grace — clean quits no longer surface as anomaly letters).
        // v6: join-time world replay — BiomeOrder/LayoutData/
        // SpawnData/TerrainData/RoomTransition are additionally EMITTED
        // TARGETED at Hello-grant to peers who missed the current floor's
        // generation broadcasts (mid-level joins + reconnects; WorldReplay).
        // Wire ENCODINGS are unchanged; the bump exists because mixed-version
        // pairs break the feature subtly rather than loudly (an older host
        // never serves the bundle → a rejoining peer hangs in the menu
        // silently; an older client loses SpawnData to its stale first-life
        // latch) — mismatched peers now reject cleanly instead.
        // v8: PvpMode carries the host's coopOn flag (also closes the missed bump for
        // EntitySpawn 0x1B, which shipped in v7). Hello carries password, target and session
        // token; InputState is a bitmask and carries the aim options; PlayerState has a number and names the last input it includes; Pong
        // carries the responder's clock; the host relays guests' inputs to each other.
        // KeepAlive 0x23.
        public const ushort ProtocolVersion = Handshake.Protocol;
        public const int MaxSlots = 4;

        private static bool _peerValidated;

        // ── Slot registry ─────────────────────────────────────────────────────
        // Slots are NETWORK player ids == playerScripts indices. Slot 0 = host
        // human; each connected client owns exactly one of slots 1..MaxPlayers-1.
        // Host maps transport connId -> slot here; clients learn their slot from
        // the Welcome message.
        public static int OwnSlot
        {
            get => _ownSlot;
            private set
            {
                _ownSlot = value;
                if (value >= 0) LastOwnSlot = _sessionSlot = value;
            }
        }
        private static int _ownSlot = -1;
        private static int _sessionSlot = -1; // of this session; stays when the connection ends

        /// <summary>The newest slot this player had, in this session or an earlier one; 0 before the first.</summary>
        internal static int LastOwnSlot { get; private set; }

        /// <summary>
        /// Which wizard is this player's. The wizards stand there until the title screen, so it stays the same when
        /// the connection has ended. Before the Welcome, and without a session: host 0, guest 1.
        /// </summary>
        internal static int LocalSlot => SessionActive && _sessionSlot >= 0 ? _sessionSlot : IsHost ? 0 : 1;
        private static readonly Dictionary<int, int> _peerSlot = new Dictionary<int, int>(); // connId -> slot

        // connIds that hold a real slot: the only peers host sends go to. Replaced as a whole
        // under _peerLock on every registry change, so senders read it without locking.
        private static volatile int[] _slottedConns = new int[0];

        // Caller holds _peerLock.
        private static void RebuildSlottedConns()
        {
            var conns = new List<int>();
            foreach (var kv in _peerSlot) if (kv.Value > 0) conns.Add(kv.Key);
            _slottedConns = conns.ToArray();
        }

        // Host included. Read from the settings once, when hosting starts.
        private static volatile int _admittedPlayers = MaxSlots;

        // Caller holds _peerLock: allocating and assigning must be one step (TCP runs one read
        // thread per peer, so two Hellos can arrive at the same time).
        private static int AllocateSlot()
        {
            return SlotChoice.Free(_peerSlot.Values, _slotToken, _admittedPlayers);
        }

        // Host, under _peerLock: whose slot it is, by session token; 0 = nobody's. It stays when that
        // guest's connection ends, which keeps the place free for them until ReleaseReservation.
        private static readonly ulong[] _slotToken = new ulong[MaxSlots];
        internal static string GameVersion = ""; // of this copy, from the title screen
        private static readonly string[] _gameVersions = new string[MaxSlots]; // host: what the guests said
        internal static string GameVersionOf(int slot) => _gameVersions[slot] ?? "";

        // Caller holds _peerLock. The slot this guest already has, or -1. If its old connection is
        // still open (we have not noticed yet that it is dead), that one is returned to be closed.
        private static int ReclaimSlot(ulong token, out int oldConn)
        {
            oldConn = -1;
            int slot = SlotChoice.Of(_slotToken, token);
            if (slot < 0) return -1;
            foreach (var kv in _peerSlot) if (kv.Value == slot) oldConn = kv.Key;
            if (oldConn >= 0) ReleaseSlot(oldConn);
            return slot;
        }

        // Host: the guest who left this slot is not expected back. False if someone is in it again.
        internal static bool ReleaseReservation(int slot)
        {
            lock (_peerLock)
            {
                if (_peerSlot.ContainsValue(slot)) return false;
                _slotToken[slot] = 0;
                return true;
            }
        }

        // Forgets a peer. Idempotent: the disconnect event usually follows an explicit release.
        // Returns the slot it held, -1 if it was still pending or already gone.
        private static int ReleaseSlot(int connId)
        {
            lock (_peerLock)
            {
                _lastRecvByConn.Remove(connId);
                _rejected.Remove(connId);
                _floodGuards.Remove(connId);
                bool orderly = _orderlyLeaves.Remove(connId);
                if (!_peerSlot.TryGetValue(connId, out int slot)) return -1;
                _peerSlot.Remove(connId);
                RebuildSlottedConns();
                if (slot <= 0) return -1;
                _slotRtt[slot] = -1;
                _leftOnPurpose[slot] = orderly;
                if (_peerEvents.TryAdd(new PeerEvent(PeerEventKind.Left, slot)))
                    System.Threading.Interlocked.Increment(ref _leftNotRaised[slot]);
                return slot;
            }
        }

        // -1 if nobody holds the slot.
        internal static int ConnIdOfSlot(int slot)
        {
            if (slot <= 0) return -1;
            lock (_peerLock)
            {
                foreach (var kv in _peerSlot) if (kv.Value == slot) return kv.Key;
            }
            return -1;
        }

        private static readonly object _peerLock = new object();

        // Refused peers: connId -> when to close the link. A guest leaves by itself when it has read the Reject; until
        // then nothing more is accepted from it. Closed sooner, a Reject that the line lost is not sent again, and one
        // that was not read yet is thrown away with the connection. Guarded by _peerLock.
        private const int RejectFlushMs = 1000;
        private static readonly Dictionary<int, int> _rejected = new Dictionary<int, int>();
        private static readonly Dictionary<int, FloodGuard> _floodGuards = new Dictionary<int, FloodGuard>(); // same keys as _peerSlot, same lock

        // Caller holds _peerLock.
        private static void ClearPeers()
        {
            _peerSlot.Clear();
            _orderlyLeaves.Clear();
            _lastRecvByConn.Clear();
            _rejected.Clear();
            _floodGuards.Clear();
            Array.Clear(_slotToken, 0, _slotToken.Length);
            for (int slot = 0; slot < MaxSlots; slot++) _slotRtt[slot] = -1;
            RebuildSlottedConns();
        }

        private static void Reject(int connId, byte reason, string why) => Reject(connId, new[] { reason }, why);

        // refusal: the reason and what belongs to it.
        private static void Reject(int connId, byte[] refusal, string why)
        {
            ThrottledLog.Warn("reject", $"[Net] Rejecting connId={connId}: {why}");
            lock (_peerLock)
            {
                if (!_peerSlot.ContainsKey(connId)) return; // gone meanwhile
                _rejected[connId] = NowMs + RejectFlushMs;
            }
            SendTo(connId, MsgType.Reject, refusal, DeliveryMode.ReliableOrdered);
        }

        // Host: ends the connection now.
        private static void Drop(int connId)
        {
            _transport?.Disconnect(connId);
            ReleaseSlot(connId); // the disconnect event follows; idempotent
        }

        private const byte PasswordSetting = 2;
        // Read once per session. Never log.
        private static string _password = "";
        private static string _joinSecret = "";
        private static JoinKind _joinKind;

        // Random per game start, sent only to the host. It proves that a guest who comes back is
        // the same one, so it is never logged or forwarded.
        private static ulong _sessionToken;
        private static ulong SessionToken()
        {
            if (_sessionToken == 0)
            {
                var bytes = new byte[8];
                System.Security.Cryptography.RandomNumberGenerator.Create().GetBytes(bytes);
                _sessionToken = BitConverter.ToUInt64(bytes, 0);
            }
            return _sessionToken;
        }

        // Not the constant itself, so that one of two equal games can be of another version (AutoTest/HandshakeMismatchProof.cs).
        internal static string ModVersion = PluginInfo.Version;

        private static void SendHello()
        {
            try
            {
                SendMsg(MsgType.Hello, new HelloMsg
                {
                    ModVersion = ModVersion,
                    Password = _joinKind == JoinKind.SteamHost ? "" : _password, // not needed there, so not told
                    TargetKind = _joinKind,
                    JoinSecret = _joinSecret,
                    SessionToken = SessionToken(),
                    GameVersion = GameVersion,
                }.Serialize(ProtocolVersion));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Net] Failed to send Hello: {e.Message}");
            }
        }

        public static ConnectionState State { get; private set; } = ConnectionState.Idle;
        // Host: connected means >=1 slotted peer. Client: handshake complete.
        public static bool IsConnected =>
            IsHost ? PeerCount > 0
                   : (State == ConnectionState.Connected && OwnSlot >= 0 && _peerValidated);
        public static bool IsHost { get; private set; }

        // Round-trip latency (ms), measured via Ping/Pong on a shared monotonic clock.
        // On the host it is that of the guest who is furthest away; see RttOfSlot.
        // -1 until the first pong. Written on the net thread, read on the main thread
        // (int read/write is atomic; a stale value for one frame is fine for a HUD).
        private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        internal static int NowMs => (int)clock.ElapsedMilliseconds;
        // The clock HostClockOffsetMs is measured against.
        internal static long LocalClockMs => clock.ElapsedMilliseconds;
        public static int LastRttMs { get; private set; } = -1;
        // Host: the same per guest.
        private static readonly int[] _slotRtt = { -1, -1, -1, -1 }; // -1 = not known, as Clear leaves it
        internal static int RttOfSlot(int slot) => _slotRtt[slot];

        // ── Application-level liveness ────────────────────────────────────────
        // Both peers exchange traffic constantly while connected (pings @2/s plus
        // the state streams), so total inbound silence means the link is dead —
        // including the TCP case a blocking Receive can't detect (cable pull /
        // power loss produce no FIN/RST). Checked from LateUpdate; UDP's own 8s
        // DisconnectTimeout remains as the transport-level backstop.
        internal const int LivenessTimeoutMs = 5000;
        // A connection that has not joined by then is dropped, whatever it sends.
        private const int PendingTimeoutMs = 3000;
        // Guest: how long the host may take to answer the Hello.
        private const int WelcomeTimeoutMs = 5000;
        private const int StallMs = 1000;
        private static int _lastReceiveMs;                                   // client-side single link
        private static int _longestSilenceMs; // guest: between two messages of the host, since it was last asked for

        /// <summary>For the recorder. A silence is known when it is over.</summary>
        internal static int TakeLongestSilenceMs() => Interlocked.Exchange(ref _longestSilenceMs, 0);
        private static int _connectedAtMs;                                   // client-side
        private static int _lastCheckMs;
        // Whether the other side's game itself runs, by slot; on a guest only slot 0, the host. See StandingStill.cs.
        private static readonly Standstill[] _standstills = NewStandstills();

        private static Standstill[] NewStandstills()
        {
            var all = new Standstill[MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new Standstill();
            return all;
        }

        /// <summary>The game of this player stands still, but its line is fine. A guest knows it only of the host.</summary>
        internal static bool StandsStill(int slot) => IsConnected && StillFor(slot, NowMs) > 0;

        /// <summary>Guest: so long nothing has come from the host's game, by when it arrived and not by the frames of this one. gapMs, sinceGapMs: its last silence (Standstill.LastGap).</summary>
        internal static int HostQuietMs(out int gapMs, out int sinceGapMs)
        {
            int now = NowMs;
            gapMs = _standstills[0].LastGap(now, out sinceGapMs);
            return _standstills[0].SinceGame(now);
        }

        // In ms, 0 = it runs. Main thread, and not under _peerLock: the transport has a lock of its own.
        private static int StillFor(int slot, int now)
        {
            var transport = _transport;
            if (transport == null || (IsHost ? !IsSlotConnected(slot) : slot != 0) || _standstills[slot].SinceGame(now) < Standstill.TellMs) return 0;
            return _standstills[slot].For(now, transport.LineIsUp(ConnIdOfSlot(slot)));
        }

        // Whoever is silent has lost the line, unless it is known that only the game stands still. Then there is more time.
        private static bool IsGone(int slot, int quietMs, int now, string who)
        {
            int still = StillFor(slot, now);
            if (still >= Standstill.GiveUpMs) Plugin.Log.LogError($"[Net] The game of {who} has stood still for {still / 1000} s - giving it up.");
            else if (still == 0 && quietMs >= LivenessTimeoutMs) Plugin.Log.LogError($"[Net] Nothing from {who} for {quietMs} ms - the connection is lost.");
            else return false;
            return true;
        }
        // Host, under _peerLock: last accepted message, or the accept time while the peer is pending.
        private static readonly Dictionary<int, int> _lastRecvByConn = new Dictionary<int, int>();
        public static void CheckLiveness()
        {
            int now = NowMs;
            // Our own game stood still (level load, dragged window): what the others sent or
            // waited for meanwhile says nothing about them. Host and guests load at the same
            // moment, so without this a long load on both sides ends a healthy session.
            bool stalled = now - _lastCheckMs > StallMs;
            _lastCheckMs = now;
            if (stalled) RestartTimeouts(now);
            else if (IsHost) CheckPeers(now);
            else CheckHost(now);
        }

        private static void RestartTimeouts(int now)
        {
            _lastReceiveMs = now;
            _connectedAtMs = now;
            foreach (var one in _standstills) one.Begins(now);
            lock (_peerLock)
                foreach (int connId in new List<int>(_lastRecvByConn.Keys)) _lastRecvByConn[connId] = now;
        }

        private static readonly List<int> _toReject = new List<int>(), _tooLate = new List<int>();
        private static readonly List<KeyValuePair<int, int>> _joined = new List<KeyValuePair<int, int>>(); // slot, how long it has been silent

        // Host, per peer: one silent peer never affects the others.
        private static void CheckPeers(int now)
        {
            // Kept, because this runs in every frame.
            var rejected = _toReject;
            var pending = _tooLate;
            var joined = _joined;
            rejected.Clear();
            pending.Clear();
            joined.Clear();
            lock (_peerLock)
            {
                foreach (var kv in _peerSlot)
                {
                    int quiet = now - _lastRecvByConn[kv.Key];
                    if (_rejected.TryGetValue(kv.Key, out int closeAt)) { if (now >= closeAt) rejected.Add(kv.Key); }
                    else if (kv.Value > 0) joined.Add(new KeyValuePair<int, int>(kv.Value, quiet));
                    else if (quiet >= PendingTimeoutMs) pending.Add(kv.Key);
                }
            }
            foreach (int connId in rejected) Drop(connId);
            foreach (int connId in pending)
            {
                ThrottledLog.Warn("pending", $"[Net] connId={connId} did not ask to join within {PendingTimeoutMs}ms - dropping it.");
                Drop(connId);
            }
            foreach (var guest in joined)
            {
                int connId = ConnIdOfSlot(guest.Key);
                if (connId >= 0 && IsGone(guest.Key, guest.Value, now, $"slot {guest.Key}")) Drop(connId);
            }
        }

        private static void CheckHost(int now)
        {
            if (State != ConnectionState.Connected || DisconnectRequested) return;
            if (!_peerValidated)
            {
                if (now - _connectedAtMs < WelcomeTimeoutMs) return;
                Plugin.Log.LogError($"[Net] No answer to the join request within {WelcomeTimeoutMs}ms.");
                EndSession(_joinKind == JoinKind.SteamHost ? ConnectText.FriendNoAnswer : ConnectText.NoAnswer);
                return;
            }
            if (!IsGone(0, now - _lastReceiveMs, now, "the host")) return;
            _droppedUnexpectedly = true;
            Disconnect();
        }

        public static void SendPing()
        {
            if (!IsConnected) return;
            SendMsg(MsgType.Ping, BitConverter.GetBytes(clock.ElapsedMilliseconds));
        }
        // Per-slot remote input. Slot 0 is the host human (never remote); slots
        // 1..3 carry each client's relayed input on the host, and on a client hold
        // the OTHER players' relayed input (its own slot simulates locally).
        public static InputState[] RemoteInputs = new InputState[MaxSlots];
        private static readonly int[] _fairLastMs = new int[MaxSlots];
        static NetManager()
        {
            for (int i = 0; i < MaxSlots; i++) RemoteInputs[i] = new InputState();
        }

        // ── Threads ───────────────────────────────────────────────────────────
        // Transport callbacks run on net threads. They touch no Unity API and no gameplay
        // state: they fill the queues / Pending* fields below or set a flag, and the pump
        // (main thread) does the rest.
        private static int _mainThreadId;
        internal static void BindMainThread() => _mainThreadId = Thread.CurrentThread.ManagedThreadId;
        internal static bool OnMainThread =>
            _mainThreadId == 0 || Thread.CurrentThread.ManagedThreadId == _mainThreadId;

        // Counts Start*/Disconnect. Callbacks of a transport that belongs to an earlier session
        // are ignored, so a late event cannot end or feed the session that replaced it.
        private static int _sessionId;

        // Callbacks that began before the number above changed can still be running (TCP does not wait for its
        // threads). Whoever ends a session waits for them before clearing what they fill.
        private static int _callbacks;
        [ThreadStatic] private static int _callbacksHere; // Steam calls back on the main thread
        private const int CallbackWaitMs = 1000;

        private static bool BeginCallback(int session)
        {
            Interlocked.Increment(ref _callbacks); // before the look: one of the two sides sees the other
            _callbacksHere++;
            if (session == _sessionId) return true;
            EndCallback();
            return false;
        }

        private static void EndCallback()
        {
            _callbacksHere--;
            Interlocked.Decrement(ref _callbacks);
        }

        // After the number has changed and the transport is stopped, which ends a send that hangs.
        private static void WaitForCallbacks()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (Interlocked.CompareExchange(ref _callbacks, 0, 0) > _callbacksHere)
            {
                if (clock.ElapsedMilliseconds > CallbackWaitMs)
                {
                    Plugin.Log.LogWarning($"[Net] A message of the ended session is still being handled after {CallbackWaitMs} ms.");
                    return;
                }
                Thread.Sleep(1);
            }
        }

        // True from StartHost/StartClient until we are back at the title screen with no connection.
        internal static bool SessionActive { get; private set; }
        internal static void TrackSessionActive(bool atTitleScreen)
        {
            if (!atTitleScreen || State != ConnectionState.Idle || !SessionActive) return;
            SessionActive = false;
            // Once more: the goodbye cleared all, but the old floor went on until now, and whoever asks for SessionActive noted what happened there.
            ModFeatures.RaiseSessionEnd();
        }

        // Like SessionActive, but only for the one who hosts: stays true after the session ended
        // until the title screen, while wizards of guests may still stand around.
        private static bool _hosting;
        internal static bool HostsSession => SessionActive && _hosting;

        // Guest: host clock minus local clock, in ms, both counted from the start of their game.
        // 0 on the host, and on a guest before the first Pong.
        internal static int HostClockOffsetMs => _hostClock.Ms;
        private static readonly ClockOffset _hostClock = new ClockOffset();

        private static void AddClockSample(long offsetMs)
        {
            lock (_hostClock) _hostClock.Add(offsetMs);
        }

        private static void ResetClock()
        {
            lock (_hostClock) _hostClock.Clear();
        }

#if DEBUG
        // Exceptions swallowed by the message dispatch and by pump stages.
        internal static int HandlerFaults;
        internal static volatile int LosesInputsOf = -1; // blow-before-press, guest: every input of this wizard is lost on the way
        internal static int MessagesRead; // given to the dispatch, whatever came of them
#endif

        // Set when the connection drops unexpectedly; consumed on the main thread.
        private static volatile bool _droppedUnexpectedly;
        public static bool DroppedUnexpectedly => _droppedUnexpectedly;
        public static void ClearDropFlag() => _droppedUnexpectedly = false;

        // The session must end; the pump calls Disconnect().
        private static int _disconnectRequested;
        private static bool DisconnectRequested => _disconnectRequested != 0;
        internal static bool ConsumeDisconnectRequest() =>
            Interlocked.Exchange(ref _disconnectRequested, 0) != 0;

        // Any thread: ends the session at the next pump and tells the player why.
        private static void EndSession(string notice)
        {
            _pendingNotice = notice;
            _disconnectRequested = 1;
        }

        // Text to show the player at the next pump.
        private static string? _pendingNotice;
        internal static string? ConsumePendingNotice() => Interlocked.Exchange(ref _pendingNotice, null);

        // Pending* fields: written on the net thread, latest wins; consumed on the main thread
        // with one atomic read. A Consume may return null if the value is already gone.

        // Scene relayed by the host. Stays pending until its load has started.
        // A newer one takes its place, but not what the older one would have done: see NewStart.
        private sealed class RelayedScene
        {
            public readonly string Name;
            public readonly bool NewStart; // this one, or one it took the place of, removed the wizards on the host
            public RelayedScene(string name, bool newStart) { Name = name; NewStart = newStart; }
        }

        private static RelayedScene? _pendingScene;
        private static string _lastRelayed = ""; // where the host is; only the dispatch and Disconnect use it
        public static string? PendingSceneName => _pendingScene?.Name;
        internal static bool PendingNewStart => _pendingScene?.NewStart ?? false;

        private static void SceneRelayed(string name)
        {
            bool newStart = RunChoices.NewStart(name, _lastRelayed);
            _lastRelayed = name;
            RelayedScene? older;
            RelayedScene newer;
            do
            {
                older = _pendingScene;
                newer = new RelayedScene(name, newStart || (older != null && older.NewStart));
            }
            while (Interlocked.CompareExchange(ref _pendingScene, newer, older) != older);
        }

        // Clears it only if no newer relay has arrived meanwhile.
        internal static void CompletePendingScene(string scene)
        {
            var pending = _pendingScene;
            if (pending != null && ReferenceEquals(pending.Name, scene)) Interlocked.CompareExchange(ref _pendingScene, null, pending);
        }

        private static string? _pendingBiomeOrder;
        public static string? PendingBiomeOrder => _pendingBiomeOrder;
        public static string? ConsumePendingBiomeOrder() => Interlocked.Exchange(ref _pendingBiomeOrder, null);

#if DEBUG
        // ── AutoTest wire-arrival oracle (DEBUG only) ─────────────────────
        // Monotonic arrival counts for the replay-relevant messages. The
        // Pending* fields are single-slot latest-wins consumed by the pump
        // every frame, so a once-per-frame scenario poller armed at Welcome
        // can MISS an arrival that was consumed before its next sample
        // (proven D3: autotest-runs/2026-08-25_18-48-39 client3 L76-87 —
        // BiomeOrder received AND applied post-rejoin yet sampled MISSING).
        // Counters make arrivals observable regardless of consumption timing;
        // scenarios zero them when arming fresh evidence so only POST-arm
        // traffic counts. Same documented-purpose pattern as
        // PlayerStateSync.HasStreamPos. Strictly MORE complete evidence than
        // the racy null-polling it replaces — never weaker.
        internal static int DebugBiomeArrivals;
        internal static int DebugLayoutArrivals;
        internal static int DebugSpawnArrivals;
        internal static int DebugTerrainArrivals;
        internal static int DebugRoomTransitionArrivals;
#endif

        // Set on the net thread when a LayoutData message arrives; consumed by the replay coroutine.
        private static byte[]? _pendingLayoutData;
        public static byte[]? PendingLayoutData => _pendingLayoutData;
        public static byte[] ConsumePendingLayoutData() => Interlocked.Exchange(ref _pendingLayoutData, null)!;

        // Set on the net thread when a SpawnData message arrives; applied once the level is ready.
        private static byte[]? _pendingSpawnData;
        public static byte[]? PendingSpawnData => _pendingSpawnData;
        public static byte[] ConsumePendingSpawnData() => Interlocked.Exchange(ref _pendingSpawnData, null)!;

        // Set on the net thread when a TerrainData message arrives; applied at GenerateWalls.
        private static byte[]? _pendingTerrainData;
        public static byte[]? PendingTerrainData => _pendingTerrainData;
        public static byte[] ConsumePendingTerrainData() => Interlocked.Exchange(ref _pendingTerrainData, null)!;

        // Invalidate any world-replay pendings at the exact
        // boundary where they lose validity — the start of a NEW generation.
        // Legit join-bundle traffic always arrives BEFORE the client's
        // generation begins (the bundle precedes its scene relay), so healthy
        // flows are untouched; only stale same-floor duplicates or leftovers
        // from an earlier floor can be non-empty here. Called from the client
        // StartGenerator prefix.
        internal static void ClearPendingWorldData()
        {
            _pendingLayoutData = null;
            _pendingSpawnData = null;
            _pendingTerrainData = null;
        }

        // Latest player state snapshot (latest-wins; stale frames are dropped).
        private static readonly LatestNews _pendingPlayerState = new LatestNews();
        private static readonly StreamOrder _playerStateOrder = new StreamOrder();
        public static byte[]? PendingPlayerState => _pendingPlayerState.Waiting;
        /// <param name="passed">Filled with those that came since the last picture and that this one took the place of.</param>
        internal static byte[]? ConsumePendingPlayerState(System.Collections.Generic.List<byte[]>? passed = null) => _pendingPlayerState.Take(passed);
        // Set on the net thread when a PvpMode message arrives; applied on the main thread.
        private static byte[]? _pendingPvpMode;
        public static byte[]? PendingPvpMode => _pendingPvpMode;
        public static byte[] ConsumePendingPvpMode() => Interlocked.Exchange(ref _pendingPvpMode, null)!;

#if DEBUG
        // Set on the net thread when the host broadcasts DriveGo (AutoTest
        // rendezvous); consumed on the main thread by the scenario tick.
        public static bool PendingDriveGo { get; private set; }
        public static void ConsumeDriveGo() => PendingDriveGo = false;
#endif

        // ── Message queues (net thread -> main thread) ────────────────────────
        // Order matters in all of them, and all but the snapshots are reliable events that must
        // not get lost, so the cap is far above anything a live session produces. Reaching it
        // on the host means a flooding guest, which is disconnected; on a guest the oldest
        // entry goes.
        private const int QueueCap = 4096;

        private sealed class BoundedQueue<T>
        {
            private readonly Queue<T> _items = new Queue<T>();
            private readonly int _cap;
            public BoundedQueue(int cap) { _cap = cap; }

            public bool TryAdd(T item)
            {
                lock (_items)
                {
                    if (_items.Count >= _cap) return false;
                    _items.Enqueue(item);
                    return true;
                }
            }

            public void AddDroppingOldest(T item)
            {
                lock (_items)
                {
                    if (_items.Count >= _cap) _items.Dequeue();
                    _items.Enqueue(item);
                }
            }

            public bool TryTake(out T item)
            {
                lock (_items)
                {
                    if (_items.Count > 0) { item = _items.Dequeue(); return true; }
                }
                item = default!;
                return false;
            }

            public void Clear() { lock (_items) _items.Clear(); }
            public int Count { get { lock (_items) return _items.Count; } }
        }

        private static byte[]? TakeOrNull(BoundedQueue<byte[]> queue) =>
            queue.TryTake(out var data) ? data : null;

        private static void Enqueue<T>(BoundedQueue<T> queue, T item, int connId, MsgType type)
        {
            if (queue.TryAdd(item)) return;
            if (IsHost)
            {
                ThrottledLog.Warn("queue", $"[Net] connId={connId} flooded the {type} queue - disconnecting it.");
                Drop(connId);
                return;
            }
            queue.AddDroppingOldest(item);
            ThrottledLog.Warn("queue", $"[Net] {type} queue is full - oldest entry dropped.");
        }

        private static readonly BoundedQueue<byte[]> pvpSkillDropQueue = new BoundedQueue<byte[]>(QueueCap);
        public static byte[]? DequeuePvpSkillDrop() => TakeOrNull(pvpSkillDropQueue);

        private static readonly BoundedQueue<byte[]> skillPickupQueue = new BoundedQueue<byte[]>(QueueCap);
        public static byte[]? DequeueSkillPickup() => TakeOrNull(skillPickupQueue);

        // Loot/economy result events (F7): a store withdraw must apply before a later
        // balance-dependent event.
        private static readonly BoundedQueue<Inbound> lootEventQueue = new BoundedQueue<Inbound>(QueueCap);
        internal static byte[]? DequeueLootEvent(out int senderSlot)
        {
            bool any = lootEventQueue.TryTake(out var m);
            senderSlot = m.SenderSlot;
            return any ? m.Data : null;
        }

        // Enemy-state snapshots, each fed to the interpolation buffers. Unreliable stream:
        // a small cap keeps a stall from building up stale frames.
        private static readonly BoundedQueue<byte[]> enemyStateQueue = new BoundedQueue<byte[]>(32); // each has only what changed
        public static byte[]? DequeueEnemyState() => TakeOrNull(enemyStateQueue);

        // Runtime/dynamic enemies (factory waves, summons) are created only on the host, which
        // assigns the id and replays the spawn here. The client must apply every one.
        private static readonly BoundedQueue<byte[]> enemySpawnQueue = new BoundedQueue<byte[]>(QueueCap);
        public static byte[]? DequeueEnemySpawn() => TakeOrNull(enemySpawnQueue);

        // Summoner minions; drained after the enemy spawns they refer to.
        private static readonly BoundedQueue<byte[]> entitySpawnQueue = new BoundedQueue<byte[]>(QueueCap);
        internal static byte[]? DequeueEntitySpawn() => TakeOrNull(entitySpawnQueue);

        // Hits on wizards; drained before the player state, which may already bring the death of the one hit.
        // Those of a standstill of this game are left out: health and state are in the player state.
        private static readonly BoundedQueue<Inbound> wizardHitQueue = new BoundedQueue<Inbound>(QueueCap);
        internal static byte[]? DequeueWizardHit()
        {
            while (wizardHitQueue.TryTake(out var m))
                if (NowMs - m.AtMs <= OldMs) return m.Data;
            return null;
        }

        // Survival-room wave-clear events: the host owns room progression; the client mirrors
        // the "wave N cleared" decision so its own gate logic fires.
        // NewFloor marks where the messages for the next floor begin.
        internal const int NewFloor = int.MaxValue;
        private static readonly BoundedQueue<int> survivalClearedQueue = new BoundedQueue<int>(QueueCap);
        public static bool TryDequeueSurvivalCleared(out int order)
        {
            if (survivalClearedQueue.TryTake(out order)) return true;
            order = -1;
            return false;
        }

        // Enemy death events: the host's enemy is removed before the next snapshot, so death
        // can't ride the snapshot - it's a discrete reliable msg.
        private static readonly BoundedQueue<byte[]> enemyDiedQueue = new BoundedQueue<byte[]>(QueueCap);
        public static byte[]? DequeueEnemyDied() => TakeOrNull(enemyDiedQueue);

        /// <summary>
        /// Guest: what the host has said of the enemies of this floor since the last time. The net thread goes on adding
        /// while this runs. What can only follow something else is taken first, so nothing is here without what it needs: a
        /// death without its enemy meant nothing, and that enemy then stood on this screen for good.
        /// </summary>
        internal static void TakeEnemyNews(List<byte[]> enemies, List<byte[]> minions, List<byte[]> deaths)
        {
            TakeOfThisFloor(enemyDiedQueue, deaths);
            TakeOfThisFloor(entitySpawnQueue, minions);
            TakeOfThisFloor(enemySpawnQueue, enemies);
        }

        private static void TakeOfThisFloor(BoundedQueue<byte[]> queue, List<byte[]> into)
        {
            into.Clear();
            while (queue.TryTake(out var data))
            {
                if (data.Length == 0) into.Clear(); // the mark of a new floor
                else into.Add(data);
            }
        }

        // ── Registered message handlers ───────────────────────────────────────
        // A feature claims a MsgType with Handle() instead of editing this file. Its messages
        // pass the same policy gate and slot forcing as every other, are queued, and reach the
        // handler on the main thread at pump order 650. senderSlot 0 = the host. On the host
        // a message of a forwarded type goes on to the other guests once its handler returned
        // without throwing.
        private struct Inbound
        {
            public int ConnId, SenderSlot;
            public int AtMs; // when it came, see ArrivedMs
            public MsgType Type;
            public byte[] Data;
        }
        private static readonly Action<int, byte[]>?[] _handlers = new Action<int, byte[]>?[256];
        private static readonly BoundedQueue<Inbound> inboundQueue = new BoundedQueue<Inbound>(QueueCap);
        private static readonly BoundedQueue<Inbound> aheadQueue = new BoundedQueue<Inbound>(QueueCap);
        private static readonly bool[] _ahead = new bool[256];

        internal static void Handle(MsgType t, Action<int, byte[]> onMainThread)
        {
            if (_handlers[(byte)t] != null)
            {
                Plugin.Log.LogError($"[Net] {t} already has a handler; the second one is ignored.");
                return;
            }
            _handlers[(byte)t] = onMainThread;
        }

        /// <summary>
        /// For what the host's enemies did in the state that they are in. The host tells of it and of the blow that ends that state in one frame, both arrive
        /// together, and the states are shown before the other messages are handed out: at 650 the word was about a state that was over.
        /// </summary>
        internal static void HandleAhead(MsgType t, Action<int, byte[]> onMainThread)
        {
            Handle(t, onMainThread);
            _ahead[(byte)t] = true;
        }

        // What is shown for a moment only. After this game has stood still it would come all at once, long after the event.
        private const int OldMs = 2000;
        private static bool IsForTheMoment(MsgType type) => type == MsgType.HitNumbers || type == MsgType.PingEmote || type == MsgType.DragonFlight || type == MsgType.WaveWay;

        // Steam's packets are read on the main thread: one may have waited there since the last frame.
        private static int ArrivedMs => _callbacksHere > 0 && _mainThreadId == Thread.CurrentThread.ManagedThreadId ? _lastCheckMs : NowMs;

        private static int? _readsFrom;

        /// <summary>When the message came whose handler runs right now; else now (ms).</summary>
        internal static int HeardAtMs => _readsFrom ?? NowMs;

        internal static void DeliverRegistered()
        {
            DeliverAhead();
            Deliver(inboundQueue);
        }

        /// <summary>Guest: after the states and deaths of enemies were taken from their queues, and before one is shown. What was sent before them is here by then.</summary>
        internal static void DeliverAhead() => Deliver(aheadQueue);

        private static void Deliver(BoundedQueue<Inbound> queue)
        {
            while (queue.TryTake(out var m))
            {
                if (IsForTheMoment(m.Type) && NowMs - m.AtMs > OldMs) continue;
                if (IsHost && m.Type == MsgType.PlayerConfig && RunRestore.KeepBack(m.SenderSlot, m.Data)) continue;
                try
                {
                    if (IsHost && m.Type == MsgType.PlayerConfig) m.Data = GuestClaims.Correct(m.SenderSlot, m.Data);
                    _readsFrom = m.AtMs;
                    _handlers[(byte)m.Type]!(m.SenderSlot, m.Data);
                    if (IsHost && MsgPolicy.HostForwards(m.Type, m.Data))
                        SendToAllExcept(m.ConnId, m.Type, m.Data);
                }
                catch (Exception e) { WolMultiplayer.Pump.Fault($"handler {m.Type}", e); }
                finally { _readsFrom = null; }
            }
        }

        // ── Peer events for features (net thread -> pump 700) ─────────────────
        private enum PeerEventKind { Joined, Left, Welcome }
        private struct PeerEvent
        {
            public readonly PeerEventKind Kind;
            public readonly int Slot;
            public PeerEvent(PeerEventKind kind, int slot) { Kind = kind; Slot = slot; }
        }
        // By slot. After a long frame the messages of somebody who is back are here before the news
        // that they were gone.
        private static readonly int[] _leftNotRaised = new int[MaxSlots];
        internal static bool HasUnseenLeave(int slot) => _leftNotRaised[slot] > 0;
        private static readonly BoundedQueue<PeerEvent> _peerEvents = new BoundedQueue<PeerEvent>(QueueCap);

        internal static void RaisePeerEvents()
        {
            while (_peerEvents.TryTake(out var e))
            {
                switch (e.Kind)
                {
                    case PeerEventKind.Joined: ModFeatures.RaisePeerJoined(e.Slot); break;
                    case PeerEventKind.Left:
                        System.Threading.Interlocked.Decrement(ref _leftNotRaised[e.Slot]);
                        ModFeatures.RaisePeerLeft(e.Slot);
                        break;
                    case PeerEventKind.Welcome: ModFeatures.RaiseWelcome(e.Slot); break;
                }
            }
        }

        // The winner's rematch/exit selection, relayed from the DECIDER (the winner's
        // instance) to the peer. 0 = rematch (Confirm), 1 = exit (Cancel), -1 = none.
        private static volatile int _pendingPvpChoice = -1;
        public static int? PendingPvpChoice
        {
            get { int c = _pendingPvpChoice; return c < 0 ? (int?)null : c; }
        }
        public static void ConsumePvpChoice() => _pendingPvpChoice = -1;
        // Host: bit n = the guest in slot n may decide now. Set by VersusRound.
        internal static volatile int PvpDeciders;

        // One queue per slot, so one player's burst never delays another's presses.
        private static readonly PressQueue[] _presses = NewPressQueues();
        private static PressQueue[] NewPressQueues()
        {
            var queues = new PressQueue[MaxSlots];
            for (int i = 0; i < queues.Length; i++) queues[i] = new PressQueue();
            return queues;
        }
        internal static int WaitingPresses(int slot) => _presses[slot].Count;

        private static ITransport? _transport;
        private static readonly object inputLock = new object();

        // Which transport is active this session (for the HUD/logs).
        public static bool UsingUdp { get; private set; }

        // Build the active transport and wire its callbacks. All implement ITransport, so nothing
        // above this method changes. target: what a guest joins, null for a host.
        private static ITransport CreateTransport(JoinTarget? target)
        {
            UsingUdp = Plugin.UseUdp != null && Plugin.UseUdp.Value;
            ITransport direct = UsingUdp ? new UdpTransport() : (ITransport)new TcpTransport();
            var steam = SteamInvites.CreateTransport(target); // null: not this time
            ITransport t = steam == null ? direct
                : target == null ? new HostTransports(direct, steam) : (ITransport)steam;
            int session = _sessionId;
            t.OnPeerConnected = connId =>
            {
                if (!BeginCallback(session)) return;
                try { OnPeerConnected(connId); } finally { EndCallback(); }
            };
            t.OnPeerDisconnected = (connId, unexpected) =>
            {
                if (!BeginCallback(session)) return;
                try { OnPeerDisconnectedConn(connId, unexpected); } finally { EndCallback(); }
            };
            t.OnConnectFailed = why =>
            {
                if (!BeginCallback(session)) return;
                try { EndSession(why); } finally { EndCallback(); }
            };
            t.OnMessage = (connId, type, data) =>
            {
                if (!BeginCallback(session)) return;
                try { DispatchMsg(connId, type, data); } finally { EndCallback(); }
            };
            t.IsJoined           = IsJoined;
            var udp = direct as UdpTransport;
            if (udp != null)
            {
                udp.IsOrderlyLeave = IsOrderlyLeave; // teardown grace
                udp.Password = _password;
            }
            string name = UsingUdp ? "UDP (LiteNetLib)" : "TCP";
            if (steam != null) name = target == null ? name + " + Steam" : "Steam";
            Plugin.Log.LogInfo($"[Net] Transport = {name}");
            return t;
        }

        // Replacing _transport alone would leak the old
        // instance's listener/dial threads and let stale dials and Hellos race
        // fresh attempts (the redial-churn class). Stop synchronously first.
        private static void StopStaleTransport()
        {
            var stale = _transport;
            _transport = null;
            if (stale == null) return;
            try { stale.Stop(); }
            catch (Exception e) { Plugin.Log.LogWarning($"[Net] Stale transport stop failed: {e.Message}"); }
        }

        private static void BeginSession()
        {
            Interlocked.Increment(ref _sessionId);
            _toDial = null;
            StopStaleTransport();
            WaitForCallbacks();
            _disconnectRequested = 0;
            PumpStages.OnSessionStarting();
            _password = Settings.GetString(PasswordSetting);
            _inputSeq = 0;
            Array.Clear(_ownPresses, 0, _ownPresses.Length);
            _ownDown = 0;
            lock (inputLock) _streams = new InputStreams();
            lock (_peerLock) ClearPeers();
            _sessionSlot = -1;
            SessionActive = true;
        }

        public static void StartHost()
        {
            BeginSession();
            IsHost = _hosting = true;
            State = ConnectionState.Hosting;
            OwnSlot = 0; // the host human is slot 0
            _admittedPlayers = Plugin.MaxPlayersValue;
            _transport = CreateTransport(null);
            int port = Port;
#if DEBUG
            if (Plugin.AutoTestListenPort != null && Plugin.AutoTestListenPort.Value > 0)
                port = Plugin.AutoTestListenPort.Value;
#endif
            try { _transport.StartHost(port, Math.Max(1, _admittedPlayers - 1)); }
            catch (Exception e)
            {
                // A transport start failure (bind error, dependency throw) must not
                // leave us wedged in Hosting — the AutoTest client retries only from
                // Idle, and so would any future reconnect logic.
                Plugin.Log.LogError($"[Net] StartHost failed: {e.Message}");
                EndSession(ConnectText.CannotHost);
            }
        }

        // By address: the title menu and the test scenarios.
        public static void StartClient(string hostIP) => StartClient(JoinTarget.Direct(hostIP, Port));

        // What this player joined last, for ReconnectFlow.
        internal static JoinTarget? LastTarget { get; private set; }

        // A guest connects only when all patches are in: what the host sends goes through them, and putting
        // them in at once would stop the picture for seconds. Until then the target waits here, in the state
        // Connecting, so the window with Cancel is there. No time limit has begun: each counts from the dial.
        private static bool _mayDial;
        private static JoinTarget? _toDial;

        /// <summary>Guest: the patches are not in yet, so it has not begun to connect.</summary>
        internal static bool WaitsToDial => _toDial != null;

        /// <summary>The patches are in. From now on StartClient connects at once.</summary>
        internal static void AllowDialing()
        {
            _mayDial = true;
            Dial();
        }

        internal static void StartClient(JoinTarget target)
        {
            LastTarget = target;
            BeginSession();
            IsHost = _hosting = false;
            State = ConnectionState.Connecting;
            _joinKind = target.Kind;
            _joinSecret = target.JoinSecret;
            _transport = CreateTransport(target);
            _toDial = target;
            if (_mayDial) Dial();
            else Plugin.Log.LogInfo("[Net] Connecting as soon as the patches are in.");
        }

        private static void Dial()
        {
            JoinTarget? target = _toDial;
            _toDial = null;
            if (target == null || _transport == null) return;
#if DEBUG
            // Test harness only: dial a local delay relay instead of the host.
            if (target.Kind == JoinKind.Direct &&
                Plugin.AutoTestConnectPort != null && Plugin.AutoTestConnectPort.Value > 0)
                target = JoinTarget.Direct(target.Address, Plugin.AutoTestConnectPort.Value);
#endif
            try { _transport.StartClient(target); }
            catch (Exception e)
            {
                Plugin.Log.LogError($"[Net] StartClient failed: {e.Message}");
                EndSession(ConnectText.NoAnswer);
            }
        }

        // ── Orderly exit announcement (teardown grace) ──────
        // A DELIBERATE local quit announces itself on the wire BEFORE tearing
        // the link down, so the surviving side logs an orderly goodbye instead
        // of an anomaly-class disconnect warning. Evidence: AutoTest clients
        // quit during the host finish-grace and every clean goodbye surfaced
        // as "[Net/UDP] … disconnected: RemoteConnectionClose" on the host
        // (G6 teardown-echo class). Genuine drops never send Leave and keep
        // their full warnings — nothing is suppressed but the false alarm.
        private const int HostGoodbyeMs = 100;
        public static void OrderlyExit()
        {
            if (_transport == null || !IsConnected) return;
            try
            {
                SendMsg(IsHost ? MsgType.HostLeft : MsgType.Leave, new byte[0]);
                // A guest that misses it would try to reconnect to nobody. Time to send it a second
                // time if it gets lost, and for the guests to read it before the line closes.
                if (IsHost) Thread.Sleep(HostGoodbyeMs);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[Net] OrderlyExit announce failed: {e.Message}"); }
        }

        // connIds that announced a deliberate Leave; consulted by the transport
        // layer when their disconnect event lands. Guarded by _peerLock.
        private static readonly HashSet<int> _orderlyLeaves = new HashSet<int>();

        // By slot: whether its last player said goodbye. Written before OnPeerLeft is raised.
        private static readonly bool[] _leftOnPurpose = new bool[MaxSlots];
        internal static bool LeftOnPurpose(int slot) => _leftOnPurpose[slot];
        private static bool IsOrderlyLeave(int connId)
        {
            lock (_peerLock) return _orderlyLeaves.Contains(connId);
        }

        private static bool IsJoined(int connId)
        {
            lock (_peerLock) return _peerSlot.TryGetValue(connId, out int slot) && slot > 0;
        }

        // ── Transport callbacks (invoked on the transport's net thread(s)) ────
        private static void OnPeerConnected(int connId)
        {
            if (IsHost)
            {
                lock (_peerLock)
                {
                    _peerSlot[connId] = -1; // pending until its Hello is accepted
                    _lastRecvByConn[connId] = NowMs;
                    _floodGuards[connId] = new FloodGuard(NowMs);
                }
                ThrottledLog.Info("awaiting", $"[Net] Peer connId={connId} awaiting join handshake.", burst: 5);
                // The client will send its Hello now; we answer Welcome/Reject there.
                return;
            }

            // CLIENT path: the connection is up — start the join handshake.
            _lastReceiveMs = _connectedAtMs = NowMs;
            _standstills[0].Begins(NowMs);
            _peerValidated = false;
            OwnSlot = -1;
            State = ConnectionState.Connected;
            SendHello();
            Plugin.Log.LogInfo("[Net] Connected — requesting join slot...");
        }

        private static void OnPeerDisconnectedConn(int connId, bool unexpected)
        {
            if (!IsHost)
            {
                OnPeerDisconnectedClientDrop(unexpected);
                return;
            }

            // An announced Leave (deliberate exit) downgrades this goodbye from
            // anomaly-class warning to orderly INFO — the teardown grace.
            int slot = ReleaseSlot(connId);

            if (slot > 0)
            {
                if (LeftOnPurpose(slot))
                    Plugin.Log.LogInfo($"[Net] Slot {slot} (connId={connId}) left the session (orderly goodbye).");
                else
                    Plugin.Log.LogWarning($"[Net] Slot {slot} (connId={connId}) left the session.");
            }
        }

        private static void OnPeerDisconnectedClientDrop(bool unexpected)
        {
            // Client path: losing THE connection is a session-ending event - unless the session
            // is already ending (the host closes the link right after a Reject).
            if (!unexpected || State != ConnectionState.Connected || DisconnectRequested) return;
            if (!_peerValidated)
            {
                EndSession("The host closed the connection. The game may be full.");
                return;
            }
            // This order: a pump between the two lines ends the session first, and returns to
            // the title screen one frame later.
            _disconnectRequested = 1;
            _droppedUnexpectedly = true;
        }

        private static int PeerCount
        {
            get
            {
                // Only peers holding a REAL slot count. Pending
                // pre-handshake dials (slot -1) would inflate this and could
                // false-GREEN join predicates against a ghost connection.
                lock (_peerLock)
                {
                    int slotted = 0;
                    foreach (var kv in _peerSlot) if (kv.Value > 0) slotted++;
                    return slotted;
                }
            }
        }
        // Test/observability surface: number of currently registered peers.
        public static int PeerSlotCount => PeerCount;
        // True when a live network peer HOLDS this slot (granted via Welcome).
        public static bool IsSlotConnected(int slot)
        {
            lock (_peerLock)
            {
                foreach (var s in _peerSlot.Values) if (s == slot) return true;
            }
            return false;
        }

        private static InputStreams _streams = new InputStreams(); // under inputLock

        private static byte[] PackInput(int to, InputState state, bool forPuppets)
        {
            lock (inputLock)
            {
                state.Blow = IsHost ? FreshBlow(state.Slot) : WolMultiplayer.WizardHitSync.LastBlow(state.Slot);
                return _streams.Pack(to, state, forPuppets);
            }
        }

        // For the log, counted since the last call.
        internal static void TakeInputLosses(out int lost, out int recovered, out int dropped)
        {
            lock (inputLock)
            {
                lost = _streams.Lost;
                recovered = _streams.Recovered;
                dropped = _streams.Dropped;
                _streams.Lost = _streams.Recovered = _streams.Dropped = 0;
            }
        }

        // The last repeat of a blow's news leaves after 0.3 s (HitNews).
        private const int BlowNewsMs = 300;
        private static readonly ushort[] _blow = new ushort[MaxSlots]; // under inputLock: input is passed on by the network's thread
        private static readonly int[] _blowAtMs = new int[MaxSlots];

        /// <summary>Host: this blow has just stunned or frozen the wizard.</summary>
        internal static void NoteBlow(int slot, ushort number)
        {
            lock (inputLock)
            {
                _blow[slot] = number;
                _blowAtMs[slot] = NowMs;
                _releases[slot].Blow(number);
                for (int skill = 0; skill < InputState.Skills; skill++)
                {
                    var count = WolMultiplayer.RefusedCounts.Of(slot, skill);
                    _releases[slot].Had(skill, count.Press, count.Last);
                }
            }
        }

        // Host, under inputLock. Before anybody uses them, the other guests too.
        private static readonly ReleaseCounts[] _releases = NewReleases();
        private static ReleaseCounts[] NewReleases()
        {
            var all = new ReleaseCounts[MaxSlots];
            for (int slot = 0; slot < all.Length; slot++) all[slot] = new ReleaseCounts();
            return all;
        }

        private static void CountReleases(int slot, List<InputStreams.Edge> edges)
        {
            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                byte casts = _releases[slot].Of(edge.Pressed, edge.Released, edge.Seq, edge.Blow, edge.Casts);
                if (casts == edge.Casts) continue;
                ThrottledLog.Info("release-count", $"[InputRelay] a release of slot {slot} says {edge.Casts} casts, from before its player heard of the last blow; {casts} had begun here by then", burst: 10);
                edge.Casts = casts;
                edges[i] = edge;
            }
        }

        // Host, under inputLock. Only one whose news can still be on its way: a guest that has just joined never hears of an older one.
        private static ushort FreshBlow(int slot) =>
            _blow[slot] != 0 && unchecked(NowMs - _blowAtMs[slot]) < BlowNewsMs ? _blow[slot] : (ushort)0;

        private static ushort _inputSeq;
        internal static ushort LastInputSeq => _inputSeq;
        /// <summary>Whether the own inputs get their numbers. Also those of a host that is alone just now: who joins a moment later has to hear by which press its wizard casts, and
        /// a press without a number of its own went by that of the last one that anybody heard (join-held 2026-12-29_16-11-08, "press 0").</summary>
        internal static bool CountsInputs => IsConnected || IsHost && State == ConnectionState.Hosting;
        internal static ushort NextInputSeq => Numbers.After(_inputSeq);
        private static readonly ushort[] _ownPresses = new ushort[InputState.Skills];
        private static ushort _ownDown; // the buttons that the others hold down by the last input

        // With the number of casts, as any release (clear-view-4p 2027-01-02_00-40-40, 68.0 s: a copy in a long picture made one swing of two).
        private static void LetGoUnsaid(InputState state, ushort gone)
        {
            for (int skill = 0; skill < InputState.Skills; skill++)
                if ((gone & 1 << skill) != 0) state.ReleasedButtons.Add(WolMultiplayer.InputCapture.GameplayActions[skill]);
        }

        // The own wizard and the press of this frame, which it has met, as InputState.Casts says it.
        private static byte WhatPressDid(int slot, int skill)
        {
            if (WolMultiplayer.OwnActionPrediction.SignsAfterTheDash(skill)) return InputState.ToSign(skill);
            bool begins = WolMultiplayer.OwnActionPrediction.StartsAnew == skill || WolMultiplayer.OwnActionPrediction.SignsLater(skill);
            bool cast = begins || WolMultiplayer.AttackDice.CastsSincePress(slot, skill) > 0, signs = begins || WolMultiplayer.OwnActionPrediction.UsedSignature(slot, skill);
            byte casts = (byte)InputState.CastByPress(cast, WolMultiplayer.VolleyShots.CutByPress(slot));
            return signs ? InputState.Signed(0, casts, skill, !PlayerStateSync.HealsInstead(slot))
                : WolMultiplayer.ColdDashes.OwnWasPlain(skill, NextInputSeq) ? InputState.Plain(0, casts) : casts;
        }

        public static void SendInput(InputState state)
        {
            ushort gone = InputState.GoneUnsaid(ref _ownDown, InputState.MaskOf(state.PressedButtons), InputState.MaskOf(state.ReleasedButtons), InputState.MaskOf(state.HeldButtons));
            if (gone != 0) LetGoUnsaid(state, gone);
            int skill = InputState.CountsCasts(InputState.MaskOf(state.PressedButtons), InputState.MaskOf(state.ReleasedButtons));
            int up = InputState.FirstSkill(InputState.MaskOf(state.ReleasedButtons)), down = InputState.FirstSkill(InputState.MaskOf(state.PressedButtons));
            byte ofPress = 0;
            int signs = -1;
            // The signature takes every other press of its frame along.
            for (int one = down; one >= 0 && one < InputState.Skills && signs < 0; one++)
            {
                if (!state.PressedButtons.Contains(WolMultiplayer.InputCapture.GameplayActions[one])) continue;
                byte did = WhatPressDid(state.Slot, one);
                InputState.Unsigned(0, did, out signs);
                if (one == down || signs >= 0) ofPress = did;
            }
            // It cast with this press and fell in the same frame: said to be the ghost's, the press made a ghost emote that nobody had asked for on every other
            // screen (moments-4 2026-12-29_01-40-28, 66.8 s).
            bool fallen = InputState.IsOfGhost(PlayerStateSync.IsFallen(state.Slot), up < 0 && down >= 0 && WolMultiplayer.AttackDice.CastsSincePress(state.Slot, down) > 0);
            state.Casts = fallen ? InputState.ByFallen : up < 0 ? ofPress : (byte)Math.Min(InputState.MostCasts, WolMultiplayer.AttackDice.RealCastsSincePress(state.Slot, up));
            state.Beside = fallen || up < 0 ? (byte)0 : ofPress;
            state.Pulls = IsHost ? (byte)0 : WolMultiplayer.SurvivalRoomSync.PullsBehind();
            state.Loadout = skill >= 0 && state.PressedButtons.Count > 0 ? PlayerConfigSync.NumberForPress() : (byte)0;
            state.Seq = _inputSeq = NextInputSeq;
#if DEBUG
            StickNotes.Heard(state.Slot, state.MoveVector, state.Seq);
#endif
            InputState.NotePresses(_ownPresses, InputState.MaskOf(state.PressedButtons), state.Seq);
            if (!fallen) WolMultiplayer.OwnActionPrediction.PressSent(state.Seq, signs);
            if (!IsHost) SendMsg(MsgType.InputState, PackInput(0, state, false));
            else
                for (int slot = 1; slot < MaxSlots; slot++)
                    if (ConnIdOfSlot(slot) >= 0) SendToSlot(slot, MsgType.InputState, PackInput(slot, state, true));
            if (IsConnected) InputRelayStats.OnSent(state.PressedButtons.Count > 0 || state.ReleasedButtons.Count > 0);
        }

        internal static int ReliableQueueDepth => _transport?.ReliableQueueDepth ?? 0;
        internal static int UnreliableRoom => _transport?.UnreliableRoom ?? int.MaxValue;

        // Send a typed message (callable from any thread). Host: to every SLOTTED peer - peers
        // that have not completed the handshake get nothing but their Welcome/Reject. Guest: to
        // the host. The transport handles framing/reliability; delivery mode is chosen centrally.
        // Hello and Pong BYPASS the session gate: Hello IS the join request (the
        // client is by definition not "connected" yet), and Pong keeps the liveness
        // probe working across every state transition (found live 2026-08-25:
        // gating them left the client unable to join at all and silenced RTT).
        public static void SendMsg(MsgType type, byte[] data) => SendMsg(type, data, MsgDelivery.DeliveryFor(type));

        internal static void SendMsg(MsgType type, byte[] data, DeliveryMode delivery)
        {
            var transport = _transport;
            if (transport == null) return;
            if (IsHost)
            {
                foreach (int connId in _slottedConns) transport.Send(connId, type, data, delivery);
                return;
            }
            if (!IsConnected && type != MsgType.Hello && type != MsgType.Pong) return;
            transport.Broadcast(type, data, delivery); // a guest has exactly one connection
        }

        // Targeted send (handshake replies, per-peer biome orders). Host-side.
        // Parameter names are bound by the F4RejectSpy test patch.
        internal static void SendTo(int connId, MsgType type, byte[] data, DeliveryMode delivery)
        {
            if (!IsHost) return;
            _transport?.Send(connId, type, data, delivery);
        }

        internal static void SendToSlot(int slot, MsgType type, byte[] data)
        {
            int connId = ConnIdOfSlot(slot);
            if (connId >= 0) SendTo(connId, type, data, MsgDelivery.DeliveryFor(type));
        }

        // Host: every slotted peer but one.
        internal static void SendToAllExcept(int connId, MsgType type, byte[] data)
        {
            if (!IsHost) return;
            var delivery = MsgDelivery.DeliveryFor(type);
            foreach (int other in _slottedConns)
                if (other != connId) SendTo(other, type, data, delivery);
        }

        // Host: the newest input whose buttons this slot's wizard sees now. Presses wait their turn, one a frame.
        internal static ushort MetInput(int slot)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].Met(RemoteInputs[slot].Seq); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See <see cref="PressQueue.SawPressesTo"/>.</summary>
        internal static ushort SawPressesTo(int slot)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].SawPressesTo(RemoteInputs[slot].Seq); }
            finally { Monitor.Exit(inputLock); }
        }

        // A press can be said for as long as its number lies behind the newest one: half of all numbers, nine minutes. This leaves three for the way.
        private const int OldestHeld = 20000;

        /// <summary>Host, every frame: the button of the arcana that this player holds, or -1. See <see cref="InputStreams.Holds"/>.</summary>
        internal static void SayHeld(int slot, int skill, bool signature, UnityEngine.Vector2 aim)
        {
            ushort press = skill < 0 ? (ushort)0 : LastPress(slot, skill);
            Monitor.Enter(inputLock);
            try
            {
                ushort newest = slot == OwnSlot ? _inputSeq : RemoteInputs[slot].Seq;
                if (press == 0 || (ushort)(newest - press) > OldestHeld)
                {
                    _streams.Holds(slot, null);
                    return;
                }
                _streams.Holds(slot, new InputStreams.Edge
                {
                    Seq = press, Pressed = (ushort)(1 << skill), Aim = aim,
                    Casts = signature ? InputState.Signed(0, 1, skill) : (byte)1
                });
            }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See <see cref="PressQueue.CastWaits"/> and <see cref="CastFirst.IsUnheard"/>.</summary>
        internal static bool CastWaits(int slot, int skill, ushort press)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].CastWaits(skill, press) || CastFirst.IsUnheard(press, _streams.Newest(slot)); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>How far that press has come. Only for a cast that still comes (CastWaits, or PlayerStateSync.BeginsOwed).</summary>
        internal static CastStep StepOf(int slot, int skill, ushort press)
        {
            Monitor.Enter(inputLock);
            try { return CastFirst.IsUnheard(press, _streams.Newest(slot)) ? CastStep.Unheard : _presses[slot].CastWaits(skill, press) ? CastStep.Waits : CastStep.Owed; }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See <see cref="PressQueue.CastComes"/>.</summary>
        internal static bool CastComes(int slot, ushort applied)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].CastComes(applied); }
            finally { Monitor.Exit(inputLock); }
        }

        // Guest: another player's wizard sees its last press of this button once more, in the next frame. True: that press is for the signature.
        internal static bool RepeatPress(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try
            {
                _presses[slot].Repeat(RemoteInputs[slot], skill);
                return _presses[slot].WasSignature(skill);
            }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>Nothing has been heard from this player for a moment: see <see cref="PressQueue.IsSilent"/>. Not one who has never said anything.</summary>
        internal static bool IsSilent(int slot)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].HasSpoken && _presses[slot].IsSilent(NowMs); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>The button of this player is down by what the wizard has seen, but may be up, or is: see <see cref="PressQueue.IsSilent"/>
        /// and <see cref="PressQueue.ReleaseWaits"/>.</summary>
        internal static bool MayBeUp(int slot, string button)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].IsSilent(NowMs) || _presses[slot].ReleaseWaits(button); }
            finally { Monitor.Exit(inputLock); }
        }

        // Another player's wizard: the button is up, but their own wizard began one more cast with it than this one
        // so far (PressQueue.OwedMs). Only within the same series of casts: a blow ends it here for good.
        internal static bool OwesCast(int slot, string button)
        {
            int skill = Array.IndexOf(WolMultiplayer.InputCapture.GameplayActions, button);
            if (skill < 0 || skill >= InputState.Skills) return false;
            int owed, begun = WolMultiplayer.AttackDice.RealCastsSincePress(slot, skill);
            Monitor.Enter(inputLock);
            try { owed = _presses[slot].CastsOwed(skill, (int)_gameMs, begun); }
            finally { Monitor.Exit(inputLock); }
            if (owed < 2 || begun == 0 || PlayerStateSync.ButtonOfCast(slot) != skill) return false; // its arcana may have been swapped meanwhile (moments-1 2026-12-30_19-02-02, 207.2 s)
            WolMultiplayer.CastHands.InARow(slot, skill, out int here, out int there);
            if (!PressQueue.IsOwed(here, there)) return false;
            ThrottledLog.Info("owes-cast", $"[InputRelay] {button} of slot {slot} stays down: {here} of {there} casts begun here");
            return true;
        }

        // Another player's wizard sees a press for the signature in this frame, and the button is up again already (RepeatPress). The game begins a signature
        // only with a button that is down, and would cast the ordinary arcana.
        internal static bool TapsSignature(int slot, string button)
        {
            if (!RemoteInputs[slot].PressedButtons.Contains(button)) return false;
            int skill = Array.IndexOf(WolMultiplayer.InputCapture.GameplayActions, button);
            return skill >= 0 && skill < InputState.Skills && IsSignaturePress(slot, skill) && !WolMultiplayer.HeldCasts.Waits(slot, button);
        }

        /// <summary>The wizard sees this press once more in this frame. One in the last part of a cast asks for buttons that are down, not for presses.</summary>
        internal static bool RepeatsNow(int slot, string button) =>
            RemoteInputs[slot].PressedButtons.Contains(button) && _presses[slot].RepeatsNow(Array.IndexOf(WolMultiplayer.InputCapture.GameplayActions, button));

        // The other way round: the button went up here just after another cast had begun.
        private static void EndExtraCasts()
        {
            for (int slot = 0; slot < MaxSlots; slot++)
            {
                int skill = slot == OwnSlot ? -1 : PlayerStateSync.CastingSlot(slot);
                if (skill < 0 || skill >= InputState.Skills) continue;
                int casts;
                Monitor.Enter(inputLock);
                try { casts = _presses[slot].CastsOwed(skill, (int)_gameMs); }
                finally { Monitor.Exit(inputLock); }
                if (casts == 0) continue;
                WolMultiplayer.CastHands.InARow(slot, skill, out int here, out int there);
                if (PressQueue.IsOneTooMany(here, there)) PlayerStateSync.EndExtraCast(slot);
            }
        }

        private static bool StillToCast(int slot, int skill, int casts)
        {
            int here = WolMultiplayer.AttackDice.CastsSincePress(slot, skill);
            bool parries = PlayerStateSync.Parries(slot); // at its end the game takes a button that is down, as after a slide
            if (here > 0 || parries) WolMultiplayer.CastHands.InARow(slot, skill, out here, out casts); // what its player cast before that parry is over there too
            return PressTurn.IsStillToCast(PlayerStateSync.ButtonOfCast(slot), parries || PlayerStateSync.Slides(slot), skill, here, casts);
        }

        // Under inputLock. Another arcana that is down was cast on the player's own screen, and this slot's wizard has yet to begin it. inTheAir: only one that lifts it.
        private static bool HeldIsToCome(int slot, int but, bool inTheAir)
        {
            if (but < 0) return false;
            for (int skill = 0; skill < InputState.Skills; skill++)
            {
                if (inTheAir && !IsHost && skill != but && _presses[slot].LeftOut(skill) && WolMultiplayer.OwnActionPrediction.Lifts(slot, skill)
                    && WolMultiplayer.AttackDice.CastsSincePress(slot, skill) == 0 && PlayerStateSync.MayComeAfterAll(slot, skill, _presses[slot].LastPress(skill))) return true;
                if (skill == but || !RemoteInputs[slot].HeldButtons.Contains(WolMultiplayer.InputCapture.GameplayActions[skill])
                    || _presses[slot].LeftOut(skill) || inTheAir && !WolMultiplayer.OwnActionPrediction.Lifts(slot, skill)) continue;
                if (PressTurn.HeldIsToCome(WolMultiplayer.AttackDice.CastsSincePress(slot, skill), WolMultiplayer.HeldCasts.IsWaiting(slot, skill, _presses[slot].LastPress(skill)),
                    PlayerStateSync.ButtonOfCast(slot) >= 0, WolMultiplayer.CastHands.NextHasBegun(slot, skill, out _))) return true;
            }
            return false;
        }

        // The input with the last press of this skill button that this slot's wizard has seen.
        internal static ushort LastPress(int slot, int skill)
        {
            if (slot == OwnSlot) return _ownPresses[skill];
            Monitor.Enter(inputLock);
            try { return _presses[slot].LastPress(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.WasIdle.</summary>
        internal static bool IsIdlePress(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].WasIdle(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.WasCastThere.</summary>
        internal static bool WasCastThere(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].WasCastThere(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.WasPlainThere.</summary>
        internal static bool WasPlainThere(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].WasPlainThere(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.WasFullThere.</summary>
        internal static bool WasFullThere(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].WasFullThere(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>This button is down for the wizard of another player, or goes down in this frame.</summary>
        internal static bool IsButtonDown(int slot, int skill)
        {
            string button = WolMultiplayer.InputCapture.GameplayActions[skill];
            Monitor.Enter(inputLock);
            try { return RemoteInputs[slot].HeldButtons.Contains(button) || RemoteInputs[slot].PressedButtons.Contains(button); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.MetStun.</summary>
        internal static void PressMetStun(int slot)
        {
            Monitor.Enter(inputLock);
            try { _presses[slot].MetStun(RemoteInputs[slot].PressedButtons); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.MetBeside.</summary>
        internal static ushort MetBeside(int slot, int skill, ushort met)
        {
            ushort here = MetInput(slot);
            if (skill < 0) return here;
            Monitor.Enter(inputLock);
            try { return _presses[slot].MetBeside(skill, here, met); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>See PressQueue.LaterPressWaits.</summary>
        internal static bool LaterPressWaits(int slot, int skill, ushort met)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].LaterPressWaits(skill, met); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>Another player's wizard: its last press of this button is for the signature, and it has not cast with it yet.</summary>
        internal static bool IsSignaturePress(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try
            {
                if (!_presses[slot].WasSignature(skill)) return false;
            }
            finally { Monitor.Exit(inputLock); }
            return WolMultiplayer.AttackDice.CastsSincePress(slot, skill) == 0;
        }

        /// <summary>Another player's wizard: see <see cref="PressQueue.IsToSign"/>.</summary>
        internal static bool IsToSign(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].IsToSign(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>Guest, with the news that the host's wizard casts: see <see cref="PressQueue.SignedThere"/>. False: that press did not tell of a signature in a dash.</summary>
        internal static bool SignedThere(int slot, int skill, ushort met)
        {
            Monitor.Enter(inputLock);
            try
            {
                if (!_presses[slot].WasToSign(skill) || (short)(met - _presses[slot].LastPress(skill)) < 0) return false;
                _presses[slot].SignedThere(skill);
                return true;
            }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>Another player's wizard: see <see cref="PressQueue.NothingYet"/>.</summary>
        internal static bool NothingYet(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].NothingYet(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        // Another player's wizard: its last press of this skill button was not given to it here.
        internal static bool PressLeftOut(int slot, int skill)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].LeftOut(skill); }
            finally { Monitor.Exit(inputLock); }
        }

        // A press can wait for its turn or for the end of a stun. It goes where its player aimed then.
        // The later shots of a volley go where the player's own went, or else where the host's did. So does each swing.
        internal static UnityEngine.Vector2 AimOf(int slot) =>
            SwingTold(slot, WolMultiplayer.SwingWays.Aiming(slot), out var swing) ? swing
            : BeginsWithPress(slot, out var aimed, out _, out _) ? aimed
            : RemoteInputs[slot].PressedButtons.Count > 0 ? _presses[slot].PressAim
            : _toldShots[slot].Of(WolMultiplayer.VolleyShots.NextShot(slot), AimMs, out var way) ? way
            // An arcana that is held goes where its player aimed as the button came up. The news of the frames after that may be here already.
            : RemoteInputs[slot].ReleasedButtons.Count > 0 ? _presses[slot].PressAim
            : PlayerStateSync.ShotAim(slot, out var aim) ? aim : RemoteInputs[slot].AimVector;

        // Where this slot's wizard walks; in the frame of a press, where its player walked at that press.
        // A dash from a button that is still down goes where the player's own went (SwingWays).
        internal static UnityEngine.Vector2 MoveOf(int slot) =>
            SwingTold(slot, WolMultiplayer.SwingWays.AimingDash(slot), out var dash) ? dash
            : BeginsWithPress(slot, out _, out var walked, out _) ? walked
            : RemoteInputs[slot].PressedButtons.Count > 0 ? _presses[slot].PressMove
                : PlayerStateSync.IsFreeTooSoon(slot) ? new UnityEngine.Vector2()
                : WolMultiplayer.RunSlide.Stick(slot, RunOuts.Stick(slot, RemoteInputs[slot].MoveVector, RemoteInputs[slot].Ran));

        // This slot's wizard begins a cast at this moment that its player's own made with the press itself, however much later than the press that is here.
        private static bool BeginsWithPress(int slot, out UnityEngine.Vector2 aim, out UnityEngine.Vector2 move, out byte faces)
        {
            aim = move = default(UnityEngine.Vector2);
            faces = 0;
            int skill = WolMultiplayer.SwingWays.FirstOfPress(slot);
            return skill >= 0 && _presses[slot].WayAtOnce(skill, out aim, out move, out faces);
        }

        /// <summary>Where another player's own wizard looks, by its newest input; in the frame of a press, where it looked at that press. 0: not said.</summary>
        internal static byte FacesOf(int slot) =>
            PressLook.WayOf(BeginsWithPress(slot, out _, out _, out byte looked) ? looked : PressLook.Of(RemoteInputs[slot].PressedButtons.Count > 0, _presses[slot].PressFaces, RemoteInputs[slot].Looks));

        /// <summary>
        /// This slot's wizard begins a cast at this moment that its player's own made out of a button that was still down: which way that went, and what was said beside it
        /// (PressLook.OfTheCast). Not the newest aim: a player who lets go of stick and button right after the cast has none any more.
        /// </summary>
        internal static bool CastTold(int slot, out UnityEngine.Vector2 way, out byte said) => _toldSwings[slot].Of(WolMultiplayer.SwingWays.Pointing(slot, out _), AimMs, out way, out said);

        /// <summary>The same for a cast that began with its press: what AimOf says is only where that wizard looked.</summary>
        internal static bool DidNotAim(int slot)
        {
            bool atPress = RemoteInputs[slot].PressedButtons.Count > 0 && PressLook.IsAtRest(_presses[slot].PressFaces);
            return BeginsWithPress(slot, out _, out _, out byte said) ? PressLook.IsAtRest(said) : atPress;
        }

        /// <summary>
        /// How far the mouse pointer of another player was from its wizard as its own cast asked: the same order as AimOf. The newest distance is that of a later moment, when a press
        /// waits here, when several inputs come at once, or when the own cast came from a button that was still down.
        /// </summary>
        internal static float PointerOf(int slot)
        {
            ulong name = WolMultiplayer.SwingWays.Pointing(slot, out int first);
            if (_toldSwings[slot].Of(name, AimMs, out _, out byte near)) return PointerNear.Distance(near);
            if (first >= 0 && _presses[slot].WayAtOnce(first, out _, out _, out byte said)) return PointerNear.Distance(said);
            return RemoteInputs[slot].PressedButtons.Count > 0 ? PointerNear.Distance(_presses[slot].PressFaces) : RemoteInputs[slot].MouseDistance;
        }

        /// <summary>Where this player's wizard looks on its own screen, by the newest input alone.</summary>
        internal static byte LooksOf(int slot) => PressLook.WayOf(RemoteInputs[slot].Looks);

        private static readonly bool[] _pressIgnored = new bool[MaxSlots];

        /// <summary>Host: the press whose turn has just come was left out, see FlushRemoteInput.</summary>
        internal static bool PressIgnored(int slot) => _pressIgnored[slot];

        /// <summary>Which way this swing of another player's wizard went on that player's own screen.</summary>
        internal static bool SwingTold(int slot, ulong name, out UnityEngine.Vector2 way) => _toldSwings[slot].Of(name, AimMs, out way);

        /// <param name="said">PressLook.OfTheCast.</param>
        internal static bool SwingTold(int slot, ulong name, out UnityEngine.Vector2 way, out byte said) => _toldSwings[slot].Of(name, AimMs, out way, out said);

        internal static bool IsNewestSwing(int slot, ulong name) => _toldSwings[slot].IsNewest(name);

        /// <summary>What the same input says that names the newest swing: whether that is charged (ChargeRule).</summary>
        internal static AimOptions HeldWord(int slot) => _presses[slot].NewestOfTheHold;

        /// <summary>With which hand this cast of another player's wizard began on that player's own screen (HandWord).</summary>
        internal static bool HandTold(int slot, ulong name, ushort press, out bool before, out bool after)
        {
            Monitor.Enter(inputLock);
            try { return _toldHands[slot].Of(name, press, NowMs, out before, out after); }
            finally { Monitor.Exit(inputLock); }
        }

        internal static int LastInARow(int slot, int skill, ushort press, ushort blow, int here)
        {
            Monitor.Enter(inputLock);
            try { return _toldHands[slot].LastInARow(skill, press, blow, here); }
            finally { Monitor.Exit(inputLock); }
        }

        internal static int NumberAfter(int slot, ulong other, int skill, ushort press, ushort blow, int about)
        {
            Monitor.Enter(inputLock);
            try { return _toldHands[slot].NumberAfter(other, skill, press, blow, about); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>Another player's own wizard has gone on to a later cast than this one (ToldHands.IsPast).</summary>
        internal static bool IsPastCast(int slot, ulong name, ushort press)
        {
            Monitor.Enter(inputLock);
            try { return _toldHands[slot].IsPast(name, press); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>What this cast cut short on its player's own screen (CutWord), 0 = nothing, or not told.</summary>
        internal static byte CutTold(int slot, ulong name, ushort press)
        {
            Monitor.Enter(inputLock);
            try { return _toldHands[slot].CutBy(name, press, NowMs); }
            finally { Monitor.Exit(inputLock); }
        }

        private static ToldHands[] _toldHands = NewToldHands();

        private static ToldHands[] NewToldHands()
        {
            var all = new ToldHands[MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new ToldHands();
            return all;
        }

        private static ToldSwings[] _toldSwings = NewToldSwings();

        private static ToldSwings[] NewToldSwings()
        {
            var all = new ToldSwings[MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new ToldSwings();
            return all;
        }

        /// <summary>The word of this shot of another player's volley is not here yet (ToldShots.Awaits). A press that waits says
        /// itself how many shots the volley had fired: those are not awaited.</summary>
        internal static bool AwaitsShot(int slot, int number)
        {
            if (slot == OwnSlot) return false;
            Monitor.Enter(inputLock);
            try { return _presses[slot].ToldFired < number && _toldShots[slot].Awaits(number, AimMs); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>Which way this step of another player's signature went on that player's own screen (StepWays).</summary>
        internal static bool StepTold(int slot, int step, out UnityEngine.Vector2 way)
        {
            Monitor.Enter(inputLock);
            try { return _toldShots[slot].OfStep(step, AimMs, out way); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>How long ago the word of this step came here, in seconds. Below 0: it has not.</summary>
        internal static float SecSinceStepTold(int slot, int step)
        {
            Monitor.Enter(inputLock);
            try { return _toldShots[slot].AgeOfStep(step, AimMs) / 1000f; }
            finally { Monitor.Exit(inputLock); }
        }

        internal static bool AwaitsStep(int slot, int step) => !StepTold(slot, step, out _);
#if DEBUG
        internal static bool ShotTold(int slot, int number) => _toldShots[slot].Of(number, AimMs, out _);
        internal static int NewestShotTold(int slot) => _toldShots[slot].Newest;

        // volley-edge: the words of the shots come badly, as on a bad line. That of a first shot is lost and the others are late.
        // A word that comes with a press is not: the press would be as late.
        internal static int ShotWordsLateMs;
        private sealed class LateWord { internal int Slot, At; internal byte Number; internal UnityEngine.Vector2 Way; }
        private static readonly List<LateWord> _lateWords = new List<LateWord>();

        // Under inputLock.
        private static void HearLateShots()
        {
            while (_lateWords.Count > 0 && unchecked(NowMs - _lateWords[0].At) >= 0)
            {
                _toldShots[_lateWords[0].Slot].Hear(_lateWords[0].Number, _lateWords[0].Way, AimMs);
                _lateWords.RemoveAt(0);
            }
        }
#endif

        private static ToldShots[] _toldShots = NewToldShots();

        private static ToldShots[] NewToldShots()
        {
            var all = new ToldShots[MaxSlots];
            for (int i = 0; i < all.Length; i++) all[i] = new ToldShots();
            return all;
        }

        // The game's time, under inputLock: it goes slower in slow motion, like the casts that are waited for.
        private static double _gameMs;

        // The words of which way a swing or a shot went age by the game's time. In the slow motion of a signature a cast here waits on for the end of the one before:
        // a Flak Field began 0.65 s after its word, which counted as too old, and it went where its player aimed by then (moments-random-fight 2026-12-29_18-57-21, 57.6 s).
        private static int AimMs => (int)_gameMs;

        private static int _flushedMs;

        private sealed class Taker : IPressTaker // under inputLock
        {
            private readonly int _slot;
            internal Taker(int slot) { _slot = slot; }
            public StunnedInput.Fate FateOf(ushort seq, ushort blow, int signature) => PlayerStateSync.FateOf(_slot, seq, blow, signature);
            public byte Loadout => PlayerConfigSync.NumberOf(_slot);
            public bool IsFallen => PlayerStateSync.IsFallen(_slot);
            public bool FliesBack => PlayerStateSync.IsFlyingBack(_slot);
            public bool IsStunned => PlayerStateSync.IsStunned(_slot);
            public bool EndsItsStun(int signature) => PlayerStateSync.EndsItsStun(_slot, signature);
            public ushort LastBlow => _blow[_slot];
            public ushort RecentBlow => _blow[_slot] != 0 && unchecked(NowMs - _blowAtMs[_slot]) < PressQueue.BlowMs ? _blow[_slot] : (ushort)0;
            public void Casts(int skill) => WolMultiplayer.UpgradeWaits.EndFor(_slot, skill);
            public int ColdRestMs(int skill) => PlayerStateSync.ColdRestMs(_slot, skill);
            public bool OwesShots(int shots) => WolMultiplayer.VolleyShots.Owes(_slot, shots);
            public bool FireNow() => WolMultiplayer.VolleyShots.FireNow(_slot);
            public bool IsStillToCast(int skill, int casts) => StillToCast(_slot, skill, casts);
            public bool HeldIsToCome(int but, bool inTheAir) => NetManager.HeldIsToCome(_slot, but, inTheAir);
            public bool DoesNothing(int idle, ushort seq) => PlayerStateSync.DoesNothing(_slot, idle, seq);
        }

        private static readonly Taker[] _takers = { new Taker(0), new Taker(1), new Taker(2), new Taker(3) };

        public static void FlushRemoteInput()
        {
            int freed = 0, sign = 0; // bit n = slot n
            Monitor.Enter(inputLock);
            try
            {
                _gameMs += PressQueue.Counts(UnityEngine.Time.deltaTime * 1000.0);
                foreach (var queue in _presses) queue.TimeGoesOn((int)_gameMs);
                // This game stood still. What was pressed meanwhile is over: it does nothing, instead of one cast after the other.
                int now = NowMs;
                if (now - _flushedMs > OldMs) foreach (var queue in _presses) queue.AllAreOld();
                foreach (var queue in _presses) queue.FrameTook(unchecked(now - _flushedMs), (int)_gameMs);
                _flushedMs = now;
#if DEBUG
                HearLateShots();
#endif
                // Clear last frame's edges, then replay exactly one queued edge-frame
                // per slot this frame (preserves each press/release as its own
                // GetButtonDown/Up edge).
                for (int i = 0; i < MaxSlots; i++)
                {
                    var presses = _presses[i];
                    presses.StartFrame(RemoteInputs[i]);
                    _pressIgnored[i] = false;
                    if (presses.Count == 0) continue;
                    if (presses.NextIsOld)
                    {
                        _pressIgnored[i] = IsHost; // as below
                        presses.Next(RemoteInputs[i], true, PlayerStateSync.IsFallen(i));
                        continue;
                    }
                    if (IsHost && presses.WasBeforePull(WolMultiplayer.SurvivalRoomSync.PullsOf(i)))
                    {
                        ThrottledLog.Info("before-pull", $"[InputRelay] a press of slot {i} was made before the room pulled its wizard in: it does nothing");
                        _pressIgnored[i] = true; // the guests hear of it as of a press during a stun, and its player gets the cooldown back
                        presses.Next(RemoteInputs[i], true, PlayerStateSync.IsFallen(i));
                        continue;
                    }
                    if (!PressTurn.Comes(presses, _takers[i], RemoteInputs[i], IsHost, now, (int)_gameMs, out var fate)) continue;
                    if (fate == StunnedInput.Fate.EndsStun) freed |= 1 << i;
                    if (!IsHost && fate != StunnedInput.Fate.Ignored && presses.NextSigns && !PlayerStateSync.IsFallen(i)) sign |= 1 << i;
                    if (IsHost && fate == StunnedInput.Fate.Ignored)
                    {
                        _pressIgnored[i] = true; // as above
                        presses.NextWasCut(RemoteInputs[i], PlayerStateSync.IsFallen(i));
                    }
                    else presses.Next(RemoteInputs[i], fate == StunnedInput.Fate.Ignored, PlayerStateSync.IsFallen(i));
                }
            }
            finally
            {
                Monitor.Exit(inputLock);
            }
            EndExtraCasts();
            // The press is read in the next frame, and by then the wizard can act.
            for (int i = 0; freed != 0 && i < MaxSlots; i++)
                if ((freed & (1 << i)) != 0) PlayerStateSync.EndStun(i);
            for (int i = 0; sign != 0 && i < MaxSlots; i++)
                if ((sign & (1 << i)) != 0) WolMultiplayer.OwnActionPrediction.UseWithPress(i);
        }

        // Host: the player of this slot is gone. Their wizard lets go of every button, here and on
        // the other guests' screens; without the release a held spell would never end.
        internal static void LetGoOfInput(int slot)
        {
            var last = new InputState { Slot = (byte)slot };
            bool isBack = IsSlotConnected(slot); // not under inputLock: a Hello takes the two locks the other way round
            Monitor.Enter(inputLock);
            try
            {
                last.ReleasedButtons.UnionWith(RemoteInputs[slot].HeldButtons);
                _presses[slot].LetGo(last.ReleasedButtons);
                // After a long frame its player can be back before this.
                RemoteInputs[slot] = new InputState { Seq = isBack ? _streams.Newest(slot) : (ushort)0 };
                _fairLastMs[slot] = 0;
                _streams.Restart(slot);
            }
            finally { Monitor.Exit(inputLock); }
            // Nothing follows that would repeat it.
            for (int to = 1; to < MaxSlots; to++)
                if (to != slot && ConnIdOfSlot(to) >= 0)
                    SendTo(ConnIdOfSlot(to), MsgType.InputState, PackInput(to, last, true), DeliveryMode.ReliableOrdered);
        }

        /// <summary>Host: the game of this guest did not count all of a long frame, and goes on. Says it once.</summary>
        internal static bool TakeStood(int slot)
        {
            Monitor.Enter(inputLock);
            try { return _presses[slot].TakeStood(); }
            finally { Monitor.Exit(inputLock); }
        }

        /// <summary>
        /// The game of this player stands still: until it goes on, its wizard here stops and lets go of every button. Its
        /// line is up and its numbers go on, and the first input after that brings everything back.
        /// </summary>
        internal static void HoldStill(int slot)
        {
            Monitor.Enter(inputLock);
            try { _presses[slot].HoldStill(RemoteInputs[slot]); }
            finally { Monitor.Exit(inputLock); }
        }

        // Main thread only: it resets gameplay-side state. Net threads set _disconnectRequested.
        public static void Disconnect()
        {
            if (!OnMainThread)
            {
#if DEBUG
                Plugin.Log.LogError("[Net] Disconnect() called off the main thread; deferred to the pump.");
#endif
                _disconnectRequested = 1;
                return;
            }
            bool hadSession = State != ConnectionState.Idle;
            Interlocked.Increment(ref _sessionId); // from here on, callbacks of this transport are ignored
            State = ConnectionState.Idle;
            IsHost = false;
            _toDial = null;
            // Stopped before the clears below, so its threads cannot refill what they empty.
            _transport?.Stop();
            _transport = null;
            WaitForCallbacks();
            LastRttMs = -1;
            ResetClock();
            _peerValidated = false;
            OwnSlot = -1;
            _pendingScene = null;
            _lastRelayed = "";
            _pendingBiomeOrder = null;
            ClearPendingWorldData();
            _pendingPlayerState.Clear();
            _playerStateOrder.Clear();
            _pendingPvpMode = null;
            _pendingPvpChoice = -1;
#if DEBUG
            PendingDriveGo = false;
#endif
            pvpSkillDropQueue.Clear();
            skillPickupQueue.Clear();
            lootEventQueue.Clear();
            enemyStateQueue.Clear();
            enemySpawnQueue.Clear();
            entitySpawnQueue.Clear();
            wizardHitQueue.Clear();
            survivalClearedQueue.Clear();
            enemyDiedQueue.Clear();
            inboundQueue.Clear();
            aheadQueue.Clear();
            _peerEvents.Clear();
            Array.Clear(_leftNotRaised, 0, _leftNotRaised.Length);
            Monitor.Enter(inputLock);
            try
            {
                foreach (var queue in _presses) queue.Clear();
                Array.Clear(_blow, 0, _blow.Length);
                foreach (var release in _releases) release.Clear();
                _toldSwings = NewToldSwings();
                _toldHands = NewToldHands();
                _toldShots = NewToldShots();
#if DEBUG
                StickNotes.Clear();
#endif
            }
            finally { Monitor.Exit(inputLock); }
            lock (_peerLock) ClearPeers();
            WorldReplay.Reset();
            for (int i = 0; i < MaxSlots; i++) RemoteInputs[i] = new InputState();
            PlayerConfigSync.Reset();
            WolMultiplayer.PvpMatchEnd.ResetPromptGuards();
            SpawnSync.Reset();
            WolMultiplayer.SurvivalRoomRecordPatch.ResetSeen();
            LayoutReplay.BeginRecording();
            _disconnectRequested = 0;
            Plugin.Log.LogInfo("[Net] Disconnected.");
            if (hadSession) ModFeatures.RaiseSessionEnd();
        }

        // ── AutoTest hook (DEBUG builds only) ────────────────────────────────
        // corrupt-fuzz feeds hostile frames through the REAL production dispatch
        // entry — no test double exists anywhere near the wire.
#if DEBUG
        internal static void DispatchForTest(MsgType type, byte[] data)
        {
            DispatchMsg(0, type, data);
        }

        internal static bool HasHandler(MsgType type) => _handlers[(byte)type] != null;
#endif

        private static void DispatchMsg(int connId, MsgType type, byte[] data)
        {
            // Guard the whole handler: a throw here would propagate
            // into TcpTransport.ReadLoop's catch and kill a healthy connection as
            // an "unexpected drop" (and dropped the rest of a UDP poll batch).
#if DEBUG
            Interlocked.Increment(ref MessagesRead);
#endif
            try
            {
                HandleMsg(connId, type, data);
            }
            catch (Exception e)
            {
#if DEBUG
                Interlocked.Increment(ref HandlerFaults);
#endif
                ThrottledLog.Error("handler", $"[Net] Error handling msg 0x{(byte)type:X2} len={data.Length}: {e.GetType().Name}: {e.Message}");
            }
        }

#if DEBUG
        private const bool DebugBuild = true;
#else
        private const bool DebugBuild = false;
#endif

        // The single gate for everything that arrives: who sent it, may they, and for whom does
        // it speak. False = drop the message.
        private static bool Admit(int connId, MsgType type, byte[] data, out int senderSlot)
        {
            senderSlot = 0;
            var from = Sender.Host;
            if (IsHost)
            {
                FloodVerdict flood;
                // Unknown: just dropped, its last messages are still in the pipe. Must not join again.
                lock (_peerLock)
                {
                    if (!_peerSlot.TryGetValue(connId, out senderSlot) || _rejected.ContainsKey(connId)) return false;
                    flood = _floodGuards[connId].Look(type, data.Length, NowMs);
                }
                if (flood == FloodVerdict.End) Reject(connId, Handshake.RejectFlood, $"slot {senderSlot} sends far too much.");
                else if (flood == FloodVerdict.Drop)
                    ThrottledLog.Warn("flood", $"[Net] Dropped {type} from slot {senderSlot}: too many.");
                if (flood != FloodVerdict.Pass) return false;
                from = senderSlot > 0 ? Sender.Guest : Sender.PendingPeer;
            }

            if (!MsgPolicy.Allow(type, IsHost, from, data.Length, DebugBuild)
                || !MsgPolicy.AllowPayload(type, IsHost, data, DebugBuild))
            {
                if (from != Sender.PendingPeer)
                    ThrottledLog.Warn("policy", $"[Net] Dropped message 0x{(byte)type:X2} ({type}, {data.Length} bytes) from " +
                                            (IsHost ? $"slot {senderSlot}" : "the host") + ": not allowed.");
                return false;
            }

            if (from != Sender.PendingPeer)
            {
                int whose = type == MsgType.InputState && data.Length > 0 ? data[MsgPolicy.SlotOffset(type)] : 0;
                if (Standstill.IsFromThread(type, from == Sender.Host, whose)) _standstills[senderSlot].FromThread(NowMs);
                else _standstills[senderSlot].FromGame(NowMs);
            }
            // Not a sign of life. The answers to pings, twice a second, are: also from a game that stands still.
            if (type == MsgType.KeepAlive) return false;

            // Only accepted messages prove the link is alive. This happens before handling, so
            // one that turns out malformed still counts.
            // A pending peer's stamp stays at its accept time.
            if (!IsHost)
            {
                int now = NowMs;
                if (now - _lastReceiveMs > _longestSilenceMs) _longestSilenceMs = now - _lastReceiveMs;
                _lastReceiveMs = now;
            }
            else if (senderSlot > 0)
                lock (_peerLock) { if (_lastRecvByConn.ContainsKey(connId)) _lastRecvByConn[connId] = NowMs; }

            int slotAt = MsgPolicy.SlotOffset(type);
            if (slotAt >= 0 && slotAt < data.Length)
            {
                if (IsHost) data[slotAt] = (byte)senderSlot;
                else if (data[slotAt] == OwnSlot && MsgPolicy.GuestIgnoresOwnSlot(type)) return false;
            }
            return true;
        }

        private const int MaxHostTextBytes = 1024; // a scene name, a list of level names

        private static void HandleMsg(int connId, MsgType type, byte[] data)
        {
            if (!Admit(connId, type, data, out int senderSlot)) return;

            if (_handlers[(byte)type] != null)
            {
                // While this guest's game stands still these must not push out what has to arrive.
                if (!IsHost && IsForTheMoment(type) && inboundQueue.Count >= QueueCap / 4) return;
                Enqueue(_ahead[(byte)type] ? aheadQueue : inboundQueue, new Inbound { ConnId = connId, SenderSlot = senderSlot, Type = type, Data = data, AtMs = ArrivedMs },
                        connId, type);
                return;
            }

            switch (type)
            {
                case MsgType.Hello:
                {
                    // HOST side of the handshake: validate, grant a slot or reject. Admit only
                    // lets it through for a peer without a slot, so a repeated Hello can never
                    // disturb an established session.
                    HelloMsg hello;
                    try
                    {
                        ushort ver = HelloMsg.ReadProtocol(data);
                        if (ver != ProtocolVersion)
                        {
                            Reject(connId, Handshake.VersionRefusal(Handshake.RejectVersion, ModVersion), $"protocol v{ver}, ours is v{ProtocolVersion} (mod {ModVersion}).");
                            break;
                        }
                        hello = HelloMsg.Deserialize(data);
                    }
                    catch (Exception e)
                    {
                        ThrottledLog.Warn("hello", $"[Net] Malformed Hello from connId={connId}, disconnecting it: {e.Message}");
                        Drop(connId);
                        break;
                    }
                    // Whoever came through Steam is in the host's lobby. The number is this side's, not the guest's claim.
                    bool invited = connId >= SteamTransport.FirstConnId;
                    if (!invited && !Handshake.PasswordAccepted(_password, hello.Password))
                    {
                        Reject(connId, Handshake.RejectPassword, "wrong password.");
                        break;
                    }
                    string peerMod = ThrottledLog.Printable(hello.ModVersion);
                    // After the password: only who may join learns the host's version. Before a place is given: one who comes back
                    // with another version must not end its own old connection, and "full" is not told.
                    if (hello.ModVersion != ModVersion)
                    {
                        Reject(connId, Handshake.VersionRefusal(Handshake.RejectOtherMod, ModVersion), $"its mod is {peerMod}, ours is {ModVersion}.");
                        break;
                    }
                    int slot, oldConn;
                    ushort before = 0;
                    lock (_peerLock)
                    {
                        if (!_peerSlot.ContainsKey(connId)) break; // dropped meanwhile
                        slot = ReclaimSlot(hello.SessionToken, out oldConn);
                        if (slot < 0) slot = AllocateSlot();
                        if (slot > 0)
                        {
                            lock (inputLock)
                            {
                                _streams.Joined(slot);
                                _releases[slot].Clear();
                                before = _streams.Before(slot);
                                RemoteInputs[slot].Seq = before; // or the newcomer would hear that none of its inputs has met the wizard since 0, which can be a later number
                            }
                            _peerSlot[connId] = slot;
                            _slotToken[slot] = hello.SessionToken;
                            _gameVersions[slot] = hello.GameVersion;
                            _lastRecvByConn[connId] = NowMs;
                            _standstills[slot].Begins(NowMs);
                            RebuildSlottedConns();
                            _peerEvents.TryAdd(new PeerEvent(PeerEventKind.Joined, slot));
                        }
                    }
                    if (oldConn >= 0) _transport?.Disconnect(oldConn);
                    if (slot < 0)
                    {
                        Reject(connId, Handshake.RejectFull, $"the game is full (mod {peerMod}).");
                        break;
                    }
                    SendTo(connId, MsgType.Welcome, new[] { (byte)slot, (byte)0, (byte)before, (byte)(before >> 8) }, DeliveryMode.ReliableOrdered);
                    // Every granted slot — first join, late join,
                    // or reconnect — is queued for join-time world replay. The
                    // mechanism itself decides deterministically who needs the
                    // full current-floor bundle vs biome-order-only.
                    WorldReplay.EnqueueJoinReplay(connId, slot);
                    Plugin.Log.LogInfo($"[Net] Handshake OK: connId={connId} joined as SLOT {slot} (protocol v{ProtocolVersion}, mod v{peerMod}).");
                    break;
                }
                case MsgType.Welcome:
                {
                    // CLIENT: our slot assignment. From here we are fully joined.
                    if (data.Length < 2) break;
                    int granted = BitConverter.ToUInt16(data, 0);
                    if (_peerValidated || granted < 1 || granted >= MaxSlots)
                    {
                        ThrottledLog.Warn("welcome", $"[Net] Welcome for slot {granted} ignored" +
                                                 (_peerValidated ? " - already joined." : " - no such slot."));
                        break;
                    }
                    // The numbers of this place go on from those of whoever had it before (InputStreams.Before).
                    if (data.Length >= 4) _inputSeq = BitConverter.ToUInt16(data, 2);
                    OwnSlot = granted;
                    _peerValidated = true;
                    _peerEvents.TryAdd(new PeerEvent(PeerEventKind.Welcome, granted));
                    // A Welcome starts a FRESH world-replay
                    // session. First-life latches must never consume the
                    // incoming join bundle early — a stale ClientLevelReady=true
                    // (previous life's generated level) would let the pump apply
                    // SpawnData while still at the menu, losing it for the real
                    // level; a stale HasPendingOffset could override one replay
                    // offset. Deterministic reset tied to the join event.
                    SpawnSync.ClientLevelReady = false;
                    LayoutReplay.HasPendingOffset = false;
#if DEBUG
                    // D3 resolution (final form): the arrival oracle is scoped
                    // BY THE JOIN ITSELF — zeroed HERE inside the ordered
                    // message stream, so any later increment is by construction
                    // a POST-Welcome arrival (reliable-ordered delivery
                    // guarantees Welcome is handled before anything behind it).
                    // Scenario-tick zeroing alone raced the same frame as the
                    // first post-Welcome messages (run 2026-08-25_22-36-16:
                    // biome wiped between arm and first sample).
                    DebugBiomeArrivals = 0;
                    DebugLayoutArrivals = 0;
                    DebugSpawnArrivals = 0;
                    DebugTerrainArrivals = 0;
                    DebugRoomTransitionArrivals = 0;
#endif
                    Plugin.Log.LogInfo($"[Net] Welcome — assigned SLOT {OwnSlot}.");
                    break;
                }
                case MsgType.Reject:
                {
                    if (data.Length < 1) break;
                    string why = Handshake.RefusalText(data, _password.Length > 0, ModVersion);
                    Plugin.Log.LogError($"[Net] Join rejected by the host (reason {data[0]}): {why}");
                    EndSession(why);
                    break;
                }
                case MsgType.InputState:
                {
#if DEBUG
                    if (LosesInputsOf >= 0 && senderSlot <= 0 && LosesInputsOf == (data.Length > 0 ? data[MsgPolicy.SlotOffset(type)] : -1)) break;
#endif
                    InputRelayStats.OnReceived();
                    var forwards = new byte[MaxSlots][];
                    // Before inputLock is taken: a Hello takes it inside _peerLock. Over TCP each guest has a thread of its own, and the two waited for each other for good.
                    int present = 0; // bit n = slot n
                    for (int to = 1; IsHost && to < MaxSlots; to++) if (ConnIdOfSlot(to) >= 0) present |= 1 << to;
                    Monitor.Enter(inputLock);
                    try
                    {
                        // Sanitized; the slot was already forced by Admit.
                        var edges = _streams.Take(data, senderSlot, out var state);
                        if (edges == null) break; // late, or a copy
                        int slot = state.Slot;
                        if (IsHost) CountReleases(slot, edges);
#if DEBUG
                        StickNotes.Heard(slot, state.MoveVector, state.Seq);
#endif
                        _presses[slot].Heard(NowMs, state.Seq);
                        for (int to = 1; IsHost && to < MaxSlots; to++)
                            if (to != slot && (present & 1 << to) != 0) forwards[to] = _streams.Forward(to, state, edges, FreshBlow(slot), WolMultiplayer.OwnActionPrediction.MayUseSignature(slot));
                        var ri = RemoteInputs[slot];
                        // F6 fairness (sample-and-hold): when enabled, remote
                        // CONTINUOUS inputs refresh at most every 50ms - remote
                        // wizards move in uniform steps, equalizing per-player
                        // latency. Button edges always land immediately.
                        bool fairnessHold = IsHost && Plugin.FairnessInputDelay != null &&
                                            Plugin.FairnessInputDelay.Value && slot >= 1 &&
                                            _fairLastMs[slot] != 0 &&
                                            NowMs - _fairLastMs[slot] < 50;
                        if (!fairnessHold)
                        {
                            if (slot >= 1) _fairLastMs[slot] = NowMs;
                            _presses[slot].Move(ri, state, edges);
                            ri.AimVector  = state.AimVector;
                            ri.Ran = state.Ran;
                            ri.StopWay = state.StopWay;
                            if (!IsHost) PlayerStateSync.AimsOf(slot).Arrived(state.Seq, state.AimVector);
                            ri.MouseDistance = state.MouseDistance;
                        }
                        PressQueue.TakeOptions(ri, state.Options);
                        ri.Looks = state.Looks;
                        ri.Balls = ToldBeats.Count(ri.Balls, ri.Shot, state.Shot);
                        ri.Shot = state.Shot;
                        ri.ShotMore = state.ShotMore;
                        ri.ShotWay = state.ShotWay;
                        _toldHands[slot].Hear(state.Hand, NowMs, state.Seq, state.Cut);
                        // Beats of a held arcana and swings are no shots.
                        _toldSwings[slot].Hear(state.ShotWord, state.ShotWay, AimMs, PressLook.OfTheCast(state.Looks));
                        if (SwingCount.IsName(state.Shot)) _toldShots[slot].HearCast();
                        if ((state.Shot & OwnBeats.Mark) == 0 && !SwingCount.IsName(state.Shot))
                        {
#if DEBUG
                            if (ShotWordsLateMs > 0 && state.PressedButtons.Count == 0)
                            {
                                if (state.Shot != 1)
                                    _lateWords.Add(new LateWord { Slot = slot, At = unchecked(NowMs + ShotWordsLateMs), Number = state.Shot, Way = state.ShotWay });
                            }
                            else
                            {
                                _lateWords.RemoveAll(word => word.Slot == slot);
                                _toldShots[slot].Hear(state.Shot, state.ShotWay, AimMs);
                            }
#else
                            _toldShots[slot].Hear(state.Shot, state.ShotWay, AimMs);
#endif
                        }
                        for (int joined = _presses[slot].Add(edges, (int)_gameMs); joined > 0; joined--) InputRelayStats.OnEdgeFrameMerged();
                        _presses[slot].Hold(ri, state.HeldButtons, state.Options);
                    }
                    finally { Monitor.Exit(inputLock); }
                    for (int to = 1; to < MaxSlots; to++)
                        if (forwards[to] != null) SendToSlot(to, type, forwards[to]);
                    break;
                }
                case MsgType.BiomeOrder:
                    if (data.Length > MaxHostTextBytes) throw new System.IO.InvalidDataException("text too long");
                    _pendingBiomeOrder = Encoding.UTF8.GetString(data);
#if DEBUG
                    System.Threading.Interlocked.Increment(ref DebugBiomeArrivals);
#endif
                    Plugin.Log.LogInfo($"[Net] BiomeOrder received: {ThrottledLog.Printable(_pendingBiomeOrder, 200)}");
                    break;
                case MsgType.LayoutData:
                    _pendingLayoutData = data;
#if DEBUG
                    System.Threading.Interlocked.Increment(ref DebugLayoutArrivals);
#endif
                    Plugin.Log.LogInfo($"[Net] LayoutData received: {data.Length} bytes");
                    break;
                case MsgType.SpawnData:
                    _pendingSpawnData = data;
#if DEBUG
                    System.Threading.Interlocked.Increment(ref DebugSpawnArrivals);
#endif
                    Plugin.Log.LogInfo($"[Net] SpawnData received: {data.Length} bytes");
                    break;
                case MsgType.TerrainData:
                    _pendingTerrainData = data;
#if DEBUG
                    System.Threading.Interlocked.Increment(ref DebugTerrainArrivals);
#endif
                    Plugin.Log.LogInfo($"[Net] TerrainData received: {data.Length} bytes");
                    break;
                case MsgType.PlayerState:
                    if (_playerStateOrder.IsNewer(data)) _pendingPlayerState.Came(data); // latest-wins, no log (60/s)
                    break;
                case MsgType.PvpMode:
                    _pendingPvpMode = data;
                    break;
                case MsgType.PvpSkillDrop:
                    Enqueue(pvpSkillDropQueue, data, connId, type);
                    break;
                case MsgType.PvpChoice:
                    if (IsHost && (PvpDeciders & (1 << senderSlot)) == 0) break; // not theirs to decide
                    _pendingPvpChoice = data[0]; // 0 or 1, checked by MsgPolicy
                    if (IsHost) SendToAllExcept(connId, type, new[] { data[0] });
                    break;
                case MsgType.SkillPickup:
                    Enqueue(skillPickupQueue, data, connId, type);
                    break;
                case MsgType.LootEvent:
                    Enqueue(lootEventQueue, new Inbound { ConnId = connId, SenderSlot = senderSlot, Type = type, Data = data },
                            connId, type);
                    break;
#if DEBUG
                case MsgType.DriveGo:
                    PendingDriveGo = true;   // host-only broadcast; empty payload
                    break;
#endif
                case MsgType.EntitySpawn:
                    Enqueue(entitySpawnQueue, data, connId, type);
                    break;
                case MsgType.WizardHit:
                    Enqueue(wizardHitQueue, new Inbound { Data = data, AtMs = ArrivedMs }, connId, type);
                    break;
                case MsgType.Leave:
                {
                    // HOST side only: a client announcing its deliberate exit
                    // (app quit / scenario finish) BEFORE tearing the link.
                    // Marks the conn so its disconnect lands as an orderly
                    // INFO goodbye instead of an anomaly-class warning.
                    int leaveSlot;
                    lock (_peerLock)
                    {
                        if (!_peerSlot.TryGetValue(connId, out leaveSlot)) break; // unknown conn
                        if (!_orderlyLeaves.Add(connId)) break; // said so already
                    }
                    Plugin.Log.LogInfo($"[Net] Slot {leaveSlot} (connId={connId}) announced orderly leave.");
                    break;
                }
                case MsgType.RoomTransition:
                    if (data.Length > MaxHostTextBytes) throw new System.IO.InvalidDataException("text too long");
                    string sceneName = Encoding.UTF8.GetString(data);
                    Enqueue(survivalClearedQueue, NewFloor, connId, type);
                    // The marks EnemyStateSync's host side sends come when its scene has loaded,
                    // which can be after this guest's. Everything queued so far is the old floor's.
                    Enqueue(enemySpawnQueue, new byte[0], connId, type);
                    Enqueue(entitySpawnQueue, new byte[0], connId, type);
                    Enqueue(enemyDiedQueue, new byte[0], connId, type);
                    SceneRelayed(sceneName);
#if DEBUG
                    System.Threading.Interlocked.Increment(ref DebugRoomTransitionArrivals);
#endif
                    Plugin.Log.LogInfo($"[Net] RoomTransition received: {ThrottledLog.Printable(sceneName)}");
                    break;
                case MsgType.EnemyState:
                    enemyStateQueue.AddDroppingOldest(data);
                    break;
                case MsgType.EnemyDied:
                    Enqueue(enemyDiedQueue, data, connId, type);
                    break;
                case MsgType.EnemySpawn:
                    Enqueue(enemySpawnQueue, data, connId, type);
                    break;
                case MsgType.SurvivalCleared:
                    if (data.Length < 4) { Plugin.Log.LogWarning("[Net] SurvivalCleared with bad length ignored."); break; }
                    Enqueue(survivalClearedQueue, BitConverter.ToInt32(data, 0), connId, type);
                    break;
                case MsgType.Ping:
                    // [i64 the sender's clock, echoed][i64 our clock], to the sender only: the
                    // first half is meaningless on any other peer's clock.
                    var pong = new byte[16];
                    Buffer.BlockCopy(data, 0, pong, 0, 8);
                    BitConverter.GetBytes(clock.ElapsedMilliseconds).CopyTo(pong, 8);
                    if (IsHost) SendTo(connId, MsgType.Pong, pong, DeliveryMode.Unreliable);
                    else SendMsg(MsgType.Pong, pong);
                    break;
                case MsgType.Pong:
                {
                    if (data.Length != 16) throw new System.IO.InvalidDataException("Pong without a clock");
                    long now = clock.ElapsedMilliseconds;
                    // Unchecked on purpose: a made-up timestamp may wrap, and fails the range tests.
                    long rtt = unchecked(now - BitConverter.ToInt64(data, 0));
                    if (rtt < 0 || rtt > 10000) break;
                    if (IsHost)
                    {
                        _slotRtt[senderSlot] = (int)rtt;
                        int worst = -1;
                        for (int slot = 1; slot < MaxSlots; slot++) worst = Math.Max(worst, _slotRtt[slot]);
                        LastRttMs = worst;
                    }
                    else
                    {
                        LastRttMs = (int)rtt;
                        AddClockSample(unchecked(BitConverter.ToInt64(data, 8) + rtt / 2 - now));
                    }
                    break;
                }
                default:
                    ThrottledLog.Warn("unhandled", $"[Net] No handler for msg type 0x{(byte)type:X2} len={data.Length}");
                    break;
            }
        }
    }
}
