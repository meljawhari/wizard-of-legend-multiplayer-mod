#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolMultiplayer.Network;

namespace WolMultiplayer.AutoTest
{
    // What one copy of the game shows right now. The host sends its view to the guests over
    // LaneLink, and each guest compares it with its own.
    internal sealed class WorldView
    {
        internal struct Body
        {
            public bool Alive;
            public float X, Y;
            public int Hp;
            public int MaxHp;
            public float Charge; // of a wizard's signature
            public float Grown;  // a wizard's outfit; the one that grows begins at -0.5
        }

        public string Scene = "";
        public bool Loading;
        public int Gold;
        public int[] Wins = new int[0];
        public readonly Dictionary<int, Body> Wizards = new Dictionary<int, Body>();
        internal const float GrowsNot = -1f; // Body.Grown of any other outfit

        public readonly Dictionary<int, Body> Enemies = new Dictionary<int, Body>(); // living ones only

        internal static WorldView Capture()
        {
            var view = new WorldView
            {
                Scene = SceneManager.GetActiveScene().name ?? "",
                Loading = LoadingScreen.loading || GameController.queuedLevelName != string.Empty,
                Gold = Player.goldWallet != null ? Player.goldWallet.balance : 0,
                Wins = Arena.Wins(),
            };
            var players = GameController.playerScripts;
            for (int slot = 0; players != null && slot < players.Length; slot++)
                if (players[slot] != null) view.Wizards[slot] = BodyOf(players[slot]);
            foreach (var pair in EnemyStateSync.SnapshotIds())
            {
                if (pair.Value == null) continue;
                var body = BodyOf(pair.Value);
                if (body.Alive) view.Enemies[pair.Key] = body;
            }
            return view;
        }

        private static Body BodyOf(Entity e)
        {
            var wizard = e as Player;
            var rb = e.GetComponent<Rigidbody2D>();
            Vector2 at = rb != null ? rb.position : (Vector2)e.transform.position;
            return new Body
            {
                Alive = e.fsm == null || e.fsm.currentStateName != "Dead",
                X = at.x,
                Y = at.y,
                Hp = e.health != null ? e.health.CurrentHealthValue : 0,
                MaxHp = e.health != null && e.health.healthStat != null ? (int)e.health.healthStat.ModifiedValue : 0,
                Charge = wizard != null ? wizard.OverdriveProgress : 0f,
                Grown = wizard != null ? OwnOutfit.LevelOf(wizard) ?? GrowsNot : GrowsNot,
            };
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Scene);
            w.Write(Loading);
            w.Write(Gold);
            w.Write(Wins.Length);
            foreach (int n in Wins) w.Write(n);
            WriteBodies(w, Wizards);
            WriteBodies(w, Enemies);
        }

        internal static WorldView Read(BinaryReader r)
        {
            var view = new WorldView { Scene = r.ReadString(), Loading = r.ReadBoolean(), Gold = r.ReadInt32() };
            view.Wins = new int[r.ReadInt32()];
            for (int i = 0; i < view.Wins.Length; i++) view.Wins[i] = r.ReadInt32();
            ReadBodies(r, view.Wizards);
            ReadBodies(r, view.Enemies);
            return view;
        }

        private static void WriteBodies(BinaryWriter w, Dictionary<int, Body> bodies)
        {
            w.Write(bodies.Count);
            foreach (var pair in bodies)
            {
                w.Write(pair.Key);
                w.Write(pair.Value.Alive);
                w.Write(pair.Value.X);
                w.Write(pair.Value.Y);
                w.Write(pair.Value.Hp);
                w.Write(pair.Value.MaxHp);
                w.Write(pair.Value.Charge);
                w.Write(pair.Value.Grown);
            }
        }

