using System.IO;

namespace WolMultiplayer.Network
{
    internal enum PlayerNews : byte { LostConnection, Left, Returned, GivenUp, StandsStill, PlaceFree }

    // PlayerNotice 0x31, host -> guests: [u8 news][u8 slot][u16 seconds the place is kept].
    // No Unity, BepInEx or Harmony types: the unit tests link this file.
    internal struct PlayerNotice
    {
        private const int MaxNameChars = 20; // the notice is one line

        public PlayerNews News;
        public byte Slot;
        public ushort Seconds;

        internal byte[] Serialize() =>
            new[] { (byte)News, Slot, (byte)Seconds, (byte)(Seconds >> 8) };

        internal static PlayerNotice Deserialize(byte[] data, int maxSlots)
        {
            if (data.Length != 4 || data[0] > (byte)PlayerNews.PlaceFree || data[1] >= maxSlots)
                throw new InvalidDataException("bad PlayerNotice");
            return new PlayerNotice { News = (PlayerNews)data[0], Slot = data[1], Seconds = (ushort)(data[2] | data[3] << 8) };
        }

        private static string Short(string name) => name.Length > MaxNameChars ? name.Substring(0, MaxNameChars - 3).TrimEnd() + "..." : name;

        /// <summary>Not sent as a notice: PauseSync has the host's word.</summary>
        internal static string HasPaused(string name) => Short(name) + " has paused the game.";

        internal string Text(string name)
        {
            name = Short(name);
            switch (News)
            {
                case PlayerNews.Returned: return name + " is back.";
                case PlayerNews.GivenUp: return name + " did not come back.";
                case PlayerNews.StandsStill: return "Waiting for " + name + ". Their game is standing still.";
            }
            string what = name + (News == PlayerNews.Left ? " left the game." : " lost the connection.");
            return Seconds == 0 ? what : what + $" Their place is kept for {Seconds} second{(Seconds == 1 ? "" : "s")}.";
        }
    }
}
