// Somebody leaves for good, and another player takes the same place and casts at once (O382).
using System;
using System.Linq;
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class NewcomerTests
    {
        private const int Skill = 2;
        private static string Button => InputCapture.GameplayActions[Skill];

        private static byte[] Press(InputStreams from, byte slot, ushort seq, int to = 0) => from.Pack(to,
            new InputState { Slot = slot, Seq = seq, PressedButtons = { Button }, HeldButtons = { Button }, Casts = 1 }, to != 0);

        private static byte[] Release(InputStreams from, byte slot, ushort seq, int to = 0) => from.Pack(to,
            new InputState { Slot = slot, Seq = seq, ReleasedButtons = { Button }, Casts = 1 }, to != 0);

        private static ushort Before(Peer guest)
        {
            var welcome = guest[MsgType.Welcome];
            T.Equal(4, welcome.Length, "the slot and a number");
            return BitConverter.ToUInt16(welcome, 2);
        }

        // Host, as Departures.GiveUp does it.
        private static void GiveUp(int slot)
        {
            T.Check(NetManager.ReleaseReservation(slot), "nobody is back");
            PlayerNotices.Tell(PlayerNews.PlaceFree, slot);
        }

        // On the host. The last press of the one before has every number that the newcomer's first inputs had, when those began at 1 again.
        [Test]
        private static void ANewcomersPressIsNobodyElses()
        {
            foreach (string scene in new[] { "Tier1", "PvPArena" })
                foreach (ushort last in new ushort[] { 1, 20, 31, 32, 33, 5000, 64600, 65500, 65535 })
                {
                    string what = $"{scene}, {last} inputs before: ";
                    Session.Clear();
                    int port = Session.Host();
                    Session.GoTo(scene);
                    PlayerConfigSync.Forgotten.Clear();
                    using (var first = Peer.Joining(port, 1001))
                    {
                        T.Equal((ushort)0, Before(first), what + "nobody was here before");
                        var presses = new InputStreams();
                        first.Send(MsgType.InputState, Press(presses, 1, last));
                        Session.Until(() => NetManager.LastPress(1, Skill) == last, what + "the press");
                        first.Drop();
                        Session.Until(() => !NetManager.IsSlotConnected(1), what + "leaving");
                        Session.Frame();
                        NetManager.LetGoOfInput(1);
                    }
                    GiveUp(1);
                    T.Equal("1", string.Join(",", PlayerConfigSync.Forgotten), what + "whose loadout is forgotten");
                    Session.Frame();

                    using var next = Peer.Joining(port, 1002);
                    T.Equal(1, next.Slot, what + "the same place");
                    ushort before = Before(next), now = Numbers.After(before);
                    T.Check((short)(now - last) > StunnedInput.Known && (short)(now - last) > SpentMeter.FarApart, what + $"the first number is {now}");
                    T.Equal(before, NetManager.RemoteInputs[1].Seq, what + "what the host says it has of the newcomer");
                    T.Equal(before, NetManager.MetInput(1), what + "and its wizard has met");

                    // The host's word about the stun in which the last press before was made says nothing about the newcomer's.
                    var stun = new StunnedInput();
                    stun.Record(last, true);
                    stun.Record(now, false);
                    T.Equal(0u, stun.Stunned, what + "the stun of the one before");

                    var its = new InputStreams();
                    next.Send(MsgType.InputState, Press(its, 1, now));
                    Session.Until(() => NetManager.LastPress(1, Skill) == now, what + "the newcomer's first input is a cast");
                    T.Check(NetManager.RemoteInputs[1].PressedButtons.Contains(Button), what + "its wizard gets it in that frame");
                    next.Send(MsgType.InputState, Release(its, 1, Numbers.After(now)));
                    Session.Until(() => !NetManager.RemoteInputs[1].HeldButtons.Contains(Button), what + "the release");
                }
            Session.Clear();
        }

        // The same player again, in the wizard that waited: the numbers go on too. And one that never said anything uses none up.
        [Test]
        private static void TheNumbersOfAPlaceGoOnForWhoComesBack()
        {
            Session.Clear();
            int port = Session.Host();
            Session.GoTo("Tier1");
            using (var first = Peer.Joining(port, 1003))
            {
                first.Send(MsgType.InputState, Press(new InputStreams(), 1, 40));
                Session.Until(() => NetManager.LastPress(1, Skill) == 40, "the press");
            }
            ushort before;
            using (var silent = Peer.Joining(port, 1003))
            {
                before = Before(silent);
                T.Check(before > 40, "later than the press");
            }
            using var back = Peer.Joining(port, 1003);
            T.Equal(before, Before(back), "nothing was said in between");
            // After a long frame of the host the news that it was gone comes when it is back.
            NetManager.LetGoOfInput(1);
            T.Equal(before, NetManager.RemoteInputs[1].Seq, "still what the host says it has");
            Session.Clear();
        }

        // A guest counts from the number that the host names, and hears it with its first press.
        [Test]
        private static void AGuestCountsFromWhereThePlaceWas()
        {
            Session.Clear();
            using var host = Peer.Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Until(() => host.Count(MsgType.Hello) == 1, "the request");
            host.Send(MsgType.Welcome, 1, 0, 0xFE, 0xFF);
            Session.Until(() => NetManager.IsConnected, "being let in");
            var streams = new InputStreams();
            foreach (ushort wanted in new ushort[] { 65535, 1, 2 })
            {
                NetManager.SendInput(new InputState { Slot = 1 });
                T.Equal(wanted, NetManager.LastInputSeq, "its number");
            }
            Session.Clear();
        }

        // On another guest's screen.
        [Test]
        private static void AFriendsScreenTellsTheTwoApart()
        {
            foreach (string scene in new[] { "Tier1", "PvPArena" })
            {
                Session.Clear();
                using var host = Peer.Joined(slot: 2);
                Session.GoTo(scene);
                PlayerConfigSync.Forgotten.Clear();
                var streams = new InputStreams(); // the host's
                streams.Joined(2);
                host.Send(MsgType.InputState, Press(streams, 1, 300, to: 2));
                Session.Until(() => NetManager.LastPress(1, Skill) == 300, "the press of the first");
                streams.Restart(1);
                host.Send(MsgType.InputState, Release(streams, 1, 0, to: 2));
                Session.Until(() => !NetManager.RemoteInputs[1].HeldButtons.Contains(Button), "letting go");
                int notices = GameUI.Notices.Count;
                host.Send(MsgType.PlayerNotice, new PlayerNotice { News = PlayerNews.PlaceFree, Slot = 1 }.Serialize());
                Session.Until(() => PlayerConfigSync.Forgotten.Count > 0, "the place being free");
                T.Equal(notices, GameUI.Notices.Count, "without a word on the screen");

                streams.Restart(1);
                ushort now = 300 + InputStreams.Apart + 2;
                host.Send(MsgType.InputState, Press(streams, 1, now, to: 2));
                Session.Until(() => NetManager.LastPress(1, Skill) == now, "the newcomer's press");
                T.Check(NetManager.RemoteInputs[1].PressedButtons.Contains(Button), "its copy casts");
            }
            Session.Clear();
        }

        // A Hello takes the lock of the inputs inside that of the guests. An input took them the other way round, on another thread over TCP: the host's game stood for good.
        [Test]
        private static void AnInputAndAHelloDoNotWaitForEachOther()
        {
            Session.Clear();
            int port = Session.Host();
            using var guest = Peer.Joining(port, 1006);
            using var friend = Peer.Joining(port, 1007);
            object peers = Session.Get<object>("_peerLock"), inputs = Session.Get<object>("inputLock");
            int conn = NetManager.ConnIdOfSlot(1);
            var presses = new InputStreams();
            bool stop = false, stuck = false;
            var reader = new Thread(() =>
            {
                for (ushort seq = 1; !stop && seq < 60000; seq++)
                    Session.Call("DispatchMsg", conn, MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = seq }, false));
            }) { IsBackground = true };
            reader.Start();
            for (int i = 0; i < 20000 && !stuck; i++)
                lock (peers)
                {
                    if (Monitor.TryEnter(inputs, 3000)) Monitor.Exit(inputs);
                    else stuck = true;
                }
            stop = true;
            T.Check(!stuck, "each held what the other waited for");
            T.Check(Wait.End(reader, 5000), "the reader ends");
            Session.Clear();
        }
    }
}
