// Where a wizard's copy may be on a guest (Network/CopyPlace.cs).
using WolMultiplayer.Network;

namespace WolMultiplayer.Tests
{
    internal static class CopyPlaceTests
    {
        // rush 2026-12-27 at 175.4 s: a pillar rose in the host's wizard, 2.3 units within one frame at 82 pictures a second.
        [Test]
        private static void AWizardThatWasThrownStrays()
        {
            T.Check(CopyPlace.Strays(2.3f, true, 1f / 82f), "it stood");
            T.Check(CopyPlace.Strays(2.3f, false, 1f / 82f), "it walked");
            T.Check(CopyPlace.Strays(0.36f, true, 1f / 82f), "a little, but it stands");
        }

        [Test]
        private static void AWizardThatWalksDoesNot()
        {
            foreach (float speed in new[] { 0f, 6f, 12f })
                for (float age = 0f; age < CopyPlace.FreshSec; age += 0.005f)
                    T.Check(!CopyPlace.Strays(speed * age, false, age), $"{speed} units a second for {age} s");
            T.Check(!CopyPlace.Strays(0.05f, true, 0.01f), "it stands, and touches somebody");
        }

        [Test]
        private static void AnOldPlaceSaysNothing()
        {
            T.Check(!CopyPlace.Strays(30f, true, CopyPlace.FreshSec), "the line stood still");
            T.Check(!CopyPlace.Strays(30f, false, 1000f), "nothing was heard yet");
        }
    }
}
