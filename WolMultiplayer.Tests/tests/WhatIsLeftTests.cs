// What a session leaves behind in the memory of the game, one of every message having come in. A list or a mark that nobody empties was found by
// chance before (ISSUES 151). A new field that stays as the session left it is emptied, or named in SessionResidue with the reason. The name of the class sorts
// after SettingsTests, which needs the settings untouched.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using WolMultiplayer.AutoTest;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class WhatIsLeftTests
    {
        private static Dictionary<string, string> Memory()
        {
            var memory = SessionResidue.Memory(typeof(NetManager).Assembly);
            memory.Remove("PlayerStateSync.Aims"); // of the stand-in for the game (FakeGame)
            memory.Remove("InputCapture.Asked"); // the same: its counters of how often the stages came by
            memory.Remove("InputCapture.Sent");
            return memory;
        }

        private static void Compare(string what, Dictionary<string, string> before)
        {
            var left = SessionResidue.Of(Memory(), before);
            T.Check(left.Count == 0, $"{what}: left behind: {string.Join("; ", left.ToArray())}");
        }

        [Test]
        private static void ASessionLeavesNothingBehind()
        {
            Session.Clear();
            ThreadsEnded();
            var before = Memory();
            // The mod leaves before the other side goes: else it depends on the computer's speed whether the mod says first that the connection is lost.
            using (var guest = Peer.Joining(Session.Host(), 71))
            {
                Talk(guest);
                NetManager.Disconnect();
            }
            End("host", before);
            Session.Clear();
            ThreadsEnded();
            before = Memory();
            using (var host = Peer.Joined())
            {
                Talk(host);
                NetManager.Disconnect();
            }
            End("guest", before);
            Session.Clear();
        }

        // A transport that is stopped does not wait for its threads: they end a moment later, on a busy computer later than the lists are read.
        private static void ThreadsEnded()
        {
            bool ended = Wait.Until(() => NetThread.Alive == "none", 10000);
            T.Check(ended, "threads of the transports still run: " + NetThread.Alive);
        }

        // One of every message, twice.
        private static void Talk(Peer other)
        {
            for (int round = 0; round < 2; round++)
                foreach (var one in WireFormatTests.Examples())
                    if (one.Type != MsgType.Leave && one.Type != MsgType.Reject && one.Type != MsgType.Welcome && one.Type != MsgType.Hello) other.Send(one.Type, one.Data);
            other.Send(MsgType.Ping, new byte[8]);
            Session.Until(() => other.Count(MsgType.Pong) > 0, "everything being read");
        }

        private static void End(string who, Dictionary<string, string> before)
        {
            Session.GoTo("TitleScreen");
            ThreadsEnded();
            for (int i = 0; i < 5; i++) Session.Frame();
            Compare(who, before);
        }
    }
}
