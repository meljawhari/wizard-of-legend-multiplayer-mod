using System.Collections.Generic;
using System.IO;

namespace WolMultiplayer.Network
{
    internal struct LobbyPlayer
    {
        public byte Slot;
        public bool Ready;
        public bool Away;  // lost the connection, its place is kept
        public int RttMs;  // to the host; -1 = not known, or the host itself
    }

    // LobbyState 0x28.
    //   guest -> host: [u8 ready 0/1]
    //   host -> guest: [u8 flags, bit0 = the host is playing][u8 count] count x [u8 slot][u8 flags][u16 rtt]
    //                  slot flags: bit0 ready, bit1 away. rtt 0xFFFF = not known.
    // No Unity, BepInEx or Harmony types: the unit tests link this file.
    internal sealed class LobbyList
    {
        private const ushort UnknownRtt = 0xFFFF;

        public bool HostPlaying;
        public readonly List<LobbyPlayer> Players = new List<LobbyPlayer>();

        internal byte[] Serialize()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)(HostPlaying ? 1 : 0));
                w.Write((byte)Players.Count);
                foreach (var p in Players)
                {
                    w.Write(p.Slot);
                    w.Write((byte)((p.Ready ? 1 : 0) | (p.Away ? 2 : 0)));
                    w.Write(p.RttMs < 0 ? UnknownRtt : p.RttMs >= UnknownRtt ? (ushort)(UnknownRtt - 1) : (ushort)p.RttMs);
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        // Throws on anything Serialize would not have written.
        internal static LobbyList Deserialize(byte[] data, int maxSlots)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                byte state = r.ReadByte();
                if (state > 1) throw new InvalidDataException($"Lobby flags {state}");
                var list = new LobbyList { HostPlaying = state == 1 };
                int count = r.ReadByte();
                if (count > maxSlots) throw new InvalidDataException($"Lobby of {count} players");
                int last = -1;
                for (int i = 0; i < count; i++)
                {
                    byte slot = r.ReadByte(), flags = r.ReadByte();
                    ushort rtt = r.ReadUInt16();
                    if (slot >= maxSlots || slot <= last) throw new InvalidDataException($"Lobby entry for slot {slot}");
                    if (flags > 3) throw new InvalidDataException($"Lobby flags {flags} of slot {slot}");
                    last = slot;
                    list.Players.Add(new LobbyPlayer
                    {
                        Slot = slot, Ready = (flags & 1) != 0, Away = (flags & 2) != 0,
                        RttMs = rtt == UnknownRtt ? -1 : rtt,
                    });
                }
                if (ms.Position != ms.Length) throw new InvalidDataException("Lobby has trailing bytes");
                return list;
            }
        }

        /// <summary>Guest, in the lobby: the host does not have what this player has said. Once the host plays, nobody's word counts any more.</summary>
        internal bool SaysOtherwise(int slot, bool ready) => !HostPlaying && Players.Exists(p => p.Slot == slot && p.Ready != ready);

        internal static byte[] Ready(bool ready) => new[] { (byte)(ready ? 1 : 0) };

        internal static bool ParseReady(byte[] data)
        {
            if (data.Length != 1 || data[0] > 1) throw new InvalidDataException($"Ready message of {data.Length} bytes");
            return data[0] == 1;
        }
    }
}
