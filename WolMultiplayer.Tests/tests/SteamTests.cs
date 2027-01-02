// Steam lobby and transport over a stand-in for Steam (LoopbackSteam): who gets in, what the refused
// player is told, and that messages survive. No Steam call is made here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class SteamTests
    {
        // Several accounts, driven by hand like frames of the game, on a clock that can jump.
        private sealed class World : IDisposable
        {
            private readonly Patience _watch = new Patience(); // a stall of the computer is no time
            private readonly List<Account> _accounts = new List<Account>();
            private long _skipped;

            public long Now => _watch.Ms + _skipped;
            public void Skip(long ms) => _skipped += ms;

            public Account Add()
            {
                var account = new Account(this);
                _accounts.Add(account);
                return account;
            }

            public void Frame()
            {
                foreach (var a in _accounts)
                {
                    if (a.Loading) continue;
                    a.Steam.RunCallbacks();
                    a.Net.Poll();
                    a.Lobby.Tick();
                }
                Thread.Sleep(1);
            }

            public bool Until(Func<bool> done, int ms = 5000)
            {
                var limit = new Patience();
                while (!done())
                {
                    if (limit.Ms > ms) return false;
                    Frame();
                }
                return true;
            }

            // Only for what must not happen, or for time that has to go by. What a test needs before it goes on, it waits for by name (Until): on a full computer the news was not there yet.
            public void Run(int ms) => Until(() => false, ms);
            public void Dispose() { foreach (var a in _accounts) a.Steam.Dispose(); }
        }

        private sealed class Account
        {
            public readonly LoopbackSteam Steam = new LoopbackSteam();
            public readonly SteamLobby Lobby;
            public SteamTransport Net = null!;
            public bool Loading; // no frames for now
            public readonly List<int> Connected = new List<int>();
            public readonly List<int> Gone = new List<int>();
            public readonly HashSet<int> Joined = new HashSet<int>();
            public readonly List<string> Failed = new List<string>();
            public readonly List<(int Conn, MsgType Type, byte[] Data)> Messages = new List<(int, MsgType, byte[])>();

            public Account(World world)
            {
                Lobby = new SteamLobby(Steam, () => world.Now);
                NewNet();
            }

            // One per session, as in the game.
            public void NewNet()
            {
                Net = new SteamTransport(Steam, Lobby);
                Wire(Net);
            }

            public void Wire(ITransport net)
            {
                net.OnPeerConnected = c => { lock (Connected) Connected.Add(c); };
                net.OnPeerDisconnected = (c, _) => { lock (Gone) Gone.Add(c); };
                net.OnConnectFailed = why => Failed.Add(why);
                net.OnMessage = (c, t, d) => { if (t != MsgType.KeepAlive) lock (Messages) Messages.Add((c, t, d)); };
                net.IsJoined = c => { lock (Joined) return Joined.Contains(c); };
            }
        }

        private static JoinTarget HostedBy(Account a) => new JoinTarget { Kind = JoinKind.SteamHost, SteamId = a.Steam.Self };

        private static Account Host(World world, int capacity = 3)
        {
            var host = world.Add();
            host.Net.StartHost(0, capacity);
            string? result = "pending";
            host.Lobby.Create(HostedBy(host), failure => result = failure);
            T.Check(world.Until(() => result == null), "lobby is created: " + result);
            return host;
        }

        private static void Enter(World world, Account guest, ulong lobby)
        {
            string? result = "pending";
            guest.Lobby.Join(lobby, failure => result = failure);
            T.Check(world.Until(() => result == null), "guest enters the lobby: " + result);
        }

        private static void Dial(Account guest)
        {
            var target = guest.Lobby.ReadTarget();
            T.Check(target != null, "the lobby names the host");
            guest.NewNet();
            guest.Net.StartClient(target!);
        }

        private static Account Guest(World world, Account host)
        {
            var guest = world.Add();
            Enter(world, guest, host.Lobby.Id);
            Dial(guest);
            return guest;
        }

        // Returns the host's connId.
        private static int Joins(World world, Account host, Account guest)
        {
            int before = host.Connected.Count;
            T.Check(world.Until(() => guest.Connected.Count > 0 && host.Connected.Count > before), "guest connects");
            int conn = host.Connected.Last();
            host.Joined.Add(conn);
            return conn;
        }

        private static string Refused(World world, Account guest)
        {
            T.Check(world.Until(() => guest.Failed.Count > 0), "guest is refused");
            T.Equal(0, guest.Connected.Count, "connections of the refused guest");
            return guest.Failed.LastOrDefault() ?? "";
        }

        [Test]
        private static void InviteReachesAFriendAndTheyPlay()
        {
            using var world = new World();
            var host = Host(world);
            var guest = world.Add();
            ulong invited = 0;
            guest.Steam.JoinRequested = lobby => invited = lobby;
            guest.Steam.Invited = guest.Steam.AcceptInvite;
            guest.Steam.GoOnline(host.Steam.Self);
            T.Check(world.Until(() => host.Steam.SeesOnline(guest.Steam.Self)), "the friend is in the host's window");
            host.Lobby.OpenInviteWindow();
            T.Check(world.Until(() => invited != 0), "the invite arrives");
            Enter(world, guest, invited);
            Dial(guest);
            int conn = Joins(world, host, guest);
            T.Check(conn >= SteamTransport.FirstConnId, "ids stay apart from the direct transport's");

            for (int i = 0; i < 300; i++)
            {
                guest.Net.Send(guest.Connected[0], MsgType.InputState, new[] { (byte)i }, DeliveryMode.ReliableOrdered);
                host.Net.Send(conn, MsgType.LootEvent, new[] { (byte)i }, DeliveryMode.ReliableOrdered);
            }
            host.Net.Send(conn, MsgType.EnemyState, new byte[3000], DeliveryMode.Unreliable); // above Steam's limit
            host.Net.Broadcast(MsgType.LayoutData, new byte[300 * 1024], DeliveryMode.ReliableOrdered);
            guest.Net.Broadcast(MsgType.Leave, new byte[0], DeliveryMode.ReliableOrdered);
            T.Check(world.Until(() => guest.Messages.Count == 302 && host.Messages.Count == 301), "everything arrives");
            for (int i = 0; i < 300; i++)
                T.Check(guest.Messages[i].Data[0] == (byte)i && host.Messages[i].Data[0] == (byte)i, "in order at " + i);
            T.Equal(3000, guest.Messages[300].Data.Length, "large state");
            T.Equal(300 * 1024, guest.Messages[301].Data.Length, "large level");
            T.Check(host.Messages[300].Type == MsgType.Leave && host.Messages[300].Data.Length == 0, "empty message");
            T.Equal(1, host.Connected.Count, "the repeated request made one connection");
        }

        // The owner's rule: the lobby is the invitation, whoever is in it needs no password. The real check of the host.
        [Test]
        private static void AFriendFromTheLobbyNeedsNoPassword()
        {
            Session.Clear();
            using var world = new World();
            var host = world.Add();
            Settings.Set(2, "secret");
            SteamInvites.Steam = host.Net;
            try
            {
                int port = Session.Host();
                string? result = "pending";
                host.Lobby.Create(HostedBy(host), failure => result = failure);
                T.Check(world.Until(() => result == null), "lobby");

                var stranger = world.Add();
                stranger.Net.StartClient(HostedBy(host)); // never in the lobby
                var former = world.Add();
                Enter(world, former, host.Lobby.Id);
                var target = former.Lobby.ReadTarget()!;
                former.Lobby.Leave();
                T.Check(world.Until(() => !host.Steam.Knows(host.Lobby.Id, former.Steam.Self)), "the host hears that one has left");
                former.Net.StartClient(target);
                world.Run(1200);
                T.Equal(0, stranger.Connected.Count + former.Connected.Count, "connections without being in the lobby");

                var friend = Guest(world, host);
                T.Check(world.Until(() => friend.Connected.Count == 1), "the friend connects");
                friend.Net.Send(friend.Connected[0], MsgType.Hello, Session.Hello(301), DeliveryMode.ReliableOrdered);
                T.Check(world.Until(() => { Session.Frame(); return friend.Messages.Any(m => m.Type == MsgType.Welcome); }), "and gets in");

                using var direct = Peer.Dialing(port);
                direct.Send(MsgType.Hello, new HelloMsg { ModVersion = "9.9.9", TargetKind = JoinKind.SteamHost, SessionToken = 302 }.Serialize(NetManager.ProtocolVersion));
                Session.Until(() => direct.Count(MsgType.Reject) == 1, "the answer to a guest by address");
                T.Equal(Handshake.RejectPassword, direct[MsgType.Reject][0], "who only says that it came through Steam");
                T.Equal(1, NetManager.PeerSlotCount, "guests");
            }
            finally
            {
                SteamInvites.Steam = null;
                Session.Clear();
            }
        }

        [Test(Waits = true)]
        private static void AnotherKindOfModIsToldSo()
        {
            using var world = new World();
            var host = Host(world);
            var guest = world.Add();
            Enter(world, guest, host.Lobby.Id);
            var got = new List<byte[]>();
            guest.Steam.Send(host.Steam.Self, new byte[] { 1, 7, 0, 0, 0 }.Concat(Encoding.UTF8.GetBytes("other")).ToArray(), true);
            T.Check(world.Until(() =>
            {
                if (guest.Steam.Read(1000, out _, out var data, out _)) got.Add(data);
                return got.Count > 0;
            }), "answered");
            T.Check(got[0][0] == 3 && got[0][5] == Handshake.RejectVersion, "refused, and why");
            T.Equal(0, host.Connected.Count, "connections");
        }

        [Test]
        private static void FullGameSaysSoAndSilentOnesDoNotFillIt()
        {
            using var world = new World();
            var host = Host(world, capacity: 1);
            var silent = Guest(world, host);
            T.Check(world.Until(() => host.Connected.Count == 1), "someone connects and never joins");
            var friend = Guest(world, host);
            Joins(world, host, friend);
            T.Equal(Handshake.RejectText(Handshake.RejectFull, false), Refused(world, Guest(world, host)), "text");

            friend.Connected.Clear();
            Dial(friend); // the same player again: takes over their own place
            Joins(world, host, friend);
            T.Equal(1, host.Gone.Count, "the old connection ends");
            T.Equal(0, silent.Failed.Count, "the silent one was not refused");
        }

        [Test(Waits = true)]
        private static void OnlyLobbyMembersGetThrough()
        {
            using var world = new World();
            var host = Host(world);
            var stranger = world.Add();
            stranger.Net.StartClient(HostedBy(host)); // knows the host's id, but was never invited
            world.Run(1500);
            T.Equal(0, host.Connected.Count + stranger.Connected.Count + stranger.Failed.Count, "reactions to a stranger");

            var guest = Guest(world, host);
            Joins(world, host, guest);
            guest.Lobby.Leave();
            T.Check(world.Until(() => host.Gone.Count == 1), "leaving the lobby ends the connection");
            int messages = host.Messages.Count;
            guest.Steam.Send(host.Steam.Self, new byte[] { 4, 0, 0, 0, 0, 1 }, true);
            world.Run(200);
            T.Equal(messages, host.Messages.Count, "messages from a former member");
            world.Skip(2500);
            T.Check(world.Until(() => host.Steam.ClosedSessions.Contains(guest.Steam.Self)), "Steam connection is closed");
            guest.Net.StartClient(HostedBy(host));
            world.Run(1200);
            T.Equal(1, host.Connected.Count, "connections, a former member can't come back in");
        }

        [Test]
        private static void HostileGuestPackets()
        {
            using var world = new World();
            var host = Host(world);
            var guest = Guest(world, host);
            int conn = Joins(world, host, guest);
            guest.Net.Send(guest.Connected[0], MsgType.LootEvent, new byte[MsgPolicy.HostInboundMax], DeliveryMode.ReliableOrdered);
            guest.Net.Send(guest.Connected[0], MsgType.LootEvent, new byte[MsgPolicy.HostInboundMax + 1], DeliveryMode.ReliableOrdered);
            guest.Net.Send(guest.Connected[0], MsgType.LootEvent, new byte[500000], DeliveryMode.ReliableOrdered);
            var random = new Random(5);
            for (int i = 0; i < 2000; i++)
            {
                var noise = new byte[random.Next(0, 40)];
                random.NextBytes(noise);
                if (noise.Length > 0) noise[0] = (byte)(i % 7);
                guest.Steam.Send(host.Steam.Self, noise, true);
            }
            guest.Net.Send(guest.Connected[0], MsgType.Leave, new byte[0], DeliveryMode.ReliableOrdered);
            T.Check(world.Until(() => host.Messages.Any(m => m.Type == MsgType.Leave)), "the connection survives");
            T.Equal(2, host.Messages.Count, "messages taken");
            T.Equal(conn, host.Messages[1].Conn, "from");
            T.Equal(1, host.Connected.Count, "connections, noise makes none");
        }

        [Test]
        private static void BothSidesLearnOfTheEnd()
        {
            using var world = new World();
            var host = Host(world);
            var first = Guest(world, host);
            int conn = Joins(world, host, first);
            host.Net.Send(conn, MsgType.Reject, new byte[] { 1 }, DeliveryMode.ReliableOrdered);
            host.Net.Disconnect(conn);
            T.Check(world.Until(() => host.Gone.Count == 1 && first.Gone.Count == 1), "dropped by the host");
            T.Equal(1, first.Messages.Count, "the reason arrives first");

            var second = Guest(world, host);
            Joins(world, host, second);
            second.Net.Stop();
            T.Check(world.Until(() => host.Gone.Count == 2), "guest leaves");
            T.Equal(0, second.Gone.Count, "own goodbye is no event");

            var third = Guest(world, host);
            Joins(world, host, third);
            host.Net.Stop();
            host.Lobby.Leave();
            T.Check(world.Until(() => third.Gone.Count == 1), "host stops");
        }

        [Test]
        private static void LastWordsOfTheHostReachALoadingGuest()
        {
            using var world = new World();
            var host = Host(world);
            var guest = Guest(world, host);
            int conn = Joins(world, host, guest);
            guest.Loading = true;
            host.Net.Send(conn, MsgType.HostLeft, new byte[0], DeliveryMode.ReliableOrdered);
            host.Net.Stop();
            host.Lobby.Leave();
            world.Run(300);
            guest.Loading = false;
            T.Check(world.Until(() => guest.Gone.Count == 1), "the end arrives");
            T.Check(guest.Messages.Count == 1 && guest.Messages[0].Type == MsgType.HostLeft, "with the reason");
        }

        [Test]
        private static void AGuestWhoTakesNothingAnyMoreIsGivenUp()
        {
            using var world = new World();
            var host = Host(world);
            int conn = Joins(world, host, Guest(world, host));
            host.Steam.RefuseSends = true;
            for (int i = 0; i < 2000; i++) host.Net.Send(conn, MsgType.LootEvent, new byte[1], DeliveryMode.ReliableOrdered);
            world.Run(50);
            T.Equal(0, host.Gone.Count, "2000 may wait");
            host.Net.Send(conn, MsgType.LootEvent, new byte[1], DeliveryMode.ReliableOrdered);
            T.Check(world.Until(() => host.Gone.Contains(conn)), "one more ends the connection");
        }

        [Test]
        private static void RefusedAndForeignThreadSendsArriveInOrder()
        {
            using var world = new World();
            var host = Host(world);
            var guest = Guest(world, host);
            int conn = Joins(world, host, guest);
            host.Steam.RefuseSends = true;
            for (int i = 0; i < 50; i++) host.Net.Send(conn, MsgType.LootEvent, new[] { (byte)i }, DeliveryMode.ReliableOrdered);
            host.Net.Send(conn, MsgType.PlayerState, new byte[] { 99 }, DeliveryMode.Unreliable); // out of date later
            world.Run(100);
            T.Check(host.Net.ReliableQueueDepth == 50, "they wait: " + host.Net.ReliableQueueDepth);
            host.Steam.RefuseSends = false;
            var other = new Thread(() =>
            {
                for (int i = 50; i < 100; i++) host.Net.Send(conn, MsgType.LootEvent, new[] { (byte)i }, DeliveryMode.ReliableOrdered);
            });
            other.Start();
            other.Join();
            host.Net.Send(conn, MsgType.PlayerState, new byte[] { 100 }, DeliveryMode.Unreliable);
            T.Check(world.Until(() => guest.Messages.Count == 101), "all arrive");
            for (int i = 0; i < guest.Messages.Count; i++) T.Equal((byte)i, guest.Messages[i].Data[0], "message " + i);
        }

        // Steam may tell the host later than the guest that the guest is in the lobby.
        [Test(Waits = true)]
        private static void GuestDialsBeforeTheHostHearsOfThem()
        {
            using var world = new World();
            var host = Host(world);
            world.Run(100);
            host.Steam.HoldMemberNews = true;
            var guest = Guest(world, host);
            world.Run(1500);
            T.Equal(0, host.Connected.Count + guest.Connected.Count + guest.Failed.Count, "reactions to somebody not in the lobby");
            host.Steam.HoldMemberNews = false;
            Joins(world, host, guest);
            T.Equal(1, host.Connected.Count, "connections");
        }

        [Test]
        private static void LostPacketsTakeOnlyWhatMayGetLost()
        {
            using var world = new World();
            var host = Host(world);
            var guest = Guest(world, host);
            int conn = Joins(world, host, guest);
            host.Steam.LoseUnreliable = true;
            for (int i = 0; i < 50; i++)
            {
                host.Net.Send(conn, MsgType.PlayerState, new byte[] { 99 }, DeliveryMode.Unreliable);
                host.Net.Send(conn, MsgType.LootEvent, new[] { (byte)i }, DeliveryMode.ReliableOrdered);
            }
            T.Check(world.Until(() => guest.Messages.Count == 50), "what must arrive does: " + guest.Messages.Count);
            for (int i = 0; i < guest.Messages.Count; i++)
                T.Check(guest.Messages[i].Type == MsgType.LootEvent && guest.Messages[i].Data[0] == i, "message " + i);
            host.Steam.LoseUnreliable = false;
            host.Net.Send(conn, MsgType.PlayerState, new byte[] { 1 }, DeliveryMode.Unreliable);
            T.Check(world.Until(() => guest.Messages.Count == 51), "states come through again");
            T.Equal(0, host.Gone.Count + guest.Gone.Count, "connections lost");
        }

        [Test]
        private static void NobodyAnswers()
        {
            using var world = new World();
            var host = Host(world);
            var guest = world.Add();
            Enter(world, guest, host.Lobby.Id);
            host.Net.Stop(); // still in the lobby, no longer hosting
            Dial(guest);
            world.Run(200);
            T.Equal(0, guest.Failed.Count, "failures at once");
            world.Skip(15000);
            T.Equal(ConnectText.FriendNoAnswer, Refused(world, guest), "text");
        }

        // The host of the game is whoever the lobby names. Its owner may be someone else.
        [Test]
        private static void TheLobbyOwnerNeedNotHost()
        {
            using var world = new World();
            var owner = world.Add();
            var host = world.Add();
            host.Net.StartHost(0, 3);
            string? created = "pending";
            owner.Lobby.Create(HostedBy(host), failure => created = failure);
            T.Check(world.Until(() => created == null), "created");
            T.Check(owner.Lobby.ReadTarget() == null, "the host is not there yet");
            Enter(world, host, owner.Lobby.Id);
            var guest = Guest(world, owner);
            Joins(world, host, guest);
            T.Equal(0, owner.Connected.Count, "connections to the owner");

            host.Lobby.Leave();
            T.Check(world.Until(() => guest.Lobby.ReadTarget() == null), "no target once the host has left");
        }

        [Test]
        private static void LobbyDataRoundTripAndHostileValues()
        {
            var data = new Dictionary<string, string>();
            JoinTarget? Read() => LobbyData.Read(key => data.TryGetValue(key, out var v) ? v : "");
            bool Write(JoinTarget t) => LobbyData.Write(t, (key, value) => { data[key] = value; return true; });

            T.Check(Read() == null, "an empty lobby");
            T.Check(Write(new JoinTarget { Kind = JoinKind.SteamHost, SteamId = 76561198000000001 }), "written");
            T.Check(Read() is { Kind: JoinKind.SteamHost, SteamId: 76561198000000001 }, "Steam host");
            foreach (var bad in new[] { "", "0", "-1", "abc", "99999999999999999999999", " 5" })
            {
                data["steamid"] = bad;
                T.Check(Read() == null, "steamid '" + bad + "'");
            }

            data.Clear();
            T.Check(Write(new JoinTarget { Kind = JoinKind.Server, Address = "eu.example.org", Port = 7890, JoinSecret = "s3cret" }), "written");
            T.Check(Read() is { Kind: JoinKind.Server, Address: "eu.example.org", Port: 7890, JoinSecret: "" }, "server");
            T.Check(!data.Values.Any(v => v.Contains("s3cret")), "the secret is in the lobby data");
            foreach (var bad in new[] { "", "0", "65536", "-7", "x" }) { data["port"] = bad; T.Check(Read() == null, "port '" + bad + "'"); }
            data["port"] = "7890";
            foreach (var bad in new[] { "", "a b", "<b>", "a\nb", new string('a', 65) }) { data["address"] = bad; T.Check(Read() == null, "address '" + bad + "'"); }
            data["address"] = "10.0.0.1";
            T.Check(Read() != null, "good again");
            data["kind"] = "other";
            T.Check(Read() == null, "unknown kind");
            data["kind"] = "server";
            data["wolmp"] = "2";
            T.Check(Read() == null, "unknown format");
            T.Check(!Write(JoinTarget.Direct("10.0.0.1", 7890)), "a direct address is not for lobbies");
        }

        [Test]
        private static void SteamOutageDoesNotEndTheGame()
        {
            using var world = new World();
            var host = Host(world);
            var guest = Guest(world, host);
            Joins(world, host, guest);
            host.Steam.Offline = true;
            T.Check(world.Until(() => !host.Lobby.Inside), "the outage is noticed");
            guest.Net.Send(guest.Connected[0], MsgType.InputState, new byte[] { 1 }, DeliveryMode.ReliableOrdered);
            T.Check(world.Until(() => host.Messages.Count == 1), "the game goes on");
            T.Equal(0, host.Gone.Count + guest.Gone.Count, "connections lost");
            guest.NewNet();
            guest.Net.StartClient(HostedBy(host));
            world.Run(700);
            T.Equal(1, host.Connected.Count, "the old list of members lets nobody new in");
            host.Steam.Offline = false;
            world.Skip(10000);
            T.Check(world.Until(() => host.Lobby.Inside), "back in the lobby");
            T.Check(host.Lobby.Owned, "still the host's lobby");
        }

        // Steam ends a lobby with its last member, so a host who was alone has none to go back to.
        [Test]
        private static void AHostWhoWasAloneGetsANewLobbyByItself()
        {
            using var world = new World();
            var host = Host(world);
            ulong old = host.Lobby.Id;
            int remade = 0;
            host.Lobby.Remade = () => remade++;
            host.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost), "the loss is noticed");
            world.Skip(60000);
            world.Run(50);
            T.Check(host.Lobby.Owned && host.Lobby.Id == old && !host.Lobby.Busy, "nothing is asked of Steam while it is away");
            host.Steam.Offline = false;
            T.Check(world.Until(() => host.Lobby.Inside), "in a lobby again, at once");
            T.Check(host.Lobby.Id != old && host.Lobby.Owned && !host.Lobby.Lost, "a new one, and its own");
            T.Equal(1, remade, "times told");
            T.Equal(1, host.Steam.OwnLobbies, "lobbies left");

            var late = world.Add();
            string? answer = "pending";
            late.Lobby.Join(old, failure => answer = failure);
            T.Check(world.Until(() => answer != "pending") && answer == "DoesntExist", "an invite from before: " + answer);
            Joins(world, host, Guest(world, host));
        }

        [Test]
        private static void ALobbyWithAGuestInItIsGoneBackTo()
        {
            using var world = new World();
            var host = Host(world);
            ulong old = host.Lobby.Id;
            Enter(world, world.Add(), old);
            host.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost), "the loss is noticed");
            host.Steam.Offline = false;
            T.Check(world.Until(() => host.Lobby.Inside), "back");
            T.Equal(old, host.Lobby.Id, "the lobby, so invites from before stay good");
            T.Equal(1, host.Steam.OwnLobbies, "lobbies");
        }

        // Steam itself is away for everybody: the lobby is gone, the game goes on, and a guest whose line breaks later still comes back.
        [Test]
        private static void WhoPlayedBeforeTheLossStaysAndMayComeBack()
        {
            using var world = new World();
            var host = Host(world);
            var guest = Guest(world, host);
            int conn = Joins(world, host, guest);
            ulong old = host.Lobby.Id;
            host.Steam.HoldMemberNews = guest.Steam.HoldMemberNews = true; // both go in the same moment, neither hears of the other
            host.Steam.Offline = guest.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost && guest.Lobby.Lost && host.Steam.OwnLobbies == 0), "all are out");
            host.Steam.HoldMemberNews = guest.Steam.HoldMemberNews = false;
            host.Steam.Offline = guest.Steam.Offline = false;
            T.Check(world.Until(() => host.Lobby.Inside && host.Lobby.Id != old), "the host has a new lobby");
            world.Skip(5000);
            host.Net.Send(conn, MsgType.LootEvent, new byte[] { 1 }, DeliveryMode.ReliableOrdered);
            guest.Net.Send(guest.Connected[0], MsgType.InputState, new byte[] { 1 }, DeliveryMode.ReliableOrdered);
            T.Check(world.Until(() => host.Messages.Count == 1 && guest.Messages.Count == 1), "the game goes on");
            T.Equal(0, host.Gone.Count + guest.Gone.Count, "connections lost");
            T.Check(host.Lobby.IsHere(guest.Steam.Self), "the list of friends calls the guest joined");

            guest.Connected.Clear();
            guest.NewNet();
            guest.Net.StartClient(HostedBy(host));
            Joins(world, host, guest);
            T.Equal(2, host.Connected.Count, "connections, the second after the loss");
            var stranger = world.Add();
            stranger.Net.StartClient(HostedBy(host));
            world.Run(700);
            T.Equal(2, host.Connected.Count, "nobody who never was in a lobby of this host");
            host.Lobby.Leave();
            T.Check(!host.Lobby.IsMember(guest.Steam.Self), "forgotten with the session");
        }

        [Test]
        private static void ALobbyThatNoLongerTakesUsIsReplacedAfterAFewTries()
        {
            using var world = new World();
            var host = Host(world);
            ulong old = host.Lobby.Id;
            Enter(world, world.Add(), old); // it lives on
            T.Check(world.Until(() => host.Lobby.Inside), "in it");
            host.Steam.RefuseBack = "NotAllowed";
            host.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost), "the loss is noticed");
            host.Steam.Offline = false;
            world.Run(100);
            T.Equal(old, host.Lobby.Id, "after one no");
            for (int i = 0; i < 2; i++) { world.Skip(10000); world.Run(100); }
            T.Check(host.Lobby.Inside && host.Lobby.Id != old, "a new one after three");
        }

        [Test]
        private static void LeavingWhileTheNewLobbyIsMadeLeavesNone()
        {
            using var world = new World();
            var host = Host(world);
            ulong old = host.Lobby.Id;
            host.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost), "the loss is noticed");
            host.Steam.Offline = false;
            bool told = false;
            host.Lobby.Remade = () => told = true;
            host.Steam.Creating = host.Lobby.Leave; // as the wish for the new one goes out
            world.Run(200);
            T.Check(host.Steam.Creating == null, "a new one was being made");
            T.Check(host.Lobby.Id == 0 && !host.Lobby.Owned && !host.Lobby.Busy && !told, "left for good");
            T.Equal(0, host.Steam.OwnLobbies, "lobbies left behind");
        }

        // The two rules of a lobby together, asked as SteamInvites.Tick asks them: LobbyKeep lets go of one that no session needs, and
        // SteamLobby goes back into a lost one or makes a new one.
        private static bool Lets(LobbyKeep keep, Account who, bool session, World world)
        {
            if (!keep.IsOver(who.Lobby.Id == 0 || who.Lobby.Busy || session, false, world.Now)) return false;
            who.Lobby.Leave();
            return true;
        }

        [Test]
        private static void ALobbyMadeAgainStaysWhileHostingAndNoneIsMadeAfterwards()
        {
            using var world = new World();
            var host = Host(world);
            ulong old = host.Lobby.Id;
            var keep = new LobbyKeep();
            host.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost), "the loss is noticed");
            host.Steam.Offline = false;
            T.Check(world.Until(() => { Lets(keep, host, true, world); return host.Lobby.Inside; }) && host.Lobby.Id != old, "a new one");
            for (int i = 0; i < 20; i++) { world.Skip(500); world.Frame(); T.Equal(false, Lets(keep, host, true, world), "left while hosting"); }
            host.Steam.Offline = true;
            T.Check(world.Until(() => host.Lobby.Lost), "lost once more");
            host.Lobby.Leave(); // the session ends: SteamInvites.OnSessionEnd
            host.Steam.Offline = false;
            for (int i = 0; i < 20; i++) { world.Skip(1000); world.Frame(); Lets(keep, host, false, world); }
            T.Check(host.Lobby.Id == 0 && host.Steam.OwnLobbies == 0, "none without a session");
        }

        [Test]
        private static void AGuestWhoseSessionIsOverIsNotHeldByTheWayBack()
        {
            using var world = new World();
            var host = Host(world);
            var guest = world.Add();
            Enter(world, guest, host.Lobby.Id);
            guest.Steam.Offline = true;
            T.Check(world.Until(() => guest.Lobby.Lost), "the guest is out");
            host.Steam.Dispose(); // from now on nobody answers
            host.Loading = true;
            guest.Steam.Offline = false;
            var keep = new LobbyKeep();
            bool left = false, tried = false;
            for (int i = 0; i < 60 && !left; i++) { world.Skip(500); world.Frame(); tried |= guest.Lobby.Busy; left = Lets(keep, guest, false, world); }
            T.Check(tried, "it was on its way back");
            T.Check(left && guest.Lobby.Id == 0, "left at the latest after one try without an answer");
        }

        [Test]
        private static void LateAndMissingAnswers()
        {
            using var world = new World();
            var a = world.Add();
            bool called = false;
            a.Lobby.Create(HostedBy(a), _ => called = true);
            a.Lobby.Leave(); // before Steam has answered
            world.Run(100);
            T.Check(!called && a.Lobby.Id == 0 && !a.Lobby.Busy, "a cancelled lobby is left again");

            var gone = new LoopbackSteam();
            gone.Dispose();
            string? result = null;
            a.Lobby.Join(gone.Self * 100 + 1, failure => result = failure);
            world.Run(100);
            T.Check(a.Lobby.Busy && result == null, "waiting for Steam");
            world.Skip(20001);
            T.Check(world.Until(() => result != null, 500) && !a.Lobby.Busy, "gives up after 20 s");
        }

        [Test]
        private static void FriendsByAddressAndBySteamInOneGame()
        {
            using var world = new World();
            var host = world.Add();
            var byAddress = new UdpTransport { Password = "pw" };
            var both = new HostTransports(byAddress, host.Net);
            host.Wire(both);
            both.StartHost(0, 3);
            int port = UdpTransportTests.PortOf(byAddress);
            string? created = "pending";
            host.Lobby.Create(HostedBy(host), failure => created = failure);
            T.Check(world.Until(() => created == null), "lobby");

            var direct = new Account(world);
            var udp = new UdpTransport { Password = "pw" };
            direct.Wire(udp);
            udp.StartClient(JoinTarget.Direct("127.0.0.1", port));
            T.Check(world.Until(() => { lock (host.Connected) return host.Connected.Count == 1; }), "by address");
            int udpConn = host.Connected[0];
            lock (host.Joined) host.Joined.Add(udpConn);
            int steamConn = Joins(world, host, Guest(world, host));
            T.Check(udpConn < SteamTransport.FirstConnId && steamConn >= SteamTransport.FirstConnId, "ids differ");

            both.Broadcast(MsgType.PauseState, new byte[] { 1, 0 }, DeliveryMode.ReliableOrdered);
            both.Send(udpConn, MsgType.LootEvent, new byte[] { 1 }, DeliveryMode.ReliableOrdered);
            both.Send(steamConn, MsgType.LootEvent, new byte[] { 2 }, DeliveryMode.ReliableOrdered);
            T.Check(world.Until(() => { lock (direct.Messages) return direct.Messages.Count == 2; }), "address guest hears both");
            T.Equal((byte)1, direct.Messages[1].Data[0], "its own message");
            both.Disconnect(udpConn);
            T.Check(world.Until(() => { lock (host.Gone) return host.Gone.Contains(udpConn); }), "dropping one");
            T.Check(!host.Gone.Contains(steamConn), "keeps the other");
            both.Stop();
            udp.Stop();
            direct.Steam.Dispose();
        }

        [Test]
        private static void WrongKindIsRefusedPolitely()
        {
            using var world = new World();
            var a = world.Add();
            a.Net.StartClient(JoinTarget.Direct("127.0.0.1", 1));
            T.Equal(ConnectText.NotSupported, a.Failed.LastOrDefault(), "text");
        }
    }
}
