// Network/Handshake.cs (W1-A): Hello and Reject (PLAN 2.2 items 1-3), passwords. Built in once
// W1-A is merged.
using System;
using System.IO;
using System.Linq;
using System.Net;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HandshakeTests
    {
        private const ushort Proto = Handshake.Protocol;

        private static HelloMsg Hello(string version, string password, string secret) => new HelloMsg
        {
            ModVersion = version, Password = password, TargetKind = JoinKind.Server, JoinSecret = secret,
            SessionToken = 0x0102030405060708, GameVersion = version,
        };

        private static void RoundTrip(HelloMsg a, string what)
        {
            var bytes = a.Serialize(Proto);
            T.Check(bytes.Length <= MsgPolicy.HelloMax, $"{what}: {bytes.Length} bytes, the gate takes {MsgPolicy.HelloMax}");
            T.Equal(Proto, HelloMsg.ReadProtocol(bytes), what + " protocol");
            var b = HelloMsg.Deserialize(bytes);
            T.Equal(a.ModVersion, b.ModVersion, what + " version");
            T.Equal(a.Password, b.Password, what + " password");
            T.Equal(a.TargetKind, b.TargetKind, what + " kind");
            T.Equal(a.JoinSecret, b.JoinSecret, what + " secret");
            T.Equal(a.SessionToken, b.SessionToken, what + " token");
            T.Equal(a.GameVersion, b.GameVersion, what + " version of the game");
        }

        [Test]
        private static void HelloRoundTrips()
        {
            RoundTrip(new HelloMsg { SessionToken = 1 }, "empty");
            RoundTrip(Hello("1.1.0", "friends", ""), "typical");
            RoundTrip(Hello(new string('v', 32), new string('p', 64), new string('s', 64)), "longest");
            RoundTrip(Hello("1", new string('\u20ac', 20), ""), "20 three byte characters");
        }

        [Test]
        private static void AnotherGameIsOnlyWarnedAboutIfBothAreKnown()
        {
            T.Check(Handshake.OtherGameText("Robin", "V1.23.4a", "V1.23.4a") == null, "equal games");
            T.Check(Handshake.OtherGameText("Robin", "", "V1.23.4a") == null, "theirs is not known");
            T.Check(Handshake.OtherGameText("Robin", "V1.23.4a", "") == null, "ours is not known");
            T.Equal("Robin has another version of the game. Update both, or rooms and enemies may differ.",
                Handshake.OtherGameText("Robin", "V1.22", "V1.23.4a"), "another one");
        }

        [Test]
        private static void HelloRefusesBadInput()
        {
            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(Hello(new string('v', 33), "", "").Serialize(Proto)), "version of 33");
            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(Hello("", new string('p', 65), "").Serialize(Proto)), "password of 65");
            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(Hello("", "", new string('s', 65)).Serialize(Proto)), "secret of 65");

            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(new HelloMsg().Serialize(Proto)), "no session token");

            var valid = Hello("1.1.0", "pw", "x").Serialize(Proto);
            for (int len = 0; len < valid.Length; len++)
            {
                var cut = Hostile.Cut(valid, len);
                T.Throws<EndOfStreamException>(() => HelloMsg.Deserialize(cut), $"cut to {len}/{valid.Length}");
            }
            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(valid.Concat(new byte[1]).ToArray()), "trailing byte");
            var kind = Hello("", "", "").Serialize(Proto);
            kind[4] = 3; // [u16 proto][0][0][kind]
            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(kind), "target kind 3");
            T.Throws<EndOfStreamException>(() => HelloMsg.ReadProtocol(new byte[1]), "one byte");
            var endless = new byte[] { 8, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F };
            T.Throws<InvalidDataException>(() => HelloMsg.Deserialize(endless), "string length never ends");

            var bad = new Hostile();
            foreach (var (data, what) in Hostile.Random(701, 3000, 256).Concat(Hostile.Mutated(702, 5000, valid)))
                bad.Run(() => HelloMsg.Deserialize(data), what);
            T.Check(!bad.Any, "Hello noise: " + bad);
        }

        [Test]
        private static void Passwords()
        {
            foreach (var given in new[] { "", "anything" })
                T.Check(Handshake.PasswordAccepted("", given), "no password set, given '" + given + "'");
            T.Check(Handshake.PasswordAccepted("secret", "secret"), "right password");
            foreach (var wrong in new[] { "", "s", "secre", "secrets", "Secret", "secretsecret", "secret\0" })
                T.Check(!Handshake.PasswordAccepted("secret", wrong), "wrong password '" + wrong + "' accepted");

            T.Check(Handshake.KeyAccepted("secret", Handshake.ConnectKey("secret")), "right key");
            T.Check(Handshake.KeyAccepted("", Handshake.ConnectKey("left over")), "open game, guest still has one");
            T.Check(!Handshake.KeyAccepted("secret", Handshake.ConnectKey("")), "no password given");
            T.Check(!Handshake.KeyAccepted("secret", "secret"), "key without the mod prefix");
            T.Check(!Handshake.KeyAccepted("", ""), "empty key");
        }

        [Test]
        private static void RejectReasonsAndTexts()
        {
            T.Check(Handshake.RejectVersion == 0 && Handshake.RejectFull == 1 &&
                    Handshake.RejectPassword == 2 && Handshake.RejectNotAllowed == 3 && Handshake.RejectOtherMod == 7, "reason numbers (PLAN 2.2 item 2)");
            foreach (byte reason in new byte[] { 0, 1, 2, 3, 200 })
                foreach (bool gave in new[] { false, true })
                {
                    var text = Handshake.RejectText(reason, gave);
                    T.Check(text.Length > 0 && !text.Any(char.IsDigit), $"reason {reason}: '{text}'");
                }
        }

        // 1.1.0 refuses a password that it does not have without a word. The likely reason is the version, not the invite.
        [Test]
        private static void ARefusalWithoutAReasonNamesTheVersionToo()
        {
            foreach (bool gave in new[] { false, true })
            {
                string text = Handshake.RefusalText(new byte[0], gave, "1.9.0");
                T.Check(text.Contains("same version of the mod") && text.Contains("invite"), text);
                T.Equal(text, Handshake.RefusalText(new byte[] { 200 }, gave, "1.9.0"), "a reason that only a later version has");
                T.Check(Handshake.IsLasting(text) && Handshake.GaveUpText(text).EndsWith(text), "reconnecting ends with it");
            }
        }

        private static string Said(byte reason, string hosts, string own = "1.8.9") => Handshake.RefusalText(Handshake.VersionRefusal(reason, hosts), false, own);

        [Test]
        private static void ARefusedGuestReadsBothVersions()
        {
            string plain = Handshake.RejectText(Handshake.RejectVersion, false);
            foreach (byte reason in new[] { Handshake.RejectVersion, Handshake.RejectOtherMod })
            {
                T.Equal("The host has 1.9.0, you have 1.8.9. Everybody needs the same version.", Said(reason, "1.9.0"), "both");
                T.Equal("The host has 10.10.10.10, you have 1.8.9. Everybody needs the same version.", Said(reason, "10.10.10.10"), "a long one");
                T.Equal(plain, Said(reason, "1.8.9"), "the same version");
                T.Equal(plain, Said(reason, ""), "empty");
                T.Equal(plain, Said(reason, new string('1', 17)), "too long to show");
                T.Equal(plain, Said(reason, new string('1', 33)), "too long to read");
                foreach (string bad in new[] { "1.9.0\n", "1.9.0-beta", "<b>1</b>", "1 9", "\u0661.0", "\u202e1.9", "v1.9.0" })
                    T.Equal(plain, Said(reason, bad), "wrong characters: " + bad);
                T.Equal(plain, Said(reason, "1.9.0", ""), "own not known");

                byte[] right = Handshake.VersionRefusal(reason, "1.9.0");
                T.Equal(reason, right[0], "the reason comes first, 1.1.0 reads only that");
                for (int length = 1; length < right.Length; length++)
                    T.Equal(plain, Handshake.RefusalText(Hostile.Cut(right, length), false, "1.8.9"), "cut to " + length);
                T.Equal(plain, Handshake.RefusalText(right.Concat(new byte[1]).ToArray(), false, "1.8.9"), "trailing byte");
                T.Equal(plain, Handshake.RefusalText(new byte[] { reason, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F }, false, "1.8.9"), "a length that never ends");
                T.Equal(plain, Handshake.RefusalText(new byte[] { reason, 2, 0xC3, 0x28 }, false, "1.8.9"), "no text at all");
                foreach (var (data, what) in Hostile.Random(703 + reason, 3000, 64))
                {
                    string text = Handshake.RefusalText(new[] { reason }.Concat(data).ToArray(), false, "1.8.9");
                    T.Check(text == plain || System.Text.RegularExpressions.Regex.IsMatch(text, @"^The host has [0-9.]{1,16}, you have 1\.8\.9\. Everybody"), what + ": " + text);
                }
            }
        }

        [Test]
        private static void PasswordGuessingIsSlowedDown()
        {
            var guard = new PasswordGuard<IPAddress>();
            var a = IPAddress.Parse("10.0.0.1");
            for (int i = 0; i < 5; i++)
            {
                T.Check(!guard.IsBlocked(a, i), "blocked too early at " + i);
                T.Check(guard.CountWrong(a, i), "answer " + i);
            }
            T.Check(guard.IsBlocked(a, 100), "not blocked after 5");
            T.Equal("Too many wrong passwords. Wait 10 seconds, then join again.", Handshake.RefusalText(guard.Refusal(a, 100), true, "1.0"), "how long");
            T.Equal((byte)1, guard.Refusal(a, 9999)[1], "the last second");
            T.Check(!guard.CountWrong(a, 100), "6th wrong password answered");
            T.Check(!guard.IsBlocked(IPAddress.Parse("10.0.0.2"), 100), "other address blocked");
            T.Check(guard.IsBlocked(a, 9999), "blocked until 10 s");
            T.Check(!guard.IsBlocked(a, 10000), "still blocked after 10 s");
            T.Check(guard.CountWrong(a, 10000), "not answered after 10 s");

            // A repeated attempt is known, at any time; another one is not, nor one that was not answered.
            var slow = new PasswordGuard<IPAddress>();
            for (int i = 0; i < 6; i++)
            {
                T.Check(!slow.IsRepeat(a, "4000 guess" + i), "a new one " + i);
                T.Equal(i < 5, slow.CountWrong(a, i, "4000 guess" + i), "answer " + i);
                T.Equal(i < 5, slow.IsRepeat(a, "4000 guess" + i), "the same again " + i);
            }
            T.Check(!slow.IsRepeat(a, "4001 guess0") && !slow.IsRepeat(IPAddress.Parse("10.0.0.2"), "4000 guess0"), "from elsewhere");
            T.Check(slow.IsRepeat(a, "4000 guess4"), "still known after 10 s");
            slow.CountWrong(a, 10000, "4000 later");
            T.Check(!slow.IsRepeat(a, "4000 guess4") && slow.IsRepeat(a, "4000 later"), "nothing piles up");

            // Forged sender addresses must not grow it without limit.
            var flood = new PasswordGuard<IPAddress>();
            int answered = 0;
            for (int i = 0; i < 2000; i++)
                if (flood.CountWrong(new IPAddress(new byte[] { 10, 1, (byte)(i >> 8), (byte)i }), 0)) answered++;
            T.Equal(256, answered, "addresses answered within one window");
            T.Check(flood.CountWrong(a, 10000), "room again after the window");
        }

        [Test]
        private static void PendingLimits()
        {
            var pending = new System.Collections.Generic.List<IPAddress>();
            IPAddress At(int n) => new IPAddress(new byte[] { 10, 0, 0, (byte)n });
            for (int i = 0; i < 4; i++)
            {
                T.Check(PendingLimit.Allows(pending, At(1), out _), "connection " + i + " of one address");
                pending.Add(At(1));
            }
            T.Check(!PendingLimit.Allows(pending, At(1), out _), "5th of one address");
            while (pending.Count < 16)
            {
                T.Check(PendingLimit.Allows(pending, At(pending.Count), out int nobody) && nobody < 0, "others still get in at " + pending.Count);
                pending.Add(At(pending.Count));
            }
            T.Check(PendingLimit.Allows(pending, At(99), out int giveUp) && giveUp == 0, "17th in all takes the oldest place of who has most");
            pending.RemoveAt(giveUp);
            pending.Add(At(99));
            for (int n = 0; n < pending.Count; n++) pending[n] = At(20 + n);
            T.Check(PendingLimit.Allows(pending, At(99), out giveUp) && giveUp == 0, "one each: the oldest for a new address");
            T.Check(!PendingLimit.Allows(pending, At(25), out _), "but none for who has one already");
        }
    }
}
