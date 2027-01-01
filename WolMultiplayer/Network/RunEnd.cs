using System.IO;

namespace WolMultiplayer.Network
{
    // The end of a run as the host has it, the last two bytes of PvpMode:
    //   [u8 slot of the winner, 255 = none yet][u8 the credits lead to: 0 the summary of the run, 1 the title screen]
    // No Unity, BepInEx or Harmony types: the unit tests link this file.
    internal struct RunEnd
    {
        internal const int Nobody = -1;
        private const byte NobodyByte = 255;
        private const int Slots = 4;

        public int Winner;
        public bool CreditsToTitle;

        /// <summary>False for a scene of another run. A player who lost the connection comes back through the title screen.</summary>
        internal static bool SameRunIn(string scene) => scene is "TitleScreen" or "Ending" or "Credits" or "Epilogue";

        internal static void Write(BinaryWriter w, RunEnd end)
        {
            w.Write(end.Winner == Nobody ? NobodyByte : (byte)end.Winner);
            w.Write((byte)(end.CreditsToTitle ? 1 : 0));
        }

        internal static RunEnd Read(BinaryReader r)
        {
            byte winner = r.ReadByte(), leadsTo = r.ReadByte();
            if (winner != NobodyByte && winner >= Slots) throw new InvalidDataException("winner in slot " + winner);
            if (leadsTo > 1) throw new InvalidDataException("credits lead to " + leadsTo);
            return new RunEnd { Winner = winner == NobodyByte ? Nobody : winner, CreditsToTitle = leadsTo == 1 };
        }
    }
}
