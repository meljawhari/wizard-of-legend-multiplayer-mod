// LobbyState (both ways) and what a player reads when reconnecting has failed.
using System;
using System.IO;
using System.Linq;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class LobbyTests
    {
        private static byte[] WithFlag(byte[] list, int at, int bit)
        {
            var other = (byte[])list.Clone();
            other[at] |= (byte)(1 << bit);
            return other;
        }

        private static LobbyList Three()
        {
            var list = new LobbyList { HostPlaying = true };
            list.Players.Add(new LobbyPlayer { Slot = 0, RttMs = -1 });
            list.Players.Add(new LobbyPlayer { Slot = 1, Ready = true, RttMs = 38 });
            list.Players.Add(new LobbyPlayer { Slot = 3, Away = true, RttMs = 70000 });
            return list;
        }

        [Test]
        private static void ListRoundTrip()
        {
            LobbyList back = LobbyList.Deserialize(Three().Serialize(), 4);
            T.Check(back.HostPlaying, "host playing");
            T.Equal(3, back.Players.Count, "players");
            T.Equal(-1, back.Players[0].RttMs, "unknown latency");
            T.Check(back.Players[1].Ready && !back.Players[1].Away, "slot 1 is ready");
            T.Equal(38, back.Players[1].RttMs, "latency");
            T.Check(back.Players[2].Away && !back.Players[2].Ready, "slot 3 is away");
            T.Equal(3, (int)back.Players[2].Slot, "slot");
            T.Equal(65534, back.Players[2].RttMs, "a huge latency stays known");
        }

        [Test]
        private static void BadListsAreRefused()
        {
            byte[] good = Three().Serialize();
            for (int cut = 0; cut < good.Length; cut++)
                T.Throws<EndOfStreamException>(() => LobbyList.Deserialize(good.Take(cut).ToArray(), 4), $"cut to {cut}");
            T.Throws<InvalidDataException>(() => LobbyList.Deserialize(good.Concat(new byte[1]).ToArray(), 4), "one byte more");
            T.Throws<InvalidDataException>(() => LobbyList.Deserialize(good, 3), "slot 3 of 3");
            T.Throws<InvalidDataException>(() => LobbyList.Deserialize(good, 2), "three players of 2");
            foreach (int bit in new[] { 1, 2, 7 }) T.Throws<InvalidDataException>(() => LobbyList.Deserialize(WithFlag(good, 0, bit), 4), $"list flag {bit}");
            foreach (int bit in new[] { 2, 3, 7 }) T.Throws<InvalidDataException>(() => LobbyList.Deserialize(WithFlag(good, 3, bit), 4), $"player flag {bit}");
            var twice = Three();
            twice.Players[1] = twice.Players[0];
            T.Throws<InvalidDataException>(() => LobbyList.Deserialize(twice.Serialize(), 4), "a slot twice");
        }

        [Test]
        private static void Ready()
        {
            T.Check(LobbyList.ParseReady(LobbyList.Ready(true)), "ready");
            T.Check(!LobbyList.ParseReady(LobbyList.Ready(false)), "not ready");
            T.Throws<InvalidDataException>(() => LobbyList.ParseReady(new byte[0]), "empty");
            T.Throws<InvalidDataException>(() => LobbyList.ParseReady(new byte[] { 2 }), "2");
            T.Throws<InvalidDataException>(() => LobbyList.ParseReady(new byte[2]), "two bytes");
        }

        [Test]
        private static void WhichFailuresEndReconnecting()
        {
            T.Check(Handshake.IsLasting(Handshake.RejectText(Handshake.RejectVersion, false)), "version");
            T.Check(Handshake.IsLasting(Handshake.OtherModText("1.9.0", "1.8.9")), "another version, named");
            T.Check(Handshake.IsLasting(Handshake.RejectText(Handshake.RejectPassword, true)), "wrong password");
            T.Check(Handshake.IsLasting(Handshake.RejectText(Handshake.RejectPassword, false)), "password missing");
            T.Check(Handshake.IsLasting(Handshake.RejectText(Handshake.RejectNotAllowed, false)), "not allowed");
            T.Check(Handshake.IsLasting(Handshake.RejectText(Handshake.RejectFlood, false)), "sent too much");
            T.Check(!Handshake.IsLasting(Handshake.RejectText(Handshake.RejectFull, false)), "full may pass");
            T.Check(!Handshake.IsLasting(ConnectText.NoAnswer), "no answer may pass");
        }

        [Test]
        private static void GaveUpTexts()
        {
            const string silent = "Could not reconnect. The host did not answer.";
            T.Equal(silent, Handshake.GaveUpText(null), "never answered");
            T.Equal(silent, Handshake.GaveUpText(ConnectText.NoAnswer), "no answer");
            T.Equal("Could not reconnect. The game is full.",
                Handshake.GaveUpText(Handshake.RejectText(Handshake.RejectFull, false)), "full");
            T.Equal("Could not reconnect. The host has 1.9.0, you have 1.8.9. Everybody needs the same version.",
                Handshake.GaveUpText(Handshake.OtherModText("1.9.0", "1.8.9")), "another version");
            T.Equal("Could not reconnect. X.", Handshake.GaveUpText("X."), "any other reason");
        }
    }
}
