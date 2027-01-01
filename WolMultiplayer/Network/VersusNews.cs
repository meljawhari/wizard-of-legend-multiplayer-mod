using System.IO;

namespace WolMultiplayer.Network
{
    internal enum VersusNewsKind : byte { Rematch, Result, NextRound, Score, Begin, Running, Freed }

    // PvpReset 0x0B, host to guests: what the host decided in versus. Uses no Unity type.
    //   rematch or back to the lobby: [u8 0][u16 number of the last PlayerState]
    //   a round is over:              [u8 1][u8 winner's slot, 255 = a draw][u8 count][u8 wins of each slot]
    //   the arena is reset:           [u8 2][u16 number of the last PlayerState]
    //   the score, to a joiner only:  [u8 3][u8 count][u8 wins of each slot]
    //   the countdown has begun:      [u8 4][i32 the host's clock then, ms][u8 number of the round]
    //   a round runs, to a joiner only: [u8 5][as 4][u8 1 = its result is being shown, 2 = the joiner has a wizard in it][u8 its wizards, a bit each]
    //   a place is free for good:     [u8 6][u8 slot]: its wins and tokens go, whoever comes next begins at zero
    internal sealed class VersusNews
    {
        internal const int Draw = -1;
        private const int MaxSlots = 4;
        private const byte DrawByte = 255;

        public VersusNewsKind Kind;
        public int Winner = Draw;
        public int[] Wins = new int[0];
        public ushort LastState; // what was sent up to here still shows the wizards of the round before
        public int HostMs;       // Begin
        public byte Round;
        public bool Over, Plays; // Running
        public byte Wizards;
        public byte Slot; // Freed

        internal byte[] Write()
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((byte)Kind);
                if (Kind == VersusNewsKind.Result || Kind == VersusNewsKind.Score)
                {
                    if (Kind == VersusNewsKind.Result) w.Write(Winner == Draw ? DrawByte : (byte)Winner);
                    w.Write((byte)Wins.Length);
                    foreach (int wins in Wins) w.Write(WireFit.Byte("rounds won", wins));
                }
                else if (Kind == VersusNewsKind.Begin || Kind == VersusNewsKind.Running)
                {
                    w.Write(HostMs);
                    w.Write(Round);
                    if (Kind == VersusNewsKind.Running)
                    {
                        w.Write((byte)((Over ? 1 : 0) | (Plays ? 2 : 0)));
                        w.Write(Wizards);
                    }
                }
                else if (Kind == VersusNewsKind.Freed) w.Write(Slot);
                else w.Write(LastState);
                return ms.ToArray();
            }
        }

        internal static VersusNews Read(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
            {
                var news = new VersusNews { Kind = (VersusNewsKind)r.ReadByte() };
                if (news.Kind > VersusNewsKind.Freed) throw new InvalidDataException($"versus news {news.Kind}");
                if (news.Kind == VersusNewsKind.Result || news.Kind == VersusNewsKind.Score)
                {
                    byte winner = news.Kind == VersusNewsKind.Result ? r.ReadByte() : DrawByte, count = r.ReadByte();
                    if (count > MaxSlots) throw new InvalidDataException($"wins of {count} players");
                    if (winner != DrawByte && winner >= count) throw new InvalidDataException($"slot {winner} won among {count}");
                    news.Winner = winner == DrawByte ? Draw : winner;
                    news.Wins = new int[count];
                    for (int slot = 0; slot < count; slot++) news.Wins[slot] = r.ReadByte();
                }
                else if (news.Kind == VersusNewsKind.Begin || news.Kind == VersusNewsKind.Running)
                {
                    news.HostMs = r.ReadInt32();
                    news.Round = r.ReadByte();
                    if (news.Kind == VersusNewsKind.Running)
                    {
                        byte how = r.ReadByte();
                        news.Wizards = r.ReadByte();
                        if (how > 3 || news.Wizards >= 1 << MaxSlots) throw new InvalidDataException($"round {how} with wizards {news.Wizards}");
                        news.Over = (how & 1) != 0;
                        news.Plays = (how & 2) != 0;
                    }
                }
                else if (news.Kind == VersusNewsKind.Freed)
                {
                    news.Slot = r.ReadByte();
                    if (news.Slot == 0 || news.Slot >= MaxSlots) throw new InvalidDataException($"slot {news.Slot} is free");
                }
                else news.LastState = r.ReadUInt16();
                if (ms.Position != ms.Length) throw new InvalidDataException("versus news: bytes left over");
                return news;
            }
        }
    }
}
