using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class HostMovesTests
    {
        [Test]
        private static void EveryNewCountIsAMoveButTheFirst()
        {
            var moves = new HostMoves();
            T.Check(!moves.Hear(2, 10f), "the first count after joining");
            T.Check(!moves.Hear(2, 10.1f), "the same again");
            T.Check(moves.Hear(3, 10.2f), "counted on");
            T.Check(moves.Hear(0, 10.3f), "begins again");
            T.Check(!moves.Hear(0, 10.4f), "only once");
        }

        // playthrough-lightning 12-26-45, 959.1 s: moved here 41 ms before the host, back again, and there once more.
        [Test]
        private static void MovedHereFirstWaitsForTheHost()
        {
            var moves = new HostMoves();
            moves.Hear(0, 10f);
            moves.MovedHere(20f);
            T.Check(moves.Waits(20.04f), "the host's old position does not count");
            T.Check(moves.Hear(1, 20.06f) && !moves.Waits(20.06f), "its news does");
        }

        [Test]
        private static void AMoveThatTheHostDoesNotMakeIsPutRight()
        {
            var moves = new HostMoves();
            moves.MovedHere(20f);
            T.Check(!moves.Waits(20f + HostMoves.WaitSec), "not for long");
        }

        [Test]
        private static void AfterTheHostsNewsNothingWaits()
        {
            var moves = new HostMoves();
            moves.Hear(0, 10f);
            moves.Hear(1, 20f);
            moves.MovedHere(20.03f);
            T.Check(!moves.Waits(20.04f), "the host was first");
        }
    }
}
