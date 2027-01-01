// A game that stands still although the line is fine (Network/Standstill.cs, StandingStill.cs): who is told, how long it
// is waited for, and that nothing old comes afterwards. By address and over Steam (LoopbackSteam).
using System;
using System.Collections.Generic;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class StandstillTests
    {
        private const string Waiting = "Waiting for Name{0}. Their game is standing still.", Back = "Name{0} is back.";

        private static bool Told(string text, int slot) => GameUI.Notices.Contains(string.Format(text, slot));

        // Half a second in which the other side's network thread answers a ping, but its game sends nothing.
        private static void OnlyAnswers(Peer peer, int slot, int ms)
        {
            var still = Session.Get<Standstill[]>("_standstills")[slot];
            for (int gone = 0; gone < ms; gone += 500)
            {
                Session.Pass(500);
                if (NetManager.IsHost ? !NetManager.IsSlotConnected(slot) : !NetManager.IsConnected) return; // given up
                int before = still.Answers;
                peer.Send(MsgType.Pong, new byte[16]);
                Session.Until(() => still.Answers > before, "the answer");
                Session.Frame();
            }
        }

        // Waits until the news is there. Somebody who is only quiet does not stand still either, and on a busy computer the time went on
        // for the friend before its news had come: it was dropped, with a clock that no real time moves.
        private static void Goes(Peer peer, int slot)
        {
            peer.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => Session.IsHeardNow(slot) && !NetManager.StandsStill(slot), "news of the game");
            Session.Frame();
        }

        [Test]
        private static void AFrozenGuestIsWaitedForAMinute()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var guest = Peer.Joining(port, 71);
            using var friend = Peer.Joining(port, 72);
            Session.GoTo("Tier1");
            Session.Frame();
            GameUI.Notices.Clear();
            NetManager.RemoteInputs[1].HeldButtons = new HashSet<string> { "Skill0" };
            NetManager.RemoteInputs[1].MoveVector = new UnityEngine.Vector2(1f, 0f);
            OnlyAnswers(guest, 1, 1500);
            Goes(friend, 2);
            T.Check(!StandingStill.Of(1) && GameUI.Notices.Count == 0, "not after 1.5 s: " + string.Join(" / ", GameUI.Notices));
            OnlyAnswers(guest, 1, 1000);
            Goes(friend, 2);
            T.Check(StandingStill.Of(1) && Told(Waiting, 1), "told after 2.5 s: " + string.Join(" / ", GameUI.Notices));
            T.Check(!StandingStill.Of(2), "the friend plays on");
            Session.Until(() => friend.Count(MsgType.PlayerNotice) == 1, "the friend's news");
            T.Equal((byte)PlayerNews.StandsStill, friend[MsgType.PlayerNotice][0], "news");
            T.Equal(0, guest.Count(MsgType.PlayerNotice), "nothing for the one it is about");
            Session.Frame();
            T.Equal(0, NetManager.RemoteInputs[1].HeldButtons.Count, "buttons it holds");
            T.Equal(0f, NetManager.RemoteInputs[1].MoveVector.x, "it walks");

            for (int sec = 0; sec < 6; sec += 2) { OnlyAnswers(guest, 1, 2000); Goes(friend, 2); }
            T.Equal(2, NetManager.PeerSlotCount, "guests after 8.5 s");
            Goes(guest, 1);
            T.Check(!StandingStill.Of(1) && Told(Back, 1), "told that it goes on");
            Session.Until(() => friend.Count(MsgType.PlayerNotice) == 2, "the friend's second news");

            for (int sec = 0; sec < 58; sec += 2) { OnlyAnswers(guest, 1, 2000); Goes(friend, 2); }
            T.Equal(2, NetManager.PeerSlotCount, "guests after 58 s");
            OnlyAnswers(guest, 1, 4000);
            T.Equal(1, NetManager.PeerSlotCount, "one that hangs for a minute is given up");
            Session.Clear();
        }

        [Test]
        private static void AFrozenHostIsWaitedForAMinute()
        {
            Session.Clear();
            Session.HoldClock();
            using var host = Peer.Joined();
            Session.GoTo("Tier1");
            Session.Frame();
            GameUI.Notices.Clear();
            OnlyAnswers(host, 0, 1500);
            T.Equal(0, GameUI.Notices.Count, "notices after 1.5 s");
            OnlyAnswers(host, 0, 6500);
            T.Check(NetManager.IsConnected && StandingStill.Of(0) && Told(Waiting, 0), "told, and still there after 8 s");
            Goes(host, 0);
            T.Check(!StandingStill.Of(0) && Told(Back, 0), "told that it goes on");
            OnlyAnswers(host, 0, 59000);
            T.Check(NetManager.IsConnected, "still there after 59 s");
            OnlyAnswers(host, 0, 1500);
            T.Check(NetManager.State == ConnectionState.Idle, "a host that hangs for a minute is given up");
            Session.Clear();
        }

        // Over Steam a frozen game is silent: nothing of the mod runs beside its main thread. Steam says whether the line is up.
        [Test]
        private static void AFrozenGuestOverSteamIsWaitedForToo()
        {
            Session.Clear();
            using var host = new LoopbackSteam();
            using var friend = new LoopbackSteam();
            using var game = new SteamGame(host, friend, underTest: host);
            try
            {
                Session.HoldClock();
                Session.Host();
                game.Meet();
                game.Until(() => NetManager.IsSlotConnected(1), "the friend is in");
                Session.GoTo("Tier1");
                game.OtherFrozen = true;
                game.Silence(8000);
                T.Check(NetManager.IsSlotConnected(1) && StandingStill.Of(1) && Told(Waiting, 1), "waited for after 8 s of silence");
                game.OtherFrozen = false;
                game.Say(MsgType.Ping, new byte[8]);
                game.Until(() => !StandingStill.Of(1), "it goes on");
                T.Check(Told(Back, 1), "told that it goes on");

                game.OtherFrozen = true;
                game.Silence(4500);
                host.LineLost = true; // what we send is lost, and Steam says so
                NetManager.SendPing();
                game.Until(() => !NetManager.StandsStill(1), "Steam's word");
                Session.Pass(600);
                T.Check(!NetManager.IsSlotConnected(1), "a lost line ends after 5 s, over Steam as well");
            }
            finally { SteamInvites.Steam = null; Session.Clear(); }
        }

        [Test]
        private static void AFrozenHostOverSteamIsWaitedForToo()
        {
            Session.Clear();
            using var host = new LoopbackSteam();
            using var friend = new LoopbackSteam();
            using var game = new SteamGame(host, friend, underTest: friend);
            try
            {
                Session.HoldClock();
                game.Meet();
                NetManager.StartClient(new JoinTarget { Kind = JoinKind.SteamHost, SteamId = host.Self });
                game.Until(() => game.Heard(MsgType.Hello), "the request to join");
                game.Say(MsgType.Welcome, new byte[] { 1, 0 });
                game.Until(() => NetManager.IsConnected, "being let in");
                Session.GoTo("Tier1");
                game.OtherFrozen = true;
                game.Silence(8000);
                T.Check(NetManager.IsConnected && StandingStill.Of(0) && Told(Waiting, 0), "waited for after 8 s of silence");
                game.OtherFrozen = false;
                game.Say(MsgType.Ping, new byte[8]);
                game.Until(() => !StandingStill.Of(0), "it goes on");
                T.Check(Told(Back, 0), "told that it goes on");

                game.OtherFrozen = true;
                game.Silence(3000);
                host.LeaveLobby(game.Lobby); // its game has closed: Steam takes it out of the lobby
                // The news goes through threads of the stand-in, in real time. On a busy computer they were later than the 2.5 s that are only counted here.
                game.Until(() => !friend.Knows(game.Lobby, host.Self), "the news that it has left");
                T.Check(NetManager.IsConnected, "3 s of silence are too few");
                game.Silence(2500, untilGone: true);
                T.Check(!NetManager.IsConnected, "a host that is no longer there ends after 5 s");
            }
            finally { SteamInvites.Steam = null; Session.Clear(); }
        }

        // Two accounts of the stand-in for Steam: the session under test, and the other side, played by hand.
        private sealed class SteamGame : IDisposable
        {
            private readonly LoopbackSteam _hostApi, _guestApi;
            private readonly bool _testsHost;
            private readonly SteamLobby _hostLobby, _guestLobby;
            private readonly SteamTransport _host, _guest;
            private readonly List<MsgType> _heard = new List<MsgType>(); // by the other side
            private readonly Patience _clock = new Patience();
            private int _conn = -1;
            internal bool OtherFrozen;
            internal ulong Lobby => _hostLobby.Id;

            internal SteamGame(LoopbackSteam host, LoopbackSteam guest, LoopbackSteam underTest)
            {
                _hostApi = host;
                _guestApi = guest;
                _testsHost = underTest == host;
                _hostLobby = new SteamLobby(host, () => _clock.Ms);
                _guestLobby = new SteamLobby(guest, () => _clock.Ms);
                _host = new SteamTransport(host, _hostLobby);
                _guest = new SteamTransport(guest, _guestLobby);
                SteamInvites.Steam = _testsHost ? _host : _guest;
                var other = _testsHost ? _guest : _host;
                other.OnPeerConnected = c =>
                {
                    _conn = c;
                    if (_testsHost) other.Send(c, MsgType.Hello, Session.Hello(501), DeliveryMode.ReliableOrdered);
                };
                other.OnPeerDisconnected = (c, _) => { };
                other.OnConnectFailed = why => { };
                other.OnMessage = (c, t, d) => _heard.Add(t);
                other.IsJoined = c => true;
            }

            internal bool Heard(MsgType type) => _heard.Contains(type);
            internal void Say(MsgType type, byte[] data) => (_testsHost ? _guest : _host).Send(_conn, type, data, DeliveryMode.ReliableOrdered);

            // Both in one lobby. The other side then waits for the session under test, or dials it.
            internal void Meet()
            {
                var target = new JoinTarget { Kind = JoinKind.SteamHost, SteamId = _hostApi.Self };
                bool made = false, joined = false;
                if (!_testsHost) _host.StartHost(0, 3);
                _hostLobby.Create(target, failure => made = failure == null);
                Until(() => made, "the lobby");
                _guestLobby.Join(_hostLobby.Id, failure => joined = failure == null);
                Until(() => joined, "the friend in the lobby");
                if (_testsHost) _guest.StartClient(target);
            }

            private void Frame()
            {
                foreach (bool host in new[] { true, false })
                {
                    if (host != _testsHost && OtherFrozen) continue;
                    (host ? _hostApi : _guestApi).RunCallbacks();
                    (host ? _host : _guest).Poll();
                    (host ? _hostLobby : _guestLobby).Tick();
                }
                Session.Frame();
            }

            internal void Until(Func<bool> done, string what)
            {
                var limit = new Patience();
                while (!done())
                {
                    if (limit.Ms > 8000) throw new Exception("timed out waiting for " + what);
                    Frame();
                    System.Threading.Thread.Sleep(2);
                }
            }

            internal void Silence(int ms, bool untilGone = false)
            {
                for (int gone = 0; gone < ms; gone += 500)
                {
                    Session.Pass(500);
                    if (untilGone && !NetManager.IsConnected) return;
                    for (int frame = 0; frame < 10; frame++) { Frame(); System.Threading.Thread.Sleep(1); }
                }
            }

            public void Dispose() { }
        }

        // Another guest's input comes from the host's network thread too.
        [Test]
        private static void OnlyWhatTheGameSendsCounts()
        {
            foreach (MsgType type in Enum.GetValues(typeof(MsgType)))
                T.Equal(type == MsgType.KeepAlive || type == MsgType.Pong, Standstill.IsFromThread(type, true, 0), type + " of the host");
            T.Check(Standstill.IsFromThread(MsgType.InputState, true, 2), "another guest's input, passed on");
            T.Check(!Standstill.IsFromThread(MsgType.InputState, false, 2), "a guest's own input");

            var one = new Standstill();
            one.FromGame(0);
            T.Equal(0, one.For(4900, false), "a dead line: neither the game nor an answer");
            T.Equal(4900, one.For(4900, true), "the same, but the transport knows that the line is up");
            one.FromThread(4900);
            T.Equal(0, one.For(4950, false), "a line that is back: the first answer came before the game's news");
            one.FromThread(5400);
            one.FromThread(5900);
            T.Equal(5950, one.For(5950, false), "a second of nothing but answers");
            T.Equal(0, one.For(7500, false), "then the line dies");
            one.FromGame(7500);
            T.Equal(0, one.For(7600, false), "the game goes on");
        }

        [Test(Waits = true)]
        private static void OldPressesDoNothing()
        {
            var queue = new PressQueue();
            var wizard = new InputState();
            void Press(ushort seq, ushort down, ushort up) =>
                queue.Add(new List<InputStreams.Edge> { new InputStreams.Edge { Seq = seq, Pressed = down, Released = up } }, 0);
            for (ushort i = 1; i <= 20; i++) Press(i, (ushort)(i % 2), (ushort)((i + 1) % 2));
            T.Equal(PressQueue.Most, queue.Count, "waiting");
            queue.AllAreOld();
            Press(21, 2, 0); // after the standstill
            int old = 0;
            while (queue.NextIsOld)
            {
                queue.Next(wizard, true);
                old++;
                T.Equal(0, wizard.PressedButtons.Count, "presses from before");
            }
            T.Equal(PressQueue.Most, old, "old ones");
            queue.Next(wizard, false);
            T.Check(wizard.PressedButtons.SetEquals(new[] { "Skill1" }), "the new one counts");
        }

        [Test]
        private static void AWizardHeldStillGoesOnWithItsNextInput()
        {
            foreach (ushort seq in new ushort[] { 5, 40000, 65530 })
            {
                var queue = new PressQueue();
                var wizard = new InputState { Seq = seq, MoveVector = new UnityEngine.Vector2(1f, 0f), HeldButtons = new HashSet<string> { "Skill2" } };
                queue.HoldStill(wizard);
                queue.Next(wizard, false);
                T.Check(wizard.MoveVector.x == 0f && wizard.HeldButtons.Count == 0 && wizard.ReleasedButtons.Contains("Skill2"), $"stops, {seq}");
                var next = new InputState { Seq = unchecked((ushort)(seq + 1)), MoveVector = new UnityEngine.Vector2(0f, 1f) };
                queue.Move(wizard, next, new List<InputStreams.Edge>());
                T.Equal(1f, wizard.MoveVector.y, $"goes on, {seq}");
            }
        }

        // The first thing a player does after a standstill, whoever stood still. What was pressed during the host's own is over.
        [Test]
        private static void TheFirstPressAfterAStandstillCounts()
        {
            string dash = InputCapture.GameplayActions[1];
            foreach (bool guestStoodStill in new[] { true, false })
            {
                Session.Clear();
                Session.HoldClock();
                int port = Session.Host();
                using var guest = Peer.Joining(port, 71);
                Session.GoTo("Tier1");
                Session.Frame();
                var presses = new InputStreams();
                ushort seq = 0;
                void Input(bool down, bool up)
                {
                    var state = new InputState { Slot = 1, Seq = ++seq };
                    if (down) { state.PressedButtons.Add(dash); state.HeldButtons.Add(dash); }
                    if (up) state.ReleasedButtons.Add(dash);
                    guest.Send(MsgType.InputState, presses.Pack(0, state, false));
                }
                int seen = 0;
                void Look() { if (NetManager.RemoteInputs[1].PressedButtons.Contains(dash)) seen++; }

                Input(false, false);
                Goes(guest, 1);
                if (guestStoodStill)
                {
                    OnlyAnswers(guest, 1, 8000);
                    T.Check(StandingStill.Of(1), "it stands still");
                }
                else
                {
                    for (int i = 0; i < PressQueue.Most / 2; i++) { Input(true, false); Input(false, true); } // all that it keeps: more could arrive after the look
                    var handled = Session.Get<PressQueue[]>("_presses")[1];
                    Wait.Until(() => handled.Count >= PressQueue.Most, 5000); // no frame of the host
                    T.Equal(PressQueue.Most, handled.Count, "presses that wait");
                    Session.Set("_flushedMs", Session.Get<int>("_flushedMs") - 8000);
                    for (int i = 0; i < 30; i++) { Session.Frame(); Look(); }
                    T.Equal(0, seen, "presses from the standstill");
                }
                Input(true, false);
                Session.Until(() => { Look(); return seen > 0; }, "the first press after it");
                Input(false, true);
                for (int i = 0; i < 30; i++) { Session.Frame(); Look(); }
                T.Equal(1, seen, guestStoodStill ? "after the guest's own standstill" : "after the host's");
                T.Check(!StandingStill.Of(1), "it goes on");
                Session.Clear();
            }
        }

        // attack-meets 2026-12-28_13-37-54, 86.9 s: a blob's touch and the blow after it arrived in one frame, and the blow was shown first.
        [Test]
        private static void WhatAnEnemyDidIsHandedOutBeforeItsNextState()
        {
            Session.Clear();
            var handlers = Session.Get<Action<int, byte[]>?[]>("_handlers");
            var ahead = Session.Get<bool[]>("_ahead");
            var kept = (handlers[(byte)MsgType.AttackTouch], handlers[(byte)MsgType.PlayerNotice], ahead[(byte)MsgType.AttackTouch]);
            var got = new List<string>();
            try
            {
                handlers[(byte)MsgType.AttackTouch] = null;
                NetManager.HandleAhead(MsgType.AttackTouch, (_, d) => got.Add("touch"));
                handlers[(byte)MsgType.PlayerNotice] = (_, d) => got.Add("notice");
                using var host = Peer.Joined();
                Session.Frame();
                int Waiting(string name) { var queue = Session.Get<object>(name); return (int)queue.GetType().GetProperty("Count")!.GetValue(queue)!; }
                void Sent()
                {
                    host.Send(MsgType.PlayerNotice, 2, 1, 0, 0);
                    host.Send(MsgType.AttackTouch, new byte[24]);
                    Wait.Until(() => Waiting("inboundQueue") + Waiting("aheadQueue") >= 2, 5000);
                }
                Sent();
                NetManager.DeliverAhead();
                T.Equal("touch", string.Join(", ", got), "before the states of enemies");
                NetManager.DeliverRegistered();
                T.Equal("touch, notice", string.Join(", ", got), "then the others, and none twice");
                got.Clear();
                Sent();
                NetManager.DeliverRegistered();
                T.Equal("touch, notice", string.Join(", ", got), "where no enemies are shown, as at the end of a session, it comes too");
            }
            finally
            {
                handlers[(byte)MsgType.AttackTouch] = kept.Item1;
                handlers[(byte)MsgType.PlayerNotice] = kept.Item2;
                ahead[(byte)MsgType.AttackTouch] = kept.Item3;
                Session.Clear();
            }
        }

        // What only lasts a moment is left out after a standstill of this game; everything else arrives.
        [Test]
        private static void OldNumbersAreLeftOut()
        {
            Session.Clear();
            var handlers = Session.Get<Action<int, byte[]>?[]>("_handlers");
            var kept = (handlers[(byte)MsgType.HitNumbers], handlers[(byte)MsgType.RelicSpent]);
            var got = new List<string>();
            handlers[(byte)MsgType.HitNumbers] = (_, d) => got.Add("number " + d[0]);
            try
            {
                using var host = Peer.Joined();
                Session.Frame();
                var queue = Session.Get<object>("inboundQueue");
                int Waiting() => (int)queue.GetType().GetProperty("Count")!.GetValue(queue)!;
                var handler = handlers[(byte)MsgType.PlayerNotice];
                handlers[(byte)MsgType.PlayerNotice] = (_, d) => got.Add("news " + d[1]);
                try
                {
                    host.Send(MsgType.HitNumbers, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                    host.Send(MsgType.PlayerNotice, 2, 1, 0, 0);
                    Wait.Until(() => Waiting() >= 2, 5000);
                    Session.GoOn(2100);
                    host.Send(MsgType.HitNumbers, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                    Wait.Until(() => Waiting() >= 3, 5000);
                    NetManager.DeliverRegistered();
                    T.Equal("news 1, number 2", string.Join(", ", got), "what is shown");
                }
                finally { handlers[(byte)MsgType.PlayerNotice] = handler; }
            }
            finally
            {
                handlers[(byte)MsgType.HitNumbers] = kept.Item1;
                Session.Clear();
            }
        }
    }
}
