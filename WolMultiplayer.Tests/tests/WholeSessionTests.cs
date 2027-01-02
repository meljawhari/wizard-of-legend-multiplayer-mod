// NetManager.cs, WorldReplay.cs, PluginPump.cs and ReconnectFlow.cs as they are, in a session with
// real connections. They are static: no test here may wait next to another one. The class name
// sorts after SettingsTests, which needs the settings untouched.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    [ModFeature]
    internal static class OnlyInPartsFeature
    {
        internal static int Done;
        private static IEnumerable<Action> PatchParts(HarmonyLib.Harmony h)
        {
            yield return () => Done += 1;
            yield return () => Done += 10;
        }
    }

    internal static class WholeSessionTests
    {
        private static bool Logged(string text) => Plugin.Log.Drain().Any(l => l.Contains(text));

        // ── joining ──────────────────────────────────────────────────────────

        [Test]
        private static void AGuestIsAdmittedAndLeaves()
        {
            Session.Clear();
            int port = Session.Host();
            using var guest = Peer.Joining(port, 11);
            T.Equal(1, guest.Slot, "first free place");
            T.Check(NetManager.IsConnected && NetManager.PeerSlotCount == 1, "the host has one guest");
            guest.Dispose();
            Session.Until(() => NetManager.PeerSlotCount == 0, "the guest being gone");
            T.Check(NetManager.State == ConnectionState.Hosting, "the host goes on");
            Session.Clear();
        }

        // The patches go in a few each frame; what the host sends has to find all of them.
        [Test]
        private static void AGuestConnectsOnlyWhenThePatchesAreIn()
        {
            Session.Clear();
            Session.Set("_mayDial", false);
            using var host = Peer.Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            var patches = new PatchQueue();
            for (int i = 0; i < 20; i++) patches.Add("part", () => Thread.Sleep(10));
            while (patches.Left > 0)
            {
                patches.Run(8);
                Session.Pass(10000); // far beyond every time limit
                Session.Frame();
                T.Check(NetManager.State == ConnectionState.Connecting && !host.Up, "the window says connecting, the host hears nothing");
            }
            T.Check(LobbyScreen.Message == null, "no time limit has run out");
            NetManager.AllowDialing();
            Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join");
            Session.Pass(4000);
            Session.Frame();
            T.Check(NetManager.State == ConnectionState.Connected, "the host's time to answer began with the connection");
            host.Send(MsgType.Welcome, 1, 0);
            Session.Until(() => NetManager.IsConnected, "being admitted");
            Session.Clear();
        }

        [Test]
        private static void AFeatureMayHaveItsPatchesOnlyInParts()
        {
            Session.Clear(); // finds the features
            var names = new List<string>();
            var parts = new Dictionary<string, Action>();
            ModFeatures.ApplyPatches(new HarmonyLib.Harmony(), (name, whole) => names.Add(name), (name, part) => parts.Add(name, part));
            T.Check(!names.Contains("OnlyInPartsFeature"), "nothing as a whole");
            parts["OnlyInPartsFeature 1"]();
            T.Equal(1, OnlyInPartsFeature.Done, "the first part alone");
            parts["OnlyInPartsFeature 2"]();
            T.Equal(11, OnlyInPartsFeature.Done, "then the second");
        }

        [Test]
        private static void ACancelledJoinIsNotDialedLater()
        {
            Session.Clear();
            Session.Set("_mayDial", false);
            using var first = Peer.Hosting(out int port);
            using var second = Peer.Hosting(out int otherPort);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Frame();
            NetManager.Disconnect(); // "Cancel"
            Session.Frame();
            T.Check(NetManager.State == ConnectionState.Idle, "cancelled at once");
            NetManager.AllowDialing();
            for (int i = 0; i < 40; i++) { Session.Frame(); Thread.Sleep(5); }
            T.Check(NetManager.State == ConnectionState.Idle && !first.Up, "nobody is dialed");

            Session.Set("_mayDial", false);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            NetManager.Disconnect();
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", otherPort));
            NetManager.AllowDialing();
            Session.Until(() => second.Count(MsgType.Hello) == 1, "the request to join the second host");
            T.Check(!first.Up, "only the last choice counts");
            Session.Clear();

            Session.Set("_mayDial", false);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Host(); // changed their mind
            NetManager.AllowDialing();
            Session.Frame();
            T.Check(NetManager.State == ConnectionState.Hosting && !first.Up, "a host dials nobody");
            Session.Clear();
        }

        // roles 2026-12-31_16-26-59: a blow on the old floor, between the goodbye and the title screen, lay there as the next session began.
        [Test]
        private static void WhatTheOldFloorNotedAfterTheGoodbyeIsCleared()
        {
            Session.Clear();
            NetManager.TrackSessionActive(true);
            Session.Host();
            NetManager.Disconnect();
            T.Check(NetManager.SessionActive, "the old floor is still there");
            NoteOfAFeature.Noted = 1;
            NetManager.TrackSessionActive(false);
            T.Check(NoteOfAFeature.Noted == 1 && NetManager.SessionActive, "and goes on");
            NetManager.TrackSessionActive(true);
            T.Check(NoteOfAFeature.Noted == 0 && !NetManager.SessionActive, "the title screen is there: cleared");
            NoteOfAFeature.Noted = 2;
            NetManager.TrackSessionActive(true);
            T.Equal(2, NoteOfAFeature.Noted, "only once");
            Session.Host();
            NetManager.TrackSessionActive(true);
            T.Check(NetManager.SessionActive && NoteOfAFeature.Noted == 2, "a session at the title screen is none that ended");
            Session.Clear();
        }

        [ModFeature]
        private static class NoteOfAFeature
        {
            internal static int Noted;
            private static void OnSessionEnd() => Noted = 0;
        }

        // ISSUES 114
        [Test]
        private static void AGuestTheHostNeverAnswersGivesUp()
        {
            Session.Clear();
            using var host = Peer.Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join");
            Session.Pass(4000);
            Session.Frame();
            T.Check(NetManager.State == ConnectionState.Connected && !NetManager.IsConnected, "still waiting, not admitted");
            Session.Pass(1500);
            Session.Frame();
            T.Check(NetManager.State == ConnectionState.Idle, "gave up");
            T.Equal(ConnectText.NoAnswer, LobbyScreen.Message, "and says why");
            Session.Clear();
        }

        // ISSUES 142: TCP has a thread for every guest, so two requests are worked on at the same time.
        [Test]
        private static void OnePlaceIsGivenOnce()
        {
            Session.Clear();
            for (int round = 0; round < 300; round++)
            {
                Session.Host(players: 2);
                const int guests = 6;
                using var start = new Barrier(guests);
                var threads = Enumerable.Range(1, guests).Select(n => new Thread(() =>
                {
                    int conn = 1000 + n;
                    Session.Call("OnPeerConnected", conn);
                    start.SignalAndWait();
                    Session.Call("DispatchMsg", conn, MsgType.Hello, Session.Hello((ulong)n));
                })).ToList();
                threads.ForEach(t => t.Start());
                threads.ForEach(t => t.Join());
                var slots = Session.Get<Dictionary<int, int>>("_peerSlot").Values.Where(s => s > 0).ToList();
                NetManager.Disconnect();
                T.GoesOn();
                if (slots.Count == 1 && slots[0] == 1) continue;
                T.Check(false, $"round {round}: places {string.Join(",", slots)} given, there is only place 1");
                break;
            }
            T.Check(NetManager.HandlerFaults == 0 || !Logged("Error handling"), "no request failed");
            Session.Clear();
        }

        // ISSUES 151: while a refused or dropped guest's last messages are still in the pipe.
        [Test]
        private static void ADroppedConnectionGetsNoPlaceAgain()
        {
            Session.Clear();
            Session.Host();
            Session.Call("OnPeerConnected", 1001);
            Session.Call("DispatchMsg", 1001, MsgType.Hello, Session.Hello(5));
            T.Equal(1, NetManager.PeerSlotCount, "joined");
            Session.Call("OnPeerDisconnectedConn", 1001, true);
            Session.Call("DispatchMsg", 1001, MsgType.Hello, Session.Hello(5));
            T.Equal(0, NetManager.PeerSlotCount, "gone, its late request counts for nothing");

            Session.Call("OnPeerConnected", 1002);
            var wrong = Session.Hello(6);
            wrong[0] ^= 1; // another protocol
            Session.Call("DispatchMsg", 1002, MsgType.Hello, wrong);
            Session.Call("DispatchMsg", 1002, MsgType.Hello, Session.Hello(6));
            T.Equal(0, NetManager.PeerSlotCount, "refused stays refused");
            Session.Clear();
        }

        // Over UDP the goodbye is in the message and in the closing packet, so on a good line it comes twice.
        [Test]
        private static void TheHostsGoodbyeCountsOnce()
        {
            Session.Clear();
            using var first = Peer.Joined();
            Session.GoTo("Tier1");
            var line = Session.Get<ITransport>("_transport").OnMessage!;
            line(0, MsgType.HostLeft, new byte[0]);
            line(0, MsgType.HostLeft, new byte[0]);
            for (int i = 0; i < 5; i++) Session.Frame();
            T.Equal(1, GameUI.Notices.Count(n => n == HostLeftNotice.Text), "the player reads it once");
            T.Equal(1, GameController.Loaded.Count(l => l == "TitleScreen"), "one way to the title screen");
            T.Check(NetManager.State == ConnectionState.Idle && !NetManager.DroppedUnexpectedly, "the session is over, and nothing dials again");

            Session.GoTo("TitleScreen");
            using var second = Peer.Joined();
            line(0, MsgType.HostLeft, new byte[0]);
            for (int i = 0; i < 5; i++) Session.Frame();
            T.Check(NetManager.IsConnected && GameUI.Notices.Count(n => n == HostLeftNotice.Text) == 1, "one more, late, does not end the next session");
            Session.Clear();
        }

        [Test]
        private static void AGuestsGoodbyeCountsOnce()
        {
            Session.Clear();
            Session.Host();
            int SlotOf(int conn) => Session.Get<Dictionary<int, int>>("_peerSlot")[conn];
            Session.Call("OnPeerConnected", 1001);
            Session.Call("DispatchMsg", 1001, MsgType.Hello, Session.Hello(5));
            int slot = SlotOf(1001);
            Plugin.Log.Drain();
            for (int i = 0; i < 2; i++) Session.Call("DispatchMsg", 1001, MsgType.Leave, new byte[0]);
            T.Equal(1, Plugin.Log.Drain().Count(l => l.Contains("announced orderly leave")), "the host notes it once");
            Session.Call("OnPeerDisconnectedConn", 1001, false);
            T.Check(NetManager.LeftOnPurpose(slot), "on purpose");

            Session.Call("OnPeerConnected", 1002);
            Session.Call("DispatchMsg", 1002, MsgType.Hello, Session.Hello(5)); // the same player, back at once
            slot = SlotOf(1002);
            Session.Call("DispatchMsg", 1001, MsgType.Leave, new byte[0]);
            Session.Call("OnPeerDisconnectedConn", 1002, true);
            T.Check(!NetManager.LeftOnPurpose(slot), "one more, late, says nothing about the new connection: its line was lost");
            Session.Clear();
        }

        // ISSUES 151: ghosts of the last game.
        [Test]
        private static void HostingAgainStartsEmpty()
        {
            Session.Clear();
            using (Peer.Joining(Session.Host(), 21))
            {
                T.Equal(1, NetManager.PeerSlotCount, "one guest");
                NetManager.Disconnect();
                T.Equal(0, NetManager.PeerSlotCount, "none after the end");
            }
            using var other = Peer.Joining(Session.Host(players: 2), 22);
            T.Check(NetManager.PeerSlotCount == 1 && other.Slot == 1, "the only place is free for somebody else");
            Session.Clear();
        }

        // ISSUES 167: what a guest sends must not fill the host's log or break its lines.
        [Test]
        private static void AGuestCannotFillTheLog()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using (var liar = Refused(port, "1\n[Error] fake", 60)) { }
            using var guest = Peer.Joining(port, 61);
            T.Check(!Plugin.Log.Drain().Any(l => l.Contains('\n')), "no line break from another computer");
            for (int i = 0; i < 500; i++)
            {
                guest.Send(MsgType.EnemyDied, 1, 2, 3, 4); // only the host may
                guest.Send(MsgType.InputState, 1);         // cut short
            }
            guest.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => guest.Count(MsgType.Pong) > 0, "the host reading it all");
            int lines = Plugin.Log.Drain().Length;
            T.Check(lines > 0 && lines < 20, $"1000 bad messages, {lines} lines");
            Session.Clear();
        }

        // Beside the look the same byte says how the cast of a held button was aimed. That stood in the way of the look for as long as no other such cast came.
        [Test]
        private static void TheHostHearsWhereAGuestLooksWhateverIsSaidBesideIt()
        {
            Session.Clear();
            int port = Session.Host();
            using (var guest = Peer.Joining(port, 1))
            {
                Session.Until(() => guest.Count(MsgType.Welcome) == 1, "the welcome");
                var presses = new InputStreams();
                ushort seq = 0;
                foreach (int beside in new[] { 0, (int)PressLook.AtRest, PointerNear.Leap | PointerNear.Step, PressLook.AtRest | PointerNear.Leap })
                    for (byte look = 1; look <= 4; look++)
                    {
                        byte says = (byte)(look | beside);
                        guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = ++seq, Looks = says }, false));
                        Session.Until(() => NetManager.RemoteInputs[1].Looks == says, "the input");
                        T.Equal(look, NetManager.LooksOf(1), $"beside {beside}");
                    }
            }
            Session.Clear();
        }

        // One byte of an input names a swing, counts the beats of the Chaos Ball or numbers the shots of a volley.
        [Test]
        private static void TheHostHearsWhichWayAGuestSwung()
        {
            Session.Clear();
            int port = Session.Host();
            using (var guest = Peer.Joining(port, 1))
            {
                Session.Until(() => guest.Count(MsgType.Welcome) == 1, "the welcome");
                var presses = new InputStreams();
                ulong swing = SwingCount.NameOf(500, 0, 2);
                ushort seq = 0;
                foreach (var (word, x) in new[] { (swing, -1f), ((ulong)(OwnBeats.Mark | OwnBeats.LetGoMark), 1f), (3UL, 1f) })
                    guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = ++seq, Shot = (byte)word, ShotMore = (uint)(word >> 8), ShotWay = new UnityEngine.Vector2(x, 0f) }, false));
                Session.Until(() => NetManager.RemoteInputs[1].Shot == 3, "the last input");
                T.Check(NetManager.SwingTold(1, swing, out var way) && way.x < -0.99f, "the swing went left");
                foreach (ulong other in new ulong[] { 0, 3, SwingCount.NameOf(500, 0, 3), OwnBeats.Mark | OwnBeats.LetGoMark })
                    T.Check(!NetManager.SwingTold(1, other, out _), $"{other} is no swing that was told");
                T.Check(!NetManager.SwingTold(2, swing, out _), "it was the first guest's");
                var shots = Session.Get<ToldShots[]>("_toldShots")[1];
                T.Check(shots.Of(3, Session.NowMs, out way) && way.x > 0.99f, "the third shot went right");
                T.Check(NetManager.AwaitsShot(1, 4), "the word of the fourth is not here");
                // A press that cuts the volley says how many shots it had: nobody waits for the word of one of those.
                guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = ++seq, Shot = 3, ShotWay = new UnityEngine.Vector2(1f, 0f), PressedButtons = { InputCapture.GameplayActions[0] }, Casts = 5 }, false));
                // No frame of the host while it comes: it says so only as long as it waits, and the next frame takes it.
                T.Check(Wait.Until(() => !NetManager.AwaitsShot(1, 4), 5000), "the press");
                T.Check(NetManager.AwaitsShot(1, 5), "a fifth it does not speak of");
                Session.Frame();
                T.Check(NetManager.RemoteInputs[1].PressedButtons.Contains(InputCapture.GameplayActions[0]), "the wizard is given the press");
                // The word of a shot that never comes. The words age by the game's time: in the slow motion of a signature a cast here comes long after its word
                // (moments-random-fight 2026-12-29_18-57-21, 57.6 s: 0.65 s, and it went where the player aimed by then).
                Session.GoOn(3 * ToldShots.FreshMs);
                T.Check(NetManager.AwaitsShot(1, 4), "waited for, the game has not gone on");
                T.Check(NetManager.SwingTold(1, swing, out _), "nor is the swing over");
                int frames = 0;
                while (NetManager.AwaitsShot(1, 4) && frames < 100)
                {
                    Session.Frame();
                    frames++;
                }
                T.Check(frames > 20 && frames <= ToldShots.FreshMs / 20, $"but not for longer than half a second of the game: {frames} frames of 20 ms");
                T.Check(!NetManager.AwaitsShot(1, 5) && !NetManager.SwingTold(1, swing, out _), "nor for another, and the swing is over too");
                NetManager.Disconnect();
                T.Check(!NetManager.SwingTold(1, swing, out _), "the next session does not know it");
            }
        }

        // So does every other guest: the host passes the input on as it is.
        [Test]
        private static void TheHostHearsWithWhichHandAGuestCast()
        {
            Session.Clear();
            int port = Session.Host();
            using (var guest = Peer.Joining(port, 1))
            {
                Session.Until(() => guest.Count(MsgType.Welcome) == 1, "the welcome");
                const ushort Press = 1;
                ulong cast = HandWord.NameOf(1, Press, 0, 2);
                guest.Send(MsgType.InputState, new InputStreams().Pack(0, new InputState { Slot = 1, Seq = Press, Hand = HandWord.Of(cast, true, false) }, false));
                Session.Until(() => NetManager.HandTold(1, cast, Press, out _, out _), "the word");
                T.Check(NetManager.HandTold(1, cast, Press, out bool before, out bool after) && before && !after, "before and after");
                T.Check(!NetManager.HandTold(2, cast, Press, out _, out _), "it was the first guest's");
                NetManager.Disconnect();
                T.Check(!NetManager.HandTold(1, cast, Press, out _, out _), "the next session does not know it");
            }
        }

        private static byte[] Input(InputStreams guest, int i) =>
            guest.Pack(0, new InputState { Slot = 1, Seq = (ushort)i, MoveVector = new UnityEngine.Vector2(1, 0) }, false);

        // moments-1 2026-12-30_19-02-02, 207.2 s: the arcana was swapped in the middle of its cast, and the button that was still down cast the new one.
        [Test]
        private static void ACastIsOwedThoughTheRunningArcanaWasSwappedOut()
        {
            Session.Clear();
            Session.HoldClock();
            using var guest = Peer.Joining(Session.Host(), 91);
            string button = InputCapture.GameplayActions[0];
            var presses = new InputStreams();
            try
            {
                AttackDice.Begun = 1;
                CastHands.Told = 2;
                PlayerStateSync.Casting = -1;
                PlayerStateSync.Button = 0;
                guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = 1, PressedButtons = { button }, HeldButtons = { button }, Casts = 1 }, false));
                guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = 2, ReleasedButtons = { button }, Casts = 2 }, false));
                Session.GameSpeed = 0;
                Session.Until(() => NetManager.OwesCast(1, button), "the release");
                PlayerStateSync.Button = 1;
                T.Check(!NetManager.OwesCast(1, button), "the cast of another button");
                PlayerStateSync.Button = -1;
                T.Check(!NetManager.OwesCast(1, button), "no cast at all");
            }
            finally
            {
                AttackDice.Begun = 0;
                CastHands.Told = -1;
                PlayerStateSync.Casting = -1;
                PlayerStateSync.Button = null;
                Session.GameSpeed = 1;
            }
        }

        // versus-match-chaos 2026-12-27_21-32-58, 207.9 s: a death slowed the game down between two swings of a held button. The host's
        // second one was due 0.3 s later on the clock, and never began.
        [Test]
        private static void ACastIsOwedInTheTimeOfTheGame()
        {
            foreach (var (speed, frames, owes) in new[] { (1f, 5, true), (1f, 20, false), (0.07f, 100, true), (0.07f, 250, false) })
            {
                Session.Clear();
                Session.HoldClock();
                using var guest = Peer.Joining(Session.Host(), 91);
                string button = InputCapture.GameplayActions[0];
                var presses = new InputStreams();
                try
                {
                    AttackDice.Begun = 1;
                    CastHands.Told = 2;
                    PlayerStateSync.Casting = 0;
                    guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = 1, PressedButtons = { button }, HeldButtons = { button }, Casts = 1 }, false));
                    guest.Send(MsgType.InputState, presses.Pack(0, new InputState { Slot = 1, Seq = 2, ReleasedButtons = { button }, Casts = 2 }, false));
                    Session.GameSpeed = 0;
                    Session.Until(() => NetManager.OwesCast(1, button), "the release");
                    Session.GameSpeed = speed;
                    for (int i = 0; i < frames; i++) Session.Frame();
                    T.Equal(owes, NetManager.OwesCast(1, button), $"after {frames * 20} ms at {speed} of the speed");
                }
                finally
                {
                    AttackDice.Begun = 0;
                    CastHands.Told = -1;
                    PlayerStateSync.Casting = -1;
                    Session.GameSpeed = 1;
                }
            }
            Session.Clear();
        }

        // playthrough-earth, version 363, 758.9 s: a guest's copy of the host's wizard still swung when the host's next cast, a tap,
        // came. The release followed a frame later, and the copy never cast. Its button stays down for up to TapMs there too.
        [Test]
        private static void ATapStaysDownForABusyCopyOnAGuestToo()
        {
            foreach (var (casting, begun, down) in new[] { (0, 0, true), (-1, 0, false), (0, 1, false) })
            {
                Session.Clear();
                Session.HoldClock();
                using var host = Peer.Joined();
                string button = InputCapture.GameplayActions[0];
                var presses = new InputStreams();
                try
                {
                    AttackDice.Begun = begun; // casts of the copy since the press
                    PlayerStateSync.Casting = casting;
                    host.Send(MsgType.InputState, presses.Pack(1, new InputState { Slot = 0, Seq = 1, PressedButtons = { button }, HeldButtons = { button }, Casts = 1 }, false));
                    host.Send(MsgType.InputState, presses.Pack(1, new InputState { Slot = 0, Seq = 2, ReleasedButtons = { button }, Casts = 1 }, false));
                    bool pressed = false;
                    Session.Until(() => pressed |= NetManager.RemoteInputs[0].PressedButtons.Contains(button), "the press");
                    Session.Frame();
                    Session.Frame();
                    T.Equal(down, NetManager.RemoteInputs[0].HeldButtons.Contains(button), $"casting {casting}, begun {begun}");
                    Session.Pass(PressQueue.LoneTapMs + 100);
                    for (int i = 0; i < PressQueue.LoneTapMs / 20 + 13; i++) Session.Frame(); // of 20 ms
                    T.Check(!NetManager.RemoteInputs[0].HeldButtons.Contains(button), "not for ever");
                }
                finally
                {
                    AttackDice.Begun = 0;
                    PlayerStateSync.Casting = -1;
                }
            }
            Session.Clear();
        }

        // An arcana swapped and used at once, and the message about the swap was lost: the host's wizard gets the press when it has the new one.
        [Test]
        private static void APressWaitsForTheNewsOfItsArcana()
        {
            string button = InputCapture.GameplayActions[2];
            foreach (bool comes in new[] { true, false })
            {
                Session.Clear();
                using var guest = Peer.Joining(Session.Host(), 93);
                try
                {
                    PlayerConfigSync.Arrived[1] = 4;
                    guest.Send(MsgType.InputState, new InputStreams().Pack(0, new InputState { Slot = 1, Seq = 1, PressedButtons = { button }, HeldButtons = { button }, Casts = 1, Loadout = 5 }, false));
                    Session.Until(() => NetManager.WaitingPresses(1) == 1, "the press");
                    Session.Frame();
                    T.Check(!NetManager.RemoteInputs[1].PressedButtons.Contains(button), "not with the old arcana");
                    if (comes) PlayerConfigSync.Arrived[1] = 5;
                    else
                        for (int ms = 0; ms < PressQueue.LoadoutMs; ms += 50) // in steps: this game does not stand still
                        {
                            T.Check(!NetManager.RemoteInputs[1].PressedButtons.Contains(button), "still not");
                            Session.GoOn(50);
                            if (ms + 50 < PressQueue.LoadoutMs) Session.Frame();
                        }
                    Session.Frame();
                    T.Check(NetManager.RemoteInputs[1].PressedButtons.Contains(button), comes ? "with the new one" : "but not for ever");
                }
                finally { PlayerConfigSync.Arrived[1] = 0; }
            }
            Session.Clear();
        }

        // Nobody was there as it was made, and the friend who joins in the middle of that cast has to hear its number (join-held 2026-12-29_16-11-08).
        [Test]
        private static void APressOfAHostThatIsAloneHasItsNumber()
        {
            Session.Clear();
            T.Check(!NetManager.CountsInputs, "no session");
            int port = Session.Host();
            T.Check(!NetManager.IsConnected && NetManager.CountsInputs, "a host that is alone");
            NetManager.SendInput(new InputState());
            var down = new InputState();
            down.PressedButtons.Add("Skill3");
            NetManager.SendInput(down);
            ushort press = NetManager.LastPress(0, 3);
            T.Equal((ushort)2, press, "the press");
            NetManager.SayHeld(0, 3, false, default);
            using (var friend = Peer.Joining(port, 71))
            {
                var held = new InputState();
                held.HeldButtons.Add("Skill3");
                NetManager.SendInput(held);
                Session.Until(() => friend.Count(MsgType.InputState) > 0, "the first input");
                var heard = new InputStreams().Take(friend[MsgType.InputState], 0, out _)!;
                T.Check(heard.Any(one => one.Seq == press && one.Pressed == 1 << 3), "the friend hears of it: " + string.Join(" ", heard.Select(one => one.Seq.ToString()).ToArray()));
                NetManager.Disconnect();
            }
            T.Check(!NetManager.CountsInputs, "the session is over");
            Session.Clear();
        }

        // A menu opened, or whatever else takes a button without a release (clear-view-4p 2027-01-02_00-40-40, 68.0 s): the release that the others make up for it says no number of casts,
        // and a copy that was a picture late made one swing of two.
        [Test]
        private static void AButtonThatIsGoneWithoutAReleaseIsLetGoOnce()
        {
            ushort down = 0;
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 1, 0, 1), "pressed");
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 0, 0, 1), "held");
            T.Equal(1, (int)InputState.GoneUnsaid(ref down, 0, 0, 0), "gone");
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 0, 0, 0), "said once");
            InputState.GoneUnsaid(ref down, 1, 0, 1);
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 0, 1, 0), "a release of its own");
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 4, 4, 0), "pressed and let go at once");
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 0, 0, 0), "that is over too");
            InputState.GoneUnsaid(ref down, 4, 0, 0);
            T.Equal(4, (int)InputState.GoneUnsaid(ref down, 1, 0, 1), "one that was only pressed, as another goes down");
            ushort interact = InputState.MaskOf(new HashSet<string> { "Interact", "Confirm" });
            InputState.GoneUnsaid(ref down, interact, 0, interact);
            T.Equal(0, (int)InputState.GoneUnsaid(ref down, 0, 0, 0), "the menus of the game act on a release of these");
        }

        [Test]
        private static void ThatReleaseSaysHowManyCastsThereWere()
        {
            Session.Clear();
            using var host = Peer.Joined();
            try
            {
                AttackDice.Begun = 0;
                var down = new InputState { Slot = 1 };
                down.PressedButtons.Add("Skill0");
                down.HeldButtons.Add("Skill0");
                NetManager.SendInput(down);
                AttackDice.Begun = 2;
                var menu = new InputState { Slot = 1 };
                NetManager.SendInput(menu);
                T.Equal((byte)2, menu.Casts, "both swings are told");
                T.Check(menu.ReleasedButtons.Contains("Skill0"), "with the release");
                var after = new InputState { Slot = 1 };
                NetManager.SendInput(after);
                T.Check(after.ReleasedButtons.Count == 0, "once");
            }
            finally { AttackDice.Begun = 0; }
            Session.Clear();
        }

        [Test]
        private static void OnlyAPressOfAnArcanaNamesTheLoadout()
        {
            Session.Clear();
            using var host = Peer.Joined();
            try
            {
                PlayerConfigSync.Own = 9;
                int sent = 0;
                foreach (var (button, down, names) in new[] { ("Skill2", true, 9), ("Skill2", false, 0), ("Interact", true, 0) })
                {
                    var input = new InputState { Slot = 1 };
                    (down ? input.PressedButtons : input.ReleasedButtons).Add(button);
                    NetManager.SendInput(input);
                    T.Equal((byte)names, input.Loadout, button + (down ? " down" : " up"));
                    sent++;
                }
                Session.Until(() => host.Count(MsgType.InputState) >= sent, "the inputs");
                var first = new InputStreams();
                first.Joined(1);
                T.Equal((byte)9, first.Take(host[MsgType.InputState], 1, out _)![0].Loadout, "as the host gets it");
            }
            finally { PlayerConfigSync.Own = 0; }
            Session.Clear();
        }

        // ISSUES 168: more than an honest guest ever sends is not passed on, far more ends the connection.
        [Test]
        private static void AGuestThatFloodsCostsTheOthersNothing()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var flooder = Peer.Joining(port, 71);
            using var friend = Peer.Joining(port, 72);
            var presses = new InputStreams();
            int sent = FloodGuard.InputsAtOnce * 3;
            for (int i = 1; i <= sent; i++) flooder.Send(MsgType.InputState, Input(presses, i));
            flooder.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => flooder.Count(MsgType.Pong) > 0, "the host reading it all");
            friend.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => friend.Count(MsgType.Pong) > 0, "the friend reading what was passed on"); // the answer comes after it
            T.Equal(FloodGuard.InputsAtOnce, friend.Count(MsgType.InputState), $"of {sent} inputs passed on");
            T.Equal(2, NetManager.PeerSlotCount, "dropped input ends nothing");

            for (int i = 0; i < FloodGuard.MessagesAtOnce && flooder.Count(MsgType.Reject) == 0; i++) flooder.Send(MsgType.InputState, 1);
            Session.Until(() => flooder.Count(MsgType.Reject) == 1, "the flooder being told");
            Session.Pass(1000);
            T.Equal(1, NetManager.PeerSlotCount, "the flooder is dropped");
            T.Check(friend.Up, "the other guest stays");
            Session.Clear();
        }

        // The host shows the way of whoever is furthest away. It showed that of the one whose answer had come last.
        [Test]
        private static void TheHostNamesTheFurthestGuest()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var near = Peer.Joining(port, 91);
            using var far = Peer.Joining(port, 92);
            Session.GoOn(1000);
            void Answer(Peer guest, int ms) => guest.Send(MsgType.Pong, BitConverter.GetBytes((long)(Session.NowMs - ms)).Concat(new byte[8]).ToArray());
            Answer(far, 200);
            Session.Until(() => NetManager.RttOfSlot(far.Slot) == 200, "the far one's answer");
            Answer(near, 20);
            Session.Until(() => NetManager.RttOfSlot(near.Slot) == 20, "the near one's answer");
            T.Equal(200, NetManager.LastRttMs, "the furthest");
            T.Equal(200, NetManager.RttOfSlot(far.Slot), "of the far one still");
            Answer(far, 10);
            Session.Until(() => NetManager.LastRttMs == 20, "the other one being the furthest now");
            Session.Clear();
        }

        // Thirty seconds of input at once, as after a stall.
        [Test]
        private static void AnHonestGuestLosesNoInputAfterAStall()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var guest = Peer.Joining(port, 81);
            using var friend = Peer.Joining(port, 82);
            var presses = new InputStreams();
            for (int i = 1; i <= 30 * 60; i++) guest.Send(MsgType.InputState, Input(presses, i));
            Session.Until(() => friend.Count(MsgType.InputState) == 30 * 60, "all of it being passed on");
            T.Equal(2, NetManager.PeerSlotCount, "everybody is here");
            Session.Clear();
        }

        // Nothing wrong with the messages themselves: only their number ends it.
        [Test]
        private static void AJoinedGuestThatFloodsIsEnded()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var flooder = Peer.Joining(port, 73);
            using var friend = Peer.Joining(port, 74);
            var presses = new InputStreams();
            for (int i = 1; i <= FloodGuard.MessagesAtOnce && flooder.Count(MsgType.Reject) == 0; i++)
                flooder.Send(MsgType.InputState, Input(presses, i));
            Session.Until(() => flooder.Count(MsgType.Reject) == 1, "being told");
            Session.Pass(1000);
            T.Equal(1, NetManager.PeerSlotCount, "the flooder is dropped");
            T.Equal(Handshake.RejectFlood, flooder[MsgType.Reject][0], "why");
            T.Check(friend.Up && friend.Count(MsgType.Reject) == 0, "the other guest stays");
            Session.Clear();
        }

        // The line stands still for nearly as long as the host waits, then everything held back comes at once,
        // here with another message for every input, more than anybody sends.
        [Test]
        private static void AnHonestGuestWithABurstAfterAPauseStays()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var guest = Peer.Joining(port, 83);
            using var friend = Peer.Joining(port, 84);
            var presses = new InputStreams();
            const int Held = 5 * 60;
            int seq = 0;
            for (int pause = 1; pause <= 3; pause++)
            {
                Session.Pass(4900);
                T.Equal(2, NetManager.PeerSlotCount, "not dropped for the pause");
                for (int i = 0; i < Held; i++)
                {
                    guest.Send(MsgType.InputState, Input(presses, ++seq));
                    guest.Send(MsgType.Ping, new byte[8]);
                }
                friend.Send(MsgType.Ping, new byte[8]);
                // Also the answer to the friend: read later, after the clock has gone on again, the friend would have been silent for two pauses.
                Session.Until(() => friend.Count(MsgType.InputState) == seq && guest.Count(MsgType.Pong) == seq && friend.Count(MsgType.Pong) == pause,
                    "all of burst " + pause);
            }
            T.Check(NetManager.PeerSlotCount == 2 && guest.Up && guest.Count(MsgType.Reject) == 0, "still here");
            Session.Clear();
        }

        [Test]
        private static void AGuestThatFloodedIsToldWhy()
        {
            Session.Clear();
            using var host = Peer.Joined();
            host.Send(MsgType.Reject, Handshake.RejectFlood);
            Session.Until(() => NetManager.State == ConnectionState.Idle, "the end");
            T.Equal(Handshake.RejectText(Handshake.RejectFlood, false), LobbyScreen.Message, "text");
            Session.Clear();
        }

        // The answer may need another try on a bad line, or its reader may be late. Closed before, the guest hears only
        // that the connection is gone.
        [Test]
        private static void ARefusedGuestHasTimeToHearWhy()
        {
            Session.Clear();
            Session.HoldClock();
            int port = Session.Host();
            using var guest = Peer.Dialing(port);
            using var leaves = Peer.Dialing(port);
            var wrong = Session.Hello(75);
            wrong[0] ^= 1; // another protocol
            guest.Send(MsgType.Hello, wrong);
            leaves.Send(MsgType.Hello, wrong);
            Session.Until(() => guest.Count(MsgType.Reject) == 1 && leaves.Count(MsgType.Reject) == 1, "the answers");
            leaves.Drop();
            Session.Until(() => Session.Get<Dictionary<int, int>>("_peerSlot").Count == 1, "the end of the one who leaves");
            Session.Pass(900);
            Session.Frame();
            T.Check(Session.Get<Dictionary<int, int>>("_peerSlot").Count == 1 && guest.Up, "not closed yet");
            Session.Pass(100);
            Session.Until(() => guest.Closed, "the host closing it");
            Session.Clear();
        }

        // The end comes from the network thread at any moment, also between two looks of the same frame.
        [Test]
        private static void TheReasonIsToldInTheFrameThatEndsTheSession()
        {
            Session.Clear();
            int late = 0;
            for (int round = 0; round < 3000; round++)
            {
                LobbyScreen.Message = null;
                Session.SetState(ConnectionState.Connected);
                using var ready = new ManualResetEventSlim();
                int spin = round % 200;
                var net = new Thread(() =>
                {
                    ready.Set();
                    Thread.SpinWait(spin);
                    Session.Call("EndSession", "why");
                });
                net.Start();
                ready.Wait();
                while (NetManager.State != ConnectionState.Idle) DropsAndNotices();
                if (LobbyScreen.Message == null) late++;
                net.Join();
                DropsAndNotices();
                T.GoesOn();
            }
            T.Equal(0, late, "sessions that ended before the player was told");
            Session.Clear();
        }

        private static readonly Action DropsAndNotices = (Action)Delegate.CreateDelegate(typeof(Action),
            typeof(PumpStages).GetMethod("DropsAndNotices", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!);

        // ISSUES 169, through the real check of the password.
        [Test]
        private static void PasswordsCannotBeGuessedOverTcp()
        {
            Session.Clear();
            Settings.Set(2, "secret");
            Session.HoldClock();
            int port = Session.Host();
            TcpTransportTests.HoldClock(Session.Get<ITransport>("_transport"));
            for (int i = 0; i < PasswordGuard<int>.MaxWrong; i++)
            {
                using var guess = Peer.Dialing(port);
                guess.Send(MsgType.Hello, new HelloMsg { ModVersion = "9.9.9", Password = "guess" + i, SessionToken = 91 }.Serialize(NetManager.ProtocolVersion));
                Session.Until(() => guess.Count(MsgType.Reject) == 1, "answer " + i);
            }
            // Told the same whether it is right or wrong.
            foreach (string password in new[] { "secret", "guess" })
            {
                using var late = Peer.Dialing(port);
                late.Send(MsgType.Hello, new HelloMsg { ModVersion = "9.9.9", Password = password, SessionToken = 92 }.Serialize(NetManager.ProtocolVersion));
                Session.Until(() => late.Count(MsgType.Reject) == 1, "the answer to " + password);
                T.Equal(Handshake.RejectWait, late[MsgType.Reject][0], password);
            }
            T.Equal(0, NetManager.PeerSlotCount, "nobody got in");
            Session.Clear();
        }

        private static Peer Refused(int port, string version, ulong token, string password = "")
        {
            var guest = Peer.Dialing(port);
            guest.Send(MsgType.Hello, new HelloMsg { ModVersion = version, Password = password, SessionToken = token }.Serialize(NetManager.ProtocolVersion));
            Session.Until(() => guest.Count(MsgType.Reject) + guest.Count(MsgType.Welcome) == 1, "the answer to " + version);
            T.Equal(0, guest.Count(MsgType.Welcome), "let in with version '" + version + "'");
            return guest;
        }

        [Test]
        private static void OnlyTheSameVersionOfTheModGetsIn()
        {
            Session.Clear();
            int port = Session.Host(players: 2);
            byte[] word = Handshake.VersionRefusal(Handshake.RejectOtherMod, PluginInfo.Version);
            foreach (string version in new[] { "9.9.8", "9.9.90", "9.9", "", "9.9.9 ", "9.9.9\0", new string('9', 32) })
                using (var guest = Refused(port, version, 71))
                    T.Check(guest[MsgType.Reject].SequenceEqual(word), "the reason and the host's version, nothing else, for '" + version + "'");
            using (var guest = Peer.Dialing(port))
            {
                guest.Send(MsgType.Hello, new HelloMsg { ModVersion = new string('9', 33), SessionToken = 71 }.Serialize(NetManager.ProtocolVersion));
                Session.Until(() => guest.Closed, "the end of a guest whose version is too long to read");
                T.Equal(0, guest.Count(MsgType.Reject) + guest.Count(MsgType.Welcome), "no answer");
            }
            T.Equal(0, NetManager.PeerSlotCount, "nobody has a place");

            using var friend = Peer.Joining(port, 72);
            // The game is full now: that is not told. And the same guest once more, with another version, does not end its own connection.
            using (var guest = Refused(port, "9.9.8", 73)) T.Equal(Handshake.RejectOtherMod, guest[MsgType.Reject][0], "full, and another version");
            using (var again = Refused(port, "9.9.8", 72)) T.Equal(Handshake.RejectOtherMod, again[MsgType.Reject][0], "one who comes back");
            Session.Frame();
            T.Check(!friend.Closed && NetManager.PeerSlotCount == 1, "the friend is still there");

            // A host's version is only for who may join.
            Session.Clear();
            Settings.Set(2, "secret");
            port = Session.Host();
            using (var guest = Refused(port, "9.9.8", 74, "guess"))
                T.Check(guest[MsgType.Reject].SequenceEqual(new[] { Handshake.RejectPassword }), "wrong password, and another version");
            using (var guest = Refused(port, "9.9.8", 75, "secret")) T.Equal(Handshake.RejectOtherMod, guest[MsgType.Reject][0], "right password");
            Session.Clear();
        }

        [Test]
        private static void AGuestOfAnotherProtocolReadsTheHostsVersion()
        {
            Session.Clear();
            int port = Session.Host();
            var word = Handshake.VersionRefusal(Handshake.RejectVersion, PluginInfo.Version);
            using (var guest = Peer.Dialing(port))
            {
                guest.Send(MsgType.Hello, 1, 0); // what follows is not read
                Session.Until(() => guest.Count(MsgType.Reject) == 1, "the answer");
                T.Check(guest[MsgType.Reject].SequenceEqual(word), "the reason and the version");
            }
            // The protocols of the releases, 1.9.0 with 8 the first of them that reads the version.
            foreach (ushort older in new ushort[] { 7, 8 })
                using (var guest = Peer.Dialing(port))
                {
                    guest.Send(MsgType.Hello, new HelloMsg { ModVersion = "1.9.0", SessionToken = 71 }.Serialize(older));
                    Session.Until(() => guest.Count(MsgType.Reject) == 1, "the answer to protocol " + older);
                    T.Check(guest[MsgType.Reject].SequenceEqual(word) && guest.Count(MsgType.Welcome) == 0, "refused with protocol " + older);
                }
            T.Equal(0, NetManager.PeerSlotCount, "nobody has a place");
            T.Equal("The host has 9.9.9, you have 1.9.0. Everybody needs the same version.", Handshake.OtherModText(PluginInfo.Version, "1.9.0"), "what 1.9.0 makes of it");
            Session.Clear();
        }

        // Every version in coverage/released-wire.tsv, as a guest here and as a host. One with this protocol is refused by its version, all others by the number.
        // 1.1.0 (protocol 7) neither reads nor says a version: its guest and ours read that the versions differ.
        [Test]
        private static void EveryReleasedVersionAndThisOneRefuseEachOther()
        {
            string? root = SuiteTests.Root();
            if (root == null) { T.Skip("needs the repository"); return; }
            var released = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "coverage/released-wire.tsv")).Where(l => l.Length > 0 && l[0] != '#')
                .Select(l => l.Split('\t')).Select(r => (Version: r[0], Protocol: ushort.Parse(r[1]))).ToList();
            T.Check(released.Any(r => r.Version == "1.9.2" && r.Protocol == 9), "1.9.2 with protocol 9 is among them");
            T.Check(released.Any(r => r.Version == "1.9.3" && r.Protocol == 10), "1.9.3 with protocol 10 is among them");
            foreach (var (version, protocol) in released)
            {
                byte reason = protocol == Handshake.Protocol ? Handshake.RejectOtherMod : Handshake.RejectVersion;
                Session.Clear();
                int port = Session.Host();
                using (var guest = Peer.Dialing(port))
                {
                    guest.Send(MsgType.Hello, new HelloMsg { ModVersion = version, SessionToken = 71 }.Serialize(protocol));
                    Session.Until(() => guest.Count(MsgType.Reject) + guest.Count(MsgType.Welcome) == 1, "the answer to a guest with " + version);
                    T.Equal(0, guest.Count(MsgType.Welcome), "let in with " + version);
                    if (protocol >= 8) T.Equal($"The host has 9.9.9, you have {version}. Everybody needs the same version.", Handshake.RefusalText(guest[MsgType.Reject], false, version), "what a guest with " + version + " reads");
                    T.Equal(reason, guest[MsgType.Reject][0], "the reason for " + version);
                }
                Session.Clear();
                using (var host = Peer.Hosting(out port))
                {
                    NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
                    Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join " + version);
                    ushort asks = HelloMsg.ReadProtocol(host[MsgType.Hello]);
                    T.Equal(Handshake.Protocol, asks, "the protocol that a host with " + version + " looks at first");
                    host.Send(MsgType.Reject, protocol >= 8 ? Handshake.VersionRefusal(reason, version) : new[] { reason });
                    Session.Until(() => NetManager.State == ConnectionState.Idle, "the end at " + version);
                    T.Equal((protocol >= 8 ? $"The host has {version}, you have 9.9.9." : "Could not join: mod version mismatch.") + " Everybody needs the same version.", LobbyScreen.Message, "what a guest of today reads at a host with " + version);
                }
            }
            Session.Clear();
        }

        // The other way round: a host with 1.9.0, which has protocol 8.
        [Test]
        private static void AGuestReadsTheVersionOfAHostWithAnOlderProtocol()
        {
            Session.Clear();
            using var host = Peer.Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join");
            T.Check(HelloMsg.ReadProtocol(host[MsgType.Hello]) > 8, "a host with protocol 8 refuses it by its number");
            host.Send(MsgType.Reject, Handshake.VersionRefusal(Handshake.RejectVersion, "1.9.0"));
            Session.Until(() => NetManager.State == ConnectionState.Idle, "the end");
            T.Equal("The host has 1.9.0, you have 9.9.9. Everybody needs the same version.", LobbyScreen.Message, "what the guest reads");
            Session.Clear();
        }

        // The window of a guest, at the first join and on the way back. There it stops dialing at once.
        [Test]
        private static void AGuestReadsWhichVersionTheHostHas()
        {
            const string words = "The host has 9.10.0, you have 9.9.9. Everybody needs the same version.";
            byte[] word = Handshake.VersionRefusal(Handshake.RejectOtherMod, "9.10.0");
            Session.Clear();
            using (var host = Peer.Hosting(out int port))
            {
                NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
                Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join");
                host.Send(MsgType.Reject, word);
                Session.Until(() => NetManager.State == ConnectionState.Idle, "the end");
                T.Equal(words, LobbyScreen.Message, "joining");
            }
            Session.Clear();
            using (var host = Peer.Joined())
            {
                host.Send(MsgType.HostSettings, 1, 8, 60, 0, 0, 0);
                Session.Until(() => ReconnectGrace() == 60, "the host's rejoin time");
                host.Drop();
                Session.Until(() => ReconnectFlow.Active, "noticing it");
                Session.Until(() => host.Count(MsgType.Hello) == 2, "asking again");
                host.Send(MsgType.Reject, word);
                Session.Until(() => !ReconnectFlow.Active, "giving up");
                T.Equal("Could not reconnect. " + words, LobbyScreen.Message, "coming back");
            }
            Session.Clear();
        }

        [Test]
        private static void AGuestWhoHasToWaitIsToldHowLong()
        {
            Session.Clear();
            using var host = Peer.Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            Session.Until(() => host.Count(MsgType.Hello) == 1, "the request to join");
            host.Send(MsgType.Reject, Handshake.RejectWait, 7);
            Session.Until(() => NetManager.State == ConnectionState.Idle, "the end");
            T.Equal("Too many wrong passwords. Wait 7 seconds, then join again.", LobbyScreen.Message, "text");
            Session.Clear();
        }

        // ── time-outs ────────────────────────────────────────────────────────

        // ISSUES 143
        [Test]
        private static void ALongLoadOfOurOwnEndsNothing()
        {
            Session.Clear();
            using (var guest = Peer.Joining(Session.Host(), 31))
            {
                Session.Pass(8000, stoodStill: true);
                Session.Frame();
                T.Check(NetManager.PeerSlotCount == 1 && guest.Up, "the host keeps a guest it could not hear");
                Session.Pass(5500);
                Session.Frame();
                T.Equal(0, NetManager.PeerSlotCount, "but not one that is silent while the game runs");
            }
            Session.Clear();
            using (Peer.Joined())
            {
                Session.Pass(8000, stoodStill: true);
                Session.Frame();
                T.Check(NetManager.IsConnected, "the guest keeps a host it could not hear");
                Session.Pass(5500);
                Session.Frame();
                T.Check(NetManager.State == ConnectionState.Idle, "but not one that is silent while the game runs");
            }
            Session.Clear();
        }

        // ── the end of a session ─────────────────────────────────────────────

        // ISSUES 291: what the old host sends as the guest leaves must not reach the next thing it does.
        [Test]
        private static void NothingArrivesAfterTheEnd()
        {
            Session.Clear();
            for (int round = 0; round < 30; round++)
            {
                using var host = Peer.Joined();
                using var stop = new ManualResetEvent(false);
                var talk = new Thread(() => { while (!stop.WaitOne(0)) host.SendText(MsgType.RoomTransition, "Tier1"); });
                talk.Start();
                Thread.Sleep(round % 5);
                NetManager.Disconnect();
                string? left = NetManager.PendingSceneName;
                bool wave = NetManager.TryDequeueSurvivalCleared(out _), spawn = NetManager.DequeueEnemySpawn() != null;
                stop.Set();
                talk.Join();
                T.Check(left == null && !wave && !spawn, $"round {round}: scene {left}, wave {wave}, spawn {spawn} left over");
                Session.Frame();
                T.Equal(0, GameController.Loaded.Count, "nothing loaded at the title screen");
                if (left != null || wave || spawn) break;
            }
            Session.Clear();
        }

        // The same for one that had begun and stores what it brings after the clearing.
        [Test]
        private static void AMessageBeingHandledAtTheEndLeavesNothing()
        {
            Session.Clear();
            using var host = Peer.Joined();
            var old = Session.Get<ITransport>("_transport");
            int session = Session.Get<int>("_sessionId");
            var queue = Session.Get<object>("survivalClearedQueue");
            var items = queue.GetType().GetField("_items", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(queue)!;
            using var held = new ManualResetEvent(false);
            var ender = Thread.CurrentThread;
            // The handler of this message fills that queue first and names the scene last.
            var holder = new Thread(() =>
            {
                lock (items)
                {
                    held.Set();
                    Wait.Until(() => Session.Get<int>("_sessionId") != session, 5000);
                    Wait.Until(() => (ender.ThreadState & ThreadState.WaitSleepJoin) != 0, 5000); // it waits for the message
                }
            });
            var message = new Thread(() => old.OnMessage!(0, MsgType.RoomTransition, Encoding.UTF8.GetBytes("Tier1")));
            holder.Start();
            held.WaitOne();
            message.Start();
            T.Check(Wait.Until(() => (message.ThreadState & ThreadState.WaitSleepJoin) != 0, 5000), "the message is being handled");
            NetManager.Disconnect();
            holder.Join();
            message.Join();
            T.Equal<string?>(null, NetManager.PendingSceneName, "scene left over");
            T.Check(!NetManager.TryDequeueSurvivalCleared(out _) && NetManager.DequeueEnemySpawn() == null, "nothing else left over");
            T.Equal(0, Session.Get<int>("_callbacks"), "callbacks running");
            Session.Clear();
        }

        // ISSUES 291: the same for a callback that was already on its way.
        [Test]
        private static void ALateCallbackOfAnOldConnectionIsIgnored()
        {
            Session.Clear();
            using var host = Peer.Joined();
            var old = Session.Get<ITransport>("_transport");
            NetManager.Disconnect();
            old.OnMessage!(0, MsgType.RoomTransition, Encoding.UTF8.GetBytes("Tier1"));
            old.OnConnectFailed!("late");
            old.OnPeerDisconnected!(0, true);
            old.OnPeerConnected!(0);
            T.Check(NetManager.PendingSceneName == null && NetManager.ConsumePendingNotice() == null
                    && !NetManager.DroppedUnexpectedly && NetManager.State == ConnectionState.Idle, "all four ignored");
            Session.Clear();
        }

        // Seen in enemies-wind: the host told of a dove and in the same moment that it had left. The guest took the spawns,
        // both messages came in, and it took the deaths: three doves stood on its screen for good.
        [Test]
        private static void NoDeathIsTakenBeforeItsEnemy()
        {
            Session.Clear();
            using var host = Peer.Joined();
            const int Count = 100000;
            int taken = 0;
            var net = new Thread(() =>
            {
                for (int id = 1; id <= Count; id++)
                {
                    while (id - Volatile.Read(ref taken) > 1000) Thread.Sleep(0); // the queues are not endless
                    byte[] message = BitConverter.GetBytes(id);
                    NetManager.DispatchForTest(MsgType.EnemySpawn, message);
                    NetManager.DispatchForTest(MsgType.EntitySpawn, message);
                    NetManager.DispatchForTest(MsgType.EnemyDied, message);
                }
            });
            net.Start();
            var enemies = new List<byte[]>();
            var minions = new List<byte[]>();
            var deaths = new List<byte[]>();
            int lastEnemy = 0, lastMinion = 0, lastDeath = 0, early = 0;
            var idle = new Patience(); // since the last death
            while (lastDeath < Count && idle.Ms < 10000)
            {
                int before = lastDeath;
                NetManager.TakeEnemyNews(enemies, minions, deaths);
                if (enemies.Count > 0) lastEnemy = BitConverter.ToInt32(enemies[enemies.Count - 1], 0);
                if (minions.Count > 0) lastMinion = BitConverter.ToInt32(minions[minions.Count - 1], 0);
                if (deaths.Count > 0) lastDeath = BitConverter.ToInt32(deaths[deaths.Count - 1], 0);
                if (lastDeath > lastMinion || lastMinion > lastEnemy) early++;
                if (lastDeath != before) idle = new Patience();
                Volatile.Write(ref taken, lastDeath);
            }
            net.Join();
            T.Equal(Count, lastDeath, "all taken");
            T.Equal(0, early, "times that something came before what it needs");
            Session.Clear();
        }

        // What was said of the floor before is not for this one.
        [Test]
        private static void ANewFloorForgetsTheEnemiesOfTheOldOne()
        {
            Session.Clear();
            using var host = Peer.Joined();
            void Say(int id)
            {
                foreach (var type in new[] { MsgType.EnemySpawn, MsgType.EntitySpawn, MsgType.EnemyDied })
                    NetManager.DispatchForTest(type, BitConverter.GetBytes(id));
            }
            Say(1);
            NetManager.DispatchForTest(MsgType.RoomTransition, Encoding.UTF8.GetBytes("Tier1"));
            Say(2);
            var enemies = new List<byte[]>();
            var minions = new List<byte[]>();
            var deaths = new List<byte[]>();
            NetManager.TakeEnemyNews(enemies, minions, deaths);
            T.Check(enemies.Count == 1 && minions.Count == 1 && deaths.Count == 1 && BitConverter.ToInt32(deaths[0], 0) == 2
                    && BitConverter.ToInt32(enemies[0], 0) == 2 && BitConverter.ToInt32(minions[0], 0) == 2, "only the new floor's");
            Session.Clear();
        }

        // A floor that is begun too late, after the session has ended for the wait, must find nothing of it.
        [Test]
        private static void TheWorldOfAFloorThatWasNotBegunGoesWithTheSession()
        {
            Session.Clear();
            using var host = Peer.Joined();
            foreach (var type in new[] { MsgType.LayoutData, MsgType.SpawnData, MsgType.TerrainData })
                NetManager.DispatchForTest(type, new byte[] { 1, 2, 3 });
            T.Check(NetManager.PendingLayoutData != null && NetManager.PendingSpawnData != null && NetManager.PendingTerrainData != null, "kept for the floor");
            Session.Clear();
            T.Check(NetManager.PendingLayoutData == null && NetManager.PendingSpawnData == null && NetManager.PendingTerrainData == null, "gone");
        }

        // ISSUES 146: the connection ends between asking for a message and taking it.
        [Test]
        private static void TakingWhatIsGoneFailsNothing()
        {
            Session.Clear();
            T.Check(NetManager.ConsumePendingPlayerState() == null && NetManager.ConsumePendingPvpMode() == null
                    && NetManager.ConsumePendingBiomeOrder() == null && NetManager.ConsumePendingLayoutData() == null
                    && NetManager.ConsumePendingSpawnData() == null && NetManager.ConsumePendingTerrainData() == null, "nothing there");
            T.Check(NetManager.DequeueLootEvent(out _) == null && NetManager.DequeueEnemyState() == null
                    && NetManager.DequeueEnemySpawn() == null && NetManager.DequeueEntitySpawn() == null
                    && NetManager.DequeueWizardHit() == null && NetManager.DequeuePvpSkillDrop() == null
                    && NetManager.DequeueSkillPickup() == null && NetManager.DequeueEnemyDied() == null
                    && !NetManager.TryDequeueSurvivalCleared(out _), "empty queues");
            Session.Clear();
        }

        // ── a guest in a level ───────────────────────────────────────────────

        // ISSUES 152
        [Test]
        private static void AGuestWhoseSessionEndsGoesBackToTheTitle()
        {
            Session.Clear();
            using (var host = Peer.Joined())
            {
                host.SendText(MsgType.RoomTransition, "Tier1");
                Session.Until(() => GameController.Loaded.Contains("Tier1"), "the level");
                host.Send(MsgType.Reject, 0);
                Session.Until(() => GameController.Loaded.Last() == "TitleScreen", "the title screen after a refusal");
                T.Check(NetManager.State == ConnectionState.Idle, "session over");
                T.Check(LobbyScreen.Message != null, "and the reason is shown");
            }
            Session.Clear();
            using (var host = Peer.Joined())
            {
                host.SendText(MsgType.RoomTransition, "Tier1");
                Session.Until(() => GameController.Loaded.Contains("Tier1"), "the level");
                GameController.LoadFails = new InvalidOperationException("half a level");
                host.SendText(MsgType.RoomTransition, "Tier2");
                Session.Until(() => NetManager.State == ConnectionState.Idle, "giving up on the level");
                GameController.LoadFails = null;
                Session.Frame();
                T.Equal("TitleScreen", GameController.Loaded.Last(), "not left behind in the old level");
                T.Check(LobbyScreen.Message == "Could not load the next level. Please join again.", "and says so");
            }
            Session.Clear();
        }

        // ISSUES 412: all of it comes in after the stages for it ran in this frame, and before the stage that loads.
        [Test]
        private static void WhatCameBeforeTheSceneIsKnownWhenItLoads()
        {
            Session.Clear();
            using var host = Peer.Joined();
            byte[] mode = { 1, 2, 3 };
            bool due = true;
            string known = "";
            GameController.levelNameList.Clear();
            PvpModePatch.Applied = null;
            GameController.Loading = () =>
                known = $"{PvpModePatch.Applied == mode} {string.Join(",", GameController.levelNameList)} {Settings.IsKnown(8)}";
            Session.Between = () =>
            {
                if (!due) return;
                due = false;
                NetManager.DispatchForTest(MsgType.HostSettings, new byte[] { 1, 8, 60, 0, 0, 0 });
                NetManager.DispatchForTest(MsgType.BiomeOrder, Encoding.UTF8.GetBytes("Ice,Fire"));
                NetManager.DispatchForTest(MsgType.PvpMode, mode);
                NetManager.DispatchForTest(MsgType.RoomTransition, Encoding.UTF8.GetBytes("Tier1"));
            };
            try { Session.Until(() => GameController.Loaded.Contains("Tier1"), "the level"); }
            finally { GameController.Loading = null; Session.Between = null; }
            T.Equal("True Ice,Fire True", known, "the run's progress, the floors, the host's settings");
            Session.Clear();
        }

        // The guest stands in `at`, and all of these come in before its game goes on. What it loads then.
        private static string LoadsAfterStandingStill(Peer host, string at, params string[] road)
        {
            Session.Until(() => NetManager.PendingSceneName == null, "nothing left to load");
            NetManager.DispatchForTest(MsgType.RoomTransition, Encoding.UTF8.GetBytes(at));
            Session.Until(() => NetManager.PendingSceneName == null, "standing in " + at);
            Session.GoTo(at);
            GameController.Loaded.Clear();
            foreach (string scene in road) NetManager.DispatchForTest(MsgType.RoomTransition, Encoding.UTF8.GetBytes(scene));
            for (int i = 0; i < 5; i++) Session.Frame();
            T.Check(NetManager.PendingSceneName == null, "arrived");
            return string.Join(" ", GameController.Loaded.ToArray());
        }

        // SCENESKIP: only the newest scene is kept, but the old wizards must go if the host's have gone.
        [Test]
        private static void AGuestThatMissedANewStartGoesOverTheTitle()
        {
            Session.Clear();
            using var host = Peer.Joined();
            PvpModePatch.AppliedAgain = 0;
            T.Equal("TitleScreen PvP", LoadsAfterStandingStill(host, "Ice", "TitleScreen", "PvP"), "from a run into versus");
            T.Equal(1, PvpModePatch.AppliedAgain, "the mode again, which the title screen has reset");
            T.Equal("TitleScreen PvPArena", LoadsAfterStandingStill(host, "Ice", "TitleScreen", "PvP", "PvPArena"), "missed two scenes back");
            T.Equal("TitleScreen Hub", LoadsAfterStandingStill(host, "Ice", "PlayerRoom", "Hub"), "a new run");
            T.Equal("TitleScreen PlayerRoom", LoadsAfterStandingStill(host, "Hub", "TitleScreen", "PlayerRoom"), "from the hub this room keeps the wizards");
            Session.Clear();
        }

        [Test]
        private static void NothingIsLoadedThatIsNotNeeded()
        {
            Session.Clear();
            using var host = Peer.Joined();
            PvpModePatch.AppliedAgain = 0;
            T.Equal("Fire", LoadsAfterStandingStill(host, "Ice", "IceBossLevel", "Fire"), "floors of one run");
            T.Equal("Ice", LoadsAfterStandingStill(host, "PlayerRoom", "Hub", "Ice"), "the hub");
            T.Equal("PvP", LoadsAfterStandingStill(host, "PvPArena", "PvP"), "the lobby of versus");
            T.Equal("PlayerRoom", LoadsAfterStandingStill(host, "Ice", "TitleScreen", "PlayerRoom"), "the own room removes them itself");
            T.Equal("TitleScreen", LoadsAfterStandingStill(host, "Ice", "TitleScreen"), "the title screen alone");
            T.Equal("PvP", LoadsAfterStandingStill(host, "TitleScreen", "PvP"), "at the title screen there are no wizards");
            T.Equal("Hub", LoadsAfterStandingStill(host, "TitleScreen", "PlayerRoom", "Hub"), "nor for one who joins");
            T.Equal("PlayerRoom", LoadsAfterStandingStill(host, "Hub", "PlayerRoom"), "a step back from the hub");
            T.Equal(0, PvpModePatch.AppliedAgain, "and the mode only once");
            Session.Clear();
        }

        // What was missed belongs to one session, and is done once.
        [Test]
        private static void AMissedNewStartIsForgottenOnceItIsMade()
        {
            Session.Clear();
            using (var host = Peer.Joined())
            {
                T.Equal("TitleScreen PvP", LoadsAfterStandingStill(host, "Ice", "TitleScreen", "PvP"), "over the title");
                GameController.Loaded.Clear();
                NetManager.DispatchForTest(MsgType.RoomTransition, Encoding.UTF8.GetBytes("PvPArena"));
                for (int i = 0; i < 3; i++) Session.Frame();
                T.Equal("PvPArena", string.Join(" ", GameController.Loaded.ToArray()), "the next one directly");
                NetManager.DispatchForTest(MsgType.RoomTransition, Encoding.UTF8.GetBytes("TitleScreen"));
            }
            Session.Clear();
            T.Check(!NetManager.PendingNewStart && NetManager.PendingSceneName == null, "nothing of it in the next session");
        }

        // ISSUES 289
        [Test]
        private static void AGuestDoesNotWaitForeverForALevel()
        {
            Session.Clear();
            using var host = Peer.Joined();
            GameController.queuedLevelName = "Stuck";
            host.SendText(MsgType.RoomTransition, "Tier1");
            Session.Until(() => NetManager.PendingSceneName != null, "the scene");
            Session.Frame();
            UnityEngine.Time.unscaledTime += 29f;
            Session.Frame();
            T.Check(NetManager.IsConnected && NetManager.PendingSceneName == "Tier1", "waits half a minute");
            UnityEngine.Time.unscaledTime += 2f;
            Session.Frame();
            T.Check(NetManager.State == ConnectionState.Idle && NetManager.PendingSceneName == null, "then gives up");
            GameController.queuedLevelName = "";
            Session.Frame();
            T.Equal("TitleScreen", GameController.Loaded.LastOrDefault(), "and goes to the title screen");
            Session.Clear();
        }

        // ISSUES 290
        [Test]
        private static void AJoinerIsHeldForAMinuteAtMost()
        {
            Session.Clear();
            var told = new List<int>();
            Action<int> hear = told.Add;
            WorldReplay.JoinHeld += hear;
            try
            {
                int port = Session.Host();
                Session.GoTo("Hub");
                WorldReplay.JoinHolds.Add(() => true);
                using var guest = Peer.Joining(port, 41);
                Session.Frame();
                T.Equal(0, told.Count, "not at once");
                Hold(1100);
                Session.Frame();
                Session.Frame();
                T.Equal("1", string.Join(",", told), "told once why it waits");
                Hold(50000);
                Session.Frame();
                T.Equal(0, guest.Count(MsgType.RoomTransition), "held");
                Hold(10000);
                Session.Until(() => guest.Count(MsgType.RoomTransition) == 1, "being let in although the hold goes on");
            }
            finally { WorldReplay.JoinHeld -= hear; }
            Session.Clear();
        }

        // A guest that was dropped from this queue got nothing, and nobody told it.
        [Test]
        private static void AFloorThatStandsLateIsStillSent()
        {
            Session.Clear();
            int port = Session.Host();
            Session.GoTo("Hub");
            LoadingScreen.loading = true;
            using var guest = Peer.Joining(port, 41);
            Session.Frame();
            Age("EnqueuedAtMs", 40000);
            Session.Frame();
            Session.Frame();
            T.Equal(0, guest.Count(MsgType.RoomTransition), "not while the floor loads");
            LoadingScreen.loading = false;
            Session.Until(() => guest.Count(MsgType.RoomTransition) == 1, "the floor, however late it stands");
            Session.Clear();
        }

        // Its first request still waited in the queue, for the same place. The host has not noticed yet that the old line is dead.
        [Test]
        private static void WhoComesBackWhileTheFloorLoadsIsServedOnce()
        {
            Session.Clear();
            var served = new List<int>();
            Action<int, int> hear = (conn, slot) => served.Add(conn);
            WorldReplay.Served += hear;
            try
            {
                int port = Session.Host();
                Session.GoTo("Hub");
                LoadingScreen.loading = true;
                using var first = Peer.Joining(port, 41);
                Session.Frame();
                using var back = Peer.Joining(port, 41);
                T.Equal(1, back.Slot, "the same place");
                LoadingScreen.loading = false;
                Session.Until(() => back.Count(MsgType.RoomTransition) == 1, "the floor");
                for (int i = 0; i < 5; i++) Session.Frame();
                T.Equal(NetManager.ConnIdOfSlot(1).ToString(), string.Join(",", served), "for the line that is there, once");
            }
            finally { WorldReplay.Served -= hear; }
            Session.Clear();
        }

        private sealed class ThingA : UnityEngine.MonoBehaviour { }
        private sealed class ThingB : UnityEngine.MonoBehaviour { }

        // departure 2026-12-30_22-59-11, 19.0 s: eleven features each went through the whole scene as somebody joined. And one that failed left those after it untold.
        [Test]
        private static void AJoinerIsToldByAllAtOneLook()
        {
            Session.Clear();
            var told = new List<string>();
            Action<int, int> a = (conn, slot) => told.Add("a" + SceneLook.All<ThingA>().Length), fails = (conn, slot) => throw new InvalidOperationException("test"),
                             b = (conn, slot) => told.Add("b" + SceneLook.All<ThingB>().Length + (SceneLook.One<ThingA>() != null ? "+" : "-"));
            foreach (var one in new[] { a, fails, b }) WorldReplay.Served += one;
            UnityEngine.Object.InScene.AddRange(new object[] { new ThingA(), new ThingB(), new ThingA() });
            try
            {
                int port = Session.Host();
                Session.GoTo("Hub");
                int before = UnityEngine.Object.Searches;
                using var guest = Peer.Joining(port, 41);
                Session.Until(() => told.Count >= 2, "all being told");
                T.Equal("a2,b1+", string.Join(",", told), "each found its own, also after one that failed");
                T.Equal(1, UnityEngine.Object.Searches - before, "looks through the scene");
                SceneLook.All<ThingA>();
                SceneLook.All<ThingA>();
                T.Equal(3, UnityEngine.Object.Searches - before, "a later picture looks again");
            }
            finally
            {
                foreach (var one in new[] { a, fails, b }) WorldReplay.Served -= one;
                UnityEngine.Object.InScene.RemoveAll(one => one is ThingA || one is ThingB);
            }
            Session.Clear();
        }

        // The host forgets it when the guest's coming is noted, and that is after its first messages if the host's game had stood still meanwhile.
        [Test]
        private static void AReadyThatTheHostForgotIsSaidAgain()
        {
            Session.Clear();
            using var host = Peer.Joined();
            Lobby.SetReady(true);
            Session.Until(() => host.Count(MsgType.LobbyState) == 1, "the word");
            var list = new LobbyList();
            list.Players.Add(new LobbyPlayer { Slot = 1, RttMs = 5 });
            host.Send(MsgType.LobbyState, list.Serialize());
            Session.Until(() => host.Count(MsgType.LobbyState) == 2, "the word again");
            T.Check(LobbyList.ParseReady(host[MsgType.LobbyState]) && Lobby.OwnReady, "ready");
            list.HostPlaying = true; // it has let go of everybody's word
            host.Send(MsgType.LobbyState, list.Serialize());
            Session.Until(() => Lobby.HostPlaying, "the host playing");
            list.HostPlaying = false;
            list.Players[0] = new LobbyPlayer { Slot = 1, Ready = true, RttMs = 5 };
            host.Send(MsgType.LobbyState, list.Serialize());
            Session.Until(() => !Lobby.HostPlaying, "the last list");
            Lobby.SetReady(false);
            Session.Until(() => host.Count(MsgType.LobbyState) > 2, "the next word");
            T.Equal(3, host.Count(MsgType.LobbyState), "and none without a need before it");
            Session.Clear();
        }

        // The queued joiners have been held this much longer.
        private static void Hold(long ms) => Age("HeldSinceMs", ms);

        private static void Age(string time, long ms)
        {
            var hidden = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
            object queue = typeof(WorldReplay).GetField("_pendingPeers", hidden)!.GetValue(null)!;
            object peer = queue.GetType().GetMethod("Dequeue")!.Invoke(queue, null)!;
            var since = peer.GetType().GetField(time)!;
            since.SetValue(peer, (long)since.GetValue(peer)! - ms);
            queue.GetType().GetMethod("Enqueue")!.Invoke(queue, new[] { peer });
        }

        // L26, F: a guest who loses the line comes back without doing anything, into the same place.
        [Test]
        private static void AGuestWhoLosesTheLineDialsAgainByItself()
        {
            Session.Clear();
            using var host = Peer.Joined(slot: 2);
            host.Send(MsgType.HostSettings, 1, 8, 60, 0, 0, 0); // it keeps places for 60 s
            Session.Until(() => ReconnectGrace() == 60, "the host's rejoin time");
            host.SendText(MsgType.RoomTransition, "Tier1");
            Session.Until(() => GameController.Loaded.Contains("Tier1"), "the level");
            host.Drop();
            Session.Until(() => ReconnectFlow.Active, "noticing it");
            T.Check(GameController.Loaded.Last() == "TitleScreen" || PumpStages.GoingToTitle, "goes to the title screen");
            Session.Until(() => host.Count(MsgType.Hello) == 2, "asking again");
            host.Send(MsgType.Welcome, 2, 0);
            Session.Until(() => NetManager.IsConnected && !ReconnectFlow.Active, "being back");
            T.Equal(2, NetManager.OwnSlot, "same place");
            Session.Clear();
        }

        // Also while its own yes to a change of the run is on the way: the talk ends with the title screen (PumpStages.DropsAndNotices),
        // and until then the session is still the one in which the game's own code takes no platinum (RunChoiceSync.StepPrefix).
        [Test]
        private static void ACutLineSendsAGuestToTheTitleScreen()
        {
            Session.Clear();
            using var host = Peer.Joined();
            Session.GoTo("Hub");
            Session.Frame();
            host.Drop();
            // Without a frame of the game meanwhile: the line ends on its own thread, and the frame that sees the cut uses it up and goes to the title screen. When it came
            // between the look and the frame, this waited for something that was over (twice, on a busy computer).
            T.Check(Wait.Until(() => NetManager.DroppedUnexpectedly, Session.WaitMs), "the cut");
            T.Check(NetManager.ConsumeDisconnectRequest(), "the session is to be ended, which sends a guest to the title screen");
            NetManager.Disconnect();
            T.Check(!NetManager.IsConnected && !NetManager.IsHost && NetManager.SessionActive, "a guest without a line, not yet at the title screen");
            Session.Clear();
        }

        // The whole way, whenever in a frame the line ends.
        [Test]
        private static void ACutLineEndsAtTheTitleScreenWithAWord()
        {
            for (int i = 0; i < 5; i++)
            {
                Session.Clear();
                using var host = Peer.Joined();
                Session.GoTo("Hub");
                Session.Frame();
                host.Drop();
                Session.Until(() => GameController.Loaded.Contains("TitleScreen"), "the title screen");
                T.Check(!NetManager.DroppedUnexpectedly && GameUI.Notices.Exists(n => n.StartsWith("Connection lost")), "the player is told why");
                Session.Clear();
            }
        }

        // The wizards stand there until the title screen; the bars, prompts and the red border go by this.
        [Test]
        private static void TheOwnWizardStaysTheOwnOneUntilTheTitleScreen()
        {
            for (int slot = 1; slot < NetManager.MaxSlots; slot++)
            {
                Session.Clear();
                using var host = Peer.Joined(slot);
                Session.GoTo("PvP");
                Session.Frame();
                T.Equal(slot, NetManager.LocalSlot, "in the session");
                NetManager.Disconnect();
                Session.Frame();
                T.Check(NetManager.SessionActive && NetManager.OwnSlot == -1, "left, but not at the title screen yet");
                T.Equal(slot, NetManager.LocalSlot, "after leaving");
                T.Equal(slot, NetManager.LastOwnSlot, "for the save");
            }
            Session.Clear();
            Session.Host();
            Session.GoTo("PvP");
            NetManager.Disconnect();
            Session.Frame();
            T.Equal(0, NetManager.LocalSlot, "the host's after the end");
            Session.Clear();
        }

        // Joining somebody else, before that host has said which place it gives.
        [Test]
        private static void ANewSessionDoesNotTakeTheSlotOfTheLastOne()
        {
            Session.Clear();
            using (Peer.Joined(slot: 3)) NetManager.Disconnect();
            Session.Frame();
            T.Equal(1, NetManager.LocalSlot, "at the title screen");
            using var next = Peer.Hosting(out int port);
            NetManager.StartClient(JoinTarget.Direct("127.0.0.1", port));
            T.Equal(1, NetManager.LocalSlot, "before the Welcome");
            Session.Until(() => next.Count(MsgType.Hello) == 1, "the request to join");
            next.Send(MsgType.Welcome, 2, 0);
            Session.Until(() => NetManager.IsConnected, "being admitted");
            T.Equal(2, NetManager.LocalSlot, "the new place");
            Session.Clear();
        }

        private static int ReconnectGrace() => (int)typeof(ReconnectFlow)
            .GetField("_graceSec", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
    }
}
