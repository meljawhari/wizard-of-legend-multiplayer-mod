// Network/RunEnd.cs.
using System.IO;
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class RunEndTests
    {
        private static byte[] Bytes(int winner, bool toTitle)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                RunEnd.Write(w, new RunEnd { Winner = winner, CreditsToTitle = toTitle });
                return ms.ToArray();
            }
        }

        private static RunEnd Read(params byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data))) return RunEnd.Read(r);
        }

        [Test]
        private static void ComesBackAsWritten()
        {
            for (int winner = RunEnd.Nobody; winner < 4; winner++)
                foreach (bool toTitle in new[] { false, true })
                {
                    byte[] data = Bytes(winner, toTitle);
                    T.Equal(2, data.Length, "bytes");
                    RunEnd end = Read(data);
                    T.Equal(winner, end.Winner, "winner");
                    T.Check(end.CreditsToTitle == toTitle, "where the credits lead");
                }
        }

        [Test]
        private static void RefusesWhatIsNotValid()
        {
            T.Throws<InvalidDataException>(() => Read(4, 0), "fifth slot");
            T.Throws<InvalidDataException>(() => Read(254, 0), "no slot at all");
            T.Throws<InvalidDataException>(() => Read(0, 2), "neither summary nor title");
            T.Throws<EndOfStreamException>(() => Read(0), "cut");
        }

        [Test]
        private static void KnowsWhichScenesBelongToTheSameRun()
        {
            foreach (string scene in new[] { "TitleScreen", "Ending", "Credits", "Epilogue" })
                T.Check(RunEnd.SameRunIn(scene), scene + ": who comes back is still in the run");
            foreach (string scene in new[] { "PlayerRoom", "Hub", "Ice", "FinalBossLevel", "PvP", "" })
                T.Check(!RunEnd.SameRunIn(scene), scene + ": another run");
        }
    }
}
