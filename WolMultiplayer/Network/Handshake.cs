using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace WolMultiplayer.Network
{
    // The join handshake as data: message layout, password rules, refusal texts. No Unity,
    // BepInEx or Harmony types in this file, so the unit tests can link it.
    internal static class Handshake
    {
        // See NetManager.ProtocolVersion. WireFormatTests holds what this number stands for.
        internal const ushort Protocol = 10;

        // Payload of Reject, and of a refused UDP connection request.
        internal const byte RejectVersion = 0;    // another protocol: [str the host's version], not at a connection request
        internal const byte RejectFull = 1;
        internal const byte RejectPassword = 2;
        internal const byte RejectNotAllowed = 3; // reserved for lobbies and tickets
        internal const byte RejectFlood = 4;      // also to a guest who has joined
        internal const byte RejectWait = 5;       // [u8 seconds]: too many wrong passwords
        internal const byte RejectProve = 6;      // UDP only: [8 bytes], ask again with them, see AddressProof
        internal const byte RejectOtherMod = 7;   // the same protocol, another version of the mod: [str the host's version]

        private const int VersionMax = 32; // bytes, as in Hello
        private const int VersionShown = 16;
        // Both texts about versions end with it, so that reconnecting knows them (IsLasting).
        private const string SameVersion = " Everybody needs the same version.";

        private const string BaseKey = "wol-mp";

        // What a guest presents before a UDP connection exists.
        internal static string ConnectKey(string password) => BaseKey + password;

        internal static bool KeyAccepted(string hostPassword, string key) =>
            key.StartsWith(BaseKey, StringComparison.Ordinal)
            && PasswordAccepted(hostPassword, key.Substring(BaseKey.Length));

        // A host without a password lets everybody in, also guests who still have one entered
        // from another game (hosting and joining share the setting).
        internal static bool PasswordAccepted(string hostPassword, string given)
        {
            if (hostPassword.Length == 0) return true;
            byte[] a = Encoding.UTF8.GetBytes(hostPassword);
            byte[] b = Encoding.UTF8.GetBytes(given);
            // Looks at every byte whatever matches, so the time taken says nothing about the password.
            int diff = a.Length ^ b.Length;
            for (int i = 0; i < b.Length; i++) diff |= b[i] ^ a[i % a.Length];
            return diff == 0;
        }

        // What the refused player reads.
        internal static string RejectText(byte reason, bool gavePassword)
        {
            switch (reason)
            {
                // The host's version is not known, or is none (OtherModText).
                case RejectVersion: return "Could not join: mod version mismatch." + SameVersion;
                case RejectFull: return "Could not join: the game is full.";
                case RejectPassword:
                    return gavePassword
                        ? "Wrong password. Change it in Multiplayer Settings and join again."
                        : "This game has a password. Enter it in Multiplayer Settings and join again.";
                case RejectFlood: return "The host ended the connection, because your game sent far too much. Restart the game before you join again.";
                // No reason, or one that this version does not know: most likely the host's mod is another one. 1.1.0 refuses a wrong password so, and any password is wrong there that it has not.
                default: return "The host did not let you in. Check that everybody has the same version of the mod, or ask for a new invite.";
            }
        }

        /// <summary>What a guest reads whose mod has another version than the host's. Only what can be a version is shown, for the host may send anything.</summary>
        internal static string OtherModText(string hosts, string own) =>
            IsVersion(hosts) && IsVersion(own) && hosts != own
                ? "The host has " + hosts + ", you have " + own + "." + SameVersion : RejectText(RejectVersion, false);

        // Numbers and points: BepInEx 5 does not load a plugin with any other version.
        private static bool IsVersion(string text)
        {
            if (text.Length == 0 || text.Length > VersionShown) return false;
            foreach (char c in text)
                if (c != '.' && (c < '0' || c > '9')) return false;
            return true;
        }

        internal static byte[] VersionRefusal(byte reason, string ours)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(reason);
                w.Write(ours);
                w.Flush();
                return ms.ToArray();
            }
        }

        // "": not said, or not as it has to be.
        private static string HostsVersion(byte[] refusal)
        {
            if (refusal.Length < 2) return "";
            try
            {
                using (var ms = new MemoryStream(refusal, 1, refusal.Length - 1))
                using (var r = new BinaryReader(ms))
                {
                    string version = WireText.Read(r, VersionMax);
                    return ms.Position == ms.Length ? version : "";
                }
            }
            catch (InvalidDataException) { return ""; }
            catch (EndOfStreamException) { return ""; }
        }

        /// <summary>What the host reads about a guest whose game itself has another version. Null: the same, or not known.</summary>
        internal static string? OtherGameText(string name, string theirs, string ours) =>
            theirs.Length == 0 || ours.Length == 0 || theirs == ours ? null
                : name + " has another version of the game. Update both, or rooms and enemies may differ.";

        // refusal: the reason and what belongs to it. Empty: none was given. own: the version of this mod.
        internal static string RefusalText(byte[] refusal, bool gavePassword, string own)
        {
            if (refusal.Length == 0) return RejectText(RejectNotAllowed, gavePassword);
            if (refusal[0] == RejectVersion || refusal[0] == RejectOtherMod) return OtherModText(HostsVersion(refusal), own);
            return refusal[0] == RejectWait && refusal.Length > 1
                ? $"Too many wrong passwords. Wait {refusal[1]} seconds, then join again."
                : RejectText(refusal[0], gavePassword);
        }

        // True if trying again at once can't help. "Full" can: a dropped guest's old connection may
        // still count until the host notices.
        internal static bool IsLasting(string failure) =>
            failure.EndsWith(SameVersion, StringComparison.Ordinal) || failure == RejectText(RejectNotAllowed, false)
            || failure == RejectText(RejectFlood, false)
            || failure == RejectText(RejectPassword, true) || failure == RejectText(RejectPassword, false)
            || failure == ConnectText.NotSupported;

        // What the player reads when reconnecting has failed. failure: the last attempt's, if any.
        internal static string GaveUpText(string? failure)
        {
            if (failure == null || failure == ConnectText.NoAnswer) return "Could not reconnect. The host did not answer.";
            return failure == RejectText(RejectFull, false)
                ? "Could not reconnect. The game is full." : "Could not reconnect. " + failure;
        }
    }

    // Hello 0x15: [u16 proto][str modVer<=32][str password<=64][u8 targetKind][str joinSecret<=64][u64 sessionToken][str gameVersion<=32]
    internal sealed class HelloMsg
    {
        public string ModVersion = "";
        public string Password = "";          // never log
        public JoinKind TargetKind;
        public string JoinSecret = "";        // never log
        public ulong SessionToken;            // never log or forward
        public string GameVersion = "";       // as on the title screen, "" = not known

        internal byte[] Serialize(ushort protocol)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(protocol);
                w.Write(ModVersion);
                w.Write(Password);
                w.Write((byte)TargetKind);
                w.Write(JoinSecret);
                w.Write(SessionToken);
                w.Write(GameVersion);
                w.Flush();
                return ms.ToArray();
            }
        }

        // The version comes first in every protocol; what follows may only be read when it is ours.
        internal static ushort ReadProtocol(byte[] data)
        {
            if (data.Length < 2) throw new EndOfStreamException("Hello without a version");
            return BitConverter.ToUInt16(data, 0);
        }

        internal static HelloMsg Deserialize(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                r.ReadUInt16();
                var m = new HelloMsg { ModVersion = WireText.Read(r, 32), Password = WireText.Read(r, 64) };
                byte kind = r.ReadByte();
                if (kind > (byte)JoinKind.Server) throw new InvalidDataException($"Hello target kind {kind}");
                m.TargetKind = (JoinKind)kind;
                m.JoinSecret = WireText.Read(r, 64);
                m.SessionToken = r.ReadUInt64();
                if (m.SessionToken == 0) throw new InvalidDataException("Hello without a session token");
                m.GameVersion = WireText.Read(r, 32);
                if (ms.Position != ms.Length) throw new InvalidDataException("Hello has trailing bytes");
                return m;
            }
        }
    }

    internal static class WireText
    {
        // Reads a BinaryWriter string of at most maxBytes UTF-8 bytes. BinaryReader.ReadString
        // would believe any length the sender claims and reserve memory for it.
        internal static string Read(BinaryReader r, int maxBytes)
        {
            int length = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte b = r.ReadByte();
                length |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                if (shift >= 14) throw new InvalidDataException("String length is too long");
            }
            if (length > maxBytes) throw new InvalidDataException($"String of {length} bytes, at most {maxBytes} allowed");
            byte[] bytes = r.ReadBytes(length);
            if (bytes.Length < length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }
    }

    // Connections that have not joined (yet) never make the game full: a stranger could keep friends
    // out with them. They have limits of their own. PerAddress leaves room for friends who share a
    // router and join at the same moment. When all places are taken, one of the address that holds the most
    // is given up for an address that holds fewer, so a stranger with a few addresses cannot take them all.
    internal static class PendingLimit
    {
        internal const int PerAddress = 4;
        internal const int Total = 16;

        /// <summary>pending: oldest first. giveUp: the place in it of the connection to end for this one, or -1.</summary>
        internal static bool Allows(IList<IPAddress> pending, IPAddress from, out int giveUp)
        {
            giveUp = -1;
            int same = Count(pending, from);
            if (same >= PerAddress) return false;
            if (pending.Count < Total) return true;
            int most = same;
            for (int i = 0; i < pending.Count; i++)
            {
                int count = Count(pending, pending[i]);
                if (count <= most) continue;
                most = count;
                giveUp = i;
            }
            return giveUp >= 0;
        }

        private static int Count(IList<IPAddress> pending, IPAddress from)
        {
            int same = 0;
            foreach (var address in pending) if (address.Equals(from)) same++;
            return same;
        }
    }

    // Slows down password guessing: after 5 wrong passwords an address is only told how long to wait, whatever
    // password it sends, until 10 s after the first of them. TFrom: an IP address.
    internal sealed class PasswordGuard<TFrom> where TFrom : notnull
    {
        internal const int MaxWrong = 5;
        internal const int WindowMs = 10000;
        private const int MaxAddresses = 256;

        private struct Entry { public long SinceMs; public int Wrong; public List<string>? Attempts; }
        private readonly Dictionary<TFrom, Entry> _entries = new Dictionary<TFrom, Entry>();

        internal bool IsBlocked(TFrom from, long nowMs) =>
            _entries.TryGetValue(from, out var e) && nowMs - e.SinceMs < WindowMs && e.Wrong >= MaxWrong;

        /// <summary>What a blocked address is told. The same for every password, so it gives nothing away.</summary>
        internal byte[] Refusal(TFrom from, long nowMs)
        {
            long leftMs = _entries.TryGetValue(from, out var e) ? e.SinceMs + WindowMs - nowMs : WindowMs;
            return new[] { Handshake.RejectWait, (byte)((leftMs + 999) / 1000) };
        }

        /// <summary>This very attempt was counted already, and answered with "wrong". UDP: a guest's request is repeated until the answer is
        /// there, 0.5 s later the first time, and each repeat was one more wrong password: on a slow line three were enough to have to wait.</summary>
        internal bool IsRepeat(TFrom from, string attempt) =>
            _entries.TryGetValue(from, out var e) && e.Attempts != null && e.Attempts.Contains(attempt);

        // Counts a wrong password. False: do not say that it is wrong.
        // attempt: what IsRepeat knows it by. The password must be part of it, or somebody could try others for free.
        internal bool CountWrong(TFrom from, long nowMs, string? attempt = null)
        {
            if (!_entries.TryGetValue(from, out var e) || nowMs - e.SinceMs >= WindowMs)
            {
                if (_entries.Count >= MaxAddresses) RemoveExpired(nowMs);
                if (_entries.Count >= MaxAddresses) return false;
                e = new Entry { SinceMs = nowMs };
            }
            e.Wrong++;
            if (attempt != null && e.Wrong <= MaxWrong) (e.Attempts ??= new List<string>()).Add(attempt);
            _entries[from] = e;
            return e.Wrong <= MaxWrong;
        }

        private void RemoveExpired(long nowMs)
        {
            var expired = new List<TFrom>();
            foreach (var kv in _entries) if (nowMs - kv.Value.SinceMs >= WindowMs) expired.Add(kv.Key);
            foreach (var address in expired) _entries.Remove(address);
        }
    }
}
