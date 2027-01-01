// Network/CutStrikes.cs: what a press says of the strikes of the cast before it
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CutStrikesTests
    {
        // moments-random-fight 2026-12-31_02-17-51, 109.4 s: the signature cuts the leap 80 ms after its landing, in the frame of its press.
        [Test]
        private static void APressThatCutsALeapSaysItsLanding()
        {
            var own = new CutStrikes();
            own.Ends(1, 10, 5f);
            own.Begins(10, 5f);
            T.Equal(2, own.Said(10), "in the frame of the cut");
            T.Equal(0, own.Said(11), "a frame later");
        }

        [Test]
        private static void ALeapThatWasOverJustBeforeIsSaidToo()
        {
            var own = new CutStrikes();
            own.Ends(1, 10, 5f);
            T.Equal(0, own.Said(14), "no cast has begun");
            own.Begins(15, 5.08f);
            T.Equal(2, own.Said(15), "the next cast, 80 ms later");
            own.Begins(17, 5.1f);
            T.Equal(0, own.Said(17), "the cast after that one");
        }

        [Test]
        private static void OneThatIsLongOverOrNeverStruckIsNotSaid()
        {
            var own = new CutStrikes();
            own.Ends(1, 10, 5f);
            own.Begins(40, 5f + CutStrikes.LagSec + 0.01f);
            T.Equal(0, own.Said(40), "too long ago");
            own.Ends(0, 50, 7f);
            own.Begins(50, 7f);
            T.Equal(0, own.Said(50), "cut in the air");
            own.Ends(2, 60, 8f);
            own.Ends(0, 62, 8.03f); // a dash
            own.Begins(63, 8.05f);
            T.Equal(0, own.Said(63), "another cast lies between");
        }

        [Test]
        private static void ACopyIsBehindAsLongAsStrikesAreMissing()
        {
            T.Check(CutStrikes.IsBehind(CutStrikes.Say(1), 0), "the landing is missing");
            T.Check(!CutStrikes.IsBehind(CutStrikes.Say(1), 1), "it has landed");
            T.Check(CutStrikes.IsBehind(CutStrikes.Say(3), 2), "one of three is missing");
            T.Check(!CutStrikes.IsBehind(1, 0) && !CutStrikes.IsBehind(0, 0), "1 is the word of a cast that has only taken off, 0 is none");
        }
    }
}
