// The frames of the corrupt-fuzz scenario (AutoTest/CoopCorruptFuzz.cs) through the parts of
// the receive path that run without the game: the gate and the InputState decoder. NetManager
// itself and the loot/player-state appliers need the game and stay with the scenario.
using System;
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CorruptFuzzBatteryTests
    {
        // type, payload, passes the gate on the host (from slot 1), passes it on a guest
        private static readonly (MsgType Type, byte[] Data, bool Host, bool Guest)[] Battery =
        {
            (MsgType.LootEvent, new byte[] { 200, 0 }, false, true),
            (MsgType.LootEvent, new byte[] { 255, 255 }, false, true),
            (MsgType.LootEvent, new byte[] { 0, 0 }, false, true),
            (MsgType.LootEvent, new byte[] { 1, 0 }, false, true),        // gold, truncated
            (MsgType.LootEvent, new byte[] { 15, 0 }, false, true),       // a relic's strike, truncated: only the host decides
            (MsgType.LootEvent, new byte[] { 19, 1 }, false, true),       // healed with a full meter: only the host says so
            (MsgType.LootEvent, new byte[] { 2, 1, 0x01 }, false, true),  // heal, truncated
            (MsgType.LootEvent, new byte[] { 3, 9, 0x41 }, true, true),   // item, truncated
            (MsgType.LootEvent, new byte[] { 6, 0, 0xFF }, true, true),   // banker, truncated
            (MsgType.LootEvent, new byte[] { 4, 9 }, false, true),        // plat, truncated
            (MsgType.InputState, new byte[] { 0xFF, 0x00, 0x01, 0x02 }, true, true),
            ((MsgType)0x7F, new byte[] { 0xDE, 0xAD }, false, false),
            (MsgType.PlayerState, new byte[] { 0x01 }, false, true),
        };

        [Test]
        private static void GateDecisions()
        {
            foreach (bool debug in new[] { true, false })
                foreach (var (type, data, host, guest) in Battery)
                {
                    bool onHost = MsgPolicy.Allow(type, true, Sender.Guest, data.Length, debug)
                                  && MsgPolicy.AllowPayload(type, true, data, debug);
                    bool onGuest = MsgPolicy.Allow(type, false, Sender.Host, data.Length, debug)
                                   && MsgPolicy.AllowPayload(type, false, data, debug);
                    string what = $"{type} [{BitConverter.ToString(data)}] debug={debug}";
                    T.Equal(host, onHost, what + " on host");
                    T.Equal(guest, onGuest, what + " on guest");
                    T.Check(!MsgPolicy.Allow(type, true, Sender.PendingPeer, data.Length, debug), what + " from a pending peer");
                }
        }

        [Test]
        private static void ShortInputStateThrows()
        {
            var frame = new byte[] { 0x01, 0x00, 0x01, 0x02 }; // slot already forced to 1
            T.Throws<EndOfStreamException>(() => new InputStreams().Take(frame, 1, out _), "4 byte InputState");
        }
    }
}