        private static void ReadBodies(BinaryReader r, Dictionary<int, Body> bodies)
        {
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                int id = r.ReadInt32();
                bodies[id] = new Body
                {
                    Alive = r.ReadBoolean(), X = r.ReadSingle(), Y = r.ReadSingle(), Hp = r.ReadInt32(), MaxHp = r.ReadInt32(),
                    Charge = r.ReadSingle(), Grown = r.ReadSingle()
                };
            }
        }
    }

    internal sealed class HostReport
    {
        public BotMode Mode;
        public int Shopper;     // BotMode.Buy: whose bot it is meant for
        public bool Checking;   // guests must match the host now
        public bool Settled;    // no fault is running: every difference counts
        public bool Stall;      // the guests' games stand still for a moment, and then get several messages at once
        public bool Done;       // the test is over
        public string Dress = ""; // SoakProof: what everybody wears and carries now
        public readonly byte[] Placed = new byte[NetManager.MaxSlots];          // how often the test moved each wizard
        // The guest puts its own wizard there when this report comes, some 0.05 s later. Where something else can move the wizard before that: HostPlaces.Put alone.
        public readonly Vector2[] PlacedAt = new Vector2[NetManager.MaxSlots];  // and where to last
        public WorldView World = new WorldView();
    }

    internal sealed class GuestReport
    {
        public int Slot;
        public bool Ready;      // passed its own hub gate
        public bool CameBack;   // lost the connection and is in the session again
        public bool AtTitle;    // lost the connection, is back at the title screen and was told why
        public bool Finished;
        public int Dressed;     // the number of the last builds that this screen has shown in full
        public int Compared;    // comparisons made in the current or last check
        public string Problem = "";
        public bool Naps;       // it stands still on purpose now
        public WorldView World = new WorldView();
        public float ReceivedAt;
    }

    // A second connection between the games of one test lane, past the mod's own networking and
    // past the fault tool. The test steers the bots and compares screens through it, so a broken or
    // slow connection cannot hide its own damage. 127.0.0.1 only.
    //
    // Port: the fourth of the lane's ten (host, fault proxy, fault control, this one).
    internal static class LaneLink
    {
        private const int PortAfterHost = 3;
        private const int PortAfterFaultControl = 1;

        private static Socket? _socket;
        private static bool _isHost;
        private static EndPoint _hostAt = new IPEndPoint(IPAddress.Loopback, 0);
        private static readonly Dictionary<int, EndPoint> _guestsAt = new Dictionary<int, EndPoint>();
        private static readonly byte[] _buffer = new byte[65536];
        private static long _clockGap;
        private static bool _clockKnown;

        internal static readonly Dictionary<int, GuestReport> Guests = new Dictionary<int, GuestReport>();
        internal static readonly HeldUp HeldUp = new HeldUp();
        private static GuestReport? _reported;
        internal static HostReport? Host { get; private set; }
        internal static float HostHeardAt { get; private set; }

        internal static void Open(bool isHost)
        {
            _isHost = isHost;
            int gamePort = isHost ? Plugin.AutoTestListenPort.Value : Plugin.AutoTestConnectPort.Value;
            // With faults a guest dials the proxy, so only the control port tells it which lane this is.
            int port = FaultPoints.Port > 0 ? FaultPoints.Port + PortAfterFaultControl : gamePort + PortAfterHost;
            _hostAt = new IPEndPoint(IPAddress.Loopback, port);
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 20 };
            _socket.Bind(new IPEndPoint(IPAddress.Loopback, isHost ? port : 0));
            HostHeardAt = Time.unscaledTime;
        }

        internal static void SendToGuests(HostReport report)
        {
            byte[] data = Pack(w =>
            {
                w.Write(NowMs);
                w.Write((byte)report.Mode);
                w.Write(report.Shopper);
                w.Write(report.Checking);
                w.Write(report.Settled);
                w.Write(report.Stall);
                w.Write(report.Done);
                w.Write(report.Dress);
                for (int slot = 0; slot < NetManager.MaxSlots; slot++)
                {
                    w.Write(report.Placed[slot]);
                    w.Write(report.PlacedAt[slot].x);
                    w.Write(report.PlacedAt[slot].y);
                }
                report.World.Write(w);
            });
            foreach (var guest in _guestsAt.Values) Send(data, guest);
        }

        // The game counts a ball's flight from the picture in which it appears in the hand. A picture before the standstill took 80 ms, so the throw and the end of the flight fell into
        // one, and the ball burst in the hand on the guest's screen (no-aim 2026-12-30_16-17-18, 96.3 s; one of 566 balls). That is the original game's, and no test of ours.
        /// <summary>Whoever lets this game stand still while somebody may throw a Fireball waits until this is false.</summary>
        internal static bool HasABallInTheHand(Player wizard) => wizard.fsm.currentState is Player.ShootFireball ball && !ball.skillExecuted;

        /// <summary>This game stands still, as the test wants it: nobody's wait gets longer for that.</summary>
        internal static void Nap(int ms)
        {
            HeldUp.Meant(ms / 1000f);
            if (ms >= 100) Diagnostics.SyncRecorder.StandsStill(ms); // of shorter ones the comparison judges none
            if (!_isHost && _reported != null)
            {
                _reported.Naps = true;
                SendToHost(_reported);
                _reported.Naps = false;
            }
            System.Threading.Thread.Sleep(ms);
        }

        internal static void SendToHost(GuestReport report)
        {
            _reported = report;
            Send(Pack(w => WriteGuest(w, report)), _hostAt);
        }

        private static void WriteGuest(BinaryWriter w, GuestReport report)
        {
            w.Write(report.Slot);
            w.Write(report.Ready);
            w.Write(report.CameBack);
            w.Write(report.AtTitle);
            w.Write(report.Finished);
            w.Write(report.Dressed);
            w.Write(report.Compared);
            w.Write(report.Problem);
            w.Write(HeldUp.Lost);
            w.Write(report.Naps);
            report.World.Write(w);
        }

        // onHostView: called for every view that arrived, with the time (unscaled) it was taken.
        internal static void Receive(Action<HostReport, float>? onHostView)
        {
            while (_socket != null && _socket.Available > 0)
            {
                EndPoint from = new IPEndPoint(IPAddress.Loopback, 0);
                int size;
                try { size = _socket.ReceiveFrom(_buffer, ref from); }
                catch (SocketException) { continue; } // Windows reports a closed receiver this way
                using (var r = new BinaryReader(new MemoryStream(_buffer, 0, size)))
                {
                    if (_isHost) ReadGuest(r, from);
                    else ReadHost(r, onHostView);
                }
            }
        }

        private static void ReadGuest(BinaryReader r, EndPoint from)
        {
            var report = new GuestReport
            {
                Slot = r.ReadInt32(),
                Ready = r.ReadBoolean(),
                CameBack = r.ReadBoolean(),
                AtTitle = r.ReadBoolean(),
                Finished = r.ReadBoolean(),
                Dressed = r.ReadInt32(),
                Compared = r.ReadInt32(),
                Problem = r.ReadString(),
            };
            float lost = r.ReadSingle();
            report.Naps = r.ReadBoolean();
            report.World = WorldView.Read(r);
            report.ReceivedAt = Time.unscaledTime;
            HeldUp.Heard(report.Slot, report.ReceivedAt, lost, report.Naps);
            Guests[report.Slot] = report;
            _guestsAt[report.Slot] = from;
        }

        private static void ReadHost(BinaryReader r, Action<HostReport, float>? onHostView)
        {
            long sentAt = r.ReadInt64();
            Host = new HostReport
            {
                Mode = (BotMode)r.ReadByte(),
                Shopper = r.ReadInt32(),
                Checking = r.ReadBoolean(),
                Settled = r.ReadBoolean(),
                Stall = r.ReadBoolean(),
                Done = r.ReadBoolean(),
                Dress = r.ReadString(),
            };
            for (int slot = 0; slot < NetManager.MaxSlots; slot++)
            {
                Host.Placed[slot] = r.ReadByte();
                Host.PlacedAt[slot] = new Vector2(r.ReadSingle(), r.ReadSingle());
            }
            Host.World = WorldView.Read(r);
            HostHeardAt = Time.unscaledTime;
            // After a long frame several views are waiting. The shortest trip seen so far tells how
            // the two clocks relate, and with it when each view was really taken.
            long gap = NowMs - sentAt;
            if (!_clockKnown || gap < _clockGap) _clockGap = gap;
            _clockKnown = true;
            onHostView?.Invoke(Host, Time.unscaledTime - (gap - _clockGap) / 1000f);
        }

        private static readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        private static long NowMs => _clock.ElapsedMilliseconds;

        private static byte[] Pack(Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            {
                var w = new BinaryWriter(stream);
                write(w);
                w.Flush();
                return stream.ToArray();
            }
        }

        private static void Send(byte[] data, EndPoint to)
        {
            try { _socket?.SendTo(data, to); }
            catch (SocketException) { } // the other game has closed; its silence is noticed elsewhere
        }
    }

    // Guest: compares this screen with the host's, ten times a second. The guest is always a little
    // behind, so it only has to show something the host showed within the last second.
    internal static class SyncWatch
    {
        private const float HistorySec = HostsView.LastsSec;
        private const float WizardLimit = 1.5f;     // units, as in tools/SyncCompare
        // The own wizard runs on for a round trip after the host's was stopped, at 12 units a second. At most
        // 250 ms are counted, as in tools/SyncCompare.
        private static float OwnWizardLimit => Mathf.Max(2f, WizardLimit + 12f * Mathf.Min(NetManager.LastRttMs, 250) / 1000f);
        private const float EnemyLimit = 1.5f;

        internal const string SceneKey = "scene";
        internal static string ExtraKey(string what, int id) => $"{what} {id} extra"; // here, not on the host

        private struct Seen
        {
            public float At;
            public WorldView World;
        }
        internal sealed class Difference
        {
            public float Since;
            public string Text = "";
        }

        private static readonly List<Seen> _history = new List<Seen>();
        internal static readonly Dictionary<string, Difference> Current = new Dictionary<string, Difference>();
        private static readonly HashSet<string> _found = new HashSet<string>();
        internal static int Compared { get; private set; }

        internal static void Reset()
        {
            _history.Clear();
            Current.Clear();
        }

        internal static void HostShowed(WorldView world, float at) => _history.Add(new Seen { At = at, World = world });

        // Oldest difference that has lasted at least this long, or null.
        internal static KeyValuePair<string, Difference>? Lasting(Func<string, float> limitSec)
        {
            KeyValuePair<string, Difference>? oldest = null;
            foreach (var pair in Current)
                if (Time.unscaledTime - pair.Value.Since >= limitSec(pair.Key) &&
                    (oldest == null || pair.Value.Since < oldest.Value.Value.Since)) oldest = pair;
            return oldest;
        }

        internal static void Compare(WorldView mine)
        {
            float now = Time.unscaledTime;
            // One older view stays in, or a short gap would leave nothing to compare with.
            while (_history.Count > 1 && _history[1].At < now - HistorySec) _history.RemoveAt(0);
            if (_history.Count == 0) return;
            // A host whose game stands still tells nothing new, and what it had told last can be from before a blow that the guest shows already.
            if (HostsView.IsOld(now, _history[_history.Count - 1].At))
            {
                Current.Clear();
                return;
            }
            _found.Clear();

            if (!Any(h => h.Scene == mine.Scene && h.Loading == mine.Loading))
                Found(SceneKey, $"here {SceneText(mine)}, on the host {SceneText(Latest)}");
            else if (!mine.Loading && _history.TrueForAll(h => h.World.Scene == mine.Scene && !h.World.Loading))
            {
                Compared++;
                CompareBodies("wizard", mine.Wizards, h => h.Wizards, id => id == NetManager.OwnSlot ? OwnWizardLimit : WizardLimit);
                CompareBodies("enemy", mine.Enemies, h => h.Enemies, id => EnemyLimit);
                if (!Any(h => h.Gold == mine.Gold)) Found("gold", $"gold here {mine.Gold}, on the host {Latest.Gold}");
                if (!Any(h => SameWins(h.Wins, mine.Wins)))
                    Found("wins", $"round wins here {WinsText(mine)}, on the host {WinsText(Latest)}");
            }

            foreach (string key in new List<string>(Current.Keys))
                if (!_found.Contains(key)) Current.Remove(key);
        }

        private static void CompareBodies(string what, Dictionary<int, WorldView.Body> mine,
            Func<WorldView, Dictionary<int, WorldView.Body>> of, Func<int, float> limit)
        {
            foreach (int id in of(Latest).Keys)
                if (!mine.ContainsKey(id) && _history.TrueForAll(h => of(h.World).ContainsKey(id)))
                    Found($"{what} {id} missing", $"{what} {id} is on the host, not here");

            foreach (var pair in mine)
            {
                int id = pair.Key;
                var me = pair.Value;
                bool known = false, alive = false, hp = false;
                float nearest = float.MaxValue;
                foreach (var seen in _history)
                {
                    if (!of(seen.World).TryGetValue(id, out var host)) continue;
                    known = true;
                    alive |= host.Alive == me.Alive;
                    hp |= host.Hp == me.Hp;
                    nearest = Mathf.Min(nearest, Vector2.Distance(new Vector2(host.X, host.Y), new Vector2(me.X, me.Y)));
                }
                if (!known) { Found(ExtraKey(what, id), $"{what} {id} is here, not on the host"); continue; }
                if (!alive) Found($"{what} {id} life", $"{what} {id} is {(me.Alive ? "alive" : "dead")} here, not on the host");
                if (!hp) Found($"{what} {id} hp", $"{what} {id} has {me.Hp} hp here, the host did not show that");
                if (nearest > limit(id)) Found($"{what} {id} place", $"{what} {id} is {nearest:F1} units from where the host has it");
            }
        }

        private static WorldView Latest => _history[_history.Count - 1].World;
        private static bool Any(Predicate<WorldView> test) => _history.Exists(h => test(h.World));
        private static string SceneText(WorldView v) => v.Scene + (v.Loading ? " (loading)" : "");
        private static string WinsText(WorldView v) =>
            string.Join("-", Array.ConvertAll(v.Wins, n => n.ToString()));

        // The two copies may have arrays of different length; what is missing counts as 0.
        private static bool SameWins(int[] a, int[] b)
        {
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
                if ((i < a.Length ? a[i] : 0) != (i < b.Length ? b[i] : 0)) return false;
            return true;
        }

        private static void Found(string key, string text)
        {
            _found.Add(key);
            if (Current.TryGetValue(key, out var known)) known.Text = text;
            else Current[key] = new Difference { Since = Time.unscaledTime, Text = text };
        }
    }
}
#endif
